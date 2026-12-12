import { useEffect, useState } from "react";
import type { EditableWidget, PrenaBridge } from "../bridge/types";
import { Workbench } from "../components/Workbench";
import logoUrl from "../assets/prena-logo.png";

interface PluginStudioProps {
  bridge: PrenaBridge;
  theme: "dark" | "light";
  onToggleTheme: () => void;
}

export function PluginStudio({ bridge, theme, onToggleTheme }: PluginStudioProps) {
  const [initialTarget, setInitialTarget] = useState<EditableWidget | null>(null);
  const [toast, setToast] = useState<{ type: "ok" | "err"; text: string } | null>(null);

  const notify = (type: "ok" | "err", text: string) => {
    setToast({ type, text });
    window.setTimeout(() => setToast(null), 4000);
  };

  useEffect(() => {
    bridge.getSelectedWidget().then((found) => {
      if (found) setInitialTarget(found);
    });
  }, [bridge]);

  return (
    <div className="studio-shell">
      {toast && <div className={`toast ${toast.type}`}>{toast.text}</div>}

      <header className="studio-titlebar">
        <div
          className="studio-drag-zone"
          onMouseDown={(e) => {
            if (e.button === 0) bridge.windowAction?.("drag");
          }}
          onDoubleClick={() => bridge.windowAction?.("toggle-max")}
        >
          <div className="brand-mark" style={{ width: 28, height: 28, borderRadius: 7 }}>
            <img src={logoUrl} alt="Prena" />
          </div>
          <span className="studio-title-text">轻呈 PPT 插件 · 互动课件工作台</span>
          <span className="studio-title-sub">
            {initialTarget
              ? `正在编辑第 ${initialTarget.slideIndex} 页「${initialTarget.title}」`
              : "支持离线 3D / ECharts / KaTeX 与封面原位激活"}
          </span>
        </div>

        <div className="studio-win-controls">
          <button
            className="win-ctrl-btn"
            onClick={onToggleTheme}
            title="切换浅色 / 深色主题"
          >
            {theme === "dark" ? "☀" : "🌙"}
          </button>
          <button
            className="win-ctrl-btn"
            onClick={() => bridge.windowAction?.("toggle-max")}
            title="最大化 / 还原"
          >
            □
          </button>
          <button
            className="win-ctrl-btn close"
            onClick={() => bridge.windowAction?.("close")}
            title="关闭"
          >
            ✕
          </button>
        </div>
      </header>

      <div className="studio-body">
        <Workbench
          bridge={bridge}
          initialEditTarget={initialTarget}
          onNotify={notify}
        />
      </div>
    </div>
  );
}
