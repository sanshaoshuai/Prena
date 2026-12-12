export type HostType = "plugin-drawer" | "plugin-studio" | "client";

export interface HostCapabilities {
  hostType: HostType;
  hasNativeWindowFrame: boolean;
  hasDashboard: boolean;
  hasSystemSettings: boolean;
  captureMode: "webview2-crop" | "canvas-dataurl";
  canOpenStandalonePreview: boolean;
}

export interface PrenaWidgetMeta {
  v?: number;
  title?: string;
  templateId?: string;
  subject?: string;
  grade?: string;
}

export interface SlideTemplate {
  id: string;
  grade: string;
  subject: string;
  title: string;
  description: string;
  libs: string[];
  html: string;
}

export interface EditableWidget {
  shapeId: string;
  shapeName: string;
  slideIndex: number;
  title: string;
  html: string;
  meta?: PrenaWidgetMeta;
}

export interface CaptureCropRect {
  x: number;
  y: number;
  width: number;
  height: number;
  dpr: number;
}

export interface ImportedGlbResult {
  title: string;
  modelId: string;
  fileName: string;
  sizeBytes: number;
  sourcePath?: string;
}

export interface WidgetSubmitRequest {
  mode: "insert" | "update";
  targetShapeId?: string;
  targetShapeName?: string;
  targetSlideIndex?: number;
  title: string;
  html: string;
  modelId?: string;
  modelSourcePath?: string;
  templateId?: string;
  coverMode: "capture" | "custom-image" | "plain-rect" | "keep-existing";
  storageMode?: "alt_text" | "text_frame";
  coverImageBase64?: string | null;
  cropRect?: CaptureCropRect;
}

export interface WidgetSubmitResult {
  ok: boolean;
  hostApp?: string;
  slideIndex?: number;
  shapeName?: string;
  message?: string;
}

export interface PrenaConfig {
  monitoringEnabled: boolean;
  keepState: boolean;
  forwardKeys: boolean;
  offlineThreeJs: boolean;
  minimizeToTray: boolean;
  autoStart: boolean;
}

export interface LogEntry {
  time: string;
  level: string;
  message: string;
}

export interface WidgetSummary {
  id: string;
  title: string;
  slideIndex: number;
  width: number;
  height: number;
  fullscreen: boolean;
}

export interface AppStatusPayload {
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

export interface ExportResult {
  outputDir: string;
  indexPath: string;
  count: number;
  presentationName: string;
}

export interface PrenaBridge {
  capabilities: HostCapabilities;
  getTemplates(): Promise<SlideTemplate[]>;
  setPreviewHtml(html: string): Promise<string>;
  getSelectedWidget(): Promise<EditableWidget | null>;
  submitWidget(req: WidgetSubmitRequest): Promise<WidgetSubmitResult>;
  importLocalHtml(): Promise<{ title: string; html: string } | null>;
  importLocalGlb(): Promise<ImportedGlbResult | null>;
  pickCoverImage?(): Promise<string | null>;
  openStandalonePreview?(title: string, html: string): Promise<void>;
  windowAction?(action: "drag" | "toggle-max" | "close"): void;
  drawerAction?(action: "insert" | "edit-selected" | "export"): Promise<void>;
  getClientStatus?(): Promise<AppStatusPayload>;
  subscribeClientStatus?(cb: (s: AppStatusPayload) => void): () => void;
  updateClientConfig?(cfg: PrenaConfig): Promise<AppStatusPayload>;
  toggleWidgetFullscreen?(id: string): Promise<void>;
  clearLogs?(): Promise<void>;
  exportEmergencyWeb?(): Promise<ExportResult>;
}
