const $=q=>document.querySelector(q),ru=document.documentElement.lang==='ru'
const menu=$('#menu'),toggle=$('.split button'),modal=$('dialog'),movie=$('video'),demo=$('#demo')
function dropdown(open){
 menu.hidden=!open
 toggle.setAttribute('aria-expanded',String(open))
}
document.addEventListener('click',e=>dropdown(toggle.contains(e.target)&&menu.hidden))
document.addEventListener('keydown',e=>{if(e.key==='Escape'&&!menu.hidden){dropdown(false);toggle.focus()}})
document.querySelectorAll('[data-img]').forEach(btn=>btn.onclick=()=>{
 $('[aria-pressed=true]').setAttribute('aria-pressed','false')
 btn.setAttribute('aria-pressed','true')
 $('#zoom').href=$('#shot').src=new URL(btn.dataset.img+'.png',$('#shot').src)
 $('#shot').alt='ExitEcho · '+btn.textContent
 $('#sample').hidden=btn.dataset.img!=='home'
})
function reset(){
 $('#rows').hidden=false
 $('#result').textContent=''
 $('#stop').disabled=false
}
$('#stop').onclick=()=>{
 $('#rows').hidden=true
 $('#result').textContent=ru?'Оба процесса завершены в примере. Осталось 0 МБ.':'Both sample processes closed. 0 MB left.'
 $('#stop').disabled=true
}
$('#reset').onclick=reset
$('#sample').onclick=$('.try').onclick=()=>{
 reset();movie.hidden=true;demo.hidden=false;modal.showModal()
}
$('#watch').onclick=()=>{
 demo.hidden=true;movie.hidden=false;modal.showModal()
 if(!movie.src)movie.src=movie.dataset.src
 movie.play().catch(()=>{})
}
$('#close').onclick=()=>modal.close()
modal.onclick=e=>{if(e.target===modal)modal.close()}
modal.onclose=()=>{movie.pause();movie.currentTime=0}
async function releases(){
 const url='https://api.github.com/repos/Feel11ng/ExitEcho/releases'
 const get=async part=>{
  const r=await fetch(url+part,{credentials:'omit',referrerPolicy:'no-referrer',signal:AbortSignal.timeout(8000)})
  if(!r.ok)throw Error()
  return r.json()
 }
 const data=await get('?per_page=100')
 const total=data.flatMap(r=>r.assets).reduce((n,a)=>n+(/\.(exe|zip)$/i.test(a.name)?a.download_count:0),0)
 if(total>0&&data.length<100)$('#count').textContent=total.toLocaleString(ru?'ru':'en')
 const tag=(await get('/latest')).tag_name
 if(/^v\d+\.\d+\.\d+$/.test(tag)&&tag!==$('.badge strong').textContent){
  $('.badge strong').textContent=tag
  $('.badge').href='https://github.com/Feel11ng/ExitEcho/releases/latest'
 }
}
releases().catch(()=>{})
if(ru){const count=$("#count");const format=()=>{const n=Number(count.textContent.replace(/\D/g,""));count.nextSibling.textContent=" "+({one:"скачивание",few:"скачивания",many:"скачиваний"}[new Intl.PluralRules("ru").select(n)]||"скачиваний")};new MutationObserver(format).observe(count,{childList:true});format()}
