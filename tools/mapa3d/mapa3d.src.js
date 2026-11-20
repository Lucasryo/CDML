// Mapa do corpo em 3D (protótipo do CDML). three.js (MIT) + modelo BodyParts3D reduzido (CC BY-SA 2.1 JP, asset à parte).
// Interface para a tela: window.mapa3d.selecionar(chave), .filtro(nome), .pronto (Promise).
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';

const COR = {
  pele: 0xEFD9C9, osso: 0xEFE6D6, coracao: 0xD8473F, pulmoes: 0xEE9C94, figado: 0x9E3F33, estomago: 0xE8906E,
  rins: 0xA83A34, intestinos: 0xE9A97E, pelve: 0xE4BE57, cerebro: 0xEDB7AE, carotidas: 0xCC3B30,
};
const ESTADO = { ok: 0x0AA0D2, achado: 0xC27A0E, alterado: 0xC21B0D, sem: 0xA6ABB1 };

function base64ParaBuffer(b64) {
  const bin = atob(b64); const u = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) u[i] = bin.charCodeAt(i);
  return u.buffer;
}

export function montar(caixa, { estados, aoEscolher, parado }) {
  const temGL = (() => { try { const c = document.createElement('canvas'); return !!(c.getContext('webgl2') || c.getContext('webgl')); } catch { return false; } })();
  if (!temGL) { caixa.classList.add('mapa3d--sem-gl'); return { pronto: Promise.resolve(false), selecionar() {}, filtro() {} }; }

  const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, matchMedia('(max-width: 767px)').matches ? 1.5 : 2));
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping; renderer.toneMappingExposure = 1.05;
  caixa.appendChild(renderer.domElement);
  const cena = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(28, 1, 0.01, 50); camera.position.set(0, 0, 3);
  cena.add(new THREE.HemisphereLight(0xffffff, 0xE9E1D8, 1.4));
  const sol = new THREE.DirectionalLight(0xffffff, 1.6); sol.position.set(1.5, 2.5, 3); cena.add(sol);
  const contra = new THREE.DirectionalLight(0xFFE9DC, 0.6); contra.position.set(-2, 1, -2); cena.add(contra);

  let sujo = 4; const sujar = () => { sujo = Math.max(sujo, 2); };
  const controles = new OrbitControls(camera, renderer.domElement); controles.addEventListener('change', sujar);
  controles.enableDamping = !parado; controles.dampingFactor = 0.08; controles.enablePan = false;
  controles.minDistance = 0.35; controles.maxDistance = 3.2; controles.rotateSpeed = 0.7;

  const orgaos = {}; const marcas = {}; let raiz;
  const tamanho = () => { sujar(); const w = caixa.clientWidth, h = caixa.clientHeight; renderer.setSize(w, h, false); camera.aspect = w / h; camera.updateProjectionMatrix(); };
  new ResizeObserver(tamanho).observe(caixa); tamanho();

  const pronto = new Promise((ok, falha) => {
    new GLTFLoader().parse(base64ParaBuffer(window.CORPO_BP3D_GLB_BASE64), '', (gltf) => {
      raiz = gltf.scene; cena.add(raiz);
      raiz.updateMatrixWorld(true);
      raiz.traverse((o) => {
        if (!o.isMesh) return;
        const k = o.name.split('__')[0];
        o.geometry.computeVertexNormals();
        if (k === 'pele') {
          o.material = new THREE.MeshStandardMaterial({ color: COR.pele, roughness: 0.55, transparent: true, opacity: 0.13, depthWrite: false, side: THREE.FrontSide });
          o.renderOrder = 10;
        } else if (k === 'osso') {
          o.material = new THREE.MeshStandardMaterial({ color: COR.osso, roughness: 0.8, transparent: true, opacity: 0.55, depthWrite: false });
          o.renderOrder = 1;
        } else {
          o.material = new THREE.MeshStandardMaterial({ color: COR[k] ?? 0xddd2c8, roughness: 0.38, metalness: 0, transparent: true, opacity: 1 });
          o.userData.base = k === 'pulmoes' ? 0.5 : 1; o.material.opacity = o.userData.base; if (k === 'pulmoes') { o.material.depthWrite = false; o.renderOrder = 3; }
          o.renderOrder = 2;
          (orgaos[k] ??= []).push(o);
        }
      });
      // centro do modelo na origem, altura 1
      const caixaM = new THREE.Box3().setFromObject(raiz); const t = caixaM.getSize(new THREE.Vector3()); const c = caixaM.getCenter(new THREE.Vector3());
      const esc = 1 / Math.max(t.x, t.y, t.z); raiz.scale.setScalar(esc); raiz.position.sub(c.multiplyScalar(esc)); raiz.updateMatrixWorld(true);
      // marcas: anel na cor do estado, sobre o órgão, sempre à vista
      for (const [k, partes] of Object.entries(orgaos)) {
        const b = new THREE.Box3(); partes.forEach((p) => b.expandByObject(p));
        const centro = b.getCenter(new THREE.Vector3());
        if (k === 'pulmoes') centro.x -= (b.max.x - b.min.x) * 0.28;
        const cor = ESTADO[estados[k] ?? 'sem'];
        const g = new THREE.Group(); g.position.copy(centro);
        const ponto = new THREE.Mesh(new THREE.CircleGeometry(0.0065, 32), new THREE.MeshBasicMaterial({ color: cor, depthTest: false, depthWrite: false, transparent: true }));
        const borda = new THREE.Mesh(new THREE.RingGeometry(0.0065, 0.0088, 32), new THREE.MeshBasicMaterial({ color: 0xffffff, depthTest: false, transparent: true }));
        const halo = new THREE.Mesh(new THREE.RingGeometry(0.0088, 0.015, 32), new THREE.MeshBasicMaterial({ color: cor, depthTest: false, transparent: true, opacity: 0.3 }));
        [halo, borda, ponto].forEach((m, i) => { m.renderOrder = 100 + i; g.add(m); });
        g.userData = { chave: k, halo, ponto }; cena.add(g); marcas[k] = g;
      }
      window.__dbg = { esc, t: t.toArray(), c: caixaM.getCenter(new THREE.Vector3()).toArray() };
      voar(VISTAS.corpo, true); sujar();
      window.__dbg.cam = camera.position.toArray(); window.__dbg.alvo = controles.target.toArray();
      ok(true);
    }, falha);
  });

  const VISTAS = {
    corpo: { alvo: [0, 0.01, 0], dist: 2.15 }, // QA de Design: o corpo inteiro cabe na caixa de 640 (os pés saíam)
    cardio: { alvo: [0, 0.25, 0], dist: 0.75 },
    abdome: { alvo: [0, 0.07, 0], dist: 0.8 },
    pele: { alvo: [0, 0.01, 0], dist: 2.15 },
  };
  let voo = null;
  function voar(v, ja) {
    const de = { alvo: controles.target.clone(), pos: camera.position.clone() };
    const dir = camera.position.clone().sub(controles.target); if (dir.lengthSq() < 1e-6) dir.set(0, 0, 1); dir.normalize();
    const alvo = new THREE.Vector3(...v.alvo); const pos = alvo.clone().add(dir.multiplyScalar(v.dist));
    if (ja || parado) { controles.target.copy(alvo); camera.position.copy(pos); controles.update(); return; }
    voo = { de, alvo, pos, t0: performance.now(), dur: 800 };
  }
  let escolhido = null;
  function selecionar(k) {
    escolhido = k; sujar();
    for (const [kk, partes] of Object.entries(orgaos)) partes.forEach((p) => {
      const sel = kk === k; p.material.opacity = (p.userData.base ?? 1) * (k && !sel ? 0.6 : 1); p.material.depthWrite = kk !== 'pulmoes' && (!k || sel);
      p.material.emissive = new THREE.Color(sel ? 0x3a1410 : 0x000000);
    });
  }
  function filtro(f) {
    const vis = (k) => f === 'corpo' ? k !== 'pele' : f === 'pele' ? k === 'pele' : (estados.__regiao?.[k] === f);
    for (const [k, g] of Object.entries(marcas)) g.visible = vis(k);
    raiz?.traverse((o) => { if (o.isMesh && o.name.startsWith('pele')) o.material.opacity = f === 'pele' ? 0.55 : 0.16; });
    voar(VISTAS[f] ?? VISTAS.corpo); sujar();
  }
  // clique: órgão ou marca
  const ray = new THREE.Raycaster(); const p = new THREE.Vector2(); let baixo = null;
  renderer.domElement.addEventListener('pointerdown', (e) => { baixo = [e.clientX, e.clientY]; });
  renderer.domElement.addEventListener('pointerup', (e) => {
    if (!baixo || Math.hypot(e.clientX - baixo[0], e.clientY - baixo[1]) > 6) return;
    const r = renderer.domElement.getBoundingClientRect(); p.set(((e.clientX - r.left) / r.width) * 2 - 1, -((e.clientY - r.top) / r.height) * 2 + 1);
    ray.setFromCamera(p, camera);
    const alvos = [...Object.values(marcas).filter((g) => g.visible).flatMap((g) => g.children), ...Object.values(orgaos).flat()];
    const hit = ray.intersectObjects(alvos, false)[0];
    if (!hit) return;
    let o = hit.object; while (o && !o.userData?.chave && o.parent) o = o.parent;
    const k = o?.userData?.chave ?? hit.object.name.split('__')[0];
    if (k) aoEscolher(k);
  });
  // laço de desenho (para quando nada muda: economiza bateria)
  let quadros = 0, t0 = performance.now(); window.__mapa3dFps = 0;
  (function laco(t) {
    if (voo) { sujo = 2;
      const k = Math.min(1, (t - voo.t0) / voo.dur), e = 1 - Math.pow(1 - k, 3);
      controles.target.lerpVectors(voo.de.alvo, voo.alvo, e); camera.position.lerpVectors(voo.de.pos, voo.pos, e);
      if (k >= 1) voo = null;
    }
    if (controles.update()) sujo = 2;
    if (!sujo) { requestAnimationFrame(laco); return; } sujo--;
    const perto = camera.position.distanceTo(controles.target) / 1.9;
    for (const [kk, g] of Object.entries(marcas)) { g.quaternion.copy(camera.quaternion); g.scale.setScalar(perto * (kk === escolhido ? 1.35 : 1)); }
    renderer.render(cena, camera);
    quadros++; if (t - t0 > 1000) { window.__mapa3dFps = Math.round(quadros * 1000 / (t - t0)); quadros = 0; t0 = t; }
    requestAnimationFrame(laco);
  })(performance.now());

  function girar(graus) { if (voo) { controles.target.copy(voo.alvo); camera.position.copy(voo.pos); voo = null; } const a = THREE.MathUtils.degToRad(graus); const d = camera.position.clone().sub(controles.target); d.applyAxisAngle(new THREE.Vector3(0, 1, 0), a); camera.position.copy(controles.target.clone().add(d)); controles.update(); sujar(); }
  function mudarEstado(k, e) { const g = marcas[k]; if (!g) return; const c = ESTADO[e] ?? ESTADO.sem; g.userData.ponto.material.color.setHex(c); g.userData.halo.material.color.setHex(c); sujar(); }
  function acender(chaves) { escolhido = null; for (const [kk, partes] of Object.entries(orgaos)) partes.forEach((p) => { const on = !chaves || chaves.includes(kk); p.material.opacity = (p.userData.base ?? 1) * (on ? 1 : 0.35); p.material.emissive = new THREE.Color(chaves && on ? 0x3a1410 : 0x000000); }); sujar(); }
  return { pronto, selecionar, filtro, girar, mudarEstado, acender };
}
window.mapa3dMontar = montar;
