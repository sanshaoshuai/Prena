using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;

namespace Prena.Addin
{
    internal sealed class PortalHtmlEntry
    {
        public string Html;
        public bool ForwardKeys;
        public bool OfflineThreeJs;
        public bool ShowToolbar;
    }

    internal sealed class LocalServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly object _lock = new object();
        private readonly Dictionary<string, PortalHtmlEntry> _store = new Dictionary<string, PortalHtmlEntry>();
        private readonly Action<string> _onNavigate;
        private readonly Action<string> _onToggleFullscreen;
        private readonly Action<string> _onDrawerAction;
        private volatile bool _running;
        private static string _threeJsCache;
        private static byte[] _logoPngCache;

        public int Port { get; private set; }

        public LocalServer(Action<string> onNavigate, Action<string> onToggleFullscreen, Action<string> onDrawerAction)
        {
            _onNavigate = onNavigate;
            _onToggleFullscreen = onToggleFullscreen;
            _onDrawerAction = onDrawerAction;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _running = true;

            Thread acceptThread = new Thread(AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Name = "PrenaLocalServer";
            acceptThread.Start();
        }

        public static string GetEmbeddedThreeJs()
        {
            if (_threeJsCache != null) return _threeJsCache;
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream("three.min.js"))
            {
                if (stream == null)
                {
                    _threeJsCache = "/* three.min.js resource missing */";
                    return _threeJsCache;
                }
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    _threeJsCache = reader.ReadToEnd();
                    return _threeJsCache;
                }
            }
        }

        public static byte[] GetEmbeddedLogoPng()
        {
            if (_logoPngCache != null) return _logoPngCache;
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream("prena-logo.png"))
            {
                if (stream == null)
                {
                    _logoPngCache = new byte[0];
                    return _logoPngCache;
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    _logoPngCache = ms.ToArray();
                    return _logoPngCache;
                }
            }
        }

        public void SetEntry(string id, PortalHtmlEntry entry)
        {
            lock (_lock)
            {
                _store[id] = entry;
            }
        }

        public string GetPortalUrl(string id, int versionTag)
        {
            return string.Format("http://127.0.0.1:{0}/scene/{1}?v={2}", Port, Uri.EscapeDataString(id), versionTag);
        }

        public string GetDrawerUrl()
        {
            return string.Format("http://127.0.0.1:{0}/drawer", Port);
        }

        public string GetStudioUrl()
        {
            return string.Format("http://127.0.0.1:{0}/studio", Port);
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(HandleClient, client);
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private static bool ReadHttpRequest(NetworkStream ns, out string method, out string path, out string body)
        {
            method = "GET";
            path = "/";
            body = "";

            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[8192];
                int headerEnd = -1;
                int contentLength = 0;

                while (headerEnd < 0)
                {
                    int n = ns.Read(buf, 0, buf.Length);
                    if (n <= 0) return false;
                    ms.Write(buf, 0, n);
                    byte[] arr = ms.ToArray();
                    headerEnd = FindHeaderEnd(arr);
                    if (headerEnd >= 0)
                    {
                        string headerStr = Encoding.ASCII.GetString(arr, 0, headerEnd);
                        string[] lines = headerStr.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                        if (lines.Length > 0)
                        {
                            string[] parts = lines[0].Split(' ');
                            if (parts.Length >= 2)
                            {
                                method = parts[0].ToUpperInvariant();
                                path = parts[1];
                            }
                        }
                        for (int i = 1; i < lines.Length; i++)
                        {
                            if (lines[i].StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                            {
                                int parsed;
                                if (int.TryParse(lines[i].Substring("Content-Length:".Length).Trim(), out parsed))
                                {
                                    contentLength = parsed;
                                }
                            }
                        }

                        int bodyStart = headerEnd + 4;
                        int alreadyHave = arr.Length - bodyStart;
                        while (alreadyHave < contentLength)
                        {
                            int more = ns.Read(buf, 0, Math.Min(buf.Length, contentLength - alreadyHave));
                            if (more <= 0) break;
                            ms.Write(buf, 0, more);
                            alreadyHave += more;
                        }
                        if (contentLength > 0)
                        {
                            byte[] full = ms.ToArray();
                            int len = Math.Min(contentLength, full.Length - bodyStart);
                            if (len > 0) body = Encoding.UTF8.GetString(full, bodyStart, len);
                        }
                        return true;
                    }
                    if (ms.Length > 65536) return false;
                }
            }
            return false;
        }

        private static int FindHeaderEnd(byte[] data)
        {
            for (int i = 0; i <= data.Length - 4; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
                    return i;
            }
            return -1;
        }

        private void HandleClient(object state)
        {
            using (TcpClient client = (TcpClient)state)
            {
                try
                {
                    client.ReceiveTimeout = 3000;
                    client.SendTimeout = 5000;
                    NetworkStream ns = client.GetStream();

                    string method;
                    string path;
                    string body;
                    if (!ReadHttpRequest(ns, out method, out path, out body)) return;

                    if (method == "OPTIONS")
                    {
                        SendResponse(ns, "204 No Content", "text/plain", new byte[0]);
                        return;
                    }

                    if (path == "/assets/logo.png")
                    {
                        SendResponse(ns, "200 OK", "image/png", GetEmbeddedLogoPng());
                        return;
                    }

                    if (path == "/studio" || path.StartsWith("/studio?"))
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(StudioUiBuilder.BuildStudioHtml());
                        SendResponse(ns, "200 OK", "text/html; charset=utf-8", bytes);
                        return;
                    }

                    if (path == "/api/templates")
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(StudioUiBuilder.BuildTemplatesJson());
                        SendResponse(ns, "200 OK", "application/json; charset=utf-8", bytes);
                        return;
                    }

                    if (method == "POST" && path == "/api/studio-preview")
                    {
                        SetEntry("__studio_preview__", new PortalHtmlEntry
                        {
                            Html = body,
                            ForwardKeys = false,
                            OfflineThreeJs = true,
                            ShowToolbar = false
                        });
                        SendResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    if (path == "/studio-preview" || path.StartsWith("/studio-preview?"))
                    {
                        PortalHtmlEntry entry = null;
                        lock (_lock)
                        {
                            _store.TryGetValue("__studio_preview__", out entry);
                        }
                        if (entry != null)
                        {
                            string html = RewriteThreeJsUrls(entry.Html ?? "", true);
                            SendResponse(ns, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));
                            return;
                        }
                        SendResponse(ns, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes("<!doctype html><html><body style='margin:0;background:#0f172a'></body></html>"));
                        return;
                    }

                    if (path == "/drawer" || path.StartsWith("/drawer?"))
                    {
                        byte[] drawerBytes = Encoding.UTF8.GetBytes(StudioUiBuilder.BuildDrawerHtml());
                        SendResponse(ns, "200 OK", "text/html; charset=utf-8", drawerBytes);
                        return;
                    }

                    if (path.StartsWith("/api/drawer-action?action="))
                    {
                        string act = path.Substring("/api/drawer-action?action=".Length);
                        int amp = act.IndexOf('&');
                        if (amp >= 0) act = act.Substring(0, amp);
                        if (_onDrawerAction != null) _onDrawerAction(act);
                        SendResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    if (path == "/libs/three.min.js")
                    {
                        byte[] jsBytes = Encoding.UTF8.GetBytes(GetEmbeddedThreeJs());
                        SendResponse(ns, "200 OK", "application/javascript; charset=utf-8", jsBytes);
                        return;
                    }

                    if (path.StartsWith("/api/nav?action="))
                    {
                        string action = path.Substring("/api/nav?action=".Length);
                        int amp = action.IndexOf('&');
                        if (amp >= 0) action = action.Substring(0, amp);
                        if (_onNavigate != null) _onNavigate(action);
                        SendResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    if (path.StartsWith("/api/fullscreen?id="))
                    {
                        string id = path.Substring("/api/fullscreen?id=".Length);
                        int amp = id.IndexOf('&');
                        if (amp >= 0) id = id.Substring(0, amp);
                        id = Uri.UnescapeDataString(id);
                        if (_onToggleFullscreen != null) _onToggleFullscreen(id);
                        SendResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    if (path.StartsWith("/scene/"))
                    {
                        string rest = path.Substring("/scene/".Length);
                        int q = rest.IndexOf('?');
                        string id = Uri.UnescapeDataString(q >= 0 ? rest.Substring(0, q) : rest);

                        PortalHtmlEntry entry = null;
                        lock (_lock)
                        {
                            _store.TryGetValue(id, out entry);
                        }

                        if (entry != null)
                        {
                            string html = DecorateHtml(id, entry);
                            SendResponse(ns, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));
                            return;
                        }
                    }

                    SendResponse(ns, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Not Found"));
                }
                catch { }
            }
        }

        private static string RewriteThreeJsUrls(string html, bool offlineThreeJs)
        {
            string res = html.Replace("local://three.min.js", "/libs/three.min.js");
            if (offlineThreeJs)
            {
                string[] cdns = new string[]
                {
                    "https://cdn.jsdelivr.net/npm/three@0.147.0/build/three.min.js",
                    "https://cdn.jsdelivr.net/npm/three@0.128.0/build/three.min.js",
                    "https://cdnjs.cloudflare.com/ajax/libs/three.js/r128/three.min.js",
                    "https://unpkg.com/three@0.147.0/build/three.min.js"
                };
                for (int i = 0; i < cdns.Length; i++)
                {
                    res = res.Replace(cdns[i], "/libs/three.min.js");
                }
            }
            return res;
        }

        private static string DecorateHtml(string id, PortalHtmlEntry entry)
        {
            string html = RewriteThreeJsUrls(entry.Html ?? "", entry.OfflineThreeJs);
            if (!entry.ShowToolbar && !entry.ForwardKeys)
            {
                return html;
            }

            string toolbarHtml = entry.ShowToolbar
                ? "<style>"
                  + "#__prena_bar{position:fixed;top:8px;right:8px;z-index:2147483647;display:flex;gap:6px;padding:4px 6px;"
                  + "border-radius:999px;background:rgba(15,23,42,0.72);backdrop-filter:blur(8px);"
                  + "border:1px solid rgba(45,212,191,0.32);opacity:0.22;transition:opacity 0.2s ease;user-select:none;}"
                  + "#__prena_bar:hover{opacity:1;}"
                  + "#__prena_bar button{border:none;background:transparent;color:#f8fafc;cursor:pointer;font-size:13px;line-height:1;padding:4px 7px;border-radius:999px;}"
                  + "#__prena_bar button:hover{background:rgba(20,184,166,0.32);}"
                  + "</style>"
                  + "<div id='__prena_bar' title='轻呈 悬浮工具条'>"
                  + "<button id='__prena_fs' title='全屏放大 / 还原'>⛶</button>"
                  + "<button id='__prena_reload' title='重置当前互动画面'>↻</button>"
                  + "</div>"
                : "";

            string safeId = id.Replace("\\", "\\\\").Replace("'", "\\'");
            string bridge = toolbarHtml
                + "<script>(function(){"
                + "var sceneId='" + safeId + "';"
                + "var forwardKeys=" + (entry.ForwardKeys ? "true" : "false") + ";"
                + "var isFs=false;"
                + "var fsBtn=document.getElementById('__prena_fs');"
                + "var reloadBtn=document.getElementById('__prena_reload');"
                + "function toggleFs(){isFs=!isFs;if(fsBtn)fsBtn.textContent=isFs?'🗗':'⛶';fetch('/api/fullscreen?id='+encodeURIComponent(sceneId)).catch(function(){});}"
                + "if(fsBtn)fsBtn.addEventListener('click',toggleFs);"
                + "if(reloadBtn)reloadBtn.addEventListener('click',function(){location.reload();});"
                + "if(forwardKeys){window.addEventListener('keydown',function(e){"
                + "var tag=(e.target&&e.target.tagName)?e.target.tagName.toUpperCase():'';"
                + "if(tag==='INPUT'||tag==='TEXTAREA'||tag==='SELECT')return;"
                + "if(e.key==='ArrowRight'||e.key==='PageDown'){e.preventDefault();fetch('/api/nav?action=next').catch(function(){});}"
                + "else if(e.key==='ArrowLeft'||e.key==='PageUp'){e.preventDefault();fetch('/api/nav?action=prev').catch(function(){});}"
                + "else if(e.key==='Escape'){e.preventDefault();if(isFs){toggleFs();}else{fetch('/api/nav?action=exit').catch(function(){});}}"
                + "},true);}"
                + "})();</script>";

            int bodyIdx = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            if (bodyIdx >= 0)
            {
                return html.Substring(0, bodyIdx) + bridge + html.Substring(bodyIdx);
            }
            return html + bridge;
        }

        private static void SendResponse(NetworkStream ns, string status, string contentType, byte[] body)
        {
            string header = string.Format(
                "HTTP/1.1 {0}\r\nContent-Type: {1}\r\nContent-Length: {2}\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\nAccess-Control-Allow-Headers: Content-Type\r\nConnection: close\r\n\r\n",
                status, contentType, body.Length);
            byte[] headerBytes = Encoding.ASCII.GetBytes(header);
            ns.Write(headerBytes, 0, headerBytes.Length);
            if (body.Length > 0) ns.Write(body, 0, body.Length);
            ns.Flush();
        }

        public void Dispose()
        {
            _running = false;
            try { _listener.Stop(); } catch { }
        }
    }
}
