import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';

// Visualisation only. No motor commands are issued from JavaScript.
const canvasHost = document.getElementById('view');
const scene = new THREE.Scene();
scene.background = new THREE.Color('#081523');
scene.fog = new THREE.FogExp2('#081523', 0.045);
const camera = new THREE.PerspectiveCamera(37, 1, 0.1, 90);
camera.position.set(5.5, 5.8, 8.2);
const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: false, powerPreference: 'high-performance' });
renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 1.5));
renderer.outputColorSpace = THREE.SRGBColorSpace;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.6;
canvasHost.appendChild(renderer.domElement);
const orbit = new OrbitControls(camera, renderer.domElement);
orbit.target.set(0, 0.45, 0);
orbit.enableDamping = true;
orbit.dampingFactor = 0.075;
orbit.maxPolarAngle = Math.PI * 0.47;
orbit.minPolarAngle = 0.12;
orbit.minDistance = 4.2;
orbit.maxDistance = 11.5;
orbit.enablePan = false;

scene.add(new THREE.HemisphereLight(0xcce9ff, 0x182c46, 2.4));
const keyLight = new THREE.DirectionalLight(0xf4fbff, 3.1);
keyLight.position.set(5, 9, 7);
scene.add(keyLight);
const rimLight = new THREE.DirectionalLight(0x25d9ae, 1.75);
rimLight.position.set(-6, 4, -5);
scene.add(rimLight);

const paint = new THREE.MeshPhysicalMaterial({ color:0xdce9f1, metalness:.42, roughness:.31, clearcoat:.9, clearcoatRoughness:.2 });
const black = new THREE.MeshStandardMaterial({ color:0x111d29, roughness:.68, metalness:.18 });
const tire = new THREE.MeshStandardMaterial({ color:0x132b37, roughness:.92 });
const silver = new THREE.MeshStandardMaterial({ color:0x88a4b2, roughness:.35, metalness:.65 });
const teal = new THREE.MeshStandardMaterial({ color:0x44dbaf, emissive:0x1a9475, emissiveIntensity:.55, roughness:.3, metalness:.2 });
const bladeMat = new THREE.MeshStandardMaterial({ color:0x9fb4c3, metalness:.8, roughness:.24, side: THREE.DoubleSide });

function solid(geometry, material, parent, x=0, y=0, z=0) {
  const mesh = new THREE.Mesh(geometry, material);
  mesh.position.set(x, y, z);
  parent.add(mesh);
  return mesh;
}
const body = new THREE.Group();
scene.add(body);
const outerDeck = solid(new THREE.BoxGeometry(2.43,.34,3.26,1,1,1), black, body, 0,.50,0);
outerDeck.geometry.translate(0,0,0);
solid(new THREE.BoxGeometry(2.06,.48,2.82), paint, body, 0,.81,-.02);
solid(new THREE.BoxGeometry(1.80,.14,1.72), silver, body, 0,1.08,.16);
solid(new THREE.BoxGeometry(1.64,.18,1.54), paint, body, 0,1.20,.14);
solid(new THREE.BoxGeometry(1.2,.10,.56), black, body, 0,1.32,-.95);
solid(new THREE.BoxGeometry(.8,.04,.35), teal, body, 0,1.385,-.94);
const consoleBody = solid(new THREE.BoxGeometry(.87,.21,.65), black, body, 0,1.38,-.50);
consoleBody.userData.part = 'Модуль электроники';
const screen = solid(new THREE.BoxGeometry(.59,.025,.25), new THREE.MeshStandardMaterial({color:0x102b39,emissive:0x005c52,emissiveIntensity:.3}), body, 0,1.50,-.48);
screen.userData.part = 'Панель управления';
solid(new THREE.BoxGeometry(1.2,.2,.21), silver, body, 0,.79,-1.55);
solid(new THREE.BoxGeometry(1.52,.22,.30), black, body, 0,.68,1.58);
const rtk = solid(new THREE.CylinderGeometry(.21,.23,.18,24), black, body, 0,1.49,.64);
solid(new THREE.CylinderGeometry(.13,.13,.08,24), teal, body, 0,1.62,.64);
rtk.userData.part = 'RTK / позиционирование';

