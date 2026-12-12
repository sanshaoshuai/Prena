use std::collections::hash_map::DefaultHasher;
use std::collections::HashMap;
use std::hash::{Hash, Hasher};
use std::io::{Read, Write};
use std::net::{TcpListener, TcpStream};
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex, OnceLock};
use std::thread;

pub const THREE_JS_BUNDLE: &str = include_str!("../../../shared/offline-libs/three.min.js");
pub const ORBIT_CONTROLS_BUNDLE: &str =
    include_str!("../../../shared/offline-libs/OrbitControls.js");
pub const GLTF_LOADER_BUNDLE: &str = include_str!("../../../shared/offline-libs/GLTFLoader.js");
pub const ECHARTS_BUNDLE: &str = include_str!("../../../shared/offline-libs/echarts.min.js");
pub const KATEX_JS_BUNDLE: &str = include_str!("../../../shared/offline-libs/katex.min.js");
pub const KATEX_CSS_BUNDLE: &str = include_str!("../../../shared/offline-libs/katex.min.css");
pub const CAPTURE_BRIDGE_JS: &str = include_str!("../../../shared/scripts/capture_bridge.js");
pub const KEY_FORWARD_JS: &str = include_str!("../../../shared/scripts/key_forward.js");

pub fn offline_lib_entries() -> &'static [(&'static str, &'static str, &'static str)] {
    &[
        (
            "three.min.js",
            "application/javascript; charset=utf-8",
            THREE_JS_BUNDLE,
        ),
        (
            "OrbitControls.js",
            "application/javascript; charset=utf-8",
            ORBIT_CONTROLS_BUNDLE,
        ),
        (
            "GLTFLoader.js",
            "application/javascript; charset=utf-8",
            GLTF_LOADER_BUNDLE,
        ),
        (
            "echarts.min.js",
            "application/javascript; charset=utf-8",
            ECHARTS_BUNDLE,
        ),
        (
            "katex.min.js",
            "application/javascript; charset=utf-8",
            KATEX_JS_BUNDLE,
        ),
        (
            "katex.min.css",
            "text/css; charset=utf-8",
            KATEX_CSS_BUNDLE,
        ),
    ]
}

#[derive(Default)]
struct ModelRegistry {
    active_pres_dir: Option<String>,
    embedded: HashMap<String, Vec<u8>>,
}

fn model_registry() -> &'static Mutex<ModelRegistry> {
    static REG: OnceLock<Mutex<ModelRegistry>> = OnceLock::new();
    REG.get_or_init(|| Mutex::new(ModelRegistry::default()))
}

pub fn local_models_cache_dir() -> PathBuf {
    let base = std::env::var("LOCALAPPDATA")
        .map(PathBuf::from)
        .unwrap_or_else(|_| std::env::temp_dir());
    let dir = base.join("Prena").join("Models");
    let _ = std::fs::create_dir_all(&dir);
    dir
}

pub fn set_active_presentation_dir(dir: Option<String>) {
    if let Ok(mut reg) = model_registry().lock() {
        reg.active_pres_dir = dir;
    }
}

pub fn register_embedded_model(model_id: &str, bytes: Vec<u8>) {
    if model_id.is_empty() || bytes.is_empty() {
        return;
    }
    let safe_id = Path::new(model_id)
        .file_name()
        .map(|s| s.to_string_lossy().to_string())
        .unwrap_or_else(|| model_id.to_string());
    if let Ok(mut reg) = model_registry().lock() {
        reg.embedded.insert(safe_id, bytes);
    }
}

pub fn resolve_model_bytes(model_id: &str) -> Option<Vec<u8>> {
    let safe_id = Path::new(model_id)
        .file_name()?
        .to_string_lossy()
        .to_string();
    let (pres_dir, mem_bytes) = model_registry()
        .lock()
        .ok()
        .map(|reg| (reg.active_pres_dir.clone(), reg.embedded.get(&safe_id).cloned()))
        .unwrap_or((None, None));

    if let Some(dir) = pres_dir {
        let sidecar = Path::new(&dir).join("prena_models").join(&safe_id);
        if let Ok(b) = std::fs::read(&sidecar) {
            return Some(b);
        }
    }

    let cache_path = local_models_cache_dir().join(&safe_id);
    if let Ok(b) = std::fs::read(&cache_path) {
        return Some(b);
    }

    mem_bytes
}

