'use strict';
// Keep the entire project in the local vault. List changes are private to
// this account, including when they change which project's scope is active.
const projectRemoved=id=>!!db?.removedProjects?.includes(id);
const listedProjects=()=>db.projects.filter(p=>!projectRemoved(p.id));
const projectLocation=p=>p.demo?'示例项目':p.branches.find(b=>b.id===p.work)?.path||p.branches.find(b=>b.path)?.path||'本地项目';
const projectLabel=p=>`<span class="project-text grow"><b>${esc(p.name)}${p.remote?' · '+esc(remoteLabel(p)):''}</b><small>${esc(projectLocation(p))}</small></span>`;
const removedProjectCount=()=>db.removedProjects?.length||0;
function projectPicker(focusId){
 const active=proj();
 const rows=listedProjects().map(p=>{
  const current=p===active,label=esc(p.name),id=esc(p.id);
  return `<div class="project-row ${current?'chosen':''}" data-project="${id}">
   <button type="button" data-act="choose" data-id="${id}" aria-current="${current}" class="project-choose" title="${esc(projectLocation(p))}">
    ${projectLabel(p)}${current?tag('当前','','ok'):''}
   </button>
   <button type="button" class="icon-btn project-more" data-act="projectRemove" data-id="${id}" title="从项目列表移除" aria-label="移除项目 ${label}" aria-haspopup="dialog">${icon('more')}</button>
  </div>`
 }).join('');
 const removed=removedProjectCount();
 modal('切换项目',`<div id="projects" class="stack">${rows||'<p class="hint">项目列表为空，可恢复之前的项目或导入本地目录。</p>'}</div>`+
  (rows?'<small class="project-tip">右键、长按项目或点击 ··· 可从列表移除。</small>':''),
  (removed?btn('projectBin','已移除 ('+removed+')','restore','link small'):'')+
  '<span class="grow"></span>'+(canMigrate()?btn('migrate','复制旧版项目','copy'):'')+btn('import','导入本地项目','file')+btn('remoteConnect','连接远端仓库','cloud','primary'));
 installProjectGestures($('projects'));
 if(focusId)Array.from($('projects').children).find(row=>row.dataset.project===focusId)?.querySelector('.project-more')?.focus();
}

// One confirmation path for the button, keyboard, mouse and touch. Capture
// only a stationary primary press. A pan or interrupted press never removes.
function installProjectGestures(list){
 let press=null;
 const row=e=>e.target.closest('.project-row');
 function cancel(){clearTimeout(press?.timer);press=null}
 function show(target){
  cancel();
  if(target&&list.isConnected&&$('dialog').open)run(()=>action('projectRemove',target.dataset.project))
 }
 list.addEventListener('contextmenu',e=>{
  if(row(e)){e.preventDefault();show(row(e))}
 });
 list.addEventListener('keydown',e=>{
  if(e.key==='Delete'||e.key==='ContextMenu'||(e.shiftKey&&e.key==='F10')){
   e.preventDefault();if(!e.repeat)show(row(e))
  }
 });
 list.addEventListener('pointerdown',e=>{
  cancel();
  const target=row(e);
  if(!target||e.button!==0||!e.isPrimary)return;
  press={pointer:e.pointerId,x:e.clientX,y:e.clientY,timer:setTimeout(()=>show(target),600)};
 });
 list.addEventListener('pointermove',e=>{
  if(press&&press.pointer===e.pointerId&&Math.hypot(e.clientX-press.x,e.clientY-press.y)>10)cancel()
 });
 list.addEventListener('pointerup',e=>{
  cancel();
  // Some WebView hosts consume the default context menu.
  if(e.button===2&&row(e)){e.preventDefault();show(row(e))}
 });
 for(const type of ['pointercancel','pointerleave','lostpointercapture'])list.addEventListener(type,cancel);
 list.parentElement.addEventListener('scroll',cancel,{passive:true});
 // Closing the dialog or leaving the app also cancels the gesture.
 const events=new AbortController();
 window.addEventListener('blur',cancel,{signal:events.signal});
 $('dialog').addEventListener('close',()=>{
  if(!list.isConnected||!$('dialog').open){cancel();events.abort()}
 },{signal:events.signal})
}

