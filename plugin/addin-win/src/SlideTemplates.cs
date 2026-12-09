using System.Collections.Generic;

namespace Prena.Addin
{
    internal sealed class SlideTemplateItem
    {
        public string Subject;
        public string Title;
        public string Description;
        public string Html;

        public override string ToString()
        {
            return string.Format("[{0}] {1}", Subject, Title);
        }
    }

    internal static class SlideTemplates
    {
        public static List<SlideTemplateItem> GetBuiltins()
        {
            List<SlideTemplateItem> list = new List<SlideTemplateItem>();

            list.Add(new SlideTemplateItem
            {
                Subject = "数学 · 立体几何",
                Title = "正方体动态截面",
                Description = "拖动滑块沿体对角线移动平面，实时观察三角形 → 六边形 → 三角形的截面变化",
                Html = @"<!doctype html>
<html lang=""zh-CN"">
<head>
<meta charset=""UTF-8"" />
<title>正方体动态截面</title>
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body { width: 100%; height: 100%; overflow: hidden; background: radial-gradient(circle at 30% 20%, #1e293b, #0b1120 75%); color: #f8fafc; font-family: ""Microsoft YaHei"", system-ui, sans-serif; }
  #canvas-wrap { width: 100%; height: 100%; cursor: grab; }
  #canvas-wrap:active { cursor: grabbing; }
  .hud { position: fixed; left: 14px; bottom: 14px; right: 14px; background: rgba(15, 23, 42, 0.78); backdrop-filter: blur(10px); border: 1px solid rgba(148, 163, 184, 0.25); border-radius: 12px; padding: 12px 16px; display: flex; flex-wrap: wrap; align-items: center; gap: 14px; }
  .badge { background: rgba(56, 189, 248, 0.2); border: 1px solid rgba(56, 189, 248, 0.5); color: #7dd3fc; padding: 3px 10px; border-radius: 999px; font-size: 13px; font-weight: 600; }
  .ctrl { flex: 1; min-width: 160px; display: flex; align-items: center; gap: 10px; font-size: 13px; }
  input[type=range] { flex: 1; accent-color: #38bdf8; cursor: pointer; }
  .hint { position: fixed; top: 12px; left: 14px; font-size: 12px; color: #94a3b8; background: rgba(15,23,42,0.6); padding: 4px 10px; border-radius: 999px; }
</style>
<script src=""local://three.min.js""></script>
</head>
<body>
<div class=""hint"">左键拖拽旋转 · 滚轮缩放 · 平面方程 x + y + z = d</div>
<div id=""canvas-wrap""></div>
<div class=""hud"">
  <span class=""badge"" id=""shapeLabel"">正六边形 (6 边形)</span>
  <div class=""ctrl"">
    <span>截面位置 d = <b id=""dVal"">0.00</b></span>
    <input id=""dSlider"" type=""range"" min=""-1.45"" max=""1.45"" step=""0.01"" value=""0"" />
  </div>
  <button id=""autoBtn"" style=""background:#0284c7;color:#fff;border:none;padding:6px 12px;border-radius:8px;cursor:pointer;font-size:13px;"">自动演示</button>
</div>
<script>
(function(){
  var wrap = document.getElementById('canvas-wrap');
  var scene = new THREE.Scene();
  var camera = new THREE.PerspectiveCamera(42, wrap.clientWidth / wrap.clientHeight, 0.1, 100);
  var renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
  renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  wrap.appendChild(renderer.domElement);

  scene.add(new THREE.AmbientLight(0xffffff, 0.75));
  var dirLight = new THREE.DirectionalLight(0x93c5fd, 0.9);
  dirLight.position.set(4, 6, 5);
  scene.add(dirLight);

  var root = new THREE.Group();
  scene.add(root);

  var boxGeo = new THREE.BoxGeometry(1, 1, 1);
  var boxMat = new THREE.MeshPhongMaterial({ color: 0x38bdf8, transparent: true, opacity: 0.14, depthWrite: false, side: THREE.DoubleSide });
  root.add(new THREE.Mesh(boxGeo, boxMat));
  root.add(new THREE.LineSegments(new THREE.EdgesGeometry(boxGeo), new THREE.LineBasicMaterial({ color: 0x7dd3fc })));

  var verts = [[-0.5,-0.5,-0.5],[0.5,-0.5,-0.5],[0.5,0.5,-0.5],[-0.5,0.5,-0.5],[-0.5,-0.5,0.5],[0.5,-0.5,0.5],[0.5,0.5,0.5],[-0.5,0.5,0.5]].map(function(v){ return new THREE.Vector3(v[0],v[1],v[2]); });
  var edgePairs = [[0,1],[1,2],[2,3],[3,0],[4,5],[5,6],[6,7],[7,4],[0,4],[1,5],[2,6],[3,7]];
  var vGeo = new THREE.SphereGeometry(0.028, 12, 12);
  var vMat = new THREE.MeshBasicMaterial({ color: 0xe2e8f0 });
  verts.forEach(function(v){ var m = new THREE.Mesh(vGeo, vMat); m.position.copy(v); root.add(m); });

  var sectionMesh = null, sectionOutline = null;
  var normal = new THREE.Vector3(1, 1, 1).normalize();
  var uAxis = new THREE.Vector3(1, -1, 0).normalize();
  var vAxis = new THREE.Vector3().crossVectors(normal, uAxis).normalize();

  function updateSection(d) {
    if (sectionMesh) { root.remove(sectionMesh); sectionMesh.geometry.dispose(); }
    if (sectionOutline) { root.remove(sectionOutline); sectionOutline.geometry.dispose(); }
    var pts = [];
    for (var k = 0; k < edgePairs.length; k++) {
      var va = verts[edgePairs[k][0]], vb = verts[edgePairs[k][1]];
      var fa = va.x + va.y + va.z - d, fb = vb.x + vb.y + vb.z - d;
      if (Math.abs(fa) < 1e-6) pts.push(va.clone());
      else if (fa * fb < 0) pts.push(new THREE.Vector3().lerpVectors(va, vb, fa / (fa - fb)));
    }
    var uniq = [];
    for (var i = 0; i < pts.length; i++) {
      var exists = false;
      for (var j = 0; j < uniq.length; j++) if (uniq[j].distanceTo(pts[i]) < 1e-4) exists = true;
      if (!exists) uniq.push(pts[i]);
    }
    var label = document.getElementById('shapeLabel');
    if (uniq.length < 3) { label.textContent = '无截面'; return; }
    var center = new THREE.Vector3();
    uniq.forEach(function(p){ center.add(p); });
    center.divideScalar(uniq.length);
    uniq.sort(function(a, b){
      var da = a.clone().sub(center), db = b.clone().sub(center);
      return Math.atan2(da.dot(vAxis), da.dot(uAxis)) - Math.atan2(db.dot(vAxis), db.dot(uAxis));
    });
    var positions = [];
    for (var m = 1; m < uniq.length - 1; m++) {
      positions.push(uniq[0].x,uniq[0].y,uniq[0].z, uniq[m].x,uniq[m].y,uniq[m].z, uniq[m+1].x,uniq[m+1].y,uniq[m+1].z);
    }
    var geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
    geo.computeVertexNormals();
    sectionMesh = new THREE.Mesh(geo, new THREE.MeshPhongMaterial({ color: uniq.length===6?0xf59e0b:0x34d399, emissive: uniq.length===6?0x78350f:0x065f46, transparent: true, opacity: 0.78, side: THREE.DoubleSide }));
    root.add(sectionMesh);
    sectionOutline = new THREE.Line(new THREE.BufferGeometry().setFromPoints(uniq.concat([uniq[0]])), new THREE.LineBasicMaterial({ color: 0xffffff }));
    root.add(sectionOutline);
    var names = { 3:'正三角形 (3 边形)', 4:'四边形 (4 边形)', 5:'五边形 (5 边形)', 6: Math.abs(d)<0.05?'正六边形 (6 边形)':'六边形 (6 边形)' };
    label.textContent = names[uniq.length] || (uniq.length + ' 边形');
  }

  var slider = document.getElementById('dSlider'), dVal = document.getElementById('dVal'), autoBtn = document.getElementById('autoBtn');
  var autoPlay = false, autoDir = 1;
  slider.addEventListener('input', function(){ autoPlay = false; autoBtn.textContent = '自动演示'; var v = parseFloat(slider.value); dVal.textContent = v.toFixed(2); updateSection(v); });
  autoBtn.addEventListener('click', function(){ autoPlay = !autoPlay; autoBtn.textContent = autoPlay ? '暂停演示' : '自动演示'; });

  var dragging = false, px = 0, py = 0, rotX = 0.45, rotY = -0.65, dist = 3.2;
  wrap.addEventListener('pointerdown', function(e){ dragging = true; px = e.clientX; py = e.clientY; });
  window.addEventListener('pointerup', function(){ dragging = false; });
  window.addEventListener('pointermove', function(e){ if (!dragging) return; rotY += (e.clientX - px) * 0.008; rotX = Math.max(-1.4, Math.min(1.4, rotX + (e.clientY - py) * 0.008)); px = e.clientX; py = e.clientY; });
  wrap.addEventListener('wheel', function(e){ e.preventDefault(); dist = Math.max(1.8, Math.min(6.5, dist + e.deltaY * 0.002)); }, { passive: false });
  window.addEventListener('resize', function(){ camera.aspect = wrap.clientWidth / wrap.clientHeight; camera.updateProjectionMatrix(); renderer.setSize(wrap.clientWidth, wrap.clientHeight); });

  updateSection(0);
  function animate() {
    requestAnimationFrame(animate);
    if (autoPlay) {
      var v = parseFloat(slider.value) + 0.008 * autoDir;
      if (v > 1.42) { v = 1.42; autoDir = -1; }
      if (v < -1.42) { v = -1.42; autoDir = 1; }
      slider.value = v.toFixed(2); dVal.textContent = v.toFixed(2); updateSection(v);
    }
    root.rotation.y = rotY; root.rotation.x = rotX;
    camera.position.set(0, 0, dist); camera.lookAt(0, 0, 0);
    renderer.render(scene, camera);
  }
  animate();
})();
</script>
</body>
</html>"
            });

            list.Add(new SlideTemplateItem
            {
                Subject = "物理 · 电磁学",
                Title = "带电粒子磁场螺旋运动",
                Description = "调节磁感应强度 B 与倾角 θ，直观展示洛伦兹力下的三维螺旋轨迹",
                Html = @"<!doctype html>
<html lang=""zh-CN"">
<head>
<meta charset=""UTF-8"" />
<title>带电粒子磁场螺旋运动</title>
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body { width: 100%; height: 100%; overflow: hidden; background: radial-gradient(circle at 50% 20%, #172554, #090d1a 78%); color: #f8fafc; font-family: ""Microsoft YaHei"", system-ui, sans-serif; }
  #wrap { width: 100%; height: 100%; cursor: grab; }
  .hud { position: fixed; left: 14px; right: 14px; bottom: 14px; background: rgba(15, 23, 42, 0.8); backdrop-filter: blur(10px); border: 1px solid rgba(148, 163, 184, 0.25); border-radius: 12px; padding: 10px 14px; display: flex; flex-wrap: wrap; gap: 12px; align-items: center; font-size: 12px; }
  .ctrl { display: flex; align-items: center; gap: 6px; min-width: 140px; flex: 1; }
  input[type=range] { flex: 1; accent-color: #f472b6; }
  .pill { background: rgba(244,114,182,0.2); border: 1px solid rgba(244,114,182,0.45); color: #fbcfe8; padding: 3px 10px; border-radius: 999px; font-weight: 600; }
</style>
<script src=""local://three.min.js""></script>
</head>
<body>
<div id=""wrap""></div>
<div class=""hud"">
  <span class=""pill"" id=""infoPill"">回旋半径 R = 0.53</span>
  <div class=""ctrl"">磁场 B <input id=""bSl"" type=""range"" min=""0.5"" max=""3.0"" step=""0.1"" value=""1.2"" /><b id=""bVal"">1.2</b></div>
  <div class=""ctrl"">倾角 θ <input id=""aSl"" type=""range"" min=""15"" max=""85"" step=""1"" value=""55"" /><b id=""aVal"">55°</b></div>
  <button id=""pauseBtn"" style=""background:#db2777;color:#fff;border:none;padding:5px 12px;border-radius:8px;cursor:pointer;"">暂停</button>
</div>
<script>
(function(){
  var wrap = document.getElementById('wrap');
  var scene = new THREE.Scene();
  var camera = new THREE.PerspectiveCamera(45, wrap.clientWidth / wrap.clientHeight, 0.1, 100);
  var renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
  renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  wrap.appendChild(renderer.domElement);

  scene.add(new THREE.AmbientLight(0xffffff, 0.7));
  var light = new THREE.PointLight(0x38bdf8, 1.5, 20); light.position.set(4, 4, 4); scene.add(light);
  var root = new THREE.Group(); scene.add(root);

  for (var y = -1.2; y <= 1.2; y += 1.2) {
    for (var z = -1.2; z <= 1.2; z += 1.2) {
      var arrow = new THREE.ArrowHelper(new THREE.Vector3(1, 0, 0), new THREE.Vector3(-2.6, y, z), 5.2, 0x38bdf8, 0.25, 0.12);
      arrow.line.material.transparent = true; arrow.line.material.opacity = 0.28;
      arrow.cone.material.transparent = true; arrow.cone.material.opacity = 0.35;
      root.add(arrow);
    }
  }

  var helixLine = null;
  var particle = new THREE.Mesh(new THREE.SphereGeometry(0.11, 20, 20), new THREE.MeshPhongMaterial({ color: 0xf472b6, emissive: 0xbe185d }));
  root.add(particle);

  var B = 1.2, angleDeg = 55, t = 0, paused = false, v0 = 1.4;
  function rebuildHelix() {
    if (helixLine) { root.remove(helixLine); helixLine.geometry.dispose(); }
    var rad = angleDeg * Math.PI / 180, vx = v0 * Math.cos(rad), vPerp = v0 * Math.sin(rad), omega = B * 1.8, R = vPerp / omega;
    document.getElementById('infoPill').textContent = '回旋半径 R = ' + R.toFixed(2) + ' · 螺距 h = ' + (vx * 2 * Math.PI / omega).toFixed(2);
    var pts = [];
    for (var i = 0; i <= 320; i++) {
      var ti = i * 0.03, x = -2.4 + vx * ti;
      if (x > 2.5) break;
      pts.push(new THREE.Vector3(x, R * Math.cos(omega * ti), R * Math.sin(omega * ti)));
    }
    helixLine = new THREE.Line(new THREE.BufferGeometry().setFromPoints(pts), new THREE.LineBasicMaterial({ color: 0xf9a8d4 }));
    root.add(helixLine);
  }

  document.getElementById('bSl').addEventListener('input', function(e){ B = parseFloat(e.target.value); document.getElementById('bVal').textContent = B.toFixed(1); rebuildHelix(); });
  document.getElementById('aSl').addEventListener('input', function(e){ angleDeg = parseFloat(e.target.value); document.getElementById('aVal').textContent = angleDeg + '°'; rebuildHelix(); });
  document.getElementById('pauseBtn').addEventListener('click', function(e){ paused = !paused; e.target.textContent = paused ? '继续' : '暂停'; });

  var drag = false, px = 0, py = 0, rotX = 0.25, rotY = -0.35, dist = 6.2;
  wrap.addEventListener('pointerdown', function(e){ drag = true; px = e.clientX; py = e.clientY; });
  window.addEventListener('pointerup', function(){ drag = false; });
  window.addEventListener('pointermove', function(e){ if (!drag) return; rotY += (e.clientX - px) * 0.008; rotX = Math.max(-1.3, Math.min(1.3, rotX + (e.clientY - py) * 0.008)); px = e.clientX; py = e.clientY; });
  wrap.addEventListener('wheel', function(e){ e.preventDefault(); dist = Math.max(3.2, Math.min(10, dist + e.deltaY * 0.003)); }, { passive: false });
  window.addEventListener('resize', function(){ camera.aspect = wrap.clientWidth / wrap.clientHeight; camera.updateProjectionMatrix(); renderer.setSize(wrap.clientWidth, wrap.clientHeight); });

  rebuildHelix();
  function animate() {
    requestAnimationFrame(animate);
    if (!paused) {
      t += 0.025;
      var rad = angleDeg * Math.PI / 180, vx = v0 * Math.cos(rad), vPerp = v0 * Math.sin(rad), omega = B * 1.8, R = vPerp / omega;
      var x = -2.4 + vx * t; if (x > 2.5) { t = 0; x = -2.4; }
      particle.position.set(x, R * Math.cos(omega * t), R * Math.sin(omega * t));
    }
    root.rotation.x = rotX; root.rotation.y = rotY;
    camera.position.set(0, 0, dist); camera.lookAt(0, 0, 0);
    renderer.render(scene, camera);
  }
  animate();
})();
</script>
</body>
</html>"
            });

            list.Add(new SlideTemplateItem
            {
                Subject = "地理 · 天体与四季",
                Title = "黄赤交角与晨昏线",
                Description = "拖动节气滑块，观察 23.5° 黄赤交角下太阳直射点移动与极昼极夜",
                Html = @"<!doctype html>
<html lang=""zh-CN"">
<head>
<meta charset=""UTF-8"" />
<title>黄赤交角与晨昏线</title>
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body { width: 100%; height: 100%; overflow: hidden; background: radial-gradient(circle at 20% 50%, #1e1b4b, #020617 75%); color: #f8fafc; font-family: ""Microsoft YaHei"", system-ui, sans-serif; }
  #wrap { width: 100%; height: 100%; cursor: grab; }
  .hud { position: fixed; left: 14px; right: 14px; bottom: 14px; background: rgba(15, 23, 42, 0.8); backdrop-filter: blur(10px); border: 1px solid rgba(148, 163, 184, 0.25); border-radius: 12px; padding: 10px 16px; display: flex; flex-wrap: wrap; gap: 12px; align-items: center; font-size: 13px; }
  .tag { background: rgba(250, 204, 21, 0.2); border: 1px solid rgba(250, 204, 21, 0.5); color: #fde047; padding: 3px 10px; border-radius: 999px; font-weight: 600; }
  input[type=range] { flex: 1; min-width: 160px; accent-color: #facc15; }
</style>
<script src=""local://three.min.js""></script>
</head>
<body>
<div id=""wrap""></div>
<div class=""hud"">
  <span class=""tag"" id=""seasonTag"">夏至 · 直射北纬 23.5°</span>
  <span>节气进度</span>
  <input id=""daySl"" type=""range"" min=""0"" max=""360"" step=""1"" value=""90"" />
</div>
<script>
(function(){
  var wrap = document.getElementById('wrap');
  var scene = new THREE.Scene();
  var camera = new THREE.PerspectiveCamera(42, wrap.clientWidth / wrap.clientHeight, 0.1, 100);
  var renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
  renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  wrap.appendChild(renderer.domElement);

  var sunLight = new THREE.DirectionalLight(0xfffbeb, 1.8); sunLight.position.set(8, 0, 0); scene.add(sunLight);
  scene.add(new THREE.AmbientLight(0x1e293b, 0.35));

  var tiltGroup = new THREE.Group(); tiltGroup.rotation.z = -23.5 * Math.PI / 180; scene.add(tiltGroup);
  var earth = new THREE.Mesh(new THREE.SphereGeometry(1.15, 48, 36), new THREE.MeshPhongMaterial({ color: 0x2563eb, shininess: 18 }));
  tiltGroup.add(earth);
  var grid = new THREE.Mesh(new THREE.SphereGeometry(1.16, 24, 12), new THREE.MeshBasicMaterial({ color: 0x93c5fd, wireframe: true, transparent: true, opacity: 0.25 }));
  tiltGroup.add(grid);
  tiltGroup.add(new THREE.Mesh(new THREE.CylinderGeometry(0.015, 0.015, 3.0, 8), new THREE.MeshBasicMaterial({ color: 0xfef08a })));

  function addLatRing(latDeg, color) {
    var r = 1.17 * Math.cos(latDeg * Math.PI / 180), y = 1.17 * Math.sin(latDeg * Math.PI / 180), pts = [];
    for (var i = 0; i <= 64; i++) { var a = (i / 64) * Math.PI * 2; pts.push(new THREE.Vector3(r * Math.cos(a), y, r * Math.sin(a))); }
    tiltGroup.add(new THREE.Line(new THREE.BufferGeometry().setFromPoints(pts), new THREE.LineBasicMaterial({ color: color })));
  }
  addLatRing(0, 0xef4444); addLatRing(23.5, 0xfacc15); addLatRing(-23.5, 0xfacc15); addLatRing(66.5, 0x38bdf8); addLatRing(-66.5, 0x38bdf8);

  var daySl = document.getElementById('daySl'), seasonTag = document.getElementById('seasonTag');
  function updateSeason(deg) {
    var rad = deg * Math.PI / 180;
    sunLight.position.set(Math.cos(rad) * 8, 0, Math.sin(rad) * 8);
    var decl = 23.5 * Math.sin(rad);
    var name = '春分前后';
    if (deg >= 75 && deg <= 105) name = '夏至（北极极昼）';
    else if (deg >= 165 && deg <= 195) name = '秋分（昼夜平分）';
    else if (deg >= 255 && deg <= 285) name = '冬至（北极极夜）';
    else if (deg < 75 || deg > 345) name = '春分 → 夏至';
    else if (deg < 165) name = '夏至 → 秋分';
    else if (deg < 255) name = '秋分 → 冬至';
    else name = '冬至 → 春分';
    seasonTag.textContent = name + ' · 直射' + (decl >= 0 ? '北纬 ' + decl.toFixed(1) + '°' : '南纬 ' + Math.abs(decl).toFixed(1) + '°');
  }
  daySl.addEventListener('input', function(e){ updateSeason(parseFloat(e.target.value)); });
  updateSeason(90);

  var drag = false, px = 0, py = 0, rotX = 0.25, rotY = 0.5, dist = 4.2;
  wrap.addEventListener('pointerdown', function(e){ drag = true; px = e.clientX; py = e.clientY; });
  window.addEventListener('pointerup', function(){ drag = false; });
  window.addEventListener('pointermove', function(e){ if (!drag) return; rotY += (e.clientX - px) * 0.008; rotX = Math.max(-1.2, Math.min(1.2, rotX + (e.clientY - py) * 0.008)); px = e.clientX; py = e.clientY; });
  wrap.addEventListener('wheel', function(e){ e.preventDefault(); dist = Math.max(2.4, Math.min(7, dist + e.deltaY * 0.002)); }, { passive: false });
  window.addEventListener('resize', function(){ camera.aspect = wrap.clientWidth / wrap.clientHeight; camera.updateProjectionMatrix(); renderer.setSize(wrap.clientWidth, wrap.clientHeight); });

  function animate() {
    requestAnimationFrame(animate);
    earth.rotation.y += 0.006; grid.rotation.y += 0.006;
    camera.position.set(dist * Math.sin(rotY) * Math.cos(rotX), dist * Math.sin(rotX), dist * Math.cos(rotY) * Math.cos(rotX));
    camera.lookAt(0, 0, 0);
    renderer.render(scene, camera);
  }
  animate();
})();
</script>
</body>
</html>"
            });

            return list;
        }
    }
}
