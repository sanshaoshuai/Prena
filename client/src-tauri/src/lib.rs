mod autostart;
mod local_server;
mod models;
mod overlay;
mod ppt_bridge;

use crate::local_server::{start_local_server, PortalHtmlEntry, PortalStore, ServerAction, THREE_JS_BUNDLE};
use crate::models::{
    AppStatusPayload, ExportResult, InsertHtmlRequest, InsertHtmlResult, LogEntry,
    PrenaConfig, SlideShowSnapshot,
};
use crate::overlay::OverlayManager;
use std::collections::{HashMap, VecDeque};
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::{Duration, SystemTime, UNIX_EPOCH};
use tauri::menu::{Menu, MenuItem};
use tauri::tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent};
use tauri::{AppHandle, Emitter, Manager, State, WebviewUrl, WebviewWindowBuilder, WindowEvent};
use url::Url;

const MAX_LOGS: usize = 60;

struct CoreState {
    config: PrenaConfig,
    snapshot: SlideShowSnapshot,
    overlay: OverlayManager,
    logs: VecDeque<LogEntry>,
}

struct AppState {
    port: u16,
    store: PortalStore,
    core: Arc<Mutex<CoreState>>,
}

fn current_hms() -> String {
    let secs = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_secs();
    // Local UTC+8 display fallback (simple HH:MM:SS)
    let local_secs = (secs + 8 * 3600) % 86400;
    let h = local_secs / 3600;
    let m = (local_secs % 3600) / 60;
    let s = local_secs % 60;
    format!("{:02}:{:02}:{:02}", h, m, s)
}

fn push_log(logs: &mut VecDeque<LogEntry>, level: &str, message: impl Into<String>) {
    if logs.len() >= MAX_LOGS {
        logs.pop_front();
    }
    logs.push_back(LogEntry {
        time: current_hms(),
        level: level.to_string(),
        message: message.into(),
    });
}

fn build_status(port: u16, core: &CoreState) -> AppStatusPayload {
    let active_widgets = core.overlay.active_summaries();
    AppStatusPayload {
        config: core.config.clone(),
        server_port: port,
        slideshow_active: core.snapshot.active,
        host_app: core.snapshot.host_app.clone(),
        presentation_name: core.snapshot.presentation_name.clone(),
        slide_index: core.snapshot.slide_index,
        active_widget_count: active_widgets.len(),
        active_widgets,
        cached_window_count: core.overlay.cached_count(),
        logs: core.logs.iter().cloned().collect(),
    }
}

fn emit_status(app: &AppHandle, port: u16, core: &CoreState) {
    let payload = build_status(port, core);
    let _ = app.emit("status-updated", payload);
}

#[tauri::command]
fn get_status(state: State<'_, AppState>) -> Result<AppStatusPayload, String> {
    let core = state.core.lock().map_err(|_| "状态锁异常")?;
    Ok(build_status(state.port, &core))
}

#[tauri::command]
fn update_config(
    app: AppHandle,
    state: State<'_, AppState>,
    config: PrenaConfig,
) -> Result<AppStatusPayload, String> {
    let mut core = state.core.lock().map_err(|_| "状态锁异常")?;

    if core.config.auto_start != config.auto_start {
        autostart::set_auto_start(config.auto_start)?;
        push_log(
            &mut core.logs,
            "info",
            if config.auto_start {
                "已开启 Windows 开机自启动"
            } else {
                "已关闭 Windows 开机自启动"
            },
        );
    }

    if core.config.monitoring_enabled != config.monitoring_enabled {
        push_log(
            &mut core.logs,
            "info",
            if config.monitoring_enabled {
                "已恢复 PPT / WPS 放映监听"
            } else {
                "已暂停 PPT / WPS 放映监听"
            },
        );
        if !config.monitoring_enabled {
            core.overlay.close_all(&app);
        }
    }

    core.config = config;
    let payload = build_status(state.port, &core);
    let _ = app.emit("status-updated", payload.clone());
    Ok(payload)
}

#[tauri::command]
fn insert_html_box(
    app: AppHandle,
    state: State<'_, AppState>,
    req: InsertHtmlRequest,
) -> Result<InsertHtmlResult, String> {
    let res = ppt_bridge::insert_html_to_active_slide(&req)?;
    if let Ok(mut core) = state.core.lock() {
        push_log(
            &mut core.logs,
            "success",
            format!(
                "已向 {} 第 {} 页插入交互框「{}」({})",
                res.host_app, res.slide_index, req.title, res.shape_name
            ),
        );
        emit_status(&app, state.port, &core);
    }
    Ok(res)
}

#[tauri::command]
fn export_emergency_web(
    app: AppHandle,
    state: State<'_, AppState>,
) -> Result<ExportResult, String> {
    let res = ppt_bridge::export_all_html_widgets(THREE_JS_BUNDLE)?;
    if let Ok(mut core) = state.core.lock() {
        push_log(
            &mut core.logs,
            "success",
            format!(
                "应急网页包已导出到 {}（共 {} 个交互页）",
                res.output_dir, res.count
            ),
        );
        emit_status(&app, state.port, &core);
    }
    Ok(res)
}

