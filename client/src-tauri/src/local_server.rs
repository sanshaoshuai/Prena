use std::collections::HashMap;
use std::io::{Read, Write};
use std::net::{TcpListener, TcpStream};
use std::sync::{Arc, Mutex};
use std::thread;

pub const THREE_JS_BUNDLE: &str = include_str!("../resources/three.min.js");

#[derive(Clone)]
pub struct PortalHtmlEntry {
    pub html: String,
    pub forward_keys: bool,
    pub offline_three_js: bool,
}

fn inject_capture_bridge(html: &str) -> String {
    // Inject preserveDrawingBuffer patch + postMessage screenshot responder for client inline preview
    let head_patch = r#"<script>
(function(){
  if (typeof HTMLCanvasElement !== 'undefined') {
    var origGetCtx = HTMLCanvasElement.prototype.getContext;
    HTMLCanvasElement.prototype.getContext = function(type, attrs) {
      if (type === 'webgl' || type === 'webgl2' || type === 'experimental-webgl') {
        attrs = Object.assign({}, attrs || {}, { preserveDrawingBuffer: true });
      }
      return origGetCtx.call(this, type, attrs);
    };
  }
  window.addEventListener('message', function(e) {
    if (!e.data || e.data.type !== 'prena-capture-request') return;
    try {
      var canvas = document.querySelector('canvas');
      if (canvas && canvas.width > 0 && canvas.height > 0) {
        var out = document.createElement('canvas');
        out.width = canvas.width;
        out.height = canvas.height;
        var ctx = out.getContext('2d');
        var bg = window.getComputedStyle(document.body).backgroundColor || '#0f172a';
        ctx.fillStyle = (bg === 'rgba(0, 0, 0, 0)' || bg === 'transparent') ? '#0f172a' : bg;
        ctx.fillRect(0, 0, out.width, out.height);
        ctx.drawImage(canvas, 0, 0);
        window.parent.postMessage({ type: 'prena-capture-result', dataUrl: out.toDataURL('image/png') }, '*');
        return;
      }
      window.parent.postMessage({ type: 'prena-capture-result', error: '当前页面未检测到 Canvas 画布，可选择自定义图片作为封面' }, '*');
    } catch (err) {
      window.parent.postMessage({ type: 'prena-capture-result', error: String(err) }, '*');
    }
  });
})();
</script>"#;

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

    if path == "/libs/three.min.js" {
        send_response(
            &mut stream,
            "200 OK",
            "application/javascript; charset=utf-8",
            THREE_JS_BUNDLE.as_bytes(),
        );
        return;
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
            let rewritten = rewrite_three_js_urls(&entry.html, entry.offline_three_js);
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

fn rewrite_three_js_urls(html: &str, offline_three_js: bool) -> String {
    let mut out = html.replace("local://three.min.js", "/libs/three.min.js");
    if offline_three_js {
        let cdn_patterns = [
            "https://cdn.jsdelivr.net/npm/three@0.147.0/build/three.min.js",
            "https://cdn.jsdelivr.net/npm/three@0.128.0/build/three.min.js",
            "https://cdnjs.cloudflare.com/ajax/libs/three.js/r128/three.min.js",
            "https://unpkg.com/three@0.147.0/build/three.min.js",
        ];
        for pat in cdn_patterns {
            out = out.replace(pat, "/libs/three.min.js");
        }
    }
    out
}

fn decorate_html(id: &str, entry: &PortalHtmlEntry) -> String {
    let html = rewrite_three_js_urls(&entry.html, entry.offline_three_js);
    let forward_js = if entry.forward_keys { "true" } else { "false" };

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
<script>
(function() {{
  var sceneId = "{id}";
  var forwardKeys = {forward};
  var isFs = false;

  var fsBtn = document.getElementById("__prena_fs");
  var reloadBtn = document.getElementById("__prena_reload");

  function toggleFs() {{
    isFs = !isFs;
    if (fsBtn) fsBtn.textContent = isFs ? "🗗" : "⛶";
    fetch("/api/fullscreen?id=" + encodeURIComponent(sceneId)).catch(function() {{}});
  }}

  if (fsBtn) fsBtn.addEventListener("click", toggleFs);
  if (reloadBtn) reloadBtn.addEventListener("click", function() {{ location.reload(); }});

  if (forwardKeys) {{
    window.addEventListener("keydown", function(e) {{
      var tag = (e.target && e.target.tagName) ? e.target.tagName.toUpperCase() : "";
      if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT") return;

      if (e.key === "ArrowRight" || e.key === "PageDown") {{
        e.preventDefault();
        fetch("/api/nav?action=next").catch(function() {{}});
      }} else if (e.key === "ArrowLeft" || e.key === "PageUp") {{
        e.preventDefault();
        fetch("/api/nav?action=prev").catch(function() {{}});
      }} else if (e.key === "Escape") {{
        e.preventDefault();
        if (isFs) {{
          toggleFs();
        }} else {{
          fetch("/api/nav?action=exit").catch(function() {{}});
        }}
      }}
    }}, true);
  }}
}})();
</script>
"#,
        id = id,
        forward = forward_js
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
