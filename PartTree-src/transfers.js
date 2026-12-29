'use strict';
// Use real counters from the host. Unknown-length steps (network negotiation,
// finalizing refs) deliberately leave <progress> without a value.
function transferSize(n){
 const units=['B','KB','MB','GB','TB'];
 let unit=0;while(n>=1024&&unit<units.length-1){n/=1024;unit++}
 return (unit?n.toFixed(n<10?2:1):n)+' '+units[unit]
}
function showTransfer(host,data,context=''){
 if(!host)return;
 if(!host.firstElementChild){
  host.innerHTML=`<div class="meter-card">
   <div class="meter-heading"><b class="meter-title ell" role="status"></b><span class="meter-total"><small></small><strong class="meter-pct"></strong></span></div>
   <div class="meter-track"><progress max="100"></progress></div>
   <div class="meter-detail"><span class="meter-note ell"></span><span class="meter-count"></span></div>
   <div class="meter-detail"><span class="meter-path ell"><bdi></bdi></span><span class="meter-bytes"></span></div>
   <div class="meter-track meter-file" hidden><progress max="100"></progress></div>
  </div>`
 }
 const card=host.firstElementChild,bar=card.querySelector('progress');
 const title=data.stage||'准备传输',limit=data.total||data.count||0;
 const known=limit>0&&Number.isFinite(data.done),n=known?Math.max(0,Math.min(data.complete||data.unit==='objects'?100:99,Math.floor(data.done/limit*100))):0;
 const line=(selector,text)=>{
  const el=card.querySelector(selector);
  if(el.textContent!==text)el.textContent=text;
  if(el.classList.contains('ell')||el.tagName==='BDI')el.title=text
 };
 let count='';
 if(data.unit==='objects')count=data.done+' / '+data.total+' 个对象';
 else if(data.unit==='bytes')count='已接收 '+transferSize(data.done)+(data.total?' / '+transferSize(data.total):'');
 else if(data.count)count='文件 '+data.index+' / '+data.count+(data.total?' · 共 '+transferSize(data.total):'');
 const detail=[context,data.action].filter(Boolean).join(' · ');
 line('.meter-title',title);
 line('.meter-total small',known&&data.count?'本批 ':'');
 line('.meter-pct',known?n+'%':'');
 line('.meter-note',detail);
 line('.meter-count',count);
 line('.meter-path bdi',data.file||'');
 line('.meter-bytes',data.file?'当前 '+transferSize(data.bytes)+' / '+transferSize(data.length):'');
 card.querySelector('.meter-note').parentElement.hidden=!count&&!detail;
 card.querySelector('.meter-path').parentElement.hidden=!data.file;
 bar.setAttribute('aria-label',title);
 if(known){bar.value=n;bar.setAttribute('aria-valuetext',n+'% '+count)}
 else{bar.removeAttribute('value');bar.removeAttribute('aria-valuetext')}
 const track=card.querySelector('.meter-file');
 track.hidden=!data.file||!data.length;
 if(!track.hidden){
  const current=track.firstElementChild;
  current.value=Math.min(100,100*data.bytes/data.length);
  current.setAttribute('aria-label',data.action+' · '+data.file)
 }
 host.hidden=false
}
// A queue upload and an automatic fetch can run at the same time. They own
// separate rows that survive navigation without resetting the page's content.
function backgroundTransfer(label,context){
 const node=document.createElement('div'),workspace=env;
 let current={stage:label},closed=false;
 const update=data=>{
  if(closed||workspace!==env)return;
  current=data;
  if(node.isConnected)showTransfer(node,current,context)
 };
 const timer=setTimeout(()=>{
  if(!closed&&workspace===env){$('transferShelf').append(node);update(current)}
 },160);
 return {update,close(){closed=true;clearTimeout(timer);node.remove()}}
}