#[tauri::command]
fn toggle_widget_fullscreen(
    app: AppHandle,
    state: State<'_, AppState>,
    id: String,
) -> Result<(), String> {
    let mut core = state.core.lock().map_err(|_| "状态锁异常")?;
    if let Some(msg) = core.overlay.toggle_fullscreen(&app, &id) {
        push_log(&mut core.logs, "info", msg);
        emit_status(&app, state.port, &core);
    }
    Ok(())
}

#[tauri::command]
fn set_inline_preview(state: State<'_, AppState>, html: String) -> Result<String, String> {
    let preview_id = "inline_preview";
    let offline_three_js = state
        .core
        .lock()
        .map(|c| c.config.offline_three_js)
        .unwrap_or(true);

    if let Ok(mut map) = state.store.lock() {
        map.insert(
            preview_id.to_string(),
            PortalHtmlEntry {
                html,
                forward_keys: false,
                offline_three_js,
            },
        );
    }

    let ts = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_millis();
    Ok(format!(
        "http://127.0.0.1:{}/preview/{}?ts={}",
        state.port, preview_id, ts
    ))
}

#[tauri::command]
fn open_preview_window(
    app: AppHandle,
    state: State<'_, AppState>,
    title: String,
    html: String,
) -> Result<(), String> {
    let preview_id = "local_preview";
    let (forward_keys, offline_three_js) = state
        .core
        .lock()
        .map(|c| (false, c.config.offline_three_js))
        .unwrap_or((false, true));

    if let Ok(mut map) = state.store.lock() {
        map.insert(
            preview_id.to_string(),
            PortalHtmlEntry {
                html,
                forward_keys,
                offline_three_js,
            },
        );
    }

    let url_str = format!(
        "http://127.0.0.1:{}/scene/{}?ts={}",
        state.port,
        preview_id,
        SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .unwrap_or_default()
            .as_millis()
    );
    let url = Url::parse(&url_str).map_err(|e| format!("构造预览地址失败: {}", e))?;

    if let Some(existing) = app.get_webview_window("prena_preview") {
        let _ = existing.navigate(url);
        let _ = existing.set_title(&format!("预览 - {}", title));
        let _ = existing.show();
        let _ = existing.set_focus();
    } else {
        WebviewWindowBuilder::new(&app, "prena_preview", WebviewUrl::External(url))
            .title(format!("预览 - {}", title))
            .inner_size(840.0, 560.0)
            .center()
            .build()
            .map_err(|e| format!("打开预览窗口失败: {}", e))?;
    }
    Ok(())
}

#[tauri::command]
fn clear_logs(app: AppHandle, state: State<'_, AppState>) -> Result<(), String> {
    let mut core = state.core.lock().map_err(|_| "状态锁异常")?;
    core.logs.clear();
    emit_status(&app, state.port, &core);
    Ok(())
}

