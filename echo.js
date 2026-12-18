// The light field follows the user's native scroll. No wheel or touch interception.
const $=q=>document.querySelector(q)
const clamp=x=>Math.min(1,Math.max(0,x))
const smooth=x=>clamp(x)**2*(3-2*clamp(x))
const motion=matchMedia('(prefers-reduced-motion: reduce)')
const ru=document.documentElement.lang==='ru'
function field(canvas,img) {
 const gl=canvas.getContext('webgl',{alpha:true,antialias:false,depth:false,stencil:false,
   powerPreference:'low-power',failIfMajorPerformanceCaveat:true})
 if(!gl || gl.getParameter(gl.MAX_TEXTURE_SIZE)<img.naturalWidth)return
 const prog=gl.createProgram()
 function attach(type,source) {
  const sh=gl.createShader(type)
  gl.shaderSource(sh,source)
  gl.compileShader(sh)
  if(!gl.getShaderParameter(sh,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(sh))
  gl.attachShader(prog,sh)
  gl.deleteShader(sh)
 }
 attach(gl.VERTEX_SHADER,`
 attribute vec2 point;
 varying vec2 uv;
 void main(){ uv=point*vec2(.5,-.5)+.5;gl_Position=vec4(point,0.,1.); }`)
 attach(gl.FRAGMENT_SHADER,`
 precision highp float;
 varying vec2 uv;
 uniform sampler2D sea;
 uniform float time;
 uniform vec4 pointer;
 uniform vec2 state;
 void main(){
   vec2 p=uv;
   float t=time;
   float y=uv.y;
   float x=uv.x;
   float depth=smoothstep(.15,.83,y);
   vec2 d=(uv-pointer.xy)*vec2(state.x,1.);
   float lift=0.,pulse=0.;
   if(pointer.z>0.)lift=exp(-dot(d,d)*26.)*pointer.z;
   if(pointer.w<1.){
    float len=length(d);
    pulse=sin(59.*len-pointer.w*7.)*exp(-abs(len-pointer.w*.32)*15.)*(1.-pointer.w);
   }
   float roll=sin(8.*x+3.1*y+t*.51)*.021 + cos(16.*x-4.*y-t*.65)*.012;
   float drift=sin(4.5*y+3.*x-t*.35)*.012;
   p.y+=y*min(1.,(1.-y)*6.)*(roll+drift+.04*lift+.014*pulse);
   p.x+=sin(7.*y+t*.38+4.*x)*.013*depth*x*(1.-x)*4.;
   p+=(vec2(.5,.63)-p)*state.y*.21;
   p-=d*(.105*lift+.12*pulse);
   vec3 c=texture2D(sea,p).rgb;
   float sheen=max(0.,sin(p.x*7.+p.y*4.-t*.71));
   sheen*=sheen; sheen*=sheen; sheen*=sheen;
   c*=.93+sheen*.31+lift*.48+pulse*.45;
   c+=vec3(.02,.07,.2)*lift*depth;
   float grain=fract(52.982*fract(dot(floor(p*vec2(1440.,810.)),vec2(.06711056,.00583715))));
   float sparkle=max(0.,cos(grain*62.+t*2.2+x*15.));
   sparkle*=sparkle; sparkle*=sparkle; sparkle*=sparkle;
   float power8=sparkle;
   sparkle*=sparkle; sparkle*=sparkle;
   sparkle*=power8*smoothstep(.85,1.,grain);
   c+=sparkle*c.g*vec3(.75,.92,1.)*(1.+lift*4.);
   c+=vec3(.02,.1,.33)*max(0.,pulse)*.65;
   // Match the static image fade in the same pass instead of masking the full viewport.
   float opacity=min(1.,min(y/.22,(1.-y)/.15));
   gl_FragColor=vec4(clamp(c,0.,1.)*opacity,opacity);
 }`)
 gl.linkProgram(prog)
 if(!gl.getProgramParameter(prog,gl.LINK_STATUS))throw Error('WebGL link failed')
 gl.useProgram(prog)
 const attr=gl.getAttribLocation(prog,'point')
 gl.bindBuffer(gl.ARRAY_BUFFER,gl.createBuffer())
 gl.bufferData(gl.ARRAY_BUFFER,new Float32Array([-1,-1,3,-1,-1,3]),gl.STATIC_DRAW)
 gl.enableVertexAttribArray(attr)
 gl.vertexAttribPointer(attr,2,gl.FLOAT,false,0,0)
 gl.bindTexture(gl.TEXTURE_2D,gl.createTexture())
 for(const key of [gl.TEXTURE_WRAP_S,gl.TEXTURE_WRAP_T])gl.texParameteri(gl.TEXTURE_2D,key,gl.CLAMP_TO_EDGE)
 gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR)
 gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,img)
 const uniform=name=>gl.getUniformLocation(prog,name)
 const time=uniform('time'),point=uniform('pointer'),state=uniform('state')
 let aspect
 return {
  resize(w,h){
   const ratio=Math.min(devicePixelRatio,Math.sqrt(2190000/(w*h)),1.8)
   const width=Math.round(w*ratio),height=Math.round(h*ratio)
   aspect=w/h
   if(canvas.width!==width)canvas.width=width
   if(canvas.height!==height)canvas.height=height
   gl.viewport(0,0,canvas.width,canvas.height)
  },
  draw(t,x,y,gain,pulse,s){
   gl.uniform1f(time,t)
   gl.uniform4f(point,x,y,gain,pulse)
   gl.uniform2f(state,aspect,s)
   gl.drawArrays(gl.TRIANGLES,0,3)
  }
 }
}