pub fn cache_glb_model_bytes(file_name: &str, bytes: &[u8]) -> Result<String, String> {
    if bytes.is_empty() {
        return Err("GLB 模型文件为空".to_string());
    }
    let stem_raw = Path::new(file_name)
        .file_stem()
        .map(|s| s.to_string_lossy().to_string())
        .unwrap_or_else(|| "model".to_string());
    let mut stem = String::new();
    for ch in stem_raw.chars() {
        if ch.is_ascii_alphanumeric() || ch == '_' || ch == '-' {
            stem.push(ch);
        } else if !stem.is_empty() && !stem.ends_with('_') {
            stem.push('_');
        }
    }
    let stem = stem.trim_matches('_');
    let stem = if stem.is_empty() { "model" } else { stem };
    let stem_short: String = stem.chars().take(32).collect();

    let mut hasher = DefaultHasher::new();
    bytes.hash(&mut hasher);
    let h = hasher.finish();
    let model_id = format!("{}_{:08x}.glb", stem_short, (h & 0xFFFF_FFFF) as u32);

    let dest = local_models_cache_dir().join(&model_id);
    std::fs::write(&dest, bytes).map_err(|e| format!("缓存 GLB 模型失败: {}", e))?;
    register_embedded_model(&model_id, bytes.to_vec());
    Ok(model_id)
}

pub fn extract_model_id_from_html(html: &str) -> Option<String> {
    if let Some(pos) = html.find("prena:model=") {
        let rest = &html[pos + "prena:model=".len()..];
        if let Some(end) = rest.find("-->") {
            let id = rest[..end].trim();
            if !id.is_empty() {
                return Path::new(id)
                    .file_name()
                    .map(|s| s.to_string_lossy().to_string());
            }
        }
    }
    if let Some(pos) = html.find("local://model/") {
        let rest = &html[pos + "local://model/".len()..];
        let end = rest
            .find(|c: char| c == '"' || c == '\'' || c.is_whitespace())
            .unwrap_or(rest.len());
        let id = &rest[..end];
        if !id.is_empty() {
            return Path::new(id)
                .file_name()
                .map(|s| s.to_string_lossy().to_string());
        }
    }
    None
}

pub fn decode_base64_str(input: &str) -> Result<Vec<u8>, String> {
    let b64 = match input.find("base64,") {
        Some(idx) => &input[idx + 7..],
        None => input,
    };
    let mut out = Vec::with_capacity(b64.len() * 3 / 4);
    let mut buf: u32 = 0;
    let mut bits: u8 = 0;
    for byte in b64.bytes() {
        let val = match byte {
            b'A'..=b'Z' => byte - b'A',
            b'a'..=b'z' => byte - b'a' + 26,
            b'0'..=b'9' => byte - b'0' + 52,
            b'+' => 62,
            b'/' => 63,
            b'=' | b'\r' | b'\n' | b' ' | b'\t' => continue,
            _ => return Err("Base64 编码格式无效".to_string()),
        };
        buf = (buf << 6) | (val as u32);
        bits += 6;
        if bits >= 8 {
            bits -= 8;
            out.push(((buf >> bits) & 0xFF) as u8);
        }
    }
    Ok(out)
}

pub fn encode_base64_bytes(bytes: &[u8]) -> String {
    const TABLE: &[u8; 64] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    let mut out = String::with_capacity((bytes.len() + 2) / 3 * 4);
    let mut i = 0;
    while i < bytes.len() {
        let b0 = bytes[i] as u32;
        let b1 = if i + 1 < bytes.len() { bytes[i + 1] as u32 } else { 0 };
        let b2 = if i + 2 < bytes.len() { bytes[i + 2] as u32 } else { 0 };
        let triple = (b0 << 16) | (b1 << 8) | b2;
        out.push(TABLE[((triple >> 18) & 0x3F) as usize] as char);
        out.push(TABLE[((triple >> 12) & 0x3F) as usize] as char);
        if i + 1 < bytes.len() {
            out.push(TABLE[((triple >> 6) & 0x3F) as usize] as char);
        } else {
            out.push('=');
        }
        if i + 2 < bytes.len() {
            out.push(TABLE[(triple & 0x3F) as usize] as char);
        } else {
            out.push('=');
        }
        i += 3;
    }
    out
}

#[derive(Clone)]
pub struct PortalHtmlEntry {
    pub html: String,
    pub forward_keys: bool,
    pub offline_three_js: bool,
}

fn inject_capture_bridge(html: &str) -> String {
    let head_patch = format!("<script>\n{}\n</script>", CAPTURE_BRIDGE_JS);
    if let Some(idx) = html.to_lowercase().find("<head>") {
        let pos = idx + 6;
        format!("{}{}{}", &html[..pos], head_patch, &html[pos..])
    } else {
        format!("{}{}", head_patch, html)
    }
}