fn show_main_window(app: &AppHandle) {
    if let Some(win) = app.get_webview_window("main") {
        let _ = win.show();
        let _ = win.unminimize();
        let _ = win.set_focus();
    }
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .plugin(tauri_plugin_opener::init())
        .setup(|app| {
            let store: PortalStore = Arc::new(Mutex::new(HashMap::new()));
            let core_holder: Arc<Mutex<Option<Arc<Mutex<CoreState>>>>> =
                Arc::new(Mutex::new(None));

            let app_handle_action = app.handle().clone();
            let core_holder_action = Arc::clone(&core_holder);

            let port = start_local_server(
                Arc::clone(&store),
                Arc::new(move |action| match action {
                    ServerAction::Navigate(nav) => {
                        let _ = ppt_bridge::navigate_slideshow(&nav);
                    }
                    ServerAction::ToggleFullscreen(id) => {
                        if let Ok(guard) = core_holder_action.lock() {
                            if let Some(core_arc) = guard.as_ref() {
                                if let Ok(mut core) = core_arc.lock() {
                                    if let Some(msg) =
                                        core.overlay.toggle_fullscreen(&app_handle_action, &id)
                                    {
                                        push_log(&mut core.logs, "info", msg);
                                    }
                                }
                            }
                        }
                    }
                }),
            )
            .expect("Failed to start Prena local HTTP server");

            let mut init_config = PrenaConfig::default();
            init_config.auto_start = autostart::is_auto_start_enabled();

            let mut logs = VecDeque::with_capacity(MAX_LOGS);
            push_log(
                &mut logs,
                "success",
                format!(
                    "轻呈客户端已启动（离线渲染端口 127.0.0.1:{}，内置离线 Three.js）",
                    port
                ),
            );
            push_log(
                &mut logs,
                "info",
                "等待 PowerPoint 或 WPS 进入全屏放映（F5）...",
            );

            let core = Arc::new(Mutex::new(CoreState {
                config: init_config,
                snapshot: SlideShowSnapshot::default(),
                overlay: OverlayManager::new(port, Arc::clone(&store)),
                logs,
            }));

            if let Ok(mut holder) = core_holder.lock() {
                *holder = Some(Arc::clone(&core));
            }

            app.manage(AppState {
                port,
                store,
                core: Arc::clone(&core),
            });

            // Build System Tray
            let show_item = MenuItem::with_id(app, "show", "显示主界面", true, None::<&str>)?;
            let toggle_item =
                MenuItem::with_id(app, "toggle_monitor", "暂停 / 恢复监听", true, None::<&str>)?;
            let quit_item = MenuItem::with_id(app, "quit", "退出轻呈客户端", true, None::<&str>)?;
            let menu = Menu::with_items(app, &[&show_item, &toggle_item, &quit_item])?;

            let mut tray_builder = TrayIconBuilder::new()
                .menu(&menu)
                .tooltip("轻呈客户端 — Prena")
                .show_menu_on_left_click(false)
                .on_menu_event(|app, event| match event.id.as_ref() {
                    "show" => show_main_window(app),
                    "toggle_monitor" => {
                        let state = app.state::<AppState>();
                        if let Ok(mut core) = state.core.lock() {
                            core.config.monitoring_enabled = !core.config.monitoring_enabled;
                            let enabled = core.config.monitoring_enabled;
                            if !enabled {
                                core.overlay.close_all(app);
                            }
                            push_log(
                                &mut core.logs,
                                "info",
                                if enabled {
                                    "托盘操作：已恢复放映监听"
                                } else {
                                    "托盘操作：已暂停放映监听"
                                },
                            );
                            emit_status(app, state.port, &core);
                        }
                    }
                    "quit" => {
                        let state = app.state::<AppState>();
                        if let Ok(mut core) = state.core.lock() {
                            core.overlay.close_all(app);
                        }
                        app.exit(0);
                    }
                    _ => {}
                })
                .on_tray_icon_event(|tray, event| {
                    if let TrayIconEvent::Click {
                        button: MouseButton::Left,
                        button_state: MouseButtonState::Up,
                        ..
                    } = event
                    {
                        show_main_window(tray.app_handle());
                    }
                });

            if let Some(icon) = app.default_window_icon() {
                tray_builder = tray_builder.icon(icon.clone());
            }
            let _tray = tray_builder.build(app)?;

            // Start dedicated STA COM polling thread
            let poll_app = app.handle().clone();
            let poll_core = Arc::clone(&core);
            thread::spawn(move || {
                let _com_guard = ppt_bridge::ComGuard::init();
                let mut last_active = false;
                let mut last_slide = -1i32;
                let mut last_widget_count = 0usize;

                loop {
                    let monitoring = poll_core
                        .lock()
                        .map(|c| c.config.monitoring_enabled)
                        .unwrap_or(false);

                    let snapshot = if monitoring {
                        ppt_bridge::poll_slideshow_once()
                    } else {
                        SlideShowSnapshot::default()
                    };

                    if let Ok(mut core) = poll_core.lock() {
                        let config_clone = core.config.clone();
                        let new_logs = core.overlay.sync(&poll_app, &snapshot, &config_clone);

                        let changed = snapshot.active != last_active
                            || snapshot.slide_index != last_slide
                            || snapshot.widgets.len() != last_widget_count
                            || !new_logs.is_empty();

                        if snapshot.active && !last_active {
                            let host = snapshot
                                .host_app
                                .clone()
                                .unwrap_or_else(|| "演示软件".to_string());
                            let name = snapshot
                                .presentation_name
                                .clone()
                                .unwrap_or_else(|| "未命名课件".to_string());
                            push_log(
                                &mut core.logs,
                                "success",
                                format!("检测到 {} 开始放映「{}」", host, name),
                            );
                        }

                        for msg in new_logs {
                            push_log(&mut core.logs, "info", msg);
                        }

                        last_active = snapshot.active;
                        last_slide = snapshot.slide_index;
                        last_widget_count = snapshot.widgets.len();
                        core.snapshot = snapshot;

                        if changed {
                            emit_status(&poll_app, port, &core);
                        }
                    }

                    thread::sleep(Duration::from_millis(140));
                }
            });

            Ok(())
        })
        .on_window_event(|window, event| {
            if window.label() == "main" {
                if let WindowEvent::CloseRequested { api, .. } = event {
                    let minimize = window
                        .app_handle()
                        .state::<AppState>()
                        .core
                        .lock()
                        .map(|c| c.config.minimize_to_tray)
                        .unwrap_or(true);
                    if minimize {
                        api.prevent_close();
                        let _ = window.hide();
                    }
                }
            }
        })
        .invoke_handler(tauri::generate_handler![
            get_status,
            update_config,
            insert_html_box,
            export_emergency_web,
            toggle_widget_fullscreen,
            set_inline_preview,
            open_preview_window,
            clear_logs
        ])
        .run(tauri::generate_context!())
        .expect("error while running Prena Client");
}
