'use strict';
// Only this signed-in top-level view owns the file picker and the native ticket.
// The sandbox receives pixels through a private port, never a path or a command API.
let previewSession=null;
function previewEnabled(){
 return !!db&&db.swPreview!==false&&!!env?.modules?.some(m=>m.bundled&&m.id==='sw-preview')
}
function previewCard(m){
 const on=previewEnabled();
 return `<div class="pane padded preview-card"><div class="row"><span class="preview-mark">${icon('eye')}</span>
 <div class="grow"><div class="row wrap"><h2>${esc(m.name)}</h2>${tag(on?'已启用':'已停用',on?'good':'gray')}</div><small>内置 MOD　·　v${esc(m.version)}</small></div>
 <div class="row wrap">${btn('previewToggle',on?'停用':'启用','',on?'small':'primary')}${on&&proj()&&!proj().demo?btn('previewLocal','本机文件','file','small'):''}${on?btn('moduleOpen','打开预览','right','primary',m.id):''}</div></div>
 <p>${esc(m.description)}</p><small>按需读取单个文件的只读副本。查看时不启动 SolidWorks，也不写回工作目录。</small></div>`
}
function disposePreview(){
 const s=previewSession;
 if(!s)return;
 previewSession=null;
 s.port.close();
 s.frame.remove();
 rpc('previewClear').catch(()=>{})
}
const previewName=path=>path.split(/[\\/]/).at(-1);
const previewKind=path=>({part:'零件',assembly:'装配体',drawing:'工程图'})[cadKind(path)]||'SW 文件';
function sendPreview(s,state){
 if(s!==previewSession)return;
 s.frame.dataset.state='loading';
 s.port.postMessage({...state,sequence:++s.paint});
}
function previewControls(s,pending){
 if(s!==previewSession)return;
 $('dialog').querySelector('[data-act=previewBrowse]').disabled=pending;
 if(!s.ref)return;
 const active=s.index===-1&&!s.missing&&s.file?'':s.ref.version;
 if(s.pair){
  for(const button of $('previewPair').querySelectorAll('button')){
   button.disabled=!!s.readingList;
   button.setAttribute('aria-pressed',String(button.dataset.id===active))
  }
 }else{
  $('previewRevision').value=active;
  $('previewRevision').disabled=!!s.readingList
 }
}
function drawPreviewFiles(s){
 const root=$('previewFiles');
 const q=$('previewSearch').value.trim().toLowerCase(),type=$('previewType').value;
 let count=0;
 root.innerHTML=s.files.map((entry,i)=>{
  const kind=cadKind(entry.p);
  if(type&&kind!==type||q&&!entry.p.toLowerCase().includes(q))return '';
  count++;
  const path=entry.p,name=previewName(path),folder=path.length===name.length?'':path.slice(0,path.length-name.length-1);
  return `<button type="button" data-act="previewSelect" data-id="${i}" aria-current="${s.index===i}" title="${esc(path)}">
   ${fileIcon(path)}<div class="grow"><b class="ell">${esc(name)}</b><small class="ell">${previewKind(path)} · ${size(entry.size)}${folder?' · '+esc(folder):''}</small></div></button>`
 }).join('')||empty(s.files.length?'没有匹配的文件':'当前没有已保存的模型');
 $('previewCount').textContent=count+' / '+s.files.length;
 root.scrollTop=0
}
function markPreviewFile(s){
 const root=$('previewFiles');
 const active=root.querySelector('[data-id="'+s.index+'"]');
 root.querySelector('[aria-current=true]')?.setAttribute('aria-current','false');
 if(!active)return;
 active.setAttribute('aria-current','true');
 active.scrollIntoView({block:'nearest'})
}
function renderPreview(s){
 if(s!==previewSession)return;
 previewControls(s,false);
 const file=s.file;
 const local=s.index===-1;
 $('previewTitle').textContent=file?file.name:'选择要查看的文件';
 $('previewTitle').title=local?file?.name||'':s.files[s.index]?.p||'';
 $('previewOrigin').textContent=file?(local?'本机文件':s.ref.version+' · 已保存版本'):'只读预览';
 $('previewMeta').textContent=file?[previewKind(file.name),size(file.size)].join(' · '):'';
 const view=$('previewInteractive');
 view.disabled=!file?.ticket||!file.interactive||s.opening;
 view.title=file&&!file.interactive?'交互查看需要安装 64 位 eDrawings':'使用 eDrawings 打开当前只读副本';
 view.textContent=s.opening?'正在打开…':'交互查看';
 $('previewStatus').textContent=!file?'仅在本机读取，不启动 SolidWorks。':s.opening?'正在加载 eDrawings…':
  !file.interactive?'交互查看需要安装 64 位 eDrawings。':cadKind(file.name)==='drawing'?'交互查看可平移、缩放和切换图纸页。':
  cadKind(file.name)==='assembly'?'交互查看可旋转装配体。外部引用和配合请在 SW 中核对。':'交互查看可旋转模型和切换标准视角。';
 if(file)sendPreview(s,{type:'image',png:file.png||'',notice:file.notice||'',drawing:cadKind(file.name)==='drawing',interactive:file.interactive});
 else sendPreview(s,{type:'empty'})
}
async function switchPreviewRevision(s,version){
 if(!s||s!==previewSession||s.project!==proj()||!s.ref)return;
 const commit=byId(version);
 if(!commit||s.readingList||s.pair&&!s.pair.includes(version))return;
 const path=s.files[s.index]?.p||s.missing||'';
 const serial=++s.serial;
 s.readingList=true;
 s.ref=refOf(commit);s.index=-1;s.files=[];s.file=null;s.opening=false;s.missing=path;
 $('previewInteractive').disabled=true;$('previewInteractive').textContent='交互查看';
 $('previewOrigin').textContent=version+' · 已保存版本';
 $('previewTitle').textContent='正在读取版本文件…';$('previewTitle').title='';$('previewMeta').textContent='';
 $('previewStatus').textContent='切换预览不会改变工作分支。';
 $('previewSearch').value=$('previewType').value='';
 $('previewFiles').replaceChildren();$('previewCount').textContent='';
 previewControls(s,true);
 sendPreview(s,{type:'loading'});
 try{
  await rpc('previewClear');
  if(s!==previewSession||s.serial!==serial)return;
  const files=(await rpc('files',s.ref)).filter(f=>swPreviewable(f.p));
  if(s!==previewSession||s.serial!==serial)return;
  s.readingList=false;
  s.files=sortPreviewFiles(files);
  const i=path?s.files.findIndex(f=>fileKey(f.p)===fileKey(path)):0;
  drawPreviewFiles(s);
  if(i>=0&&s.files.length)return selectPreview(s,i);
  $('previewTitle').textContent=path?previewName(path):'此版本没有可预览的 SW 原生文件';
  $('previewTitle').title=path;
  sendPreview(s,{type:'missing',notice:path?'请选择左侧其他文件，或切换到包含此文件的版本。':'交换文件仍会保存在版本中，可取出副本后用 CAD 软件打开。'})
 }catch(e){
  if(s!==previewSession||s.serial!==serial)return;
  $('previewTitle').textContent='版本读取失败';
  $('previewStatus').textContent=e.message;
  sendPreview(s,{type:'error',notice:'请重试或切换到其他版本。'})
 }finally{
  if(s===previewSession&&s.serial===serial){s.readingList=false;previewControls(s,false)}
 }
}
function sortPreviewFiles(files){
 const rank={assembly:0,part:1,drawing:2};
 const order=new Intl.Collator('zh-CN',{numeric:true});
 return files.sort((a,b)=>rank[cadKind(a.p)]-rank[cadKind(b.p)]||order.compare(a.p,b.p))
}
async function selectPreview(s,index,testSample){
 if(!s||previewSession!==s||s.readingList)return;
 const local=index===-1,entry=s.files[index];
 if(!local&&!entry)return;
 const serial=++s.serial;
 const previous=s.index;
 if(!local){s.file=null;s.missing=entry.p}
 s.index=index;s.opening=false;
 previewControls(s,true);
 $('previewInteractive').disabled=true;$('previewInteractive').textContent='交互查看';
 $('previewTitle').textContent=local?'选择本机文件…':previewName(entry.p);
 $('previewTitle').title=local?'':entry.p;
 $('previewOrigin').textContent=local?'本机文件':s.ref.version+' · 已保存版本';
 $('previewMeta').textContent='';
 $('previewStatus').textContent='正在准备只读副本…';
 $('formerr').textContent='';
 markPreviewFile(s);
 sendPreview(s,{type:'loading'});
 try{
  const result=local?await rpc('previewLocal',env.test?{sample:testSample||''}:{}):
   await rpc('previewVersion',{...s.ref,relative:entry.p,hash:entry.h});
  if(s!==previewSession||serial!==s.serial)return;
  if(!result){
   if(previous>=0&&!s.file)return selectPreview(s,previous);
   s.index=previous;
   if(previous===-1&&s.missing&&!s.file&&s.ref)return switchPreviewRevision(s,s.ref.version)
  }else{s.file=result;if(local)s.missing=''}
  renderPreview(s);
  markPreviewFile(s)
 }catch(e){
  if(s!==previewSession||serial!==s.serial)return;
  s.file=null;
  if(local)s.missing='';
  previewControls(s,false);
  $('previewStatus').textContent=e.message;
  $('previewTitle').textContent=local?'本机文件':previewName(entry.p);
  $('previewInteractive').textContent='交互查看';
  sendPreview(s,{type:'error',notice:'请检查下方提示，或重新选择文件。'});
 }
}
async function interactivePreview(){
 const s=previewSession;
 if(!s?.file?.ticket||!s.file.interactive||s.opening||$('previewInteractive').disabled)return;
 const seq=s.serial;
 s.opening=true;
 const b=$('previewInteractive');
 b.disabled=true;b.textContent='正在打开…';$('formerr').textContent='';
 $('previewStatus').textContent='正在加载 eDrawings…';
 try{
  const result=await rpc('previewView',{ticket:s.file.ticket});
  if(s!==previewSession||seq!==s.serial)return;
  $('previewStatus').textContent=result.engine+' 已加载只读副本。切换文件或关闭预览时会一并关闭。';
  return result
 }catch(e){
  if(s===previewSession&&seq===s.serial)$('previewStatus').textContent=e.message;
 }finally{
  if(s===previewSession&&seq===s.serial){s.opening=false;b.disabled=false;b.textContent='交互查看'}
 }
}
async function openModelPreview(requested='',local=false,pair=null,version=''){
 if(!previewEnabled())throw Error('请先在「扩展模块」启用 SW 模型预览。');
 const project=proj(),snapshot=!local&&project&&!project.demo?(version?byId(version):current()):null;
 if(version&&!snapshot)throw Error('评审版本已变化，请刷新后重试。');
 const ref=snapshot?refOf(snapshot):null;
 const {files,content}=await wait('正在读取预览模块…',async()=>{
  const content=await rpc('moduleContent',{module:'sw-preview'});
  const files=ref?(await rpc('files',ref)).filter(f=>swPreviewable(f.p)):[];
  return {files,content}
 });
 if(project!==proj()||!db)return;
 sortPreviewFiles(files);
 const target=requested||(focusFile&&swPreviewable(focusFile)?focusFile:'');
 const initial=files.findIndex(f=>fileKey(f.p)===fileKey(target));
 if(requested&&initial<0)throw Error('此版本没有所选文件，请刷新文件列表。');
 modal('SW 模型预览',`<div id="previewPane" class="${ref?'':'local-only'}">
 <aside class="preview-browser" ${ref?'':'hidden'}>
  <div class="preview-tools"><div class="row"><b>SW 原生文件</b><span class="grow"></span><small id="previewCount"></small></div>
  <input id="previewSearch" type="search" placeholder="按名称或路径查找" aria-label="查找模型">
  <select id="previewType" aria-label="文件类型"><option value="">全部类型</option><option value="assembly">装配体</option><option value="part">零件</option><option value="drawing">工程图</option></select></div>
  <div id="previewFiles" class="scroll"></div>
 </aside>
 <section class="preview-viewer">
  <div class="row preview-head"><div class="grow"><h3 id="previewTitle" class="ell"></h3><div class="row"><small id="previewOrigin"></small><small id="previewMeta"></small></div></div>
   ${btn('previewBrowse','选择本机文件','file','small')}<button id="previewInteractive" class="primary small" data-act="previewView" disabled>交互查看</button></div>
  <div id="previewFrame"></div>
  <div class="row preview-foot">${tag('只读','good','ok')}<small id="previewStatus" role="status"></small></div>
 </section></div>`);
 const title=$('dialog').querySelector('.dhead h2');
 const choices=ref&&!pair?project.commits.slice().reverse().map(c=>
  '<option value="'+esc(c.id)+'" '+(c.id===ref.version?'selected':'')+'>'+esc(c.id+' · '+branch(c.b).name+'　'+c.title)+'</option>').join(''):'';
 title.insertAdjacentHTML('afterend',pair?
  '<div id="previewPair" role="group" aria-label="切换评审预览">'+btn('previewCompare','基准 '+pair[0],'','small',pair[0])+btn('previewCompare','评审 '+pair[1],'','small',pair[1])+'</div><span class="grow"></span>':ref?
  '<select id="previewRevision" class="grow" title="仅切换预览版本，不改变工作分支" aria-label="切换预览版本"><option value="" disabled>本机文件 · 选择版本返回</option>'+choices+'</select><span class="grow preview-spacer"></span>':
  '<span class="grow ell muted">预览本机文件</span>');
 $('dialog').querySelector('.dhead button').setAttribute('aria-label','关闭预览');
 const frame=document.createElement('iframe');
 frame.title='SW 文件预览图';frame.sandbox='allow-scripts';
 const channel=new MessageChannel();
 const s=previewSession={frame,files,ref,project,pair,index:-1,file:null,port:channel.port1,serial:0,paint:0,readingList:false,opening:false,missing:''};
 s.port.onmessage=e=>{
  if(previewSession!==s)return;
  if(e.data==='close')closeModal();
  else if(e.data?.sequence===s.paint){
   if(['painted','empty','error'].includes(e.data.state))frame.dataset.state=e.data.state;
   if(Number.isFinite(e.data.zoom))frame.dataset.zoom=e.data.zoom
  }
 };
 frame.addEventListener('load',()=>{
  if(s!==previewSession)return;
  const css=getComputedStyle(document.documentElement);
  frame.contentWindow.postMessage({type:'preview-init',dark:document.documentElement.classList.contains('dark'),
   accent:css.getPropertyValue('--blue'),font:db.skin.font,test:env.test},'*',[channel.port2]);
 },{once:true});
 frame.srcdoc=content;$('previewFrame').append(frame);
 if(ref&&!pair)$('previewRevision').onchange=e=>run(()=>switchPreviewRevision(s,e.target.value));
 $('previewSearch').oninput=$('previewType').onchange=()=>drawPreviewFiles(s);
 drawPreviewFiles(s);renderPreview(s);
 if(local||!ref)return selectPreview(s,-1);
 if(!files.length||target&&initial<0){
  s.missing=target;
  return switchPreviewRevision(s,ref.version)
 }
 return selectPreview(s,initial>=0?initial:0)
}
async function previewAction(a,id){
 if(a==='previewToggle'){
  const on=!previewEnabled();
  if(!on){if(previewSession)closeModal();await rpc('previewClear')}
  db.swPreview=on;await persist({localOnly:true});render();return
 }
 if(!previewEnabled())return;
 switch(a){
 case 'previewVersion':return openModelPreview();
 case 'previewChange':{
  const m=meetingState;
  const change=m.ready&&m.project===proj()?.id&&m.rows.find(r=>r.p===id);
  if(!change)throw Error('评审清单已变化，请刷新后重试。');
  return openModelPreview(id,false,[m.left,m.right],change.after?m.right:m.left)
 }
 case 'previewCompare':return switchPreviewRevision(previewSession,id);
 case 'previewFile':{
  const file=codeFiles[Number(id)];
  if(!file)throw Error('文件列表已变化，请刷新后重试。');
  return openModelPreview(file.p)
 }
 case 'previewLocal':return openModelPreview('',true);
 case 'previewSelect':return selectPreview(previewSession,Number(id));
 case 'previewBrowse':return selectPreview(previewSession,-1);
 case 'previewView':return interactivePreview()
 }
}
