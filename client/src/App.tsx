import { useEffect, useRef, useState } from "react";
import { invoke } from "@tauri-apps/api/core";
import { listen } from "@tauri-apps/api/event";
import { openPath } from "@tauri-apps/plugin-opener";
import { BUILTIN_TEMPLATES } from "./templates";
import "./App.css";

interface PrenaConfig {
  monitoringEnabled: boolean;
  keepState: boolean;
  forwardKeys: boolean;
  offlineThreeJs: boolean;
  minimizeToTray: boolean;
  autoStart: boolean;
}

interface LogEntry {
  time: string;
  level: string;
  message: string;
}

interface WidgetSummary {
  id: string;
  title: string;
  slideIndex: number;
  width: number;
  height: number;
  fullscreen: boolean;
}

interface AppStatusPayload {
  config: PrenaConfig;
  serverPort: number;
  slideshowActive: boolean;
  hostApp: string | null;
  presentationName: string | null;
  slideIndex: number;
  activeWidgetCount: number;
  activeWidgets: WidgetSummary[];
  cachedWindowCount: number;
  logs: LogEntry[];
}

interface InsertHtmlResult {
  hostApp: string;
  slideIndex: number;
  shapeName: string;
}

interface ExportResult {
  outputDir: string;
  indexPath: string;
  count: number;
  presentationName: string;
}

type TabKey = "dashboard" | "insert" | "settings";

