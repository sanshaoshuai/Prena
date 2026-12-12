use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct PhysicalRect {
    pub x: i32,
    pub y: i32,
    pub width: u32,
    pub height: u32,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct PortalWidget {
    /// Deterministic key across slide visits (e.g. "slide_2_shape_4")
    pub id: String,
    pub title: String,
    pub slide_index: i32,
    pub shape_name: String,
    pub html: String,
    pub content_hash: u64,
    pub rect: PhysicalRect,
    /// Full slideshow client rect (used when toggling fullscreen mode)
    pub stage_rect: PhysicalRect,
    /// Source base directory (directory of the .pptx file) for resolving relative file paths
    pub base_dir: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
pub struct SlideShowSnapshot {
    pub active: bool,
    pub host_app: Option<String>,
    pub presentation_name: Option<String>,
    pub presentation_dir: Option<String>,
    pub slide_index: i32,
    pub stage_rect: Option<PhysicalRect>,
    pub widgets: Vec<PortalWidget>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct PrenaConfig {
    pub monitoring_enabled: bool,
    pub keep_state: bool,
    pub forward_keys: bool,
    pub offline_three_js: bool,
    pub minimize_to_tray: bool,
    pub auto_start: bool,
}

impl Default for PrenaConfig {
    fn default() -> Self {
        Self {
            monitoring_enabled: true,
            keep_state: true,
            forward_keys: true,
            offline_three_js: true,
            minimize_to_tray: true,
            auto_start: false,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct LogEntry {
    pub time: String,
    pub level: String,
    pub message: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AppStatusPayload {
    pub config: PrenaConfig,
    pub server_port: u16,
    pub slideshow_active: bool,
    pub host_app: Option<String>,
    pub presentation_name: Option<String>,
    pub slide_index: i32,
    pub active_widget_count: usize,
    pub active_widgets: Vec<WidgetSummary>,
    pub cached_window_count: usize,
    pub logs: Vec<LogEntry>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct WidgetSummary {
    pub id: String,
    pub title: String,
    pub slide_index: i32,
    pub width: u32,
    pub height: u32,
    pub fullscreen: bool,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct InsertHtmlRequest {
    pub title: String,
    pub html: String,
    pub model_id: Option<String>,
    /// "alt_text" (clean placeholder box), "text_frame" (paste code directly), or "picture" (cover image + alt_text)
    pub storage_mode: String,
    /// Optional base64-encoded PNG/JPG cover image (with or without data:image/...;base64, prefix)
    pub cover_image_base64: Option<String>,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct InsertHtmlResult {
    pub host_app: String,
    pub slide_index: i32,
    pub shape_name: String,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ExportResult {
    pub output_dir: String,
    pub index_path: String,
    pub count: usize,
    pub presentation_name: String,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct EditableWidget {
    pub shape_id: String,
    pub shape_name: String,
    pub slide_index: i32,
    pub title: String,
    pub html: String,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct UpdateWidgetRequest {
    pub target_shape_id: String,
    pub target_shape_name: String,
    pub target_slide_index: i32,
    pub title: String,
    pub html: String,
    pub model_id: Option<String>,
    pub keep_existing_cover: bool,
    pub cover_image_base64: Option<String>,
}