const cutterDeck = new THREE.Group();
cutterDeck.position.y = 0.14;
scene.add(cutterDeck);
solid(new THREE.BoxGeometry(1.68,.06,1.28), black, cutterDeck, 0,.02,.16);
const cutters = {};
for (const [name,x] of [['left',-.48],['right',.48]]) {
  const group = new THREE.Group();
  group.position.set(x,-.11,.12);
  cutterDeck.add(group);
  const disk = solid(new THREE.CylinderGeometry(.42,.42,.075,32), silver, group);
  disk.userData.part = (name==='left'?'Левый':'Правый')+' режущий мотор';
  solid(new THREE.CylinderGeometry(.14,.14,.085,24), black, group,0,.05,0);
  for (let b=0;b<3;b++) {
    const blade=solid(new THREE.BoxGeometry(.53,.025,.09), bladeMat, group,.24,-.043,0);
    blade.rotation.y=b*Math.PI*2/3;
    blade.position.x=Math.cos(blade.rotation.y)*.22;
    blade.position.z=-Math.sin(blade.rotation.y)*.22;
  }
  cutters[name]=group;
}

const wheelParts = {};
const glows = {};
for (const [id,x,z] of [['lf',-1.31,-1.05],['rf',1.31,-1.05],['lb',-1.31,1.08],['rb',1.31,1.08]]) {
  const axis = new THREE.Group();
  axis.position.set(x,.39,z);
  body.add(axis);
  const outer = solid(new THREE.CylinderGeometry(.46,.46,.30,28), tire, axis);
  outer.rotation.z=Math.PI/2;
  outer.userData.part = id.toUpperCase()+' колесо';
  const cap = solid(new THREE.CylinderGeometry(.25,.25,.315,28), silver, axis);
  cap.rotation.z=Math.PI/2;
  for (let t=0;t<10;t++) {
    const angle=t*2*Math.PI/10;
    const tread=solid(new THREE.BoxGeometry(.40,.055,.09), black, axis, Math.cos(angle)*.42,Math.sin(angle)*.42,0);
    tread.rotation.z=angle;
  }
  const led=solid(new THREE.SphereGeometry(.072,12,8),
    new THREE.MeshBasicMaterial({color:0x647b8c}), body,x*.93,.92,z);
  wheelParts[id]=axis;
  glows[id]=led;
}

const ground = solid(new THREE.PlaneGeometry(90,90),new THREE.MeshStandardMaterial({color:0x081724,roughness:1}),scene,0,-.20,0);
ground.rotation.x=-Math.PI/2;
const grid=new THREE.GridHelper(18,36,0x24475b,0x183146);
grid.position.y=-.18;
scene.add(grid);
const ring=new THREE.Mesh(new THREE.RingGeometry(2.42,2.445,96),new THREE.MeshBasicMaterial({color:0x1b8a80,transparent:true,opacity:.47,side:THREE.DoubleSide}));
ring.rotation.x=-Math.PI/2;
ring.position.y=-.175;
scene.add(ring);