// A burst starts at the cross and converges on the two memory bars.
const all=q=>Array.from(document.querySelectorAll(q))
const html=document.documentElement
const stage=$('.stage'), scene=$('.journey'), glass=$('.glass'), media=$('.field')
const shine=$('.specular'), trail=$('#trail'), object=$('.object')
const housing=$('.housing'), planet=$('.planet'), ridge=$('.ridge'), setup=$('.setup')
const tour=$('.gallery'), game=$('#game'), install=$('.start-grid'), modal=$('dialog')
const poster=$('.field img'), canvas=$('.field canvas')
let moving=!motion.matches, live=false, render, initialized=false, frame, last=0
let scrollMode=false, closed=false, pos=0
const aim={x:.7,y:.5,gain:0},cursor={...aim}
let pulse=-1e4, burst=0, dirtySize=true, previousSpread=-1
function dissolve(reverse){
 cancelAnimationFrame(burst)
 if(!moving||!live){trail.hidden=true;return}
 const ctx=trail.getContext('2d')
 if(!ctx)return
 const box=trail.parentNode.getBoundingClientRect()
 const d=Math.min(1.45,devicePixelRatio)
 const card=object.getBoundingClientRect()
 const cx=card.x-box.x+card.width*.59,cy=card.y-box.y+card.height*.43
 const targets=all('.rows>div').map(node=>node.getBoundingClientRect())
 // Bound the surface using layout sizes, independent of the current
 // scale/rotation. A close and its reverse reuse the same backing store.
 const ox=card.x-box.x+card.width/2,oy=card.y-box.y+card.height/2
 const w=object.offsetWidth,h=object.offsetHeight
 const minX=Math.min(ox-w*.055, ...targets.map(t=>t.x-box.x))-w*.44
 const maxX=Math.max(ox+w*.235, ...targets.map((t,i)=>t.x-box.x+t.width*(i ? .24 : .76)))+w*.44
 // The cross starts at 43% height. Both row end positions stay inside
 // the original stage. Keep the full vertical envelope while sliding.
 const startY=oy-h*.52-w*.145
 const left=Math.max(Math.floor(box.width*(innerWidth>840 ? .225 : 0)),Math.floor((minX-5)/64)*64)
 const top=Math.max(Math.floor(box.height*(innerWidth<=840 ? .18 : 0)),Math.floor((startY-5)/64)*64)
 const right=Math.min(box.width,Math.ceil((maxX+5)/64)*64)
 const width=Math.ceil((right-left)*d),height=Math.ceil((box.height-top)*d)
 trail.style.left=left+'px';trail.style.top=top+'px'
 trail.style.width=width/d+'px';trail.style.height=height/d+'px'
 if(trail.width!==width)trail.width=width
 if(trail.height!==height)trail.height=height
 ctx.setTransform(d,0,0,d,-d*left,-d*top)
 ctx.globalCompositeOperation='lighter'
 trail.hidden=false
 const points=Array.from({length:box.width>700?940:410},(_,i)=>{
  const t=targets[i%2], k=Math.random()-.5
  const amp=card.width*(Math.random()-.5)
  return {x:cx+card.width*.29*k,y:cy+card.width*.29*k*(i%3?-1:1),u:t.x-box.x+t.width*(i%2?.24:.76)*Math.random(),v:t.bottom-box.y,
    r:Math.random()*1.7+.3,amp:amp*.88,bend:Math.sin(amp)*card.height*.34,lag:Math.random()*.32}
 })
 // The additive blend is order independent. Group by colour to avoid
 // hundreds of redundant CSS colour conversions within each frame.
 points.sort((a,b)=>a.r-b.r)
 const t0=performance.now()
 function paint(now){
  const u=clamp((now-t0)/1020)
  ctx.clearRect(left,top,width/d,height/d)
  if(u===1||!moving||!live||modal.open){trail.hidden=true;return}
  let bright=false
  ctx.fillStyle='#528cff'
  for(const a of points){
   const f=clamp(((reverse?1-u:u)-a.lag)/.68)
   if(!f||f===1)continue
   const s=smooth(f), wave=Math.sin(f*Math.PI)
   ctx.globalAlpha=wave*.9
   if(!bright&&a.r>1.6){bright=true;ctx.fillStyle='#ebf6ff'}
   const x=a.x+(a.u-a.x)*s+wave*a.amp
   const y=a.y+(a.v-a.y)*s+wave*a.bend
   ctx.fillRect(x,y,a.r,a.r)
  }
  burst=requestAnimationFrame(paint)
 }
 burst=requestAnimationFrame(paint)
}
function downloadMenu(on){
 $('.split button').setAttribute('aria-expanded',on)
 $('#menu').hidden=!on
}
function phase(next){
 if(closed===next)return
 downloadMenu(false)
 dissolve(!next)
 closed=next
 scene.dataset.phase=closed?'closed':'open'
 for(const el of all('.intro,.object,.scroll'))el.inert=closed
 for(const el of all('.explain,.result,.skip'))el.inert=!closed
 if(!next){run();$('.outcome').hidden=true; $('.inspector .choice').inert=false}
}
function playDemo(next){
 manual=scrollMode?(next ? .84 : 0):null

 const focus=next?$('.reset'):$('.closeApp')
 phase(next)
 if(scrollMode){
  window.scrollTo({top:next?(scene.offsetHeight-stage.offsetHeight)*.84:0,behavior:moving?'smooth':'instant'})
 }else if(!next||stage.offsetHeight>innerHeight){
  window.scrollTo({top:next?stage.offsetHeight-innerHeight:0,behavior:'instant'})
 }
 focus.focus({preventScroll:true})
}
for(const button of all('.closeApp,#hint,.scroll'))button.onclick=()=>playDemo(true)
for(const button of all('.reset,#again'))button.onclick=()=>playDemo(false)
function tick(now){
 // Scroll and the light field share one frame. Read scroll geometry before
 // changing the pane transforms so this frame never has to flush those writes.
 if(pending)scrub()
 frame=0
 if(!live||!moving||document.hidden||modal.open)return
 if(dirtySize&&render){
  render.resize(media.offsetWidth,media.offsetHeight)
  dirtySize=false
 }
 const k=1-Math.exp(-Math.min(90,now-last)/108)
 last=now
 for(const prop of ['x','y','gain'])cursor[prop]+=(aim[prop]-cursor[prop])*k
 const {x,y,gain}=cursor,t=now/1000
 const spread=smooth(pos/.46)
 if(!closed){
  // The rotations belong to the parent only. Inherited custom properties would
  // otherwise restyle the glass, all six panes and their children every frame.
  const ry=26+(x-.7)*gain*20-23*spread+2*Math.cos(t*.84)
  const rx=-11-(y-.5)*gain*20+1.6*Math.sin(t*.7)+13*spread
  const rz=-8+1.4*Math.cos(t*.73)+9*spread
  glass.style.transform='rotateX('+rx+'deg) rotateY('+ry+'deg) rotateZ('+rz+'deg)'
  if(spread!==previousSpread){
   previousSpread=spread
   glass.style.setProperty('--space',6.6+spread*3+'%')
   glass.style.setProperty('--fan',spread*2.7+'deg')
  }
  shine.style.transform='translateX('+(-11+16*Math.sin(.82*t)+(x-.72)*gain*85+spread*15)+'%)'
 }
 if(render){
  render.draw(t,x,y,gain,Math.min(2,(now-pulse)/1000),pos)
  if(!media.classList.contains('gpu'))media.classList.add('gpu')
 }
 if(!closed||render)frame=requestAnimationFrame(tick)
}
function run(){
 if(!frame&&live&&moving&&!document.hidden)frame=requestAnimationFrame(tick)
}
function init(){
 if(!moving||!poster.naturalWidth||initialized||!live)return
 initialized=true
 try{render=field(canvas,poster)}catch{render=null}
 dirtySize=true
 run()
}
canvas.addEventListener('webglcontextlost',e=>{
 e.preventDefault()
 media.classList.remove('gpu')
 render=null
})
canvas.addEventListener('webglcontextrestored',()=>{initialized=false;init()})
poster.addEventListener('load',init)
new IntersectionObserver(([entry])=>{
 live=entry.isIntersecting
 scene.classList.toggle('live',live)
 init();run()
}).observe(stage)
stage.addEventListener('pointermove',e=>{
 if(!moving)return
 const bounds=media.getBoundingClientRect()
 aim.x=(e.clientX-bounds.x)/bounds.width;aim.y=(e.clientY-bounds.y)/bounds.height
 aim.gain=e.pointerType==='touch'?0:1
})
stage.addEventListener('pointerleave',()=>aim.gain=0)
stage.addEventListener('pointerdown',()=>pulse=performance.now())
document.addEventListener('visibilitychange',run)
let pending=false, manual=null
// The CSS timelines run on the compositor. Older browsers use the
// same progress curve and transforms in the scroll fallback below.
const nativeTour=CSS.supports('animation-timeline: view()')&&CSS.supports('animation-range: cover 0% cover 100%')
let lastRise, lastArc, lastSlide, travel=0
function progress(el){
 const r=el.getBoundingClientRect()
 return clamp((innerHeight-r.top)/(innerHeight+r.height))
}
function scrub(){
 pending=false
 const section=location.hash&&document.getElementById(location.hash.slice(1))
 anchored=section&&Math.abs(section.getBoundingClientRect().top)<64?section:null
 // Read geometry together, before changing any transform.
 const rise=moving&&!nativeTour?1-smooth(progress(tour)/.44):0
 const arc=moving&&!nativeTour ? .5-progress(game):0
 const slide=moving&&!nativeTour?1-smooth(progress(install)/.46):0
 pos=scrollMode&&travel>0?clamp(scrollY/travel):0
 if(manual!==null&&(Math.abs(pos-manual)<.02||!scrollMode))manual=null
 if(scrollMode&&manual===null)phase(closed?pos>.35:pos>.435)

 if(!moving||nativeTour)return
 if(lastRise!==rise){
  lastRise=rise
  housing.style.transform='rotateX('+rise*32+'deg) scale('+(1-.16*rise)+')'
 }
 if(lastArc!==arc){
  lastArc=arc
  planet.style.transform='translateY('+arc*72+'%)'
  ridge.style.transform='translateY('+arc*-7+'%)'
 }
 if(lastSlide!==slide){
  lastSlide=slide
  setup.style.transform='translateY('+slide*22+'%) rotateY('+slide*-22+'deg)'
 }
}
let anchored=null
function adjust(){
 const mode=moving&&stage.offsetHeight<=innerHeight+1
 if(mode!==scrollMode){
  manual=null
  const before=scene.offsetHeight, below=scrollY>=before-64
  scrollMode=mode
  html.classList.toggle('scrub',scrollMode)
  if(anchored)anchored.scrollIntoView({block:"start",behavior:"instant"})
  else if(below)window.scrollBy({top:scene.offsetHeight-before,behavior:'instant'})
  else if(scrollMode&&closed)window.scrollTo({top:(scene.offsetHeight-stage.offsetHeight)*.84,behavior:'instant'})
  else if(!mode&&scrollY<before){

   window.scrollTo({top:closed?Math.max(0,stage.offsetHeight-innerHeight):0,behavior:'instant'})
  }
 }

 travel=scene.offsetHeight-stage.offsetHeight
 dirtySize=true
 scrub()
}
function setMotion(value){
 moving=value
 html.classList.toggle('still',!value)
 html.classList.toggle('opt-in',value)
 $('#motion').setAttribute('aria-pressed',value)
 if(!moving){
  for(const node of [housing,planet,ridge,setup,glass,shine])node.removeAttribute('style')
  lastRise=lastArc=lastSlide=undefined
  previousSpread=-1
  for(const animation of document.getAnimations())if(!animation.animationName)animation.cancel()
  media.classList.remove('gpu')
 }
 adjust();init();run()
}
window.addEventListener('resize',adjust)
window.addEventListener('scroll',()=>{
 // After the hero has left the viewport there is nothing to write on scroll.
 if(nativeTour&&!location.hash&&manual===null&&!live&&(!scrollMode||pos===1)&&scrollY>travel)return
 pending=true
 if(!frame)frame=requestAnimationFrame(tick)
},{passive:true})
for(const event of ['wheel','touchmove'])window.addEventListener(event,()=>manual=null,{passive:true})
window.addEventListener('keydown',e=>{
 if(['ArrowDown','ArrowUp','PageDown','PageUp','Home','End'].includes(e.key)||
    (e.key===' '&&!e.target.closest('button')))manual=null
})
window.addEventListener('pointerdown',e=>{if(e.clientX>=html.clientWidth)manual=null})
window.addEventListener('scrollend',()=>{if(manual!==null&&Math.abs(pos-manual)<.02)manual=null})
motion.addEventListener('change',()=>setMotion(!motion.matches))
$('#motion').onclick=()=>setMotion(!moving)
setMotion(moving)


