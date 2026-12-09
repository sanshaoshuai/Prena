using System.Collections.Generic;
using System.Text;

namespace Prena.Addin
{
    internal static class StudioUiBuilder
    {
        private static string JsonEscape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 16);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.AppendFormat("\\u{0:x4}", (int)c);
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string BuildTemplatesJson()
        {
            List<SlideTemplateItem> list = SlideTemplates.GetBuiltins();
            StringBuilder sb = new StringBuilder();
            sb.Append("[");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(",");
                SlideTemplateItem t = list[i];
                sb.Append("{");
                sb.AppendFormat("\"index\":{0},", i);
                sb.AppendFormat("\"subject\":\"{0}\",", JsonEscape(t.Subject));
                sb.AppendFormat("\"title\":\"{0}\",", JsonEscape(t.Title));
                sb.AppendFormat("\"description\":\"{0}\",", JsonEscape(t.Description));
                sb.AppendFormat("\"html\":\"{0}\"", JsonEscape(t.Html));
                sb.Append("}");
            }
            sb.Append("]");
            return sb.ToString();
        }

        public static string BuildDrawerHtml()
        {
            return @"<!doctype html>
<html lang='zh-CN'>
<head>
<meta charset='UTF-8' />
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body {
    width: 100%; height: 100%;
    background: #0b1120; color: #f8fafc;
    font-family: 'Microsoft YaHei UI', 'Segoe UI', system-ui, sans-serif;
    font-size: 13px; overflow-y: auto;
  }
  .wrap { padding: 16px; display: flex; flex-direction: column; gap: 14px; }
  .brand {
    display: flex; align-items: center; gap: 11px;
    padding-bottom: 14px; border-bottom: 1px solid rgba(148,163,184,0.14);
  }
  .logo-box {
    width: 36px; height: 36px; border-radius: 10px; flex-shrink: 0;
    background: rgba(20, 184, 166, 0.12); border: 1px solid rgba(45, 212, 191, 0.28);
    display: grid; place-items: center; padding: 5px;
  }
  .logo-box img { width: 100%; height: 100%; object-fit: contain; }
  .b-title { font-size: 15px; font-weight: 700; letter-spacing: 0.3px; }
  .b-sub { font-size: 11px; color: #94a3b8; margin-top: 2px; }
  .cta {
    width: 100%; border: none; border-radius: 11px; padding: 12px 14px;
    background: linear-gradient(135deg, #0d9488, #0284c7);
    color: #fff; font-size: 13px; font-weight: 600; cursor: pointer;
    display: flex; align-items: center; justify-content: center; gap: 8px;
    transition: transform .15s, filter .15s;
  }
  .cta:hover { filter: brightness(1.1); transform: translateY(-1px); }
  .btn-sec {
    width: 100%; border: 1px solid rgba(148,163,184,0.22); border-radius: 10px;
    padding: 10px 12px; background: rgba(30,41,59,0.7); color: #e2e8f0;
    font-size: 12.5px; font-weight: 600; cursor: pointer; transition: .15s;
  }
  .btn-sec:hover { border-color: rgba(45,212,191,0.55); background: rgba(30,41,59,1); }
  .card {
    background: rgba(17, 24, 39, 0.9);
    border: 1px solid rgba(148,163,184,0.14);
    border-radius: 12px; padding: 14px;
  }
  .card h3 { font-size: 13px; color: #5eead4; margin-bottom: 6px; font-weight: 600; }
  .card p { font-size: 12px; color: #94a3b8; line-height: 1.6; }
  .pill {
    display: inline-flex; align-items: center; gap: 6px; margin-top: 10px;
    font-size: 11px; padding: 3px 9px; border-radius: 99px;
    background: rgba(20,184,166,0.14); color: #5eead4; border: 1px solid rgba(45,212,191,0.32);
  }
  .dot { width: 6px; height: 6px; border-radius: 50%; background: #2dd4bf; }
</style>
</head>
<body>
  <div class='wrap'>
    <div class='brand'>
      <div class='logo-box'><img src='/assets/logo.png' alt='Prena' /></div>
      <div>
        <div class='b-title'>轻呈 · 右侧抽屉</div>
        <div class='b-sub'>Prena 离线 3D &amp; HTML 呈现工作台</div>
      </div>
    </div>

    <button class='cta' onclick=""fetch('/api/drawer-action?action=insert')"">
      <span>✦</span> 打开插入工作台（弹窗）
    </button>
    <button class='btn-sec' onclick=""fetch('/api/drawer-action?action=export')"">
      应急导出离线网页包
    </button>

    <div class='card'>
      <h3>轻呈侧边抽屉已就绪</h3>
      <p>右侧抽屉采用内置 WebView2 渲染，可与左侧幻灯片画布并行操作。后续可在此扩展 AI 课件生成、学科素材库或属性面板等功能。</p>
      <div class='pill'><span class='dot'></span> PowerPoint &amp; WPS 兼容</div>
    </div>

    <div class='card'>
      <h3>放映交互提示</h3>
      <p>按 <b>F5</b> 进入放映后，封面图将自动激活为可拖拽的 3D / HTML 交互画面；右上角悬浮条支持一键全屏放大，翻页笔与方向键自动透传。</p>
    </div>
  </div>
</body>
</html>";
        }

        public static string BuildStudioHtml()
        {
            return @"<!doctype html>
<html lang='zh-CN' data-theme='dark'>
<head>
<meta charset='UTF-8' />
<meta name='viewport' content='width=device-width,initial-scale=1.0' />
<title>轻呈PPT插件 · Studio</title>
<style>
  :root {
    --bg: #0b1120;
    --surface: #0f172a;
    --surface-2: #162033;
    --surface-hover: #1e293b;
    --border: rgba(148, 163, 184, 0.16);
    --border-strong: rgba(148, 163, 184, 0.28);
    --text: #f8fafc;
    --text-2: #cbd5e1;
    --muted: #94a3b8;
    --accent: #2dd4bf;
    --accent-bg: rgba(20, 184, 166, 0.14);
    --code-bg: #020617;
    --shadow: rgba(0, 0, 0, 0.35);
  }
  [data-theme='light'] {
    --bg: #f1f5f9;
    --surface: #ffffff;
    --surface-2: #f8fafc;
    --surface-hover: #e2e8f0;
    --border: rgba(15, 23, 42, 0.10);
    --border-strong: rgba(15, 23, 42, 0.18);
    --text: #0f172a;
    --text-2: #334155;
    --muted: #64748b;
    --accent: #0d9488;
    --accent-bg: rgba(13, 148, 136, 0.10);
    --code-bg: #0f172a;
    --shadow: rgba(15, 23, 42, 0.12);
  }

  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body {
    width: 100%; height: 100%; overflow: hidden;
    background: var(--bg); color: var(--text);
    font-family: 'Microsoft YaHei UI', 'Segoe UI', system-ui, sans-serif;
    font-size: 13px; user-select: none;
  }

  .app {
    width: 100%; height: 100%;
    display: flex; flex-direction: column;
    border: 1px solid var(--border-strong);
    background: var(--bg);
  }

  .titlebar {
    height: 52px; flex-shrink: 0;
    background: var(--surface);
    border-bottom: 1px solid var(--border);
    display: grid; grid-template-columns: 1fr auto 1fr; align-items: center;
    padding: 0 12px 0 16px;
    cursor: default;
  }

  .tb-left { display: flex; align-items: center; gap: 10px; }
  .brand-mark {
    width: 30px; height: 30px; border-radius: 8px;
    background: var(--accent-bg); border: 1px solid rgba(45, 212, 191, 0.3);
    display: grid; place-items: center; padding: 4px;
  }
  .brand-mark img { width: 100%; height: 100%; object-fit: contain; }
  .brand-name { font-size: 14.5px; font-weight: 700; letter-spacing: 0.3px; }
  .brand-pill {
    font-size: 11px; padding: 2px 8px; border-radius: 999px;
    background: var(--accent-bg); color: var(--accent); font-weight: 600;
  }

  .tb-center { display: flex; justify-content: center; }
  .seg {
    display: inline-flex; padding: 3px; border-radius: 10px;
    background: var(--surface-2); border: 1px solid var(--border);
    gap: 2px;
  }
  .seg button {
    border: none; background: transparent; color: var(--muted);
    padding: 5px 16px; border-radius: 7px; font-size: 12.5px; font-weight: 600;
    cursor: pointer; transition: .15s;
  }
  .seg button:hover { color: var(--text); }
  .seg button.active {
    background: var(--surface); color: var(--text);
    box-shadow: 0 2px 6px var(--shadow);
  }

  .tb-right { display: flex; justify-content: flex-end; align-items: center; gap: 4px; }
  .win-btn {
    width: 34px; height: 30px; border: none; border-radius: 7px;
    background: transparent; color: var(--muted); cursor: pointer;
    display: grid; place-items: center; font-size: 14px; transition: .15s;
  }
  .win-btn:hover { background: var(--surface-hover); color: var(--text); }
  .win-btn.close:hover { background: #ef4444; color: #fff; }

  .body { flex: 1; min-height: 0; display: flex; overflow: hidden; }

  .sidebar {
    width: 280px; flex-shrink: 0;
    background: var(--surface);
    border-right: 1px solid var(--border);
    padding: 14px;
    display: flex; flex-direction: column; gap: 10px;
    overflow-y: auto;
  }
  .sidebar.hidden { display: none; }
  .sec-label {
    font-size: 11px; font-weight: 700; color: var(--muted);
    letter-spacing: 0.6px; text-transform: uppercase; padding: 2px 4px;
  }
  .tpl-card {
    padding: 12px 13px; border-radius: 11px;
    background: var(--surface-2); border: 1px solid var(--border);
    cursor: pointer; transition: .15s; text-align: left;
  }
  .tpl-card:hover { border-color: rgba(45, 212, 191, 0.45); transform: translateY(-1px); }
  .tpl-card.active {
    border-color: var(--accent);
    background: var(--accent-bg);
    box-shadow: 0 0 0 1px var(--accent) inset;
  }
  .tpl-sub { font-size: 11px; font-weight: 600; color: var(--accent); margin-bottom: 4px; }
  .tpl-name { font-size: 13.5px; font-weight: 700; color: var(--text); margin-bottom: 4px; }
  .tpl-desc { font-size: 11.5px; color: var(--muted); line-height: 1.45; }

  .import-card {
    margin-top: auto; padding: 12px; border-radius: 11px;
    border: 1px dashed var(--border-strong); background: transparent;
    color: var(--text-2); cursor: pointer; text-align: center;
    font-size: 12.5px; font-weight: 600; transition: .15s;
  }
  .import-card:hover { border-color: var(--accent); color: var(--accent); background: var(--accent-bg); }

  .stage-wrap { flex: 1; min-width: 0; min-height: 0; display: flex; gap: 14px; padding: 14px; }
  .preview-col { flex: 1.15; min-width: 0; min-height: 0; display: flex; flex-direction: column; gap: 10px; }

  .meta-bar { display: flex; align-items: center; gap: 10px; }
  .meta-bar label { font-size: 12px; color: var(--muted); flex-shrink: 0; }
  .title-input {
    flex: 1; height: 34px; border-radius: 8px; padding: 0 12px;
    background: var(--surface); border: 1px solid var(--border);
    color: var(--text); font-size: 13px; font-weight: 600; outline: none;
  }
  .title-input:focus { border-color: var(--accent); }

  .mini-btn {
    height: 34px; padding: 0 12px; border-radius: 8px;
    border: 1px solid var(--border); background: var(--surface);
    color: var(--text-2); font-size: 12px; font-weight: 600; cursor: pointer;
    transition: .15s; flex-shrink: 0;
  }
  .mini-btn:hover { border-color: var(--accent); color: var(--accent); }

  .frame-box {
    flex: 1; min-height: 0; position: relative;
    border-radius: 13px; overflow: hidden;
    border: 1px solid var(--border-strong);
    background: #0b1120;
    box-shadow: 0 12px 32px var(--shadow);
  }
  .frame-box iframe { width: 100%; height: 100%; border: none; display: block; }
  .stage-tip {
    position: absolute; top: 10px; right: 10px; pointer-events: none;
    background: rgba(15, 23, 42, 0.72); backdrop-filter: blur(8px);
    border: 1px solid rgba(45, 212, 191, 0.25);
    color: #cbd5e1; font-size: 11px; padding: 4px 10px; border-radius: 999px;
  }

  .code-col { flex: 1; min-width: 0; min-height: 0; display: flex; flex-direction: column; gap: 10px; }
  .code-col.hidden { display: none; }
  .code-toolbar { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
  .code-chip {
    font-size: 11.5px; color: var(--accent); background: var(--accent-bg);
    padding: 5px 10px; border-radius: 7px; cursor: pointer; border: none; font-family: Consolas, monospace;
  }
  .code-chip:hover { filter: brightness(1.1); }
  .code-area {
    flex: 1; min-height: 0; width: 100%; resize: none;
    border-radius: 12px; padding: 12px 14px;
    background: var(--code-bg); color: #e2e8f0;
    border: 1px solid var(--border-strong);
    font-family: Consolas, 'Cascadia Mono', monospace; font-size: 12px; line-height: 1.55;
    outline: none; user-select: text;
  }
  .code-area:focus { border-color: var(--accent); }

  .footer {
    height: 64px; flex-shrink: 0;
    background: var(--surface);
    border-top: 1px solid var(--border);
    padding: 0 18px;
    display: flex; align-items: center; justify-content: space-between; gap: 12px;
  }
  .foot-left { display: flex; align-items: center; gap: 10px; color: var(--muted); font-size: 12px; }
  .foot-dot { width: 7px; height: 7px; border-radius: 50%; background: #2dd4bf; }
  .foot-actions { display: flex; align-items: center; gap: 9px; }

  .btn {
    height: 38px; padding: 0 15px; border-radius: 9px;
    font-size: 13px; font-weight: 600; cursor: pointer; transition: .15s;
    display: inline-flex; align-items: center; gap: 6px;
  }
  .btn-ghost { border: 1px solid var(--border); background: transparent; color: var(--text-2); }
  .btn-ghost:hover { background: var(--surface-hover); color: var(--text); }
  .btn-sec { border: 1px solid rgba(45, 212, 191, 0.35); background: var(--accent-bg); color: var(--accent); }
  .btn-sec:hover { filter: brightness(1.12); }
  .btn-primary {
    border: none; color: #fff; padding: 0 20px;
    background: linear-gradient(135deg, #0d9488 0%, #0284c7 100%);
    box-shadow: 0 6px 18px rgba(13, 148, 136, 0.35);
  }
  .btn-primary:hover { filter: brightness(1.1); transform: translateY(-1px); }

  .toast {
    position: fixed; top: 62px; left: 50%; transform: translateX(-50%);
    background: rgba(15, 23, 42, 0.92); color: #f8fafc;
    border: 1px solid rgba(45, 212, 191, 0.45);
    padding: 7px 14px; border-radius: 999px; font-size: 12px;
    opacity: 0; pointer-events: none; transition: opacity .2s; z-index: 99;
  }
  .toast.show { opacity: 1; }
</style>
</head>
<body>
<div class='app'>
  <div class='titlebar' id='titlebar'>
    <div class='tb-left'>
      <div class='brand-mark'><img src='/assets/logo.png' alt='Prena' /></div>
      <span class='brand-name'>轻呈</span>
      <span class='brand-pill'>Prena · 离线 3D</span>
    </div>

    <div class='tb-center'>
      <div class='seg'>
        <button id='tabGallery' class='active' onclick=""setMode('gallery')"">✦ 学科模板</button>
        <button id='tabCode' onclick=""setMode('code')"">&lt;/&gt; 代码工坊</button>
      </div>
    </div>

    <div class='tb-right'>
      <button class='win-btn' id='btnTheme' title='切换浅色 / 深色主题' onclick='toggleTheme()'>☀</button>
      <button class='win-btn' id='btnMax' title='最大化 / 还原' onclick=""postHost({type:'toggle-max'})"">□</button>
      <button class='win-btn close' title='关闭' onclick=""postHost({type:'close'})"">✕</button>
    </div>
  </div>

  <div class='body'>
    <aside class='sidebar' id='sidebar'>
      <div class='sec-label'>内置离线 3D 学科模板</div>
      <div id='tplList' style='display:flex;flex-direction:column;gap:9px;'></div>
      <button class='import-card' onclick=""postHost({type:'import-html'})"">
        ＋ 导入本地 .html 课件文件
      </button>
    </aside>

    <div class='stage-wrap'>
      <div class='preview-col'>
        <div class='meta-bar'>
          <label>课件名称</label>
          <input id='titleInput' class='title-input' type='text' placeholder='输入课件名称...' />
          <button class='mini-btn' onclick='pushPreview()'>↻ 刷新预览</button>
        </div>

        <div class='frame-box' id='frameBox'>
          <iframe id='previewFrame' src='about:blank'></iframe>
          <div class='stage-tip' id='stageTip'>拖拽调好 3D 角度 · 插入时自动截此画面为封面</div>
        </div>
      </div>

      <div class='code-col hidden' id='codeCol'>
        <div class='code-toolbar'>
          <button class='code-chip' title='点击复制离线 Three.js 引入代码' onclick='copyThreeTag()'>
            复制离线库: &lt;script src=&quot;local://three.min.js&quot;&gt;
          </button>
          <div style='display:flex;gap:6px;'>
            <button class='mini-btn' onclick=""postHost({type:'import-html'})"">导入 HTML</button>
            <button class='mini-btn' style='border-color:var(--accent);color:var(--accent);' onclick='pushPreview()'>▶ 应用到预览</button>
          </div>
        </div>
        <textarea id='codeArea' class='code-area' spellcheck='false' placeholder='在此粘贴完整 HTML 代码...'></textarea>
      </div>
    </div>
  </div>

  <div class='footer'>
    <div class='foot-left'>
      <span class='foot-dot'></span>
      <span id='statusText'>插入封面图后，HTML 代码自动保存在图片“可选文字”中，按 F5 放映原位激活</span>
    </div>
    <div class='foot-actions'>
      <button class='btn btn-ghost' onclick='insertPlainRect()'>文字矩形</button>
      <button class='btn btn-sec' onclick='insertCustomImg()'>自选封面图</button>
      <button class='btn btn-primary' onclick='captureAndInsert()'>📷 截取当前画面并插入 PPT</button>
    </div>
  </div>
</div>

<div class='toast' id='toast'></div>

<script>
(function(){
  var templates = [];
  var currentIdx = 0;
  var previewSeq = 0;

  function postHost(payload) {
    if (window.chrome && window.chrome.webview) {
      window.chrome.webview.postMessage(JSON.stringify(payload));
    }
  }
  window.postHost = postHost;

  function showToast(msg) {
    var t = document.getElementById('toast');
    t.textContent = msg;
    t.classList.add('show');
    clearTimeout(window.__toastTimer);
    window.__toastTimer = setTimeout(function(){ t.classList.remove('show'); }, 2200);
  }

  var titlebar = document.getElementById('titlebar');
  titlebar.addEventListener('mousedown', function(e) {
    if (e.button !== 0) return;
    if (e.target.closest('button') || e.target.closest('input')) return;
    postHost({ type: 'drag' });
  });
  titlebar.addEventListener('dblclick', function(e) {
    if (e.target.closest('button') || e.target.closest('input')) return;
    postHost({ type: 'toggle-max' });
  });

  window.setMode = function(mode) {
    var isGallery = mode === 'gallery';
    document.getElementById('tabGallery').classList.toggle('active', isGallery);
    document.getElementById('tabCode').classList.toggle('active', !isGallery);
    document.getElementById('sidebar').classList.toggle('hidden', !isGallery);
    document.getElementById('codeCol').classList.toggle('hidden', isGallery);
  };

  window.toggleTheme = function() {
    var html = document.documentElement;
    var next = html.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
    html.setAttribute('data-theme', next);
    document.getElementById('btnTheme').textContent = next === 'dark' ? '☀' : '☾';
  };

  window.copyThreeTag = function() {
    var tag = '<script src=""local://three.min.js""><' + '/script>';
    if (navigator.clipboard) navigator.clipboard.writeText(tag);
    showToast('已复制离线 Three.js 引入标签');
  };

  window.pushPreview = function() {
    var html = document.getElementById('codeArea').value || '';
    previewSeq++;
    fetch('/api/studio-preview', { method: 'POST', body: html })
      .then(function() {
        document.getElementById('previewFrame').src = '/studio-preview?v=' + previewSeq;
      })
      .catch(function(){});
  };

  function selectTemplate(idx) {
    currentIdx = idx;
    var t = templates[idx];
    if (!t) return;
    document.getElementById('titleInput').value = t.title;
    document.getElementById('codeArea').value = t.html;
    renderTplList();
    pushPreview();
  }

  function renderTplList() {
    var listEl = document.getElementById('tplList');
    listEl.innerHTML = '';
    templates.forEach(function(t, i) {
      var card = document.createElement('button');
      card.className = 'tpl-card' + (i === currentIdx ? ' active' : '');
      card.innerHTML = '<div class=""tpl-sub"">' + t.subject + '</div>'
        + '<div class=""tpl-name"">' + t.title + '</div>'
        + '<div class=""tpl-desc"">' + t.description + '</div>';
      card.onclick = function() { selectTemplate(i); };
      listEl.appendChild(card);
    });
  }

  window.captureAndInsert = function() {
    var html = document.getElementById('codeArea').value || '';
    var title = (document.getElementById('titleInput').value || '').trim() || '互动课件';
    if (!html.trim()) { showToast('请先选择模板或输入 HTML 代码'); return; }

    var tip = document.getElementById('stageTip');
    tip.style.display = 'none';

    requestAnimationFrame(function() {
      var rect = document.getElementById('previewFrame').getBoundingClientRect();
      postHost({
        type: 'capture-and-insert',
        title: title,
        html: html,
        rect: {
          x: Math.round(rect.left),
          y: Math.round(rect.top),
          width: Math.round(rect.width),
          height: Math.round(rect.height),
          dpr: window.devicePixelRatio || 1
        }
      });
    });
  };

  window.insertCustomImg = function() {
    var html = document.getElementById('codeArea').value || '';
    var title = (document.getElementById('titleInput').value || '').trim() || '互动课件';
    if (!html.trim()) { showToast('请先选择模板或输入 HTML 代码'); return; }
    postHost({ type: 'insert-custom-image', title: title, html: html });
  };

  window.insertPlainRect = function() {
    var html = document.getElementById('codeArea').value || '';
    var title = (document.getElementById('titleInput').value || '').trim() || '互动课件';
    if (!html.trim()) { showToast('请先选择模板或输入 HTML 代码'); return; }
    postHost({ type: 'insert-plain-rect', title: title, html: html });
  };

  window.__onImportedHtml = function(title, html) {
    currentIdx = -1;
    renderTplList();
    document.getElementById('titleInput').value = title;
    document.getElementById('codeArea').value = html;
    pushPreview();
    showToast('已导入本地 HTML：' + title);
  };

  fetch('/api/templates')
    .then(function(r){ return r.json(); })
    .then(function(data){
      templates = data || [];
      if (templates.length > 0) selectTemplate(0);
    });
})();
</script>
</body>
</html>";
        }
    }
}
