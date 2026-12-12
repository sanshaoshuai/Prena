import { invoke } from "@tauri-apps/api/core";
import { listen } from "@tauri-apps/api/event";
import { openPath } from "@tauri-apps/plugin-opener";
import builtinsRaw from "../../../shared/templates/builtins.json";
import type {
  AppStatusPayload,
  EditableWidget,
  ExportResult,
  ImportedGlbResult,
  PrenaBridge,
  PrenaConfig,
  SlideTemplate,
  WidgetSubmitRequest,
  WidgetSubmitResult,
} from "./types";

const BUILTINS = builtinsRaw as SlideTemplate[];

function pickFileText(accept: string): Promise<{ name: string; text: string } | null> {
  return new Promise((resolve) => {
    const input = document.createElement("input");
    input.type = "file";
    input.accept = accept;
    input.onchange = () => {
      const file = input.files?.[0];
      if (!file) {
        resolve(null);
        return;
      }
      const reader = new FileReader();
      reader.onload = () => {
        resolve({
          name: file.name.replace(/\.[^.]+$/, ""),
          text: typeof reader.result === "string" ? reader.result : "",
        });
      };
      reader.onerror = () => resolve(null);
      reader.readAsText(file, "utf-8");
    };
    input.click();
  });
}

function pickFileDataUrl(accept: string): Promise<string | null> {
  return new Promise((resolve) => {
    const input = document.createElement("input");
    input.type = "file";
    input.accept = accept;
    input.onchange = () => {
      const file = input.files?.[0];
      if (!file) {
        resolve(null);
        return;
      }
      const reader = new FileReader();
      reader.onload = () => {
        resolve(typeof reader.result === "string" ? reader.result : null);
      };
      reader.onerror = () => resolve(null);
      reader.readAsDataURL(file);
    };
    input.click();
  });
}

function pickBinaryBase64(accept: string): Promise<{ fileName: string; base64: string; sizeBytes: number } | null> {
  return new Promise((resolve) => {
    const input = document.createElement("input");
    input.type = "file";
    input.accept = accept;
    input.onchange = () => {
      const file = input.files?.[0];
      if (!file) {
        resolve(null);
        return;
      }
      const reader = new FileReader();
      reader.onload = () => {
        const res = typeof reader.result === "string" ? reader.result : "";
        const idx = res.indexOf("base64,");
        const base64 = idx >= 0 ? res.slice(idx + 7) : res;
        resolve({ fileName: file.name, base64, sizeBytes: file.size });
      };
      reader.onerror = () => resolve(null);
      reader.readAsDataURL(file);
    };
    input.click();
  });
}

export function createTauriBridge(): PrenaBridge {
  return {
    capabilities: {
      hostType: "client",
      hasNativeWindowFrame: true,
      hasDashboard: true,
      hasSystemSettings: true,
      captureMode: "canvas-dataurl",
      canOpenStandalonePreview: true,
    },

    async getTemplates(): Promise<SlideTemplate[]> {
      return BUILTINS;
    },

    async setPreviewHtml(html: string): Promise<string> {
      return invoke<string>("set_inline_preview", { html });
    },

    async getSelectedWidget(): Promise<EditableWidget | null> {
      return invoke<EditableWidget | null>("get_selected_widget");
    },

    async submitWidget(req: WidgetSubmitRequest): Promise<WidgetSubmitResult> {
      if (req.mode === "update") {
        const res = await invoke<{ hostApp: string; slideIndex: number; shapeName: string }>(
          "update_selected_widget",
          {
            req: {
              targetShapeId: req.targetShapeId ?? "",
              targetShapeName: req.targetShapeName ?? "",
              targetSlideIndex: req.targetSlideIndex ?? 0,
              title: req.title,
              html: req.html,
              modelId: req.modelId ?? null,
              keepExistingCover: req.coverMode === "keep-existing",
              coverImageBase64: req.coverImageBase64 ?? null,
            },
          }
        );
        return {
          ok: true,
          hostApp: res.hostApp,
          slideIndex: res.slideIndex,
          shapeName: res.shapeName,
        };
      }

      const storageMode =
        req.coverMode === "capture" || req.coverMode === "custom-image"
          ? "picture"
          : req.storageMode || "alt_text";

      const res = await invoke<{ hostApp: string; slideIndex: number; shapeName: string }>(
        "insert_html_box",
        {
          req: {
            title: req.title,
            html: req.html,
            modelId: req.modelId ?? null,
            storageMode,
            coverImageBase64: req.coverImageBase64 ?? null,
          },
        }
      );
      return {
        ok: true,
        hostApp: res.hostApp,
        slideIndex: res.slideIndex,
        shapeName: res.shapeName,
      };
    },

    async importLocalHtml(): Promise<{ title: string; html: string } | null> {
      const picked = await pickFileText(".html,.htm");
      if (!picked || !picked.text.trim()) return null;
      return { title: picked.name || "本地交互课件", html: picked.text };
    },

    async importLocalGlb(): Promise<ImportedGlbResult | null> {
      const picked = await pickBinaryBase64(".glb");
      if (!picked || !picked.base64) return null;
      const modelId = await invoke<string>("cache_glb_model", {
        fileName: picked.fileName,
        dataBase64: picked.base64,
      });
      return {
        title: picked.fileName.replace(/\.[^.]+$/, "") || "3D 模型",
        modelId,
        fileName: picked.fileName,
        sizeBytes: picked.sizeBytes,
      };
    },

    async pickCoverImage(): Promise<string | null> {
      return pickFileDataUrl("image/png,image/jpeg,image/webp,image/bmp");
    },

    async openStandalonePreview(title: string, html: string): Promise<void> {
      await invoke("open_preview_window", { title, html });
    },

    async getClientStatus(): Promise<AppStatusPayload> {
      return invoke<AppStatusPayload>("get_status");
    },

    subscribeClientStatus(cb: (s: AppStatusPayload) => void): () => void {
      const unlistenPromise = listen<AppStatusPayload>("status-updated", (event) => {
        cb(event.payload);
      });
      return () => {
        unlistenPromise.then((fn) => fn());
      };
    },

    async updateClientConfig(config: PrenaConfig): Promise<AppStatusPayload> {
      return invoke<AppStatusPayload>("update_config", { config });
    },

    async toggleWidgetFullscreen(id: string): Promise<void> {
      await invoke("toggle_widget_fullscreen", { id });
    },

    async clearLogs(): Promise<void> {
      await invoke("clear_logs");
    },

    async exportEmergencyWeb(): Promise<ExportResult> {
      const res = await invoke<ExportResult>("export_emergency_web");
      try {
        await openPath(res.indexPath);
      } catch {
        // ignore if opener unavailable
      }
      return res;
    },
  };
}
