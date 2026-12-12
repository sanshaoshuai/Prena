import { useState } from "react";
import type { PrenaBridge } from "../bridge/types";
import logoUrl from "../assets/prena-logo.png";

interface PluginDrawerProps {
  bridge: PrenaBridge;
  theme: "dark" | "light";
  onToggleTheme: () => void;
}

export function PluginDrawer({ bridge, theme, onToggleTheme }: PluginDrawerProps) {
  const [busy, setBusy] = useState(false);

  const runAction = async (act: "insert" | "edit-selected" | "export") => {
    setBusy(true);
    try {
      await bridge.drawerAction?.(act);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="drawer-shell">
      <div className="drawer-head">
        <div className="drawer-brand">
          <div className="brand-mark">
            <img src={logoUrl} alt="Prena" />
          </div>
          <div>
            <div style={{ fontSize: 15, fontWeight: 700 }}>轻呈 · 右侧抽屉</div>
            <div className="muted" style={{ fontSize: 11 }}>
              Prena K12 离线互动课件工作台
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

      <button
        className="btn btn-primary"
        style={{ width: "100%", padding: "11px 14px", fontSize: 13 }}
        disabled={busy}
        onClick={() => runAction("insert")}
      >
        ✦ 打开课件工作台（新建插入）
      </button>

      <button
        className="btn btn-outline"
        style={{ width: "100%", padding: "10px 14px" }}
        disabled={busy}
        onClick={() => runAction("edit-selected")}
      >
        ✎ 编辑当前选中的轻呈封面
      </button>

      <button
        className="btn btn-secondary"
        style={{ width: "100%", padding: "10px 14px" }}
        disabled={busy}
        onClick={() => runAction("export")}
      >
        📦 一键导出离线应急网页包
      </button>

      <div className="drawer-card">
        <h3>三步上课不翻车</h3>
        <p>
          1. 点击上方「打开课件工作台」挑选 K12 模板或粘贴 AI 生成的 HTML，自动截封面插进幻灯片；
          <br />
          2. 随时单击封面图 → 点击「编辑当前选中的轻呈封面」即可原地微调，排版和大小完全不变；
          <br />
          3. 按 <b>F5 全屏放映</b> 时，封面区域自动原位激活为可交互画面。
        </p>
        <div className="drawer-lib-list">
          <span className="pill">Three.js</span>
          <span className="pill">OrbitControls</span>
          <span className="pill">GLTFLoader</span>
          <span className="pill pill-sky">ECharts</span>
          <span className="pill pill-amber">KaTeX</span>
        </div>
      </div>

      <div className="drawer-card" style={{ marginTop: "auto" }}>
        <h3>教室断网保障已就绪</h3>
        <p>
          所有主流前端教学库（Three.js / OrbitControls / ECharts / KaTeX）均已内置离线接管，外部 CDN 链接在断网教室也能零延迟渲染。
        </p>
      </div>
    </div>
  );
}
