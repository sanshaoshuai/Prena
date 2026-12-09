export interface SlideTemplate {
  id: string;
  subject: string;
  title: string;
  description: string;
  html: string;
}

export const BUILTIN_TEMPLATES: SlideTemplate[] = [
  {
    id: "math-cube-section",
    subject: "数学 · 立体几何",
    title: "正方体动态截面",
    description: "拖动滑块沿体对角线移动平面，实时观察三角形 → 六边形 → 三角形的截面变化",
    html: `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<title>正方体动态截面</title>
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body { width: 100%; height: 100%; overflow: hidden; background: radial-gradient(circle at 30% 20%, #1e293b, #0b1120 75%); color: #f8fafc; font-family: "Microsoft YaHei", system-ui, sans-serif; }
  #canvas-wrap { width: 100%; height: 100%; cursor: grab; }
  #canvas-wrap:active { cursor: grabbing; }
  .hud {
    position: fixed; left: 14px; bottom: 14px; right: 14px;
    background: rgba(15, 23, 42, 0.78); backdrop-filter: blur(10px);
    border: 1px solid rgba(148, 163, 184, 0.25); border-radius: 12px;
    padding: 12px 16px; display: flex; flex-wrap: wrap; align-items: center; gap: 14px;
  }
  .badge { background: rgba(56, 189, 248, 0.2); border: 1px solid rgba(56, 189, 248, 0.5); color: #7dd3fc; padding: 3px 10px; border-radius: 999px; font-size: 13px; font-weight: 600; }
  .ctrl { flex: 1; min-width: 180px; display: flex; align-items: center; gap: 10px; font-size: 13px; }
  input[type=range] { flex: 1; accent-color: #38bdf8; cursor: pointer; }
  .hint { position: fixed; top: 12px; left: 14px; font-size: 12px; color: #94a3b8; background: rgba(15,23,42,0.6); padding: 4px 10px; border-radius: 999px; }
</style>
<script src="local://three.min.js"></script>
</head>
<body>
<div class="hint">左键拖拽旋转 · 滚轮缩放 · 平面方程 x + y + z = d</div>
<div id="canvas-wrap"></div>
<div class="hud">
  <span class="badge" id="shapeLabel">正六边形 (6 边形)</span>
  <div class="ctrl">
    <span>截面位置 d = <b id="dVal">0.00</b></span>
    <input id="dSlider" type="range" min="-1.45" max="1.45" step="0.01" value="0" />
  </div>
  <button id="autoBtn" style="background:#0284c7;color:#fff;border:none;padding:6px 12px;border-radius:8px;cursor:pointer;font-size:13px;">自动演示</button>
</div>
<script>
(function(){
  const wrap = document.getElementById('canvas-wrap');
  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(42, wrap.clientWidth / wrap.clientHeight, 0.1, 100);
  camera.position.set(2.8, 2.2, 3.0);
  camera.lookAt(0, 0, 0);

  const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
  renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  wrap.appendChild(renderer.domElement);

  scene.add(new THREE.AmbientLight(0xffffff, 0.75));
  const dirLight = new THREE.DirectionalLight(0x93c5fd, 0.9);
  dirLight.position.set(4, 6, 5);
  scene.add(dirLight);

  const root = new THREE.Group();
  scene.add(root);

  // Cube [-0.5, 0.5]^3
  const boxGeo = new THREE.BoxGeometry(1, 1, 1);
  const boxMat = new THREE.MeshPhongMaterial({ color: 0x38bdf8, transparent: true, opacity: 0.14, depthWrite: false, side: THREE.DoubleSide });
  root.add(new THREE.Mesh(boxGeo, boxMat));

  const edges = new THREE.EdgesGeometry(boxGeo);
  root.add(new THREE.LineSegments(edges, new THREE.LineBasicMaterial({ color: 0x7dd3fc })));

  // 12 edges of unit cube [-0.5, 0.5]^3
  const verts = [
    [-0.5,-0.5,-0.5],[0.5,-0.5,-0.5],[0.5,0.5,-0.5],[-0.5,0.5,-0.5],
    [-0.5,-0.5,0.5],[0.5,-0.5,0.5],[0.5,0.5,0.5],[-0.5,0.5,0.5]
  ].map(v => new THREE.Vector3(v[0], v[1], v[2]));
  const edgePairs = [[0,1],[1,2],[2,3],[3,0],[4,5],[5,6],[6,7],[7,4],[0,4],[1,5],[2,6],[3,7]];

  // Vertex spheres
  const vGeo = new THREE.SphereGeometry(0.028, 12, 12);
  const vMat = new THREE.MeshBasicMaterial({ color: 0xe2e8f0 });
  verts.forEach(v => { const m = new THREE.Mesh(vGeo, vMat); m.position.copy(v); root.add(m); });

  let sectionMesh = null;
  let sectionOutline = null;
  const normal = new THREE.Vector3(1, 1, 1).normalize();
  const uAxis = new THREE.Vector3(1, -1, 0).normalize();
  const vAxis = new THREE.Vector3().crossVectors(normal, uAxis).normalize();

  function updateSection(d) {
    if (sectionMesh) { root.remove(sectionMesh); sectionMesh.geometry.dispose(); }
    if (sectionOutline) { root.remove(sectionOutline); sectionOutline.geometry.dispose(); }

    // Plane x + y + z = d
    const pts = [];
    for (const [a, b] of edgePairs) {
      const va = verts[a], vb = verts[b];
      const fa = va.x + va.y + va.z - d;
      const fb = vb.x + vb.y + vb.z - d;
      if (Math.abs(fa) < 1e-6) pts.push(va.clone());
      else if (fa * fb < 0) {
        const t = fa / (fa - fb);
        pts.push(new THREE.Vector3().lerpVectors(va, vb, t));
      }
    }
    // Deduplicate
    const uniq = [];
    for (const p of pts) {
      if (!uniq.some(q => q.distanceTo(p) < 1e-4)) uniq.push(p);
    }

    const label = document.getElementById('shapeLabel');
    if (uniq.length < 3) {
      label.textContent = '无截面';
      return;
    }

    const center = uniq.reduce((acc, p) => acc.add(p), new THREE.Vector3()).divideScalar(uniq.length);
    uniq.sort((a, b) => {
      const da = a.clone().sub(center), db = b.clone().sub(center);
      return Math.atan2(da.dot(vAxis), da.dot(uAxis)) - Math.atan2(db.dot(vAxis), db.dot(uAxis));
    });

    const positions = [];
    for (let i = 1; i < uniq.length - 1; i++) {
      positions.push(
        uniq[0].x, uniq[0].y, uniq[0].z,
        uniq[i].x, uniq[i].y, uniq[i].z,
        uniq[i+1].x, uniq[i+1].y, uniq[i+1].z
      );
    }
    const geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
    geo.computeVertexNormals();
    const mat = new THREE.MeshPhongMaterial({
      color: uniq.length === 6 ? 0xf59e0b : 0x34d399,
      emissive: uniq.length === 6 ? 0x78350f : 0x065f46,
      transparent: true, opacity: 0.78, side: THREE.DoubleSide
    });
    sectionMesh = new THREE.Mesh(geo, mat);
    root.add(sectionMesh);

    const loopPts = uniq.concat([uniq[0]]);
    const lineGeo = new THREE.BufferGeometry().setFromPoints(loopPts);
    sectionOutline = new THREE.Line(lineGeo, new THREE.LineBasicMaterial({ color: 0xffffff }));
    root.add(sectionOutline);

    const names = { 3: '正三角形 (3 边形)', 4: '四边形 (4 边形)', 5: '五边形 (5 边形)', 6: Math.abs(d) < 0.05 ? '正六边形 (6 边形)' : '六边形 (6 边形)' };
    label.textContent = names[uniq.length] || (uniq.length + ' 边形');
  }

  const slider = document.getElementById('dSlider');
  const dVal = document.getElementById('dVal');
  const autoBtn = document.getElementById('autoBtn');
  let autoPlay = false, autoDir = 1;

  slider.addEventListener('input', () => {
    autoPlay = false;
    autoBtn.textContent = '自动演示';
    const v = parseFloat(slider.value);
    dVal.textContent = v.toFixed(2);
    updateSection(v);
  });
  autoBtn.addEventListener('click', () => {
    autoPlay = !autoPlay;
    autoBtn.textContent = autoPlay ? '暂停演示' : '自动演示';
  });

  // Simple orbit controls
  let dragging = false, px = 0, py = 0, rotX = 0.45, rotY = -0.65, dist = 3.2;
  wrap.addEventListener('pointerdown', e => { dragging = true; px = e.clientX; py = e.clientY; });
  window.addEventListener('pointerup', () => dragging = false);
  window.addEventListener('pointermove', e => {
    if (!dragging) return;
    rotY += (e.clientX - px) * 0.008;
    rotX = Math.max(-1.4, Math.min(1.4, rotX + (e.clientY - py) * 0.008));
    px = e.clientX; py = e.clientY;
  });
  wrap.addEventListener('wheel', e => {
    e.preventDefault();
    dist = Math.max(1.8, Math.min(6.5, dist + e.deltaY * 0.002));
  }, { passive: false });

  window.addEventListener('resize', () => {
    camera.aspect = wrap.clientWidth / wrap.clientHeight;
    camera.updateProjectionMatrix();
    renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  });

  updateSection(0);
  function animate() {
    requestAnimationFrame(animate);
    if (autoPlay) {
      let v = parseFloat(slider.value) + 0.008 * autoDir;
      if (v > 1.42) { v = 1.42; autoDir = -1; }
      if (v < -1.42) { v = -1.42; autoDir = 1; }
      slider.value = v.toFixed(2);
      dVal.textContent = v.toFixed(2);
      updateSection(v);
    }
    root.rotation.y = rotY;
    root.rotation.x = rotX;
    camera.position.set(0, 0, dist);
    camera.lookAt(0, 0, 0);
    renderer.render(scene, camera);
  }
  animate();
})();
</script>
</body>
</html>`
  },
  {
    id: "physics-lorentz-helix",
    subject: "物理 · 电磁学",
    title: "带电粒子磁场螺旋运动",
    description: "调节磁感应强度 B、初速度 v 与倾角 θ，直观展示洛伦兹力下的三维螺旋轨迹",
    html: `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<title>带电粒子磁场螺旋运动</title>
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body { width: 100%; height: 100%; overflow: hidden; background: radial-gradient(circle at 50% 20%, #172554, #090d1a 78%); color: #f8fafc; font-family: "Microsoft YaHei", system-ui, sans-serif; }
  #wrap { width: 100%; height: 100%; cursor: grab; }
  .hud {
    position: fixed; left: 14px; right: 14px; bottom: 14px;
    background: rgba(15, 23, 42, 0.8); backdrop-filter: blur(10px);
    border: 1px solid rgba(148, 163, 184, 0.25); border-radius: 12px;
    padding: 10px 14px; display: flex; flex-wrap: wrap; gap: 12px; align-items: center; font-size: 12px;
  }
  .ctrl { display: flex; align-items: center; gap: 6px; min-width: 150px; flex: 1; }
  input[type=range] { flex: 1; accent-color: #f472b6; }
  .pill { background: rgba(244,114,182,0.2); border: 1px solid rgba(244,114,182,0.45); color: #fbcfe8; padding: 3px 10px; border-radius: 999px; font-weight: 600; }
</style>
<script src="local://three.min.js"></script>
</head>
<body>
<div id="wrap"></div>
<div class="hud">
  <span class="pill" id="infoPill">回旋半径 R = 0.85</span>
  <div class="ctrl">磁场 B <input id="bSl" type="range" min="0.5" max="3.0" step="0.1" value="1.2" /><b id="bVal">1.2</b></div>
  <div class="ctrl">倾角 θ <input id="aSl" type="range" min="15" max="85" step="1" value="55" /><b id="aVal">55°</b></div>
  <button id="pauseBtn" style="background:#db2777;color:#fff;border:none;padding:5px 12px;border-radius:8px;cursor:pointer;">暂停</button>
</div>
<script>
(function(){
  const wrap = document.getElementById('wrap');
  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(45, wrap.clientWidth / wrap.clientHeight, 0.1, 100);
  const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
  renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  wrap.appendChild(renderer.domElement);

  scene.add(new THREE.AmbientLight(0xffffff, 0.7));
  const light = new THREE.PointLight(0x38bdf8, 1.5, 20);
  light.position.set(4, 4, 4);
  scene.add(light);

  const root = new THREE.Group();
  scene.add(root);

  // Uniform B field arrows along X axis
  for (let y = -1.2; y <= 1.2; y += 1.2) {
    for (let z = -1.2; z <= 1.2; z += 1.2) {
      const arrow = new THREE.ArrowHelper(new THREE.Vector3(1, 0, 0), new THREE.Vector3(-2.6, y, z), 5.2, 0x38bdf8, 0.25, 0.12);
      arrow.line.material.transparent = true;
      arrow.line.material.opacity = 0.28;
      arrow.cone.material.transparent = true;
      arrow.cone.material.opacity = 0.35;
      root.add(arrow);
    }
  }

  let helixLine = null;
  const particle = new THREE.Mesh(
    new THREE.SphereGeometry(0.11, 20, 20),
    new THREE.MeshPhongMaterial({ color: 0xf472b6, emissive: 0xbe185d })
  );
  root.add(particle);

  let B = 1.2, angleDeg = 55, t = 0, paused = false;
  const v0 = 1.4;

  function rebuildHelix() {
    if (helixLine) { root.remove(helixLine); helixLine.geometry.dispose(); }
    const rad = angleDeg * Math.PI / 180;
    const vx = v0 * Math.cos(rad);
    const vPerp = v0 * Math.sin(rad);
    const omega = B * 1.8;
    const R = vPerp / omega;
    document.getElementById('infoPill').textContent = '回旋半径 R = ' + R.toFixed(2) + ' · 螺距 h = ' + (vx * 2 * Math.PI / omega).toFixed(2);

    const pts = [];
    for (let i = 0; i <= 320; i++) {
      const ti = i * 0.03;
      const x = -2.4 + vx * ti;
      if (x > 2.5) break;
      pts.push(new THREE.Vector3(x, R * Math.cos(omega * ti), R * Math.sin(omega * ti)));
    }
    const geo = new THREE.BufferGeometry().setFromPoints(pts);
    helixLine = new THREE.Line(geo, new THREE.LineBasicMaterial({ color: 0xf9a8d4 }));
    root.add(helixLine);
  }

  document.getElementById('bSl').addEventListener('input', e => { B = parseFloat(e.target.value); document.getElementById('bVal').textContent = B.toFixed(1); rebuildHelix(); });
  document.getElementById('aSl').addEventListener('input', e => { angleDeg = parseFloat(e.target.value); document.getElementById('aVal').textContent = angleDeg + '°'; rebuildHelix(); });
  document.getElementById('pauseBtn').addEventListener('click', e => { paused = !paused; e.target.textContent = paused ? '继续' : '暂停'; });

  let drag = false, px = 0, py = 0, rotX = 0.25, rotY = -0.35, dist = 6.2;
  wrap.addEventListener('pointerdown', e => { drag = true; px = e.clientX; py = e.clientY; });
  window.addEventListener('pointerup', () => drag = false);
  window.addEventListener('pointermove', e => {
    if (!drag) return;
    rotY += (e.clientX - px) * 0.008;
    rotX = Math.max(-1.3, Math.min(1.3, rotX + (e.clientY - py) * 0.008));
    px = e.clientX; py = e.clientY;
  });
  wrap.addEventListener('wheel', e => { e.preventDefault(); dist = Math.max(3.2, Math.min(10, dist + e.deltaY * 0.003)); }, { passive: false });
  window.addEventListener('resize', () => {
    camera.aspect = wrap.clientWidth / wrap.clientHeight;
    camera.updateProjectionMatrix();
    renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  });

  rebuildHelix();
  function animate() {
    requestAnimationFrame(animate);
    if (!paused) {
      t += 0.025;
      const rad = angleDeg * Math.PI / 180;
      const vx = v0 * Math.cos(rad);
      const vPerp = v0 * Math.sin(rad);
      const omega = B * 1.8;
      const R = vPerp / omega;
      let x = -2.4 + vx * t;
      if (x > 2.5) { t = 0; x = -2.4; }
      particle.position.set(x, R * Math.cos(omega * t), R * Math.sin(omega * t));
    }
    root.rotation.x = rotX;
    root.rotation.y = rotY;
    camera.position.set(0, 0, dist);
    camera.lookAt(0, 0, 0);
    renderer.render(scene, camera);
  }
  animate();
})();
</script>
</body>
</html>`
  },
  {
    id: "geo-earth-seasons",
    subject: "地理 · 天体与四季",
    title: "黄赤交角与晨昏线",
    description: "拖动节气滑块，观察 23.5° 黄赤交角下太阳直射点移动与南北极极昼极夜",
    html: `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<title>黄赤交角与晨昏线</title>
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body { width: 100%; height: 100%; overflow: hidden; background: radial-gradient(circle at 20% 50%, #1e1b4b, #020617 75%); color: #f8fafc; font-family: "Microsoft YaHei", system-ui, sans-serif; }
  #wrap { width: 100%; height: 100%; cursor: grab; }
  .hud {
    position: fixed; left: 14px; right: 14px; bottom: 14px;
    background: rgba(15, 23, 42, 0.8); backdrop-filter: blur(10px);
    border: 1px solid rgba(148, 163, 184, 0.25); border-radius: 12px;
    padding: 10px 16px; display: flex; flex-wrap: wrap; gap: 12px; align-items: center; font-size: 13px;
  }
  .tag { background: rgba(250, 204, 21, 0.2); border: 1px solid rgba(250, 204, 21, 0.5); color: #fde047; padding: 3px 10px; border-radius: 999px; font-weight: 600; }
  input[type=range] { flex: 1; min-width: 180px; accent-color: #facc15; }
</style>
<script src="local://three.min.js"></script>
</head>
<body>
<div id="wrap"></div>
<div class="hud">
  <span class="tag" id="seasonTag">夏至 · 直射北纬 23.5°</span>
  <span>节气进度</span>
  <input id="daySl" type="range" min="0" max="360" step="1" value="90" />
</div>
<script>
(function(){
  const wrap = document.getElementById('wrap');
  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(42, wrap.clientWidth / wrap.clientHeight, 0.1, 100);
  const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
  renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  wrap.appendChild(renderer.domElement);

  const sunLight = new THREE.DirectionalLight(0xfffbeb, 1.8);
  sunLight.position.set(8, 0, 0);
  scene.add(sunLight);
  scene.add(new THREE.AmbientLight(0x1e293b, 0.35));

  const pivot = new THREE.Group();
  scene.add(pivot);

  const tiltGroup = new THREE.Group();
  tiltGroup.rotation.z = -23.5 * Math.PI / 180;
  pivot.add(tiltGroup);

  // Earth sphere
  const earth = new THREE.Mesh(
    new THREE.SphereGeometry(1.15, 48, 36),
    new THREE.MeshPhongMaterial({ color: 0x2563eb, shininess: 18 })
  );
  tiltGroup.add(earth);

  // Wireframe latitude/longitude grid
  const grid = new THREE.Mesh(
    new THREE.SphereGeometry(1.16, 24, 12),
    new THREE.MeshBasicMaterial({ color: 0x93c5fd, wireframe: true, transparent: true, opacity: 0.25 })
  );
  tiltGroup.add(grid);

  // Axis rod
  const axisGeo = new THREE.CylinderGeometry(0.015, 0.015, 3.0, 8);
  tiltGroup.add(new THREE.Mesh(axisGeo, new THREE.MeshBasicMaterial({ color: 0xfef08a })));

  // Equator & Tropics rings
  function addLatRing(latDeg, color) {
    const r = 1.17 * Math.cos(latDeg * Math.PI / 180);
    const y = 1.17 * Math.sin(latDeg * Math.PI / 180);
    const pts = [];
    for (let i = 0; i <= 64; i++) {
      const a = (i / 64) * Math.PI * 2;
      pts.push(new THREE.Vector3(r * Math.cos(a), y, r * Math.sin(a)));
    }
    tiltGroup.add(new THREE.Line(new THREE.BufferGeometry().setFromPoints(pts), new THREE.LineBasicMaterial({ color })));
  }
  addLatRing(0, 0xef4444);
  addLatRing(23.5, 0xfacc15);
  addLatRing(-23.5, 0xfacc15);
  addLatRing(66.5, 0x38bdf8);
  addLatRing(-66.5, 0x38bdf8);

  const daySl = document.getElementById('daySl');
  const seasonTag = document.getElementById('seasonTag');

  function updateSeason(deg) {
    const rad = deg * Math.PI / 180;
    sunLight.position.set(Math.cos(rad) * 8, 0, Math.sin(rad) * 8);
    // Approximate solar declination
    const decl = 23.5 * Math.sin(rad);
    let name = '春分前后';
    if (deg >= 75 && deg <= 105) name = '夏至（北极极昼）';
    else if (deg >= 165 && deg <= 195) name = '秋分（全球昼夜平分）';
    else if (deg >= 255 && deg <= 285) name = '冬至（北极极夜）';
    else if (deg < 75 || deg > 345) name = '春分 → 夏至';
    else if (deg < 165) name = '夏至 → 秋分';
    else if (deg < 255) name = '秋分 → 冬至';
    else name = '冬至 → 春分';
    const ns = decl >= 0 ? '北纬 ' + decl.toFixed(1) + '°' : '南纬 ' + Math.abs(decl).toFixed(1) + '°';
    seasonTag.textContent = name + ' · 直射' + ns;
  }

  daySl.addEventListener('input', e => updateSeason(parseFloat(e.target.value)));
  updateSeason(90);

  let drag = false, px = 0, py = 0, rotX = 0.25, rotY = 0.5, dist = 4.2;
  wrap.addEventListener('pointerdown', e => { drag = true; px = e.clientX; py = e.clientY; });
  window.addEventListener('pointerup', () => drag = false);
  window.addEventListener('pointermove', e => {
    if (!drag) return;
    rotY += (e.clientX - px) * 0.008;
    rotX = Math.max(-1.2, Math.min(1.2, rotX + (e.clientY - py) * 0.008));
    px = e.clientX; py = e.clientY;
  });
  wrap.addEventListener('wheel', e => { e.preventDefault(); dist = Math.max(2.4, Math.min(7, dist + e.deltaY * 0.002)); }, { passive: false });
  window.addEventListener('resize', () => {
    camera.aspect = wrap.clientWidth / wrap.clientHeight;
    camera.updateProjectionMatrix();
    renderer.setSize(wrap.clientWidth, wrap.clientHeight);
  });

  function animate() {
    requestAnimationFrame(animate);
    earth.rotation.y += 0.006;
    grid.rotation.y += 0.006;
    camera.position.set(dist * Math.sin(rotY) * Math.cos(rotX), dist * Math.sin(rotX), dist * Math.cos(rotY) * Math.cos(rotX));
    camera.lookAt(0, 0, 0);
    renderer.render(scene, camera);
  }
  animate();
})();
</script>
</body>
</html>`
  }
];
