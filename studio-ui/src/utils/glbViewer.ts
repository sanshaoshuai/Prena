export function buildGlbViewerHtml(title: string, modelId: string): string {
  const safeTitle = (title || "3D 模型").replace(/</g, "&lt;").replace(/>/g, "&gt;");
  const safeId = (modelId || "").replace(/["']/g, "");

  return `<!--prena:title=${safeTitle}-->
<!--prena:model=${safeId}-->
<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<meta name="viewport" content="width=device-width,initial-scale=1.0" />
<title>${safeTitle}</title>
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body {
    width: 100%; height: 100%; overflow: hidden;
    background: radial-gradient(circle at 35% 22%, #1e293b 0%, #0b1120 78%);
    color: #f8fafc;
    font-family: "Microsoft YaHei UI", "Segoe UI", system-ui, sans-serif;
    user-select: none;
  }
  #stage { width: 100%; height: 100%; cursor: grab; touch-action: none; }
  #stage:active { cursor: grabbing; }
  .top-pill {
    position: fixed; top: 12px; left: 14px;
    background: rgba(15, 23, 42, 0.72); backdrop-filter: blur(8px);
    border: 1px solid rgba(45, 212, 191, 0.28);
    color: #cbd5e1; font-size: 12px; padding: 5px 11px; border-radius: 999px;
    display: flex; align-items: center; gap: 8px; pointer-events: none;
  }
  .top-pill b { color: #5eead4; }
  .hud {
    position: fixed; left: 14px; right: 14px; bottom: 14px;
    background: rgba(15, 23, 42, 0.82); backdrop-filter: blur(12px);
    border: 1px solid rgba(148, 163, 184, 0.24); border-radius: 13px;
    padding: 10px 14px; display: flex; flex-wrap: wrap; align-items: center; gap: 12px;
    font-size: 12px;
  }
  .hud.collapsed { display: none; }
  .ctrl { display: flex; align-items: center; gap: 7px; flex: 1; min-width: 140px; }
  .ctrl span { color: #94a3b8; white-space: nowrap; }
  input[type=range] { flex: 1; accent-color: #2dd4bf; cursor: pointer; }
  .btn {
    border: 1px solid rgba(148,163,184,0.28); background: rgba(30,41,59,0.85);
    color: #e2e8f0; border-radius: 8px; padding: 5px 10px; font-size: 12px;
    cursor: pointer; transition: .15s; white-space: nowrap;
  }
  .btn:hover { border-color: #2dd4bf; color: #fff; }
  .btn.active { background: rgba(13,148,136,0.35); border-color: #2dd4bf; color: #5eead4; }
  .hud-toggle {
    position: fixed; right: 14px; bottom: 14px; z-index: 20;
    border: 1px solid rgba(45,212,191,0.35); background: rgba(15,23,42,0.82);
    color: #5eead4; border-radius: 999px; padding: 5px 11px; font-size: 11.5px;
    cursor: pointer; display: none;
  }
  .hud-toggle.show { display: block; }
  #loading {
    position: fixed; inset: 0; display: grid; place-items: center;
    background: rgba(11, 17, 32, 0.72); font-size: 14px; color: #5eead4; z-index: 30;
  }
</style>
<script src="local://three.min.js"></script>
<script src="local://GLTFLoader.js"></script>
</head>
<body>
<div id="loading">正在加载 3D 模型...</div>
<div class="top-pill"><b>${safeTitle}</b><span id="metaInfo">左键旋转 · 右键平移 · 滚轮缩放</span></div>
<div id="stage"></div>

<div class="hud" id="hud">
  <div class="ctrl">
    <span>拆解</span>
    <input id="explodeSl" type="range" min="0" max="1.5" step="0.01" value="0" />
  </div>
  <div class="ctrl">
    <span>剖切</span>
    <input id="sliceSl" type="range" min="0" max="100" step="1" value="100" />
  </div>
  <button class="btn" id="wireBtn">线框</button>
  <button class="btn" id="spinBtn">自转</button>
  <button class="btn active" id="gridBtn">网格</button>
  <button class="btn" id="resetBtn">重置</button>
  <button class="btn" id="hideHudBtn" title="收起控制栏">收起</button>
</div>
<button class="hud-toggle" id="showHudBtn">展开控制栏</button>

<script>
(function(){
  var MODEL_URL = "local://model/${safeId}";
  var MODEL_INLINE_B64 = "";

  var stage = document.getElementById('stage');
  var loadingEl = document.getElementById('loading');
  var metaEl = document.getElementById('metaInfo');

  var scene = new THREE.Scene();
  var camera = new THREE.PerspectiveCamera(40, stage.clientWidth / Math.max(1, stage.clientHeight), 0.01, 200);
  var renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
  renderer.setSize(stage.clientWidth, stage.clientHeight);
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
  renderer.localClippingEnabled = true;
  renderer.outputEncoding = THREE.sRGBEncoding;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.1;
  stage.appendChild(renderer.domElement);

  scene.add(new THREE.HemisphereLight(0xe0f2fe, 0x1e293b, 0.9));
  var keyLight = new THREE.DirectionalLight(0xffffff, 1.25);
  keyLight.position.set(4, 6, 5);
  scene.add(keyLight);
  var fillLight = new THREE.DirectionalLight(0x99f6e4, 0.6);
  fillLight.position.set(-5, 2, -3);
  scene.add(fillLight);
  var rimLight = new THREE.DirectionalLight(0x60a5fa, 0.45);
  rimLight.position.set(0, -4, -5);
  scene.add(rimLight);

  var grid = new THREE.GridHelper(4, 16, 0x2dd4bf, 0x1e293b);
  grid.position.y = -1.05;
  scene.add(grid);

  var pivot = new THREE.Group();
  scene.add(pivot);

  var clipPlane = new THREE.Plane(new THREE.Vector3(0, -1, 0), 5);
  var parts = [];
  var allMaterials = [];
  var modelBoundsY = { min: -1, max: 1 };

  function onGltfLoaded(gltf) {
    loadingEl.style.display = 'none';
    var root = gltf.scene || (gltf.scenes && gltf.scenes[0]);
    if (!root) {
      loadingEl.style.display = 'grid';
      loadingEl.textContent = '模型文件为空';
      return;
    }

    var box = new THREE.Box3().setFromObject(root);
    var size = new THREE.Vector3();
    var center = new THREE.Vector3();
    box.getSize(size);
    box.getCenter(center);
    var maxDim = Math.max(size.x, size.y, size.z, 0.0001);
    var scale = 2.0 / maxDim;

    root.scale.setScalar(scale);
    root.position.set(-center.x * scale, -center.y * scale, -center.z * scale);
    pivot.add(root);

    var normBox = new THREE.Box3().setFromObject(root);
    modelBoundsY.min = normBox.min.y;
    modelBoundsY.max = normBox.max.y;
    grid.position.y = normBox.min.y - 0.05;
    clipPlane.constant = modelBoundsY.max + 0.5;

    var meshCount = 0;
    root.traverse(function(obj) {
      if (obj.isMesh) {
        meshCount++;
        var mats = Array.isArray(obj.material) ? obj.material : [obj.material];
        mats.forEach(function(m) {
          if (!m) return;
          m.clippingPlanes = [clipPlane];
          m.clipShadows = true;
          m.side = THREE.DoubleSide;
          allMaterials.push(m);
        });
        var mBox = new THREE.Box3().setFromObject(obj);
        var mCenter = new THREE.Vector3();
        mBox.getCenter(mCenter);
        var dir = mCenter.clone();
        if (dir.lengthSq() < 1e-5) dir.set(0, 1, 0);
        else dir.normalize();
        parts.push({
          obj: obj,
          origPos: obj.position.clone(),
          dir: dir.multiplyScalar(1 / scale)
        });
      }
    });

    metaEl.textContent = meshCount + ' 个部件 · 左键旋转 · 右键平移 · 滚轮缩放';
  }

  function onLoadError(err) {
    loadingEl.style.display = 'grid';
    loadingEl.textContent = '加载 .glb 模型失败：' + (err && err.message ? err.message : String(err));
  }

  var loader = new THREE.GLTFLoader();
  if (MODEL_INLINE_B64 && MODEL_INLINE_B64.length > 0) {
    try {
      var binStr = atob(MODEL_INLINE_B64);
      var bytes = new Uint8Array(binStr.length);
      for (var i = 0; i < binStr.length; i++) bytes[i] = binStr.charCodeAt(i);
      loader.parse(bytes.buffer, '', onGltfLoaded, onLoadError);
    } catch (e) { onLoadError(e); }
  } else {
    loader.load(MODEL_URL, onGltfLoaded, undefined, onLoadError);
  }

  var rotX = 0.42, rotY = -0.68, dist = 3.4, panX = 0, panY = 0;
  var autoSpin = false, wireframe = false;

  document.getElementById('explodeSl').addEventListener('input', function(e) {
    var v = parseFloat(e.target.value);
    for (var i = 0; i < parts.length; i++) {
      var p = parts[i];
      p.obj.position.set(
        p.origPos.x + p.dir.x * v * 0.65,
        p.origPos.y + p.dir.y * v * 0.65,
        p.origPos.z + p.dir.z * v * 0.65
      );
    }
  });

  document.getElementById('sliceSl').addEventListener('input', function(e) {
    var pct = parseFloat(e.target.value) / 100.0;
    if (pct >= 0.995) {
      clipPlane.constant = modelBoundsY.max + 2.0;
    } else {
      clipPlane.constant = modelBoundsY.min + (modelBoundsY.max - modelBoundsY.min) * pct;
    }
  });

  var wireBtn = document.getElementById('wireBtn');
  wireBtn.addEventListener('click', function() {
    wireframe = !wireframe;
    wireBtn.classList.toggle('active', wireframe);
    allMaterials.forEach(function(m) { m.wireframe = wireframe; });
  });

  var spinBtn = document.getElementById('spinBtn');
  spinBtn.addEventListener('click', function() {
    autoSpin = !autoSpin;
    spinBtn.classList.toggle('active', autoSpin);
  });

  var gridBtn = document.getElementById('gridBtn');
  gridBtn.addEventListener('click', function() {
    grid.visible = !grid.visible;
    gridBtn.classList.toggle('active', grid.visible);
  });

  document.getElementById('resetBtn').addEventListener('click', function() {
    rotX = 0.42; rotY = -0.68; dist = 3.4; panX = 0; panY = 0;
    document.getElementById('explodeSl').value = '0';
    document.getElementById('sliceSl').value = '100';
    clipPlane.constant = modelBoundsY.max + 2.0;
    for (var i = 0; i < parts.length; i++) parts[i].obj.position.copy(parts[i].origPos);
  });

  var hud = document.getElementById('hud');
  var showHudBtn = document.getElementById('showHudBtn');
  document.getElementById('hideHudBtn').addEventListener('click', function() {
    hud.classList.add('collapsed');
    showHudBtn.classList.add('show');
  });
  showHudBtn.addEventListener('click', function() {
    hud.classList.remove('collapsed');
    showHudBtn.classList.remove('show');
  });

  var mode = 0, px = 0, py = 0;
  stage.addEventListener('contextmenu', function(e) { e.preventDefault(); });
  stage.addEventListener('pointerdown', function(e) {
    mode = (e.button === 2 || e.shiftKey) ? 2 : 1;
    px = e.clientX; py = e.clientY;
    stage.setPointerCapture(e.pointerId);
  });
  stage.addEventListener('pointerup', function() { mode = 0; });
  stage.addEventListener('pointermove', function(e) {
    if (mode === 0) return;
    var dx = e.clientX - px, dy = e.clientY - py;
    px = e.clientX; py = e.clientY;
    if (mode === 1) {
      rotY += dx * 0.008;
      rotX = Math.max(-1.48, Math.min(1.48, rotX + dy * 0.008));
    } else {
      panX += dx * 0.004 * (dist / 3.4);
      panY -= dy * 0.004 * (dist / 3.4);
    }
  });
  stage.addEventListener('wheel', function(e) {
    e.preventDefault();
    dist = Math.max(1.2, Math.min(12.0, dist + e.deltaY * 0.0025));
  }, { passive: false });

  window.addEventListener('resize', function() {
    camera.aspect = stage.clientWidth / Math.max(1, stage.clientHeight);
    camera.updateProjectionMatrix();
    renderer.setSize(stage.clientWidth, stage.clientHeight);
  });

  function animate() {
    requestAnimationFrame(animate);
    if (autoSpin && mode === 0) rotY += 0.006;
    pivot.rotation.y = rotY;
    pivot.rotation.x = rotX;
    pivot.position.set(panX, panY, 0);
    camera.position.set(0, 0, dist);
    camera.lookAt(0, 0, 0);
    renderer.render(scene, camera);
  }
  animate();
})();
</script>
</body>
</html>`;
}