pub type PortalStore = Arc<Mutex<HashMap<String, PortalHtmlEntry>>>;

pub enum ServerAction {
    Navigate(String),
    ToggleFullscreen(String),
}

pub fn start_local_server(
    store: PortalStore,
    on_action: Arc<dyn Fn(ServerAction) + Send + Sync + 'static>,
) -> Result<u16, String> {
    let listener = TcpListener::bind("127.0.0.1:0")
        .map_err(|e| format!("启动本地渲染服务失败: {}", e))?;
    let port = listener
        .local_addr()
        .map_err(|e| format!("获取本地服务端口失败: {}", e))?
        .port();

    thread::spawn(move || {
        for stream in listener.incoming().flatten() {
            let store = Arc::clone(&store);
            let on_action = Arc::clone(&on_action);
            thread::spawn(move || {
                handle_client(stream, store, on_action);
            });
        }
    });

    Ok(port)
}

fn handle_client(
    mut stream: TcpStream,
    store: PortalStore,
    on_action: Arc<dyn Fn(ServerAction) + Send + Sync>,
) {
    let mut buf = [0u8; 4096];
    let n = match stream.read(&mut buf) {
        Ok(n) if n > 0 => n,
        _ => return,
    };

    let req_str = String::from_utf8_lossy(&buf[..n]);
    let first_line = req_str.lines().next().unwrap_or("");
    let path = first_line.split_whitespace().nth(1).unwrap_or("/");
    let clean_path = path.split('?').next().unwrap_or(path);

    if let Some(lib_name) = clean_path.strip_prefix("/libs/") {
        for (name, mime, content) in offline_lib_entries() {
            if lib_name.eq_ignore_ascii_case(name) {
                send_response(&mut stream, "200 OK", mime, content.as_bytes());
                return;
            }
        }
    }

    if let Some(model_id) = clean_path.strip_prefix("/models/") {
        if let Some(bytes) = resolve_model_bytes(model_id) {
            send_response(&mut stream, "200 OK", "model/gltf-binary", &bytes);
            return;
        }
    }

    if let Some(rest) = path.strip_prefix("/api/nav?action=") {
        let action = rest.split('&').next().unwrap_or("").to_string();
        if matches!(action.as_str(), "next" | "prev" | "exit") {
            on_action(ServerAction::Navigate(action));
        }
        send_response(&mut stream, "200 OK", "application/json", b"{\"ok\":true}");
        return;
    }

    if let Some(rest) = path.strip_prefix("/api/fullscreen?id=") {
        let id = rest.split('&').next().unwrap_or("").to_string();
        if !id.is_empty() {
            on_action(ServerAction::ToggleFullscreen(id));
        }
        send_response(&mut stream, "200 OK", "application/json", b"{\"ok\":true}");
        return;
    }

    if let Some(rest) = path.strip_prefix("/preview/") {
        let id = rest.split('?').next().unwrap_or("");
        let entry = store.lock().ok().and_then(|map| map.get(id).cloned());
        if let Some(entry) = entry {
            let rewritten = rewrite_offline_lib_urls(&entry.html, entry.offline_three_js, "/libs/");
            let rendered = inject_capture_bridge(&rewritten);
            send_response(
                &mut stream,
                "200 OK",
                "text/html; charset=utf-8",
                rendered.as_bytes(),
            );
            return;
        }
    }

    if let Some(rest) = path.strip_prefix("/scene/") {
        let id = rest.split('?').next().unwrap_or("");
        let entry = store.lock().ok().and_then(|map| map.get(id).cloned());
        if let Some(entry) = entry {
            let rendered = decorate_html(id, &entry);
            send_response(
                &mut stream,
                "200 OK",
                "text/html; charset=utf-8",
                rendered.as_bytes(),
            );
            return;
        }
    }

    send_response(
        &mut stream,
        "404 Not Found",
        "text/plain; charset=utf-8",
        b"Not Found",
    );
}

fn match_cdn_lib(url: &str) -> Option<&'static str> {
    let base = url.split('?').next().unwrap_or(url).to_ascii_lowercase();
    if base.ends_with("/three.min.js") || base.ends_with("/three.js") {
        return Some("three.min.js");
    }
    if base.ends_with("/orbitcontrols.min.js") || base.ends_with("/orbitcontrols.js") {
        return Some("OrbitControls.js");
    }
    if base.ends_with("/gltfloader.min.js") || base.ends_with("/gltfloader.js") {
        return Some("GLTFLoader.js");
    }
    if base.ends_with("/echarts.min.js") || base.ends_with("/echarts.js") {
        return Some("echarts.min.js");
    }
    if base.ends_with("/katex.min.js") || base.ends_with("/katex.js") {
        return Some("katex.min.js");
    }
    if base.ends_with("/katex.min.css") || base.ends_with("/katex.css") {
        return Some("katex.min.css");
    }
    None
}