const toggle=$('.split button')
toggle.onclick=()=>downloadMenu($('#menu').hidden)
document.addEventListener('click',e=>{if(!toggle.contains(e.target))downloadMenu(false)})
document.addEventListener('focusin',e=>{if(!e.target.closest('.split'))downloadMenu(false)})
document.addEventListener('keydown',e=>{
 if(e.key==='Escape'&&!$('#menu').hidden){downloadMenu(false);toggle.focus()}
})

const dialog=modal, film=$('video'), large=$('#large'), shot=$('#shot')
function show(el){
 for(const child of [film,large,$('#confirm')])child.hidden=child!==el
 dialog.showModal()
}
$('.dismiss').onclick=()=>dialog.close()
dialog.onclick=e=>{if(e.target===dialog)dialog.close()}
dialog.onclose=()=>{
 film.pause()
 if(film.hasAttribute('src')){film.removeAttribute('src');film.load()}
 run()
}
for(const a of all('#watch,.movie'))a.onclick=e=>{
 e.preventDefault()
 film.src=a.href
 show(film)
 film.play().catch(()=>{})
}
$('.screen').onclick=()=>{
 large.src=shot.src
 large.alt=shot.alt
 show(large)
}
function resolveDemo(ended){
 $('.inspector .choice').inert=true
 $('.outcome').hidden=false
 $('.outcome p').textContent=ended?
  (ru?'Оба процесса в примере завершены.':'Both demo processes have ended.'):
  (ru?'DemoApp продолжает работать. ExitEcho больше не будет напоминать об этом приложении.':'DemoApp keeps running. ExitEcho will skip future alerts for this app.')
 $('#again').focus({preventScroll:true})
}
$('#ignore').onclick=()=>resolveDemo(false)
$('#stop').onclick=()=>{show($('#confirm'));$('#cancel').focus()}
$('#cancel').onclick=()=>dialog.close()
$('#end').onclick=()=>{dialog.close();resolveDemo(true)}

