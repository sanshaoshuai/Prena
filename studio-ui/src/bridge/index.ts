import { createPluginBridge } from "./pluginBridge";
import { createTauriBridge } from "./tauriBridge";
import type { HostType, PrenaBridge } from "./types";

export function detectHostType(): HostType {
  const hash = (window.location.hash || "").toLowerCase();
  if (hash.includes("plugin-drawer")) return "plugin-drawer";
  if (hash.includes("plugin-studio")) return "plugin-studio";
  if (hash.includes("client")) return "client";

  const path = (window.location.pathname || "").toLowerCase();
  if (path.startsWith("/drawer")) return "plugin-drawer";
  if (path.startsWith("/studio")) return "plugin-studio";

  if (typeof window !== "undefined" && "__TAURI_INTERNALS__" in window) {
    return "client";
  }
  if (typeof window !== "undefined" && window.chrome?.webview) {
    return "plugin-studio";
  }
  return "client";
}

let cachedBridge: PrenaBridge | null = null;

export function getBridge(): PrenaBridge {
  if (cachedBridge) return cachedBridge;
  const hostType = detectHostType();
  cachedBridge =
    hostType === "client" ? createTauriBridge() : createPluginBridge(hostType);
  return cachedBridge;
}