const readings = {wheel:{},cutter:{},battery:{},deck:null,positioning:null};
let currentModel='LUBA 2';
let paused=false;
let lastMessageAt=0;
const timeoutMs=2700;
const clock=new THREE.Clock();
const tooltip=document.getElementById('tooltip');
const raycaster=new THREE.Raycaster();
const mouse=new THREE.Vector2(5,5);
function finite(n){return typeof n==='number' && Number.isFinite(n);}
function metric(value,decimals,unit){
  if(!value || !finite(value.value))return '—';
  return value.value.toFixed(decimals)+(unit?' '+unit:'');
}
function state(value){
  if(!value || !finite(value.value))return 'NO DATA';
  return value.fresh ? 'LIVE RX · НЕ PASS' : 'STALE';
}
function valueColor(value){
  if(!value || !finite(value.value))return '#849cad';
  return value.fresh?'#4edbb6':'#ffc072';
}
function field(id,sample,decimals,unit){
  document.getElementById(id).textContent=metric(sample,decimals,unit);
  const st=document.getElementById(id+'Status');
  if(st){st.textContent=state(sample);st.style.color=valueColor(sample);}
}
function readingsHtml(items,labelFormatter){
  return items.map(([name,item])=>'<div class="row"><span>'+name+'</span><span style="color:'+valueColor(item)+'">'+labelFormatter(item)+'</span></div>').join('');
}
function receive(t){
  if(!t || t.type!=='telemetry')return;
  lastMessageAt=performance.now();
  paused=false;
  currentModel=t.model || currentModel;
  document.getElementById('modelName').textContent=currentModel+' · Live RX visualization';
  readings.wheel=t.wheels||{};
  readings.cutter=t.cutters||{};
  readings.battery=t.battery||{};
  readings.deck=t.deck||null;
  readings.positioning=t.positioning||null;
  field('soc',readings.battery.soc,1,'%');
  field('voltage',readings.battery.voltage,1,'V');
  field('deck',readings.deck,1,'мм');
  document.getElementById('wheels').innerHTML=readingsHtml(
    [['LF',readings.wheel.lf],['RF',readings.wheel.rf],['LR',readings.wheel.lb],['RR',readings.wheel.rb]],
    m=>metric(m,2,''));
  document.getElementById('cutters').innerHTML=readingsHtml(
    [['LEFT',readings.cutter.left],['RIGHT',readings.cutter.right]],
    m=>metric(m,0,''));
  const p=document.getElementById('position');
  p.textContent=t.positioning?.fresh ? 'LIVE RX' : t.positioning?.known ? 'STALE' : 'NO DATA';
  p.style.color=t.positioning?.fresh?'#4edbb6':'#9bb0c0';
  document.getElementById('lidar').textContent=t.lidarSupported===false ? 'N/A' : 'NO DATA';
  const live=Object.values(readings.wheel).some(m=>m?.fresh)||Object.values(readings.cutter).some(m=>m?.fresh);
  document.getElementById('rxBadge').textContent=live?'LIVE RX · НЕ PASS':'STALE / NO DATA';
}
if(window.chrome?.webview){
  window.chrome.webview.addEventListener('message',event=>{
    if(event.data?.type==='pause'){paused=true;return;}
    receive(event.data);
  });
  window.chrome.webview.postMessage({type:'ready'});
}
renderer.domElement.addEventListener('pointermove',evt=>{
  const r=renderer.domElement.getBoundingClientRect();
  mouse.set((evt.clientX-r.left)/r.width*2-1,-(evt.clientY-r.top)/r.height*2+1);
  raycaster.setFromCamera(mouse,camera);
  const hit=raycaster.intersectObjects(body.children.concat(cutterDeck.children),true).find(x=>x.object.userData?.part);
  if(hit){
    tooltip.textContent=hit.object.userData.part+' · RX не означает PASS';
    tooltip.style.display='block';
    tooltip.style.left=Math.min(evt.clientX+12,innerWidth-250)+'px';
    tooltip.style.top=Math.max(0,evt.clientY-36)+'px';
  }else tooltip.style.display='none';
});
renderer.domElement.addEventListener('pointerleave',()=>tooltip.style.display='none');
function resize(){
  const width=Math.max(1,canvasHost.clientWidth);
  const height=Math.max(1,canvasHost.clientHeight);
  camera.aspect=width/height;
  camera.updateProjectionMatrix();
  renderer.setSize(width,height,false);
}
new ResizeObserver(resize).observe(canvasHost);
resize();
renderer.domElement.addEventListener('webglcontextlost',e=>{
  e.preventDefault();
  document.getElementById('failure').style.display='flex';
  document.getElementById('failure').textContent='3D-ускорение недоступно. Вернитесь к Professional Dashboard.';
  paused=true;
});
const reduceMotion=matchMedia('(prefers-reduced-motion: reduce)').matches;
let lastFrame=0;
let active=true;
function animate(time){
  if(!active)return;
  requestAnimationFrame(animate);
  if(document.hidden || time-lastFrame < (reduceMotion?66:33))return;
  lastFrame=time;
  const delta=Math.min(.08,clock.getDelta());
  const live=!paused && time-lastMessageAt<timeoutMs;
  for(const id of Object.keys(wheelParts)){
    const m=readings.wheel[id];
    const fresh=live && m?.fresh && finite(m.value);
    if(fresh)wheelParts[id].rotation.x+=Math.max(-1.8,Math.min(1.8,m.value/.21*delta));
    glows[id].material.color.set(fresh?0x40dcac:m&&finite(m.value)?0xe3a04b:0x526777);
  }
  for(const id of Object.keys(cutters)){
    const m=readings.cutter[id];
    if(live && m?.fresh && finite(m.value)){
      // Display angular velocity from measured mechanical RPM, not inferred state.
      cutters[id].rotation.y+=Math.max(-30,Math.min(30,m.value*2*Math.PI/60))*delta;
    }
  }
  if(live && readings.deck?.fresh && finite(readings.deck.value)){
    const h=Math.max(25,Math.min(70,readings.deck.value));
    const target=.14+(h-25)/45*.25;
    cutterDeck.position.y+=(target-cutterDeck.position.y)*Math.min(1,delta*5);
  }
  orbit.update();
  renderer.render(scene,camera);
}
requestAnimationFrame(animate);
