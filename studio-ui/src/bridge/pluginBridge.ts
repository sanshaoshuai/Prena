import builtinsRaw from "../../../shared/templates/builtins.json";
import type {
  EditableWidget,
  HostType,
  ImportedGlbResult,
  PrenaBridge,
  SlideTemplate,
  WidgetSubmitRequest,
  WidgetSubmitResult,
} from "./types";

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (msg: string) => void;
      };
    };
    __onImportedHtml?: (title: string | null, html: string | null) => void;
    __onImportedGlb?: (res: ImportedGlbResult | null) => void;
    __onSubmitResult?: (res: WidgetSubmitResult) => void;
  }
}

const BUILTINS = builtinsRaw as SlideTemplate[];

function postToHost(payload: Record<string, unknown>) {
  window.chrome?.webview?.postMessage(JSON.stringify(payload));
}

export function createPluginBridge(hostType: "plugin-drawer" | "plugin-studio"): PrenaBridge {
  return {
    capabilities: {
      hostType: hostType as HostType,
      hasNativeWindowFrame: hostType === "plugin-drawer",
      hasDashboard: false,
      hasSystemSettings: false,
      captureMode: "webview2-crop",
      canOpenStandalonePreview: false,
    },

    async getTemplates(): Promise<SlideTemplate[]> {
      try {
        const res = await fetch("/api/templates");
        if (res.ok) {
          const data = (await res.json()) as SlideTemplate[];
          if (Array.isArray(data) && data.length > 0) return data;
        }
      } catch {
        // Fallback to bundled builtins
      }
      return BUILTINS;
    },

    async setPreviewHtml(html: string): Promise<string> {
      await fetch("/api/studio-preview", {
        method: "POST",
        headers: { "Content-Type": "text/html; charset=utf-8" },
        body: html,
      });
      return `/studio-preview?ts=${Date.now()}`;
    },

    async getSelectedWidget(): Promise<EditableWidget | null> {
      try {
        const res = await fetch("/api/edit-target");
        if (!res.ok) return null;
        const data = (await res.json()) as { widget?: EditableWidget | null };
        return data.widget ?? null;
      } catch {
        return null;
      }
    },

    submitWidget(req: WidgetSubmitRequest): Promise<WidgetSubmitResult> {
      return new Promise((resolve) => {
        const timer = window.setTimeout(() => {
          window.__onSubmitResult = undefined;
          resolve({ ok: true });
        }, 60000);

        window.__onSubmitResult = (res: WidgetSubmitResult) => {
          window.clearTimeout(timer);
          window.__onSubmitResult = undefined;
          resolve(res);
        };

        postToHost({
          type: "submit-widget",
          mode: req.mode,
          targetShapeId: req.targetShapeId ?? "",
          targetShapeName: req.targetShapeName ?? "",
          targetSlideIndex: req.targetSlideIndex ?? 0,
          title: req.title,
          html: req.html,
          modelId: req.modelId ?? "",
          modelSourcePath: req.modelSourcePath ?? "",
          coverMode: req.coverMode,
          rect: req.cropRect ?? null,
        });
      });
    },

    importLocalHtml(): Promise<{ title: string; html: string } | null> {
      return new Promise((resolve) => {
        window.__onImportedHtml = (title: string | null, html: string | null) => {
          window.__onImportedHtml = undefined;
          if (html) {
            resolve({ title: title || "本地交互课件", html });
          } else {
            resolve(null);
          }
        };
        postToHost({ type: "import-html" });
      });
    },

    importLocalGlb(): Promise<ImportedGlbResult | null> {
      return new Promise((resolve) => {
        window.__onImportedGlb = (res: ImportedGlbResult | null) => {
          window.__onImportedGlb = undefined;
          resolve(res);
        };
        postToHost({ type: "import-glb" });
      });
    },

    windowAction(action: "drag" | "toggle-max" | "close") {
      postToHost({ type: action });
    },

    async drawerAction(action: "insert" | "edit-selected" | "export") {
      await fetch(`/api/drawer-action?action=${encodeURIComponent(action)}`);
    },
  };
}