function nextListedProject(id){
 const remaining=listedProjects().filter(p=>p.id!==id);
 return remaining.find(p=>!p.demo)||remaining[0];
}
function confirmProjectRemoval(p){
 if(!p||projectRemoved(p.id))throw Error('项目已移除，请重新打开项目列表。');
 const active=p===proj(),next=active?nextListedProject(p.id):null;
 const queued=nasView.queue.items.filter(i=>i.project===p.id).length;
 const changes=[];
 if(active)changes.push(next?'将切换到「'+next.name+'」。':'移除后可从「已移除」恢复。');
 if(active&&swView?.armed)changes.push('当前的 SW 自动保存将停止。');
 if(queued)changes.push(queued+' 个待传版本会暂停，恢复项目后继续。');
 modal('从列表移除项目？',`<div class="project-summary note row">${icon('file')}${projectLabel(p)}</div>
  <p>只影响本机当前账号，其他成员的项目列表不变。<br>图纸、版本历史、任务、审核记录和 NAS 文件都会保留。</p>
  ${changes.length?'<p class="hint">'+esc(changes.join(''))+'</p>':''}`,
  btn('projectBack','取消','','',p.id)+btn('projectRemoveOK','确认移除','','remove-confirm',p.id));
 // A touch release after a long press must never count as confirmation.
 const confirm=$('dialog').querySelector('[data-act=projectRemoveOK]');
 let freshPress=false;
 confirm.addEventListener('pointerdown',e=>{freshPress=e.button===0});
 confirm.addEventListener('click',e=>{if(e.detail&&!freshPress)e.stopPropagation()});
 $('dialog').querySelector('[data-act=projectBack]').focus()
}

function removedProjectList(selectedId){
 const byProject=new Map(db.projects.map(p=>[p.id,p]));
 const rows=(db.removedProjects||[]).slice().reverse().map(id=>byProject.get(id)).filter(Boolean);
 modal('已移除的项目',`<p class="hint">恢复后可查看原有版本，不会改写图纸。共享地址与原目标一致时，NAS 待传版本会继续发送。</p>
  <div class="stack" id="removedProjects">${rows.map(p=>`<div class="project-row restored ${p.id===selectedId?'chosen':''}">${projectLabel(p)}${btn('projectRestore','恢复并打开','restore','small',p.id)}</div>`).join('')||empty('暂无已移除的项目')}</div>`,
  btn('switch','返回列表')+btn('cancel','完成','','primary'));
 if(selectedId)Array.from($('removedProjects').querySelectorAll('button')).find(b=>b.dataset.id===selectedId)?.focus()
}

async function updateProjectList(p,restore){
 if(!p||restore!==projectRemoved(p.id))throw Error('项目状态已更新，请重新打开项目列表。');
 if(!restore&&nasView.sending&&nasView.queue.items.some(i=>i.project===p.id&&i.id===nasView.sending))
  throw Error('该项目正在上传。请在上传结束后再移除。');
 const switched=restore||p===proj();
 if(restore){
  db.removedProjects=db.removedProjects.filter(id=>id!==p.id);
  db.current=p.id
 }else{
  if(switched)db.current=nextListedProject(p.id)?.id||'';
  (db.removedProjects??=[]).push(p.id)
 }
 await persist({localOnly:true});
 closeModal();
 if(switched){resetView();render()}
 else{
  $('fileRows')?.dispatchEvent(new Event('projectsChanged'));
  queueStatus()
 }
 toast(restore?'已恢复「'+p.name+'」':'已从列表移除「'+p.name+'」，可在「已移除」中恢复。')
}

function emptyWorkspace(){
 $('nav').innerHTML='<button id="remoteNav" data-act="remoteConnect">'+icon('cloud')+'连接远端仓库</button>';
 $('switcher').innerHTML=`<button data-act="switch">${icon('box')}<span class="grow">切换项目</span>${icon('down')}</button>`;
 $('crumb').textContent='项目工作区';
 $('last').textContent='';$('last').onclick=null;$('last').title='';
 $('page').classList.remove('embedded');
 $('page').innerHTML=`<div class="empty-workspace">
  <div class="empty-symbol">${icon('file')}</div><h1>项目列表为空</h1>
  <p class="hint">连接 NAS 共享项目或普通 SW 文件夹，也可以导入本机工程。</p>
  <div class="row wrap">${btn('remoteConnect','连接远端仓库','cloud','primary')}${btn('import','导入本地项目','file')}${removedProjectCount()?btn('projectBin','已移除 ('+removedProjectCount()+')','restore'):''}</div>
  ${previewEnabled()?btn('previewLocal','预览本机 SW 文件','eye','link'):''}</div>`
}
