using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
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
        private readonly Dictionary<string, byte[]> _embeddedModels = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private string _activePresentationDir;
        private readonly Action<string> _onNavigate;
        private readonly Action<string> _onToggleFullscreen;
        private readonly Action<string> _onDrawerAction;
        private volatile bool _running;
        private string _editTargetJson = "{\"widget\":null}";

        private static readonly Dictionary<string, byte[]> _resourceCache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _resLock = new object();

        public static readonly string[] OfflineLibNames = new string[]
        {
            "three.min.js",
            "OrbitControls.js",
            "GLTFLoader.js",
            "echarts.min.js",
            "katex.min.js",
            "katex.min.css"
        };

        private static readonly Regex RxThreeCdn = new Regex(
            @"https?://[^\s""'<>]+?/three(?:\.min)?\.js(?:\?[^\s""'<>]*)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxOrbitCdn = new Regex(
            @"https?://[^\s""'<>]+?/OrbitControls(?:\.min)?\.js(?:\?[^\s""'<>]*)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxGltfLoaderCdn = new Regex(
            @"https?://[^\s""'<>]+?/GLTFLoader(?:\.min)?\.js(?:\?[^\s""'<>]*)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxEchartsCdn = new Regex(
            @"https?://[^\s""'<>]+?/echarts(?:\.min)?\.js(?:\?[^\s""'<>]*)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxKatexJsCdn = new Regex(
            @"https?://[^\s""'<>]+?/katex(?:\.min)?\.js(?:\?[^\s""'<>]*)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxKatexCssCdn = new Regex(
            @"https?://[^\s""'<>]+?/katex(?:\.min)?\.css(?:\?[^\s""'<>]*)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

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

        public static byte[] GetEmbeddedBytes(string resourceName)
        {
            lock (_resLock)
            {
                byte[] cached;
                if (_resourceCache.TryGetValue(resourceName, out cached))
                {
                    return cached;
                }
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream stream = asm.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        cached = new byte[0];
                    }
                    else
                    {
                        using (MemoryStream ms = new MemoryStream())
                        {
                            stream.CopyTo(ms);
                            cached = ms.ToArray();
                        }
                    }
                }
                _resourceCache[resourceName] = cached;
                return cached;
            }
        }

        public static string GetEmbeddedText(string resourceName)
        {
            byte[] bytes = GetEmbeddedBytes(resourceName);
            return bytes.Length > 0 ? Encoding.UTF8.GetString(bytes) : "";
        }

        public static string GetLocalModelsCacheDir()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Prena",
                "Models");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string CacheLocalModelFile(string sourcePath, out long fileSizeBytes)
        {
            byte[] bytes = File.ReadAllBytes(sourcePath);
            fileSizeBytes = bytes.Length;

            string rawStem = Path.GetFileNameWithoutExtension(sourcePath) ?? "model";
            StringBuilder clean = new StringBuilder();
            for (int i = 0; i < rawStem.Length; i++)
            {
                char c = rawStem[i];
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') clean.Append(c);
                else if (clean.Length > 0 && clean[clean.Length - 1] != '_') clean.Append('_');
            }
            string stem = clean.ToString().Trim('_');
            if (stem.Length == 0) stem = "model";
            if (stem.Length > 32) stem = stem.Substring(0, 32);

            string hashHex;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                hashHex = BitConverter.ToString(hash, 0, 4).Replace("-", "").ToLowerInvariant();
            }

            string modelId = string.Format("{0}_{1}.glb", stem, hashHex);
            string dest = Path.Combine(GetLocalModelsCacheDir(), modelId);
            File.WriteAllBytes(dest, bytes);
            return modelId;
        }

        public void SetActivePresentationDir(string dir)
        {
            lock (_lock)
            {
                _activePresentationDir = dir;
            }
        }

        public void RegisterEmbeddedModel(string modelId, byte[] bytes)
        {
            if (string.IsNullOrEmpty(modelId) || bytes == null || bytes.Length == 0) return;
            lock (_lock)
            {
                _embeddedModels[Path.GetFileName(modelId)] = bytes;
            }
        }

        public byte[] ResolveModelBytes(string modelId)
        {
            if (string.IsNullOrEmpty(modelId)) return null;
            string safeId = Path.GetFileName(modelId);
            string presDir;
            byte[] memBytes = null;
            lock (_lock)
            {
                presDir = _activePresentationDir;
                _embeddedModels.TryGetValue(safeId, out memBytes);
            }

            if (!string.IsNullOrEmpty(presDir))
            {
                string sidecar = Path.Combine(presDir, "prena_models", safeId);
                if (File.Exists(sidecar))
                {
                    try { return File.ReadAllBytes(sidecar); } catch { }
                }
            }

            string cachePath = Path.Combine(GetLocalModelsCacheDir(), safeId);
            if (File.Exists(cachePath))
            {
                try { return File.ReadAllBytes(cachePath); } catch { }
            }

            return memBytes;
        }

        public void SetEditTargetJson(string json)
        {
            lock (_lock)
            {
                _editTargetJson = string.IsNullOrEmpty(json) ? "{\"widget\":null}" : json;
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
            return string.Format("http://127.0.0.1:{0}/drawer#plugin-drawer", Port);
        }

        public string GetStudioUrl()
        {
            return string.Format("http://127.0.0.1:{0}/studio#plugin-studio", Port);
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

                    string cleanPath = path;
                    int qIdx = cleanPath.IndexOf('?');
                    if (qIdx >= 0) cleanPath = cleanPath.Substring(0, qIdx);

                    if (cleanPath == "/assets/logo.png")
                    {
                        SendResponse(ns, "200 OK", "image/png", GetEmbeddedBytes("prena-logo.png"));
                        return;
                    }

                    if (cleanPath == "/studio" || cleanPath == "/drawer")
                    {
                        byte[] appBytes = GetEmbeddedBytes("studio-app.html");
                        SendResponse(ns, "200 OK", "text/html; charset=utf-8", appBytes);
                        return;
                    }

                    if (cleanPath == "/api/templates")
                    {
                        byte[] tplBytes = GetEmbeddedBytes("templates.json");
                        SendResponse(ns, "200 OK", "application/json; charset=utf-8", tplBytes);
                        return;
                    }

                    if (cleanPath == "/api/edit-target")
                    {
                        string json;
                        lock (_lock) { json = _editTargetJson; }
                        SendResponse(ns, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
                        return;
                    }

                    if (method == "POST" && cleanPath == "/api/studio-preview")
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

                    if (cleanPath == "/studio-preview")
                    {
                        PortalHtmlEntry entry = null;
                        lock (_lock)
                        {
                            _store.TryGetValue("__studio_preview__", out entry);
                        }
                        if (entry != null)
                        {
                            string html = RewriteOfflineLibUrls(entry.Html ?? "", true, "/libs/");
                            SendResponse(ns, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));
                            return;
                        }
                        SendResponse(ns, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes("<!doctype html><html><body style='margin:0;background:#0f172a'></body></html>"));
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

                    if (cleanPath.StartsWith("/libs/"))
                    {
                        string libName = cleanPath.Substring("/libs/".Length);
                        byte[] libBytes = GetEmbeddedBytes(libName);
                        if (libBytes.Length > 0)
                        {
                            string mime = libName.EndsWith(".css", StringComparison.OrdinalIgnoreCase)
                                ? "text/css; charset=utf-8"
                                : "application/javascript; charset=utf-8";
                            SendResponse(ns, "200 OK", mime, libBytes);
                            return;
                        }
                    }

                    if (cleanPath.StartsWith("/models/"))
                    {
                        string modelId = Uri.UnescapeDataString(cleanPath.Substring("/models/".Length));
                        byte[] modelBytes = ResolveModelBytes(modelId);
                        if (modelBytes != null && modelBytes.Length > 0)
                        {
                            SendResponse(ns, "200 OK", "model/gltf-binary", modelBytes);
                            return;
                        }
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

                    if (cleanPath.StartsWith("/scene/"))
                    {
                        string id = Uri.UnescapeDataString(cleanPath.Substring("/scene/".Length));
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

        public static string RewriteOfflineLibUrls(string html, bool interceptCdn, string libPrefix)
        {
            string res = (html ?? "").Replace("local://model/", "/models/");
            for (int i = 0; i < OfflineLibNames.Length; i++)
            {
                string name = OfflineLibNames[i];
                res = res.Replace("local://" + name, libPrefix + name);
                if (libPrefix != "/libs/")
                {
                    res = res.Replace("/libs/" + name, libPrefix + name);
                }
            }
            if (interceptCdn)
            {
                res = RxThreeCdn.Replace(res, libPrefix + "three.min.js");
                res = RxOrbitCdn.Replace(res, libPrefix + "OrbitControls.js");
                res = RxGltfLoaderCdn.Replace(res, libPrefix + "GLTFLoader.js");
                res = RxEchartsCdn.Replace(res, libPrefix + "echarts.min.js");
                res = RxKatexJsCdn.Replace(res, libPrefix + "katex.min.js");
                res = RxKatexCssCdn.Replace(res, libPrefix + "katex.min.css");
            }
            return res;
        }

        private static string DecorateHtml(string id, PortalHtmlEntry entry)
        {
            string html = RewriteOfflineLibUrls(entry.Html ?? "", entry.OfflineThreeJs, "/libs/");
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

            string safeId = id.Replace("\\", "\\\\").Replace("\"", "\\\"");
            string keyScript = GetEmbeddedText("key_forward.js");
            string bridge = toolbarHtml
                + "<script>window.__PRENA_OVERLAY__={sceneId:\"" + safeId + "\",forwardKeys:"
                + (entry.ForwardKeys ? "true" : "false") + "};</script>"
                + "<script>" + keyScript + "</script>";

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
