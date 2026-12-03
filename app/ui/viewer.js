// The live 3D view: the engine's scene file (one GLB: the game's ped wearing the piece) in the side panel. Drag to turn,
// scroll to zoom, right-drag to move. The engine's file is Y up, the ped faces +Z, units are metres, floor near y = -1.
// An animated scene holds one clip per animation name; play, pause, seek and speed drive its AnimationMixer.
import * as THREE from 'three';
import { OrbitControls } from './vendor/three/addons/controls/OrbitControls.js';
import { GLTFLoader } from './vendor/three/addons/loaders/GLTFLoader.js';
import { startEdit } from './shapetool.js';

let view = null;   // { url, box, renderer, scene, camera, controls, resize, size, timer, mixer, actions, action, paused, tick }

// puts the canvas in box and follows that box's size
function moveTo(box) {
  view.box = box; box.replaceChildren(view.renderer.domElement);
  view.resize.disconnect(); view.resize.observe(box); view.size();
}

function studio() {
  const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
  renderer.setPixelRatio(devicePixelRatio);
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.domElement.style.width = '100%'; renderer.domElement.style.height = '100%';
  const scene = new THREE.Scene();
  scene.add(new THREE.HemisphereLight(0xffffff, 0x3a3c44, 2.2));
  const key = new THREE.DirectionalLight(0xffffff, 1.6); key.position.set(1.5, 2.5, 3); scene.add(key);
  const rim = new THREE.DirectionalLight(0xffffff, 0.6); rim.position.set(-2, 1.5, -2.5); scene.add(rim);
  const camera = new THREE.PerspectiveCamera(28, 1, 0.02, 50);
  const controls = new OrbitControls(camera, renderer.domElement);
  controls.enableDamping = true;
  return { renderer, scene, camera, controls };
}

function release(root) {
  root.traverse(o => {
    if (o.geometry) o.geometry.dispose();
    for (const m of [].concat(o.material || [])) { for (const k in m) if (m[k] && m[k].isTexture) m[k].dispose(); m.dispose(); }
  });
}

function open(box) {
  const { renderer, scene, camera, controls } = studio();
  let model = null, follower = null, alive = true, copying = false;
  const size = () => { const w = box.clientWidth || 1, h = box.clientHeight || 1; renderer.setSize(w, h, false); camera.aspect = w / h; camera.updateProjectionMatrix(); };
  const resize = new ResizeObserver(size);
  box.replaceChildren(renderer.domElement); resize.observe(box); size();
  renderer.setAnimationLoop(() => { controls.update(); renderer.render(scene, camera); });
  const me = {
    camera, controls,
    copy(from) { copying = true; camera.position.copy(from.camera.position); controls.target.copy(from.controls.target); controls.update(); copying = false; },
    follow(other) { follower = other; if (model) other.copy(me); },
    async show(url) {
      const gltf = await new GLTFLoader().loadAsync(url).catch(() => null);
      if (!gltf || !alive) return false;
      const first = !model;
      if (model) { scene.remove(model); release(model); }
      model = gltf.scene; scene.add(model);
      if (first && follower && follower.shown()) me.copy(follower); else if (first) fit(camera, controls, model);
      return true;
    },
    shown: () => !!model,
    stop() { alive = false; resize.disconnect(); renderer.setAnimationLoop(null); controls.dispose(); release(scene); renderer.dispose(); renderer.domElement.remove(); },
  };
  controls.addEventListener('change', () => { if (!copying && model && follower && follower.shown()) follower.copy(me); });
  return me;
}

function dispose() {
  if (!view) return;
  view.resize.disconnect();
  view.renderer.setAnimationLoop(null);
  view.controls.dispose();
  if (view.mixer) { view.mixer.stopAllAction(); view.mixer.uncacheRoot(view.mixer.getRoot()); }
  release(view.scene);
  view.renderer.dispose();
  view.renderer.domElement.remove();
  view = null;
}

function fit(camera, controls, root) {
  const box = new THREE.Box3().setFromObject(root), size = box.getSize(new THREE.Vector3()), mid = box.getCenter(new THREE.Vector3());
  const dist = (size.y / 2) / Math.tan(THREE.MathUtils.degToRad(camera.fov / 2)) * 1.15;
  controls.target.copy(mid);
  camera.position.set(mid.x, mid.y + size.y * 0.04, mid.z + dist);
  controls.minDistance = dist * 0.25; controls.maxDistance = dist * 2.5;
  controls.update();
}

// shows url in box once it has loaded (what the box shows stays until then); still() says whether this view is still
// wanted; keep: true keeps the camera where the user turned it (the same piece, now moving)
async function show(box, url, still = () => true, { keep = false } = {}) {
  if (view && view.url === url) { moveTo(box); return true; }
  const gltf = await new GLTFLoader().loadAsync(url).catch(() => null);
  if (!gltf || !still() || !box.isConnected) return false;
  const was = keep && view ? { pos: view.camera.position.clone(), target: view.controls.target.clone() } : null;
  const tick = view && view.tick;
  dispose();
  const { renderer, scene, camera, controls } = studio();
  scene.add(gltf.scene);
  fit(camera, controls, gltf.scene);
  if (was) { camera.position.copy(was.pos); controls.target.copy(was.target); controls.update(); }
  const size = () => { if (!view) return; const b = view.box, w = b.clientWidth || 1, h = b.clientHeight || 1; renderer.setSize(w, h, false); camera.aspect = w / h; camera.updateProjectionMatrix(); };
  const resize = new ResizeObserver(size);
  const mixer = gltf.animations.length ? new THREE.AnimationMixer(gltf.scene) : null;
  const actions = mixer ? Object.fromEntries(gltf.animations.map(c => [c.name, mixer.clipAction(c)])) : {};
  const timer = new THREE.Timer();
  view = { url, box, renderer, scene, camera, controls, resize, size, timer, mixer, actions, action: null, paused: false, tick };
  moveTo(box);
  renderer.setAnimationLoop(ts => {
    timer.update(ts);
    const v = view;
    if (v.mixer && v.action && !v.paused) v.mixer.update(timer.getDelta());
    controls.update();
    if (v.beforeRender) v.beforeRender();
    renderer.render(scene, camera);
    if (v.tick && v.action) v.tick(v.action.time, v.action.getClip().duration);
  });
  return true;
}

// starts the named animation from its first frame (one already playing goes on); false when the file has no such animation
function play(name) {
  if (!view || !view.actions[name]) return false;
  if (view.action === view.actions[name]) return true;
  if (view.action && view.action !== view.actions[name]) view.action.stop();
  view.action = view.actions[name];
  view.action.reset().play();
  view.mixer.update(0);
  return true;
}
function pause(on) { if (view) view.paused = on; }
// f: 0 to 1 of the clip
function seek(f) { if (!view || !view.action) return; view.action.time = f * view.action.getClip().duration; view.mixer.update(0); }
function speed(x) { if (view && view.mixer) view.mixer.timeScale = x; }
// fn(time, duration) runs every frame while an animation is shown
function onTick(fn) { if (view) view.tick = fn; }
const anims = () => view ? Object.keys(view.actions) : [];
// shaping: the shown scene's torso swapped for the editable one from meshJson, the canvas moved into box; null when the
// scene has no skinned torso (shaping needs the animated scene)
function edit(box, meshJson, opts) {
  if (!view) return null;
  moveTo(box);
  return startEdit(view, box, meshJson, opts);
}

window.PFX3D = { show, open, stop: dispose, current: () => view && view.url, play, pause, seek, speed, onTick, anims, edit, moveTo: box => view && moveTo(box), camera: () => view && view.camera };