export default function App() {
  const [status, setStatus] = useState<AppStatusPayload | null>(null);
  const [tab, setTab] = useState<TabKey>("dashboard");
  const [selectedTplId, setSelectedTplId] = useState(BUILTIN_TEMPLATES[0].id);
  const [customTitle, setCustomTitle] = useState(BUILTIN_TEMPLATES[0].title);
  const [customHtml, setCustomHtml] = useState(BUILTIN_TEMPLATES[0].html);
  const [storageMode, setStorageMode] = useState<"alt_text" | "text_frame">("alt_text");
  const [previewUrl, setPreviewUrl] = useState<string>("");
  const [toast, setToast] = useState<{ type: "ok" | "err"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const iframeRef = useRef<HTMLIFrameElement | null>(null);
  const fileInputRef = useRef<HTMLInputElement | null>(null);

  const showToast = (type: "ok" | "err", text: string) => {
    setToast({ type, text });
    window.setTimeout(() => setToast(null), 4200);
  };

  useEffect(() => {
    invoke<AppStatusPayload>("get_status")
      .then(setStatus)
      .catch((e) => showToast("err", String(e)));

    const unlistenPromise = listen<AppStatusPayload>("status-updated", (event) => {
      setStatus(event.payload);
    });

    return () => {
      unlistenPromise.then((fn) => fn());
    };
  }, []);

  const updateConfigField = async <K extends keyof PrenaConfig>(
    key: K,
    value: PrenaConfig[K]
  ) => {
    if (!status) return;
    const nextConfig: PrenaConfig = { ...status.config, [key]: value };
    try {
      const updated = await invoke<AppStatusPayload>("update_config", { config: nextConfig });
      setStatus(updated);
    } catch (err) {
      showToast("err", String(err));
    }
  };

  const refreshInlinePreview = async (htmlText: string) => {
    if (!htmlText.trim()) return;
    try {
      const url = await invoke<string>("set_inline_preview", { html: htmlText });
      setPreviewUrl(url);
    } catch {
      // Ignore if backend not ready yet
    }
  };

  useEffect(() => {
    if (tab === "insert") {
      refreshInlinePreview(customHtml);
    }
  }, [tab, selectedTplId]);

  const handleSelectTemplate = (id: string) => {
    setSelectedTplId(id);
    const tpl = BUILTIN_TEMPLATES.find((t) => t.id === id);
    if (tpl) {
      setCustomTitle(tpl.title);
      setCustomHtml(tpl.html);
      refreshInlinePreview(tpl.html);
    }
  };

  const insertWithCover = async (coverImageBase64?: string) => {
    if (!customHtml.trim()) {
      showToast("err", "请先选择模板或粘贴 HTML 代码");
      return;
    }
    setBusy(true);
    try {
      const res = await invoke<InsertHtmlResult>("insert_html_box", {
        req: {
          title: customTitle.trim() || "互动课件",
          html: customHtml,
          storageMode: coverImageBase64 ? "picture" : storageMode,
          coverImageBase64: coverImageBase64 ?? null,
        },
      });
      showToast(
        "ok",
        `已插入${coverImageBase64 ? "封面图" : "矩形"}到 ${res.hostApp} 第 ${res.slideIndex} 页（${res.shapeName}），按 F5 放映即可交互！`
      );
    } catch (err) {
      showToast("err", String(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCaptureAndInsert = () => {
    const win = iframeRef.current?.contentWindow;
    if (!win) {
      showToast("err", "实时预览尚未加载完成，请稍候重试");
      return;
    }
    setBusy(true);
    let settled = false;

    const onMsg = (event: MessageEvent) => {
      if (!event.data || event.data.type !== "prena-capture-result") return;
      if (settled) return;
      settled = true;
      window.removeEventListener("message", onMsg);

      if (event.data.dataUrl) {
        insertWithCover(event.data.dataUrl);
      } else {
        setBusy(false);
        showToast("err", event.data.error || "未能截取预览画面，请尝试选择自定义封面图");
      }
    };

    window.addEventListener("message", onMsg);
    win.postMessage({ type: "prena-capture-request" }, "*");

    window.setTimeout(() => {
      if (!settled) {
        settled = true;
        window.removeEventListener("message", onMsg);
        setBusy(false);
        showToast("err", "截取画面超时，请先点击“刷新预览”或使用“自选封面图”");
      }
    }, 3000);
  };

  const handlePickCoverImage = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = "";
    if (!file) return;
    const reader = new FileReader();
    reader.onload = () => {
      if (typeof reader.result === "string") {
        insertWithCover(reader.result);
      }
    };
    reader.readAsDataURL(file);
  };

  const handleInsert = () => insertWithCover(undefined);

  const handlePreview = async () => {
    if (!customHtml.trim()) return;
    try {
      await invoke("open_preview_window", {
        title: customTitle.trim() || "本地预览",
        html: customHtml,
      });
    } catch (err) {
      showToast("err", String(err));
    }
  };

  const handleExportEmergency = async () => {
    setBusy(true);
    try {
      const res = await invoke<ExportResult>("export_emergency_web");
      showToast("ok", `已导出 ${res.count} 个应急网页到：${res.outputDir}`);
      await openPath(res.indexPath);
    } catch (err) {
      showToast("err", String(err));
    } finally {
      setBusy(false);
    }
  };

  const cfg = status?.config;

  return (
    <div className="app-shell">
      <aside className="sidebar">
        <div className="brand">
          <div className="brand-logo">
            <img src="/prena-logo.png" alt="Prena" />
          </div>
          <div>
            <div className="brand-name">轻呈客户端</div>
            <div className="brand-sub">Prena · 离线 3D 呈现助手</div>
          </div>
        </div>

        <nav className="nav">
          <button
            className={`nav-btn ${tab === "dashboard" ? "active" : ""}`}
            onClick={() => setTab("dashboard")}
          >
            实时监控台
          </button>
          <button
            className={`nav-btn ${tab === "insert" ? "active" : ""}`}
            onClick={() => setTab("insert")}
          >
            一键插入 HTML 框
          </button>
          <button
            className={`nav-btn ${tab === "settings" ? "active" : ""}`}
            onClick={() => setTab("settings")}
          >
            偏好与教室保障
          </button>
        </nav>

        <div className="sidebar-footer">
          <div className={`status-dot ${cfg?.monitoringEnabled ? "on" : "off"}`}>
            <span />
            {cfg?.monitoringEnabled ? "监听运行中" : "监听已暂停"}
          </div>
          <div className="port-info">
            离线 Three.js 已内置 · 端口 {status?.serverPort ?? "--"}
          </div>
        </div>
      </aside>

      <main className="main">
        {toast && <div className={`toast ${toast.type}`}>{toast.text}</div>}

        {tab === "dashboard" && (
          <div className="page">
            <header className="page-head">
              <div>
                <h1>放映实时监控</h1>
                <p>在 PowerPoint 或 WPS 中画矩形贴入 HTML（或用左侧一键插入），按 F5 放映即刻激活。</p>
              </div>
              <div className="head-actions">
                <button
                  className={`btn ${cfg?.monitoringEnabled ? "btn-secondary" : "btn-primary"}`}
                  onClick={() =>
                    cfg && updateConfigField("monitoringEnabled", !cfg.monitoringEnabled)
                  }
                >
                  {cfg?.monitoringEnabled ? "暂停监听" : "恢复监听"}
                </button>
                <button
                  className="btn btn-outline"
                  disabled={busy}
                  onClick={handleExportEmergency}
                  title="将当前打开的 PPT 里所有 HTML 框导出为纯离线网页包"
                >
                  应急导出网页包
                </button>
              </div>
            </header>

            <section className="cards-grid">
              <div className="stat-card">
                <div className="stat-label">放映状态</div>
                <div className={`stat-value ${status?.slideshowActive ? "live" : ""}`}>
                  {status?.slideshowActive ? "正在放映" : "等待 F5 放映"}
                </div>
                <div className="stat-sub">
                  {status?.hostApp ?? "支持 PowerPoint / WPS 演示"}
                </div>
              </div>

              <div className="stat-card">
                <div className="stat-label">当前课件 / 页码</div>
                <div className="stat-value">
                  {status?.slideshowActive ? `第 ${status.slideIndex} 页` : "--"}
                </div>
                <div className="stat-sub">
                  {status?.presentationName ?? "尚未进入放映"}
                </div>
              </div>

              <div className="stat-card">
                <div className="stat-label">激活交互框 / 状态缓存</div>
                <div className="stat-value">
                  {status?.activeWidgetCount ?? 0} / {status?.cachedWindowCount ?? 0}
                </div>
                <div className="stat-sub">
                  {cfg?.keepState ? "翻页状态记忆已开启" : "翻页状态记忆已关闭"}
                </div>
              </div>
            </section>

            {status && status.activeWidgets.length > 0 && (
              <section className="panel">
                <div className="panel-title">当前页面激活的交互窗口</div>
                <div className="widget-list">
                  {status.activeWidgets.map((w) => (
                    <div key={w.id} className="widget-row">
                      <div>
                        <strong>{w.title}</strong>
                        <span className="muted">
                          {" "}
                          · 第 {w.slideIndex} 页 · {w.width}×{w.height}px
                        </span>
                      </div>
                      <button
                        className="btn btn-small"
                        onClick={() => invoke("toggle_widget_fullscreen", { id: w.id })}
                      >
                        {w.fullscreen ? "还原矩形" : "全屏放大"}
                      </button>
                    </div>
                  ))}
                </div>
              </section>
            )}

            <section className="panel log-panel">
              <div className="panel-head">
                <span className="panel-title">运行日志</span>
                <button className="btn-link" onClick={() => invoke("clear_logs")}>
                  清空
                </button>
              </div>
              <div className="log-box">
                {(status?.logs ?? []).length === 0 ? (
                  <div className="muted">暂无日志</div>
                ) : (
                  status!.logs
                    .slice()
                    .reverse()
                    .map((item, idx) => (
                      <div key={idx} className={`log-line ${item.level}`}>
                        <span className="log-time">[{item.time}]</span>
                        <span>{item.message}</span>
                      </div>
                    ))
                )}
              </div>
            </section>
          </div>
        )}

        {tab === "insert" && (
          <div className="page">
            <header className="page-head">
              <div>
                <h1>一键插入 HTML 交互框</h1>
                <p>自动在当前打开的 PowerPoint / WPS 幻灯片上生成定位矩形并写入离线代码。</p>
              </div>
              <div className="head-actions">
                <button className="btn btn-outline" onClick={handlePreview}>
                  独立窗口预览
                </button>
                <button
                  className="btn btn-secondary"
                  disabled={busy}
                  onClick={() => fileInputRef.current?.click()}
                >
                  自选封面图插入
                </button>
                <button
                  className="btn btn-primary"
                  disabled={busy}
                  onClick={handleCaptureAndInsert}
                >
                  {busy ? "处理中..." : "截当前画面插封面图"}
                </button>
                <input
                  ref={fileInputRef}
                  type="file"
                  accept="image/png,image/jpeg,image/webp"
                  style={{ display: "none" }}
                  onChange={handlePickCoverImage}
                />
              </div>
            </header>

            <section className="tpl-grid">
              {BUILTIN_TEMPLATES.map((tpl) => (
                <div
                  key={tpl.id}
                  className={`tpl-card ${selectedTplId === tpl.id ? "selected" : ""}`}
                  onClick={() => handleSelectTemplate(tpl.id)}
                >
                  <div className="tpl-subject">{tpl.subject}</div>
                  <div className="tpl-title">{tpl.title}</div>
                  <div className="tpl-desc">{tpl.description}</div>
                </div>
              ))}
            </section>

            <section className="panel preview-split">
              <div className="preview-pane">
                <div className="code-head" style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                  <span>实时 3D 预览（拖拽调好角度，点右上角“截当前画面插封面图”）</span>
                  <button className="btn-link" onClick={() => refreshInlinePreview(customHtml)}>
                    刷新预览
                  </button>
                </div>
                <iframe
                  ref={iframeRef}
                  className="preview-iframe"
                  src={previewUrl || "about:blank"}
                  title="轻呈实时预览"
                />
              </div>

              <div className="editor-pane">
                <div className="form-row">
                  <label>
                    <span>课件名称</span>
                    <input
                      type="text"
                      value={customTitle}
                      onChange={(e) => setCustomTitle(e.target.value)}
                      placeholder="例如：正方体动态截面"
                    />
                  </label>

                  <label>
                    <span>文字矩形备用模式</span>
                    <select
                      value={storageMode}
                      onChange={(e) => setStorageMode(e.target.value as "alt_text" | "text_frame")}
                    >
                      <option value="alt_text">矩形可选文字</option>
                      <option value="text_frame">直接贴入矩形文本框</option>
                    </select>
                  </label>
                </div>

                <div className="code-head" style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                  <span>HTML 源码（支持 local://three.min.js 离线运行）</span>
                  <button className="btn-link" disabled={busy} onClick={handleInsert}>
                    改为插入文字矩形 →
                  </button>
                </div>
                <textarea
                  className="code-editor"
                  value={customHtml}
                  onChange={(e) => setCustomHtml(e.target.value)}
                  spellCheck={false}
                />
              </div>
            </section>
          </div>
        )}

        {tab === "settings" && cfg && (
          <div className="page">
            <header className="page-head">
              <div>
                <h1>偏好与教室防翻车设置</h1>
                <p>所有交互渲染均通过系统原生 WebView2 本地完成，不依赖外部网络。</p>
              </div>
            </header>

            <section className="panel settings-list">
              <label className="setting-item">
                <div>
                  <div className="setting-title">翻页状态记忆</div>
                  <div className="setting-desc">
                    翻到下一页后保留刚才的 3D 旋转角度与滑块状态，翻回时 0 延迟恢复。
                  </div>
                </div>
                <input
                  type="checkbox"
                  checked={cfg.keepState}
                  onChange={(e) => updateConfigField("keepState", e.target.checked)}
                />
              </label>

              <label className="setting-item">
                <div>
                  <div className="setting-title">键盘与翻页笔按键透传</div>
                  <div className="setting-desc">
                    在 3D 画面里拖拽交互后，按方向键、PageUp / PageDown 或 ESC 依然能正常翻页与退出放映。
                  </div>
                </div>
                <input
                  type="checkbox"
                  checked={cfg.forwardKeys}
                  onChange={(e) => updateConfigField("forwardKeys", e.target.checked)}
                />
              </label>

              <label className="setting-item">
                <div>
                  <div className="setting-title">内置离线 Three.js 引擎</div>
                  <div className="setting-desc">
                    自动将 local://three.min.js 及常见 Three.js CDN 链接重定向到内置离线库，断网教室也能丝滑运行。
                  </div>
                </div>
                <input
                  type="checkbox"
                  checked={cfg.offlineThreeJs}
                  onChange={(e) => updateConfigField("offlineThreeJs", e.target.checked)}
                />
              </label>

              <label className="setting-item">
                <div>
                  <div className="setting-title">关闭窗口时最小化到系统托盘</div>
                  <div className="setting-desc">
                    点击右上角关闭按钮后在右下角托盘静默待命，右键托盘图标可彻底退出。
                  </div>
                </div>
                <input
                  type="checkbox"
                  checked={cfg.minimizeToTray}
                  onChange={(e) => updateConfigField("minimizeToTray", e.target.checked)}
                />
              </label>

              <label className="setting-item">
                <div>
                  <div className="setting-title">Windows 开机自动启动</div>
                  <div className="setting-desc">
                    适合固定教室或常用电脑，开机后自动静默就绪，直接打开 PPT 放映即可。
                  </div>
                </div>
                <input
                  type="checkbox"
                  checked={cfg.autoStart}
                  onChange={(e) => updateConfigField("autoStart", e.target.checked)}
                />
              </label>
            </section>
          </div>
        )}
      </main>
    </div>
  );
}
