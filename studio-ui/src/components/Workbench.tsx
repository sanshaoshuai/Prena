import { useEffect, useMemo, useRef, useState } from "react";
import type {
  EditableWidget,
  PrenaBridge,
  SlideTemplate,
  WidgetSubmitRequest,
} from "../bridge/types";
import { attachPrenaMeta, parseWidgetMeta, stripPrenaHeader } from "../utils/meta";
import { buildGlbViewerHtml } from "../utils/glbViewer";

interface WorkbenchProps {
  bridge: PrenaBridge;
  initialEditTarget?: EditableWidget | null;
  onNotify: (type: "ok" | "err", text: string) => void;
  onSubmitted?: (mode: "insert" | "update", msg: string) => void;
}

export function Workbench({
  bridge,
  initialEditTarget = null,
  onNotify,
  onSubmitted,
}: WorkbenchProps) {
  const [templates, setTemplates] = useState<SlideTemplate[]>([]);
  const [rightTab, setRightTab] = useState<"templates" | "code">("templates");
  const [subjectFilter, setSubjectFilter] = useState<string>("全部");

  const [selectedTplId, setSelectedTplId] = useState<string>("");
  const [title, setTitle] = useState<string>("");
  const [html, setHtml] = useState<string>("");
  const [activeModelId, setActiveModelId] = useState<string>("");
  const [activeModelSourcePath, setActiveModelSourcePath] = useState<string>("");
  const [storageMode, setStorageMode] = useState<"alt_text" | "text_frame">("alt_text");
  const [previewUrl, setPreviewUrl] = useState<string>("");
  const [busy, setBusy] = useState<boolean>(false);
  const [editTarget, setEditTarget] = useState<EditableWidget | null>(initialEditTarget);

  const iframeRef = useRef<HTMLIFrameElement | null>(null);
  const previewBoxRef = useRef<HTMLDivElement | null>(null);

  const refreshPreview = async (code: string) => {
    if (!code.trim()) return;
    try {
      const url = await bridge.setPreviewHtml(code);
      setPreviewUrl(url);
    } catch {
      // ignore transient error during boot
    }
  };

  useEffect(() => {
    let active = true;
    bridge.getTemplates().then((list) => {
      if (!active) return;
      setTemplates(list);
      if (!initialEditTarget && list.length > 0 && !html) {
        const first = list[0];
        setSelectedTplId(first.id);
        setTitle(first.title);
        setHtml(first.html);
        refreshPreview(first.html);
      }
    });
    return () => {
      active = false;
    };
  }, [bridge]);

  useEffect(() => {
    if (initialEditTarget) {
      applyEditTarget(initialEditTarget);
    }
  }, [initialEditTarget]);

  const applyEditTarget = (target: EditableWidget) => {
    setEditTarget(target);
    const meta = target.meta || parseWidgetMeta(target.html);
    setSelectedTplId(meta?.templateId || "");
    setTitle(target.title || meta?.title || "互动课件");
    const clean = stripPrenaHeader(target.html);
    setHtml(clean);
    setRightTab("code");
    refreshPreview(clean);
  };

  const subjects = useMemo(() => {
    const set = new Set<string>(["全部"]);
    for (const t of templates) {
      const mainSub = t.subject.split("·")[0].trim();
      if (mainSub) set.add(mainSub);
    }
    return Array.from(set);
  }, [templates]);

  const filteredTemplates = useMemo(() => {
    if (subjectFilter === "全部") return templates;
    return templates.filter((t) => t.subject.startsWith(subjectFilter));
  }, [templates, subjectFilter]);

  const handleSelectTemplate = (tpl: SlideTemplate) => {
    setSelectedTplId(tpl.id);
    setActiveModelId("");
    setActiveModelSourcePath("");
    setTitle(tpl.title);
    setHtml(tpl.html);
    refreshPreview(tpl.html);
  };

  const handleReadSelected = async () => {
    setBusy(true);
    try {
      const found = await bridge.getSelectedWidget();
      if (!found) {
        onNotify("err", "请先在 PowerPoint / WPS 中单击选中一个已插入的轻呈封面图或交互框");
        return;
      }
      applyEditTarget(found);
      onNotify("ok", `已读取第 ${found.slideIndex} 页「${found.title}」，修改后可原地更新`);
    } catch (err) {
      onNotify("err", String(err));
    } finally {
      setBusy(false);
    }
  };

  const handleImportHtml = async () => {
    try {
      const imported = await bridge.importLocalHtml();
      if (!imported) return;
      setSelectedTplId("");
      setActiveModelId("");
      setActiveModelSourcePath("");
      setTitle(imported.title);
      setHtml(imported.html);
      setRightTab("code");
      refreshPreview(imported.html);
      onNotify("ok", `已导入本地 HTML：${imported.title}`);
    } catch (err) {
      onNotify("err", String(err));
    }
  };

  const handleImportGlb = async () => {
    try {
      const imported = await bridge.importLocalGlb();
      if (!imported) return;
      const viewerHtml = buildGlbViewerHtml(imported.title, imported.modelId);
      setSelectedTplId("");
      setActiveModelId(imported.modelId);
      setActiveModelSourcePath(imported.sourcePath || "");
      setTitle(imported.title);
      setHtml(viewerHtml);
      refreshPreview(viewerHtml);
      const sizeKB = (imported.sizeBytes / 1024).toFixed(1);
      const embedHint =
        imported.sizeBytes <= 2621440
          ? "（将自动内嵌进 PPT 文件内部，跨电脑离线可用）"
          : "（将保存到同目录 prena_models/）";
      onNotify("ok", `已加载 3D 模型 ${imported.fileName} (${sizeKB} KB)${embedHint}`);
    } catch (err) {
      onNotify("err", String(err));
    }
  };

  const captureCanvasDataUrl = (): Promise<string> => {
    return new Promise((resolve, reject) => {
      const win = iframeRef.current?.contentWindow;
      if (!win) {
        reject(new Error("实时预览尚未加载完成，请稍候重试"));
        return;
      }
      let settled = false;
      const onMsg = (event: MessageEvent) => {
        if (!event.data || event.data.type !== "prena-capture-result") return;
        if (settled) return;
        settled = true;
        window.removeEventListener("message", onMsg);
        if (event.data.dataUrl) {
          resolve(event.data.dataUrl as string);
        } else {
          reject(new Error(event.data.error || "未能截取画布，请使用“自选封面图”或直接保留原封面"));
        }
      };
      window.addEventListener("message", onMsg);
      win.postMessage({ type: "prena-capture-request" }, "*");
      window.setTimeout(() => {
        if (!settled) {
          settled = true;
          window.removeEventListener("message", onMsg);
          reject(new Error("截取画面超时，请先点击“刷新预览”或改用“自选封面图”"));
        }
      }, 3000);
    });
  };

  const computeCropRect = () => {
    const el = previewBoxRef.current;
    if (!el) return undefined;
    const r = el.getBoundingClientRect();
    return {
      x: r.left,
      y: r.top,
      width: r.width,
      height: r.height,
      dpr: window.devicePixelRatio || 1,
    };
  };

  const handleSubmit = async (
    coverMode: "capture" | "custom-image" | "plain-rect" | "keep-existing"
  ) => {
    if (!html.trim()) {
      onNotify("err", "请先选择教研模板或编写/导入 HTML 代码");
      return;
    }

    const finalTitle = title.trim() || "互动课件";
    const taggedHtml = attachPrenaMeta(html, finalTitle, selectedTplId || undefined);

    setBusy(true);
    try {
      let coverImageBase64: string | null = null;
      let cropRect = undefined;

      if (coverMode === "capture") {
        if (bridge.capabilities.captureMode === "webview2-crop") {
          cropRect = computeCropRect();
        } else {
          coverImageBase64 = await captureCanvasDataUrl();
        }
      } else if (coverMode === "custom-image" && bridge.pickCoverImage) {
        const picked = await bridge.pickCoverImage();
        if (!picked) {
          setBusy(false);
          return;
        }
        coverImageBase64 = picked;
      }

      const mode = editTarget ? "update" : "insert";
      const req: WidgetSubmitRequest = {
        mode,
        targetShapeId: editTarget?.shapeId,
        targetShapeName: editTarget?.shapeName,
        targetSlideIndex: editTarget?.slideIndex,
        title: finalTitle,
        html: taggedHtml,
        modelId: activeModelId || undefined,
        modelSourcePath: activeModelSourcePath || undefined,
        templateId: selectedTplId || undefined,
        coverMode,
        storageMode,
        coverImageBase64,
        cropRect,
      };

      const res = await bridge.submitWidget(req);
      if (res.ok) {
        const msg =
          res.message ||
          (mode === "update"
            ? `已原地更新第 ${res.slideIndex ?? editTarget?.slideIndex ?? ""} 页「${finalTitle}」，保持原排版与大小不变`
            : `已插入到 ${res.hostApp || "当前幻灯片"} 第 ${res.slideIndex ?? ""} 页（${res.shapeName || finalTitle}），按 F5 放映即可交互！`);
        onNotify("ok", msg);
        onSubmitted?.(mode, msg);
      } else if (res.message) {
        onNotify("err", res.message);
      }
    } catch (err) {
      onNotify("err", String(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="workbench">
      {editTarget && (
        <div className="wb-edit-banner">
          <div>
            <strong>编辑模式</strong> · 正在修改第 {editTarget.slideIndex} 页的「
            {editTarget.title}」（{editTarget.shapeName}），保存将原地更新并保持原有位置与尺寸
          </div>
          <button
            className="btn btn-ghost btn-small"
            onClick={() => setEditTarget(null)}
          >
            退出编辑（改为新建）
          </button>
        </div>
      )}

      <div className="wb-topbar">
        <div className="wb-tabs">
          <button
            className={`wb-tab ${rightTab === "templates" ? "active" : ""}`}
            onClick={() => setRightTab("templates")}
          >
            K12 教研模板库 ({templates.length})
          </button>
          <button
            className={`wb-tab ${rightTab === "code" ? "active" : ""}`}
            onClick={() => setRightTab("code")}
          >
            HTML 代码工坊
          </button>
        </div>

        <div className="head-actions">
          <button
            className="btn btn-secondary btn-small"
            disabled={busy}
            onClick={handleReadSelected}
            title="读取 PowerPoint / WPS 当前选中的轻呈封面图进行二次修改"
          >
            读取选中课件
          </button>
          <button
            className="btn btn-outline btn-small"
            disabled={busy}
            onClick={handleImportGlb}
            title="导入 Sculta / Blender / CAD 生成的 .glb 3D 模型，自带拆解与剖切交互"
          >
            📦 导入 .glb 模型
          </button>
          <button
            className="btn btn-secondary btn-small"
            disabled={busy}
            onClick={handleImportHtml}
          >
            导入本地 HTML
          </button>
          {bridge.capabilities.canOpenStandalonePreview && bridge.openStandalonePreview && (
            <button
              className="btn btn-outline btn-small"
              onClick={() =>
                bridge
                  .openStandalonePreview?.(title.trim() || "本地预览", html)
                  .catch((e) => onNotify("err", String(e)))
              }
            >
              独立窗口预览
            </button>
          )}
        </div>
      </div>

      <div className="wb-split">
        <div className="wb-left">
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 8 }}>
            <span className="muted" style={{ fontSize: 12 }}>
              实时离线预览（调好角度后点击右下角截取封面）
            </span>
            <button className="btn-link" onClick={() => refreshPreview(html)}>
              ↻ 刷新预览
            </button>
          </div>

          <div ref={previewBoxRef} className="preview-box">
            <iframe
              ref={iframeRef}
              className="preview-iframe"
              src={previewUrl || "about:blank"}
              title="轻呈实时预览"
            />
          </div>

          <div style={{ display: "flex", gap: 6, flexWrap: "wrap", alignItems: "center" }}>
            <span className="muted" style={{ fontSize: 11.5 }}>
              已内置 K12 离线库：
            </span>
            <span className="pill">Three.js</span>
            <span className="pill">OrbitControls</span>
            <span className="pill">GLTFLoader</span>
            <span className="pill pill-sky">ECharts</span>
            <span className="pill pill-amber">KaTeX</span>
          </div>
        </div>

        <div className="wb-right">
          <div className="form-grid">
            <label className="field">
              <span>课件标题</span>
              <input
                type="text"
                value={title}
                onChange={(e) => setTitle(e.target.value)}
                placeholder="例如：正方体动态截面"
              />
            </label>
            {!editTarget && bridge.capabilities.hostType === "client" && (
              <label className="field">
                <span>矩形备用存储</span>
                <select
                  value={storageMode}
                  onChange={(e) =>
                    setStorageMode(e.target.value as "alt_text" | "text_frame")
                  }
                >
                  <option value="alt_text">可选文字</option>
                  <option value="text_frame">文本框</option>
                </select>
              </label>
            )}
          </div>

          {rightTab === "templates" ? (
            <>
              <div className="wb-filter-row">
                {subjects.map((sub) => (
                  <button
                    key={sub}
                    className={`chip ${subjectFilter === sub ? "active" : ""}`}
                    onClick={() => setSubjectFilter(sub)}
                  >
                    {sub}
                  </button>
                ))}
              </div>

              <div className="tpl-list">
                {filteredTemplates.map((tpl) => (
                  <div
                    key={tpl.id}
                    className={`tpl-card ${selectedTplId === tpl.id ? "selected" : ""}`}
                    onClick={() => handleSelectTemplate(tpl)}
                  >
                    <div className="tpl-card-head">
                      <span className="tpl-title">{tpl.title}</span>
                      <span className="pill">{tpl.grade} · {tpl.subject}</span>
                    </div>
                    <div className="tpl-desc">{tpl.description}</div>
                  </div>
                ))}
              </div>
            </>
          ) : (
            <>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                <span className="muted" style={{ fontSize: 11.5 }}>
                  支持 <code>local://three.min.js</code> / <code>OrbitControls.js</code> / <code>echarts.min.js</code> / <code>katex.min.js</code>，外部 CDN 自动离线接管
                </span>
                <button className="btn-link" onClick={() => refreshPreview(html)}>
                  应用到预览 →
                </button>
              </div>
              <textarea
                className="code-editor"
                value={html}
                onChange={(e) => setHtml(e.target.value)}
                spellCheck={false}
              />
            </>
          )}
        </div>
      </div>

      <div className="wb-footer">
        <div>
          {!editTarget && (
            <button
              className="btn btn-ghost btn-small"
              disabled={busy}
              onClick={() => handleSubmit("plain-rect")}
            >
              改为插入纯文字矩形 →
            </button>
          )}
        </div>

        <div className="head-actions">
          {editTarget && (
            <button
              className="btn btn-outline"
              disabled={busy}
              onClick={() => handleSubmit("keep-existing")}
            >
              仅更新代码（保留原封面）
            </button>
          )}
          <button
            className="btn btn-secondary"
            disabled={busy}
            onClick={() => handleSubmit("custom-image")}
          >
            {editTarget ? "换自选封面并更新" : "自选封面图插入"}
          </button>
          <button
            className="btn btn-primary"
            disabled={busy}
            onClick={() => handleSubmit("capture")}
          >
            {busy
              ? "处理中..."
              : editTarget
                ? "截新画面并原地更新"
                : "截当前画面插封面图"}
          </button>
        </div>
      </div>
    </div>
  );
}
