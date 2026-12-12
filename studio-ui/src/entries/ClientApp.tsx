import { useEffect, useState } from "react";
import type { AppStatusPayload, PrenaBridge, PrenaConfig } from "../bridge/types";
import { Workbench } from "../components/Workbench";
import logoUrl from "../assets/prena-logo.png";

type TabKey = "dashboard" | "workbench" | "settings";

interface ClientAppProps {
  bridge: PrenaBridge;
  theme: "dark" | "light";
  onToggleTheme: () => void;
}

export function ClientApp({ bridge, theme, onToggleTheme }: ClientAppProps) {
  const [status, setStatus] = useState<AppStatusPayload | null>(null);
  const [tab, setTab] = useState<TabKey>("dashboard");
  const [toast, setToast] = useState<{ type: "ok" | "err"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const notify = (type: "ok" | "err", text: string) => {
    setToast({ type, text });
    window.setTimeout(() => setToast(null), 4200);
  };

  useEffect(() => {
    bridge
      .getClientStatus?.()
      .then(setStatus)
      .catch((e) => notify("err", String(e)));

    const unsub = bridge.subscribeClientStatus?.((payload) => setStatus(payload));
    return () => {
      unsub?.();
    };
  }, [bridge]);

  const updateConfigField = async <K extends keyof PrenaConfig>(
    key: K,
    value: PrenaConfig[K]
  ) => {
    if (!status || !bridge.updateClientConfig) return;
    const nextConfig: PrenaConfig = { ...status.config, [key]: value };
    try {
      const updated = await bridge.updateClientConfig(nextConfig);
      setStatus(updated);
    } catch (err) {
      notify("err", String(err));
    }
  };

  const handleExportEmergency = async () => {
    if (!bridge.exportEmergencyWeb) return;
    setBusy(true);
    try {
      const res = await bridge.exportEmergencyWeb();
      notify("ok", `已导出 ${res.count} 个离线应急网页到：${res.outputDir}`);
    } catch (err) {
      notify("err", String(err));
    } finally {
      setBusy(false);
    }
  };

  const cfg = status?.config;

  return (
    <div className="client-shell">
      {toast && <div className={`toast ${toast.type}`}>{toast.text}</div>}

      <aside className="client-sidebar">
        <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", gap: 8 }}>
          <div style={{ display: "flex", alignItems: "center", gap: 10 }}>
            <div className="brand-mark">
              <img src={logoUrl} alt="Prena" />
            </div>
            <div>
              <div style={{ fontSize: 15.5, fontWeight: 700 }}>轻呈客户端</div>
              <div className="muted" style={{ fontSize: 11 }}>
                Prena · 离线互动助手
              </div>
            </div>
          </div>
          <button
            className="btn btn-ghost btn-small"
            onClick={onToggleTheme}
            title="切换浅色 / 深色主题"
          >
            {theme === "dark" ? "☀" : "🌙"}
          </button>
        </div>

        <nav className="client-nav">
          <button
            className={`nav-btn ${tab === "dashboard" ? "active" : ""}`}
            onClick={() => setTab("dashboard")}
          >
            实时监控台
          </button>
          <button
            className={`nav-btn ${tab === "workbench" ? "active" : ""}`}
            onClick={() => setTab("workbench")}
          >
            互动课件工坊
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
          <div className="muted" style={{ fontSize: 11 }}>
            K12 离线库就绪 · 端口 {status?.serverPort ?? "--"}
          </div>
        </div>
      </aside>

      <main className={`client-main ${tab === "workbench" ? "no-scroll" : ""}`}>
        {tab === "dashboard" && (
          <div className="page">
            <header className="page-head">
              <div>
                <h1>放映实时监控</h1>
                <p>
                  绿色便携，无需安装插件即可监听 PowerPoint / WPS 全屏放映（F5），原位激活交互课件。
                </p>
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
                        className="btn btn-outline btn-small"
                        onClick={() => bridge.toggleWidgetFullscreen?.(w.id)}
                      >
                        {w.fullscreen ? "还原矩形" : "全屏放大"}
                      </button>
                    </div>
                  ))}
                </div>
              </section>
            )}

            <section className="panel">
              <div className="panel-head">
                <span className="panel-title">运行日志</span>
                <button className="btn-link" onClick={() => bridge.clearLogs?.()}>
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

        {tab === "workbench" && (
          <Workbench bridge={bridge} onNotify={notify} />
        )}

        {tab === "settings" && cfg && (
          <div className="page">
            <header className="page-head">
              <div>
                <h1>偏好与教室防翻车设置</h1>
                <p>所有交互渲染均通过系统原生 WebView2 本地完成，内置 K12 常用教学引擎，不依赖外网。</p>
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
                  <div className="setting-title">K12 离线库与 CDN 自动接管</div>
                  <div className="setting-desc">
                    自动将 local:// 及常见 CDN 上的 Three.js、OrbitControls、ECharts、KaTeX 重定向到本地内置离线库，断网教室丝滑运行。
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
