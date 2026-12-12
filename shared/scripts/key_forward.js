(function(){
  var cfg = window.__PRENA_OVERLAY__ || {};
  var sceneId = cfg.sceneId || "";
  var forwardKeys = !!cfg.forwardKeys;
  var isFs = false;

  var fsBtn = document.getElementById("__prena_fs");
  var reloadBtn = document.getElementById("__prena_reload");

  function toggleFs() {
    isFs = !isFs;
    if (fsBtn) fsBtn.textContent = isFs ? "\uD83D\uDDD7" : "\u26F6";
    fetch("/api/fullscreen?id=" + encodeURIComponent(sceneId)).catch(function(){});
  }

  if (fsBtn) fsBtn.addEventListener("click", toggleFs);
  if (reloadBtn) reloadBtn.addEventListener("click", function() { location.reload(); });

  if (forwardKeys) {
    window.addEventListener("keydown", function(e) {
      var tag = (e.target && e.target.tagName) ? e.target.tagName.toUpperCase() : "";
      if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT") return;

      if (e.key === "ArrowRight" || e.key === "PageDown") {
        e.preventDefault();
        fetch("/api/nav?action=next").catch(function(){});
      } else if (e.key === "ArrowLeft" || e.key === "PageUp") {
        e.preventDefault();
        fetch("/api/nav?action=prev").catch(function(){});
      } else if (e.key === "Escape") {
        e.preventDefault();
        if (isFs) {
          toggleFs();
        } else {
          fetch("/api/nav?action=exit").catch(function(){});
        }
      }
    }, true);
  }
})();
