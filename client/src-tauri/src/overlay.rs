use crate::local_server::{PortalHtmlEntry, PortalStore};
use crate::models::{PhysicalRect, PortalWidget, PrenaConfig, SlideShowSnapshot, WidgetSummary};
use std::collections::{HashMap, HashSet};
use tauri::{AppHandle, Manager, PhysicalPosition, PhysicalSize, WebviewUrl, WebviewWindowBuilder};
use url::Url;

const MAX_CACHED_WINDOWS: usize = 6;

#[derive(Debug, Clone)]
struct OverlayRecord {
    label: String,
    widget: PortalWidget,
    last_applied_rect: PhysicalRect,
    visible: bool,
    fullscreen: bool,
    last_used_tick: u64,
}

pub struct OverlayManager {
    port: u16,
    store: PortalStore,
    records: HashMap<String, OverlayRecord>,
    tick: u64,
}

impl OverlayManager {
    pub fn new(port: u16, store: PortalStore) -> Self {
        Self {
            port,
            store,
            records: HashMap::new(),
            tick: 0,
        }
    }

    pub fn cached_count(&self) -> usize {
        self.records.len()
    }

    pub fn active_summaries(&self) -> Vec<WidgetSummary> {
        self.records
            .values()
            .filter(|r| r.visible)
            .map(|r| WidgetSummary {
                id: r.widget.id.clone(),
                title: r.widget.title.clone(),
                slide_index: r.widget.slide_index,
                width: r.widget.rect.width,
                height: r.widget.rect.height,
                fullscreen: r.fullscreen,
            })
            .collect()
    }

    pub fn sync(
        &mut self,
        app: &AppHandle,
        snapshot: &SlideShowSnapshot,
        config: &PrenaConfig,
    ) -> Vec<String> {
        let mut logs = Vec::new();
        self.tick += 1;

        if !snapshot.active || !config.monitoring_enabled {
            if !self.records.is_empty() {
                self.close_all(app);
                logs.push("已退出放映或暂停监听，自动清理所有悬浮交互窗口".to_string());
            }
            return logs;
        }

        let active_ids: HashSet<String> = snapshot.widgets.iter().map(|w| w.id.clone()).collect();

        // 1. Hide or close windows not on the current slide
        let stale_ids: Vec<String> = self
            .records
            .keys()
            .filter(|id| !active_ids.contains(*id))
            .cloned()
            .collect();

        for id in stale_ids {
            if config.keep_state {
                if let Some(rec) = self.records.get_mut(&id) {
                    if rec.visible {
                        if let Some(win) = app.get_webview_window(&rec.label) {
                            let _ = win.hide();
                        }
                        rec.visible = false;
                        rec.fullscreen = false;
                    }
                }
            } else if let Some(rec) = self.records.remove(&id) {
                if let Some(win) = app.get_webview_window(&rec.label) {
                    let _ = win.close();
                }
            }
        }

        // 2. Create, show, or reposition widgets on the current slide
        for widget in &snapshot.widgets {
            let label = format!("prena_{}", widget.id);

            // Always keep latest HTML entry in local server store
            if let Ok(mut map) = self.store.lock() {
                map.insert(
                    widget.id.clone(),
                    PortalHtmlEntry {
                        html: widget.html.clone(),
                        forward_keys: config.forward_keys,
                        offline_three_js: config.offline_three_js,
                    },
                );
            }

            if let Some(rec) = self.records.get_mut(&widget.id) {
                let hash_changed = rec.widget.content_hash != widget.content_hash;
                rec.widget = widget.clone();
                rec.last_used_tick = self.tick;

                let target_rect = if rec.fullscreen {
                    widget.stage_rect.clone()
                } else {
                    widget.rect.clone()
                };

                if let Some(win) = app.get_webview_window(&rec.label) {
                    if hash_changed {
                        let url_str = format!(
                            "http://127.0.0.1:{}/scene/{}?v={}",
                            self.port, widget.id, widget.content_hash
                        );
                        if let Ok(url) = Url::parse(&url_str) {
                            let _ = win.navigate(url);
                        }
                    }
                    if rec.last_applied_rect != target_rect {
                        let _ = win.set_position(PhysicalPosition::new(target_rect.x, target_rect.y));
                        let _ = win.set_size(PhysicalSize::new(target_rect.width, target_rect.height));
                        rec.last_applied_rect = target_rect;
                    }
                    if !rec.visible {
                        let _ = win.show();
                        let _ = win.set_always_on_top(true);
                        rec.visible = true;
                        logs.push(format!(
                            "第 {} 页恢复交互框「{}」（保留上次状态）",
                            widget.slide_index, widget.title
                        ));
                    }
                } else {
                    // Window was closed externally; recreate below
                    self.records.remove(&widget.id);
                    if let Some(msg) = self.spawn_window(app, &label, widget) {
                        logs.push(msg);
                    }
                }
            } else if let Some(msg) = self.spawn_window(app, &label, widget) {
                logs.push(msg);
            }
        }

        // 3. Evict oldest hidden windows if cache exceeds limit
        if self.records.len() > MAX_CACHED_WINDOWS {
            let mut hidden: Vec<(String, u64)> = self
                .records
                .iter()
                .filter(|(_, r)| !r.visible)
                .map(|(k, r)| (k.clone(), r.last_used_tick))
                .collect();
            hidden.sort_by_key(|(_, t)| *t);

            let to_evict = self.records.len().saturating_sub(MAX_CACHED_WINDOWS);
            for (id, _) in hidden.into_iter().take(to_evict) {
                if let Some(rec) = self.records.remove(&id) {
                    if let Some(win) = app.get_webview_window(&rec.label) {
                        let _ = win.close();
                    }
                }
            }
        }

        logs
    }