const tabs=all('.tabs button')
let current=0, touch
function change(index){
 current=(index+tabs.length)%tabs.length
 const tab=tabs[current]
 tabs.forEach(b=>b.setAttribute('aria-pressed',b===tab))
 const strip=$('.tabs')
 strip.scrollTo({left:tab.offsetLeft-strip.offsetLeft-(strip.clientWidth-tab.offsetWidth)/2,behavior:moving?'smooth':'instant'})
 $('#caption').textContent=tab.dataset.note
 $('#position').textContent='0'+(current+1)+' / 05'
 const next=new Image()
 next.src=shot.src.replace(/[^/]+\.png$/,tab.dataset.img+'.png')
 next.decode().then(()=>{
  if(tab!==tabs[current])return
  shot.src=next.src; shot.alt='ExitEcho · '+tab.textContent
  if(moving)shot.animate([{opacity:.55,transform:'scale(1.025)'},{opacity:1,transform:'none'}],{duration:420,easing:'ease-out'})
 }).catch(()=>{if(tab===tabs[current])shot.src=next.src})
}
tabs.forEach((b,i)=>b.onclick=()=>change(i))
$('.prev').onclick=()=>change(current-1)
$('.next').onclick=()=>change(current+1)
$('#tour').addEventListener('keydown',e=>{
 if(['ArrowRight','ArrowLeft'].includes(e.key)){
  e.preventDefault()
  change(current+(e.key==='ArrowRight'?1:-1))
  if(tabs.includes(e.target))tabs[current].focus({preventScroll:true})
 }
})
shot.addEventListener('touchstart',e=>{touch=e.touches.length===1?e.touches[0]:null},{passive:true})
shot.addEventListener('touchend',e=>{
 if(!touch)return
 const x=e.changedTouches[0].clientX-touch.clientX, y=e.changedTouches[0].clientY-touch.clientY
 if(Math.abs(x)>46&&Math.abs(x)>Math.abs(y)*1.5)change(current-Math.sign(x))
 touch=null
})
$('#gaming').onclick=()=>{
 const on=game.classList.toggle('on')
 $('#gaming').setAttribute('aria-checked',on)
 $('.alert').setAttribute('aria-hidden',on)
 $('.quiet').setAttribute('aria-hidden',!on)
 $('.gamestatus [role]').textContent=on?(ru?'Уведомления на паузе':'Alerts paused'):(ru?'Уведомления включены':'Alerts on')
}
// The app links work independently of GitHub statistics.
async function stats(){
 try{
  const response=await fetch('https://api.github.com/repos/Feel11ng/ExitEcho/releases?per_page=100',{credentials:'omit',referrerPolicy:'no-referrer'})
  if(!response.ok)return
  const list=(await response.json()).filter(release=>!release.draft&&!release.prerelease)
  const total=list.flatMap(r=>r.assets).reduce((n,a)=>n+(/\.(exe|zip)$/i.test(a.name)?a.download_count:0),0)
  if(total){
   const plural=new Intl.PluralRules('ru').select(total)
   const suffix=ru?({one:'скачивание',few:'скачивания',many:'скачиваний'}[plural]):(total===1?'download':'downloads')
   $('#downloads').textContent=total.toLocaleString(ru?'ru':'en')+' '+suffix
  }
  const tag=list[0]?.tag_name
  if(/^v\d+\.\d+\.\d+$/.test(tag)&&tag!=='v1.0.3'){
   $('.version span').textContent=tag
   $('.version').href=$('#downloads').href+'/latest'
  }
 }catch{}
}
stats()



// Reveal typography once, keeping the document visible without JavaScript.
const entrances=new IntersectionObserver(entries=>{
 for(const item of entries){
  if(!item.isIntersecting)continue
  entrances.unobserve(item.target)
  if(!moving)continue
  const heading=item.target.tagName==='H2'
  item.target.animate(heading?[
   {clipPath:'inset(0 -10% 100% -10%)',transform:'translateY(45px)'},
   {clipPath:'inset(-10% -10% -15% -10%)',transform:'none'}
  ]:[{opacity:.12,transform:'translateY(24px)'},{opacity:1,transform:'none'}],
  {duration:heading?810:640,easing:'cubic-bezier(.16,.76,.22,1)'})
 }
},{threshold:.17})
for(const el of all('section h2, #start li, .files, #news p, #faq details, #support p'))entrances.observe(el)
