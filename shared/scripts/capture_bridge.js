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