    fn spawn_window(
        &mut self,
        app: &AppHandle,
        label: &str,
        widget: &PortalWidget,
    ) -> Option<String> {
        let url_str = format!(
            "http://127.0.0.1:{}/scene/{}?v={}",
            self.port, widget.id, widget.content_hash
        );
        let url = Url::parse(&url_str).ok()?;

        let builder = WebviewWindowBuilder::new(app, label, WebviewUrl::External(url))
            .title(&widget.title)
            .decorations(false)
            .always_on_top(true)
            .skip_taskbar(true)
            .resizable(false)
            .shadow(false)
            .focused(false)
            .visible(false);

        match builder.build() {
            Ok(win) => {
                let r = &widget.rect;
                let _ = win.set_position(PhysicalPosition::new(r.x, r.y));
                let _ = win.set_size(PhysicalSize::new(r.width, r.height));
                let _ = win.show();
                let _ = win.set_always_on_top(true);

                self.records.insert(
                    widget.id.clone(),
                    OverlayRecord {
                        label: label.to_string(),
                        widget: widget.clone(),
                        last_applied_rect: r.clone(),
                        visible: true,
                        fullscreen: false,
                        last_used_tick: self.tick,
                    },
                );

                Some(format!(
                    "第 {} 页激活交互框「{}」({}×{} @ {},{})",
                    widget.slide_index, widget.title, r.width, r.height, r.x, r.y
                ))
            }
            Err(e) => Some(format!("创建交互窗口失败 ({}): {}", widget.title, e)),
        }
    }

    pub fn toggle_fullscreen(&mut self, app: &AppHandle, id: &str) -> Option<String> {
        let rec = self.records.get_mut(id)?;
        rec.fullscreen = !rec.fullscreen;
        let target = if rec.fullscreen {
            rec.widget.stage_rect.clone()
        } else {
            rec.widget.rect.clone()
        };
        if let Some(win) = app.get_webview_window(&rec.label) {
            let _ = win.set_position(PhysicalPosition::new(target.x, target.y));
            let _ = win.set_size(PhysicalSize::new(target.width, target.height));
            let _ = win.set_always_on_top(true);
            rec.last_applied_rect = target;
        }
        Some(if rec.fullscreen {
            format!("交互框「{}」已全屏放大", rec.widget.title)
        } else {
            format!("交互框「{}」已还原到矩形区域", rec.widget.title)
        })
    }

    pub fn close_all(&mut self, app: &AppHandle) {
        let records: Vec<OverlayRecord> = self.records.drain().map(|(_, v)| v).collect();
        for rec in records {
            if let Some(win) = app.get_webview_window(&rec.label) {
                let _ = win.close();
            }
        }
    }
}