pub fn rewrite_offline_lib_urls(html: &str, intercept_cdn: bool, lib_prefix: &str) -> String {
    let mut out = html.replace("local://model/", "/models/");
    for (name, _, _) in offline_lib_entries() {
        out = out.replace(&format!("local://{}", name), &format!("{}{}", lib_prefix, name));
        if lib_prefix != "/libs/" {
            out = out.replace(&format!("/libs/{}", name), &format!("{}{}", lib_prefix, name));
        }
    }

    if !intercept_cdn {
        return out;
    }

    // Intercept any external HTTP/HTTPS CDN URL pointing to a bundled K12 offline library
    let bytes = out.as_bytes();
    let mut result = String::with_capacity(out.len());
    let mut i = 0;
    while i < bytes.len() {
        let rest = &out[i..];
        if rest.starts_with("https://") || rest.starts_with("http://") {
            let mut end = i;
            while end < bytes.len() {
                let b = bytes[end];
                if b == b'"' || b == b'\'' || b == b'<' || b == b'>' || b.is_ascii_whitespace() {
                    break;
                }
                end += 1;
            }
            let url = &out[i..end];
            if let Some(lib_name) = match_cdn_lib(url) {
                result.push_str(lib_prefix);
                result.push_str(lib_name);
                i = end;
                continue;
            }
        }
        if let Some(ch) = rest.chars().next() {
            result.push(ch);
            i += ch.len_utf8();
        } else {
            break;
        }
    }
    result
}

fn decorate_html(id: &str, entry: &PortalHtmlEntry) -> String {
    let html = rewrite_offline_lib_urls(&entry.html, entry.offline_three_js, "/libs/");
    let forward_js = if entry.forward_keys { "true" } else { "false" };
    let safe_id = id.replace('\\', "\\\\").replace('"', "\\\"");

    let bridge = format!(
        r#"
<!-- Prena Overlay Bridge -->
<style>
  #__prena_bar {{
    position: fixed;
    top: 8px;
    right: 8px;
    z-index: 2147483647;
    display: flex;
    gap: 6px;
    padding: 4px 6px;
    border-radius: 999px;
    background: rgba(15, 23, 42, 0.72);
    backdrop-filter: blur(8px);
    border: 1px solid rgba(45, 212, 191, 0.32);
    opacity: 0.22;
    transition: opacity 0.2s ease;
    font-family: system-ui, -apple-system, sans-serif;
    user-select: none;
  }}
  #__prena_bar:hover {{
    opacity: 1;
  }}
  #__prena_bar button {{
    border: none;
    background: transparent;
    color: #f8fafc;
    cursor: pointer;
    font-size: 13px;
    line-height: 1;
    padding: 4px 7px;
    border-radius: 999px;
  }}
  #__prena_bar button:hover {{
    background: rgba(20, 184, 166, 0.32);
  }}
</style>
<div id="__prena_bar" title="轻呈 悬浮工具条">
  <button id="__prena_fs" title="全屏放大 / 还原">⛶</button>
  <button id="__prena_reload" title="重置当前互动画面">↻</button>
</div>
<script>window.__PRENA_OVERLAY__={{sceneId:"{id}",forwardKeys:{forward}}};</script>
<script>
{key_js}
</script>
"#,
        id = safe_id,
        forward = forward_js,
        key_js = KEY_FORWARD_JS
    );

    if let Some(idx) = html.to_lowercase().rfind("</body>") {
        let mut res = String::with_capacity(html.len() + bridge.len());
        res.push_str(&html[..idx]);
        res.push_str(&bridge);
        res.push_str(&html[idx..]);
        res
    } else {
        format!("{}{}", html, bridge)
    }
}

fn send_response(stream: &mut TcpStream, status: &str, content_type: &str, body: &[u8]) {
    let header = format!(
        "HTTP/1.1 {}\r\nContent-Type: {}\r\nContent-Length: {}\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n",
        status,
        content_type,
        body.len()
    );
    let _ = stream.write_all(header.as_bytes());
    let _ = stream.write_all(body);
    let _ = stream.flush();
}
