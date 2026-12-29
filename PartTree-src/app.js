'use strict';
const $=id=>document.getElementById(id), esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const paths={
 up:'M12 20V4m-7 7 7-7 7 7',
 cloud:'M7 18H6a5 5 0 0 1-.7-9.95A7 7 0 0 1 18.7 9a4.5 4.5 0 0 1-.2 9H17M12 11v10m-4-4 4 4 4-4',
 eye:'M2 12C4 7 8 5 12 5s8 2 10 7c-2 5-6 7-10 7S4 17 2 12Z M15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0',
 more:'M5 12a1 1 0 1 0 2 0 1 1 0 1 0-2 0M11 12a1 1 0 1 0 2 0 1 1 0 1 0-2 0M17 12a1 1 0 1 0 2 0 1 1 0 1 0-2 0',
 restore:'M3 10a9 9 0 1 1 2 8M3 4v6h6M12 7v5l3 2',
 sw:'M12 2 4 5v6c0 5 4 9 8 11 4-2 8-6 8-11V5l-8-3Zm-4 9 3 3 5-6',
 meeting:'M9 3H4v18h5M15 3h5v18h-5M12 2v20M7 8l-2 2 2 2M17 12l2 2-2 2',
 nas:'M3 3h18v7H3zM3 14h18v7H3zM6 6.5h1m3 0h1M6 17.5h1m3 0h1',
 tree:'M6 7v9a3 3 0 1 0 2 0M3 5a3 3 0 1 0 6 0 3 3 0 1 0-6 0M16 6a3 3 0 1 0 6 0 3 3 0 1 0-6 0M19 9c0 6-12 2-12 7',
 box:'m12 2 9.5 5.4v10L12 23l-9.5-5.6v-10L12 2Zm0 11 9.5-5.6M12 13 2.5 7.4M12 13v9.5M7 5l9.5 5.4',
 file:'M3 5a2 2 0 0 1 2-2h5l3 3h6a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2ZM3 10h18',
 check:'M4 5h16v16H4zM9 3h6v4H9zM8 14l3 3 5-6',
 tasks:'M3 4h18v16H3zM9 4v16M15 4v16M6 8v4M12 8v7M18 8v2',
 demo:'M21 12a9 9 0 1 0-18 0 9 9 0 1 0 18 0M10 8l6 4-6 4Z',
 settings:'M10 2h4l.7 2.6 2.4 1.3 2.5-.7 2 3.5-1.9 1.9v2.8l1.9 1.9-2 3.5-2.5-.7-2.4 1.3L14 22h-4l-.7-2.6-2.4-1.3-2.5.7-2-3.5 1.9-1.9v-2.8L2.4 8.7l2-3.5 2.5.7 2.4-1.3ZM15.5 12a3.5 3.5 0 1 0-7 0 3.5 3.5 0 0 0 7 0',
 feedback:'M4 3h16a1 1 0 0 1 1 1v12a1 1 0 0 1-1 1H9l-5 4v-4H3V4a1 1 0 0 1 1-1ZM7 8h10M7 12h6',
 exit:'M12 2v10M6 5a9 9 0 1 0 12 0', refresh:'M21 4v6h-6M3 20v-6h6M20.5 10A9 9 0 0 0 4 7M3.5 14A9 9 0 0 0 20 17',
 trash:'M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7m4-7v7',
 down:'m7 10 5 5 5-5', right:'m10 7 5 5-5 5', plus:'M5 12h14M12 5v14',close:'M6 6l12 12M6 18 18 6',
 search:'M17 10a7 7 0 1 0-14 0 7 7 0 1 0 14 0M15 15l6 6',ok:'m4 12 5 5L20 6',
 save:'M12 15V3M7 8l5-5 5 5M4 14v6h16v-6',copy:'M12 2v13m-5-5 5 5 5-5M4 14v6h16v-6',
 tag:'M3 3h9l10 10-9 9L3 12ZM8 8h.01',clock:'M21 12a9 9 0 1 0-18 0 9 9 0 1 0 18 0M12 6v6l4 2',
 merge:'M5 2v15M2 19a3 3 0 1 0 6 0 3 3 0 1 0-6 0M16 18a3 3 0 1 0 6 0 3 3 0 1 0-6 0M19 15C19 9 5 14 5 5'
};
const icon=k=>k?`<svg class="icon" viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round"><path d="${paths[k]}"/></svg>`:'';
const btn=(a,t,i='',cls='',id='')=>`<button type="button" data-act="${a}" class="${cls}" data-id="${esc(id)}">${icon(i)}${esc(t)}</button>`;
const tag=(s,c='',i='')=>`<span class="tag ${c}">${icon(i)}<span class="ell">${esc(s)}</span></span>`;
const field=(title,s)=>`<label class="field"><span>${esc(title)}</span>${s}</label>`;
const empty=s=>`<div class="empty">${esc(s)}</div>`;
const now=()=>new Date().toISOString(), uid=()=>crypto.randomUUID?.()||Array.from(crypto.getRandomValues(new Uint32Array(4)),x=>x.toString(16).padStart(8,'0')).join('');
const stableCollabId=name=>{let h=2166136261;for(const ch of String(name||'项目')){h^=ch.charCodeAt(0);h=Math.imul(h,16777619)}return 'p-'+(h>>>0).toString(16)};
const fmt=t=>new Intl.DateTimeFormat('zh-CN',{month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',hourCycle:'h23'}).format(new Date(t)).replace('/','-');
const size=n=>n<1024?n+' B':n>=1048576?(n/1048576).toFixed(2)+' MB':Math.max(1,Math.round(n/1024))+' KB';
const colors=['#367bec','#119784','#9762d4','#d8872e','#d1577a','#347eaa'];
const presets=['#225cba','#0f776c','#f2a654'].map((accent,i)=>({format:'PartTree.Skin.1',accent,background:['#e5edf7','#d7ebe5','#202935'][i],mode:['light','light','dark'][i],font:[14,14,13][i],density:['standard','relaxed','compact'][i]}));
let db, env, page='tree',selected='',filter='',focusFile='',query='',bookmarkOnly=false,err='',lastTime='',seq=0,pending=new Map(),busy=false,toastTimer,versionOfView=0,codeFiles=[],watching=false,collabBusy=false,collabLast=0;
const rpc=(cmd,data={},progress=null)=>new Promise((resolve,reject)=>{
 const id=++seq;
 if(data.request&&cmd.startsWith('remote'))progress=update=>remoteProgress(data.request,update);
 pending.set(id,{resolve,reject,progress});
 try{window.chrome.webview.postMessage({...data,cmd,id,meter:progress?'yes':'no'})}
 catch(e){pending.delete(id);reject(e)}
});
const receiveTransfer=(id,data)=>pending.get(id)?.progress?.(data);
window.chrome.webview.addEventListener('message',e=>{
 if(e.data.openRemote){run(()=>openRemoteNotice(e.data.openRemote));return}
 if(e.data.transfer){receiveTransfer(e.data.id,e.data.transfer);return}
 if(e.data.swState){receiveSw(e.data.swState);return}
 if(e.data.authStage){loginProgress(e.data.authStage,e.data.seconds);return}
 const {id,error,result,tick}=e.data;
 if(e.data.localChanges){
  if(proj()?.auto&&!proj().demo&&!document.body.classList.contains('locked')&&!watching&&!busy&&!saving&&!$('dialog').open&&Date.now()-lastWatchError>5000)run(()=>scan(true));
  return
 }
 if(tick){
  if(db&&!document.body.classList.contains('locked')&&!busy&&!saving&&!$('dialog').open){
   if(!watching)run(async()=>{
    if(proj()?.auto&&!proj().demo)await scan(true);
    if(env&&!$('dialog').open){run(()=>remoteTick());await serviceNas();await collabTick()}
   })
  }
  return
 }
 const a=pending.get(id);if(a){pending.delete(id);if(error)a.reject(Error(error));else a.resolve(result)}
});
function toast(s){clearTimeout(toastTimer);$('toast').textContent=s;$('toast').hidden=false;toastTimer=setTimeout(()=>$('toast').hidden=true,3900)}
function warn(ex){console.error(ex);const msg=ex?.message||String(ex);if($('dialog').open&&$('formerr'))$('formerr').textContent=msg;else toast(msg)}
async function run(fn){try{return await fn()}catch(e){warn(e)}}
async function wait(text,fn){
 if(busy) throw Error('正在处理其他操作，请稍等。');
 busy=true;
 const overlay=$('busy'),meter=$('taskProgress'),d=$('dialog');
 const controls=d.open?[...d.querySelectorAll('button:enabled,input:enabled,select:enabled,textarea:enabled')]:[];
 controls.forEach(el=>el.disabled=true);
 // A modal dialog is in the browser's top layer. Put the progress view
 // inside it, otherwise a long upload can be hidden behind its own form.
 if(d.open){d.setAttribute('aria-busy','true');d.append(overlay)}
 overlay.hidden=false;
 try{
  showTransfer(meter,{stage:text});
  return await fn(update=>showTransfer(meter,update))
 }finally{
  busy=false;overlay.hidden=true;meter.replaceChildren();
  if(overlay.parentElement!==document.body)document.body.append(overlay);
  controls.forEach(el=>el.disabled=false);d.removeAttribute('aria-busy')
 }
}
function modal(title,body,actions=''){
 if($('dialog').open)closeModal();
 $('dialog').innerHTML=`<div class="dhead row between"><h2>${esc(title)}</h2>${btn('cancel','','close','icon-btn')}</div><div class="body">${body}</div><div class="error" role="alert" id="formerr"></div>${actions?'<div class="actions">'+actions+'</div>':''}`;
 $('dialog').showModal();if(guide)markGuideDialog();$('dialog').querySelector('input[type=text],textarea')?.focus();
}
function closeModal(){
 if(!$('dialog').open)return;
 if(!remoteClose())return;
 if($('dialog').querySelector('[data-act=nasFetchOK]'))nasView.fetch=null;
 if(typeof disposePreview==='function')disposePreview();
 if($('dialog').querySelector('#mode'))skin(db.skin);
 $('dialog').close()
}
$('dialog').addEventListener('cancel',e=>{
 e.preventDefault();if(busy||saving)return;
 const trashBack=$('dialog').querySelector('[data-act=trashBack]');
 if(trashBack)return removedProjectList(trashBack.dataset.id);
 const back=$('dialog').querySelector('[data-act=projectBack]');
 if(back)projectPicker(back.dataset.id);else closeModal()
});
const confirmButtons=(a,t)=>btn('cancel','取消')+btn(a,t,'','primary');
const proj=()=>db?.projects.find(p=>p.id===db.current&&!projectRemoved(p.id)), byId=id=>proj().commits.find(c=>c.id===id), branch=id=>proj().branches.find(b=>b.id===id), work=()=>branch(proj().work), current=()=>byId(selected)||byId(work().head);
const who=()=>proj().demo?'设计师 A':env.user;
const ownerOf=p=>p.demo?p.owner||'项目负责人':!p.owner||['设计师 A','设计师 B','项目负责人'].includes(p.owner)?env.user:p.owner;
const isOwner=p=>p.demo||ownerOf(p).toLowerCase()===env.user.toLowerCase();
function requireOwner(p){
 if(!isOwner(p))throw Error('仅项目负责人 '+ownerOf(p)+' 可审核或发布。请向负责人共享送审版本。')
}
const decisionUser=p=>p.demo?ownerOf(p):env.user;
window.taskIdentity=()=>({demo:!!proj().demo,login:who(),owner:ownerOf(proj()),canReview:isOwner(proj())});
const codeRule=(pattern,value='')=>!pattern||rpc('codeRule',{pattern,value});
function sample(){
 const p={id:'sample',demo:true,name:'手持终端',work:'a',auto:false,owner:'项目负责人',codePattern:'^PT-[0-9]{2}-[0-9]{3}$',codes:[],commits:[],reviews:[],releases:[],
 branches:[{id:'main',name:'主线',head:'R13'},{id:'a',name:'上壳优化',head:'S08',base:'R13'},{id:'b',name:'支架减重',head:'S07',base:'R12'},{id:'c',name:'接口调整',head:'S04',base:'R12'}]};
 const files=['终端总装.SLDASM','上壳.SLDPRT','下壳.SLDPRT','控制板支架.SLDPRT','上壳.SLDDRW','密封圈.SLDPRT','支架.SLDDRW'];
 p.files=files.map((f,i)=>({p:f,size:612003+i*250632,h:'sample'+i}));
 p.codes=files.map((f,i)=>({p:f,code:'PT-02-0'+(10+i),id:'PT-'+('0000000'+(5201+i)).slice(-8)}));
 const rows=[
 ['R11','main','导入手持终端初始装配','项目负责人',[],[0,1,2,3,4,5,6]],
 ['R12','main','确认整机装配间隙','项目负责人',['R11'],[0,2]],
 ['S03','c','调整 USB-C 接口中心位置','设计师 B',['R12'],[1]],
 ['S04','c','更新接口开孔与标注','设计师 B',['S03'],[1,4]],
 ['S05','b','减小支架加强筋厚度','设计师 B',['R12'],[3]],
 ['R13','main','合入接口调整方案','项目负责人',['R12','S04'],[0,1,4]],
 ['S06','a','修正上壳卡扣配合间隙','设计师 A',['R13'],[1]],
 ['S07','b','优化支架减重孔布局','设计师 B',['S05'],[3,6]],
 ['S08','a','调整上壳开孔与圆角','设计师 A',['S06'],[1,4,0]]];
 rows.forEach(([id,b,title,user,parents,nums],i)=>p.commits.push({id,b,title,user,parents,time:new Date(Date.now()-(rows.length-i)*4200000).toISOString(),key:id,count:7,bytes:9537250,changes:nums.map(j=>({p:files[j],op:i?'修改':'新增'}))}));
 p.reviews=[{id:'first',ref:'S08',base:'R13',status:'待审核',time:p.commits.at(-1).time}];
 p.releases=[{name:'V1.0 · 首轮打样',ref:'R12',time:p.commits[1].time}];
 return p;
}
let saved='',saving=false;
const gitCache=new Map();
const canMigrate=()=>env.legacy&&!db.projects.some(p=>!p.demo);
const refOf=c=>({key:c.key,version:c.id,project:proj().id});
const oidOf=c=>db.git?.[proj().id]?.[c.id]||'';
async function loadLog(p){
 if(p.demo)return;
 gitCache.delete(p.id);
 const result=await rpc('gitLog',{project:p.id});
 gitCache.set(p.id,result);
 return result
}
async function openLog(){
 const p=proj(), c=current();
 const log=await wait('正在读取 Git 分支与标签…',()=>loadLog(p));
 const ids=db.git[p.id];
 const h=Object.keys(log.parents).length;
 modal('Git 版本库',`<div class="row">${tag('已核对','good','ok')}<b>${esc(log.version)}</b></div>
  <div class="note"><b>${h} 次提交　·　${publishedBranches(p).length} 条分支　·　${p.releases.length} 个发布标签</b><br>${esc(log.path)}</div>
  <div><b>${esc(c.id)}　${esc(c.title)}</b><div class="mono muted" style="word-break:break-all">${esc(oidOf(c))}</div>
  ${fact('父版本',log.parents[c.id].join(' + ')||'初始快照')}</div>
  <div class="stack">${publishedBranches(p).map(b=>'<div class="row">'+icon('tree')+'<span class="grow ell">'+esc(b.name)+'</span><span class="mono">'+esc(log.heads[b.id])+' · '+esc(ids[log.heads[b.id]].slice(0,9))+'</span></div>').join('')}
  ${p.releases.map((r,i)=>'<div class="row">'+icon('tag')+'<span class="grow ell">'+esc(r.name)+'</span><span class="mono">release/'+String(i+1).padStart(4,'0')+' → '+esc(r.ref)+'</span></div>').join('')}</div>
  <p class="hint">Git 管理版本关系与清单。CAD 文件保存在本机对象库中，备份时请复制整个 vault 目录。请只通过 PartTree 提交与发布。</p>`,btn('githubSettings','GitHub 联动','tree')+btn('openData','存档目录','file')+btn('cancel','完成','','primary'))
}
async function githubSettings(){
 const p=proj(),info=await wait('正在读取 GitHub 配置…',()=>rpc('githubInfo',{project:p.id}));
 modal('GitHub 联动',`<p>同步当前项目的 Git 分支、提交历史和正式版标签。</p>
 ${field('GitHub 仓库地址','<input type="text" id="githubRemote" maxlength="300" spellcheck="false" placeholder="https://github.com/组织/仓库.git">')}
 <p class="hint">项目推送与软件反馈分开。HTTPS 使用当前 GitHub 账号，SSH 使用本机密钥。</p>
  <div class="note">CAD 文件本体继续由 NAS 管理，本功能不会上传 SolidWorks 文件。</div>`,btn('cancel','取消')+btn('githubCheck','测试远端')+btn('githubSave','保存地址')+btn('githubPush','保存并推送','','primary'));
 $('githubRemote').value=info.remote||'';
}
async function persist({localOnly=false,upload=null,progress=null}={}){
 if(saving)throw Error('正在保存，请稍后再试。');
 saving=true;
 const value=JSON.stringify(db);
 try{
  db.git=upload?await rpc('uploadWork',{value,...upload},progress):await rpc('save',{value});saved=JSON.stringify(db);if(!localOnly)queueCollabPublish();
  const p=proj(),log=p&&gitCache.get(p.id);
  if(p&&!p.demo&&(!log||Object.keys(log.parents).length!==p.commits.length||Object.keys(log.refs).length!==publishedBranches(p).length+p.releases.length)){
   try{await loadLog(p)}catch(e){err=e.message;warn(e)}
  }
 }catch(e){if(saved)db=JSON.parse(saved);throw Error((upload?'上传失败。':'保存失败。')+e.message)}
 finally{saving=false}
}
function collabEnabled(){return !!env?.nas&&!!proj()&&!proj().demo&&!proj().remoteClone}
function collabKey(p){if(!p)return '';if(!p.collabId)p.collabId=stableCollabId(p.name);return p.collabId}
function collabPayload(){const p=proj(),main=p?.branches?.find(x=>x.id==='main');return p&&{project:collabKey(p),name:p.name,owner:ownerOf(p),head:main?.head||'',revision:p.collabRevision||0,tasks:JSON.stringify(p.tasks??null),reviews:JSON.stringify(p.reviews||[])}}
// A reply may arrive after a switch, removal, login or address change.
// Retain the originating project instead of looking up the new selection.
const collabWrites=new Map();
function collabContext(p,generation){
 return !!db&&!!env&&db.projects.includes(p)&&!projectRemoved(p.id)&&generation===nasView.generation
}
async function queueCollabPublish(){
 if(!collabEnabled())return;
 const p=proj();
 collabWrites.set(p,{generation:nasView.generation,payload:collabPayload()});
 if(collabBusy)return;
 collabBusy=true;
 try{
  while(collabWrites.size){
   const [target,{generation,payload}]=collabWrites.entries().next().value;
   collabWrites.delete(target);
   if(!collabContext(target,generation))continue;
   try{
    payload.revision=target.collabRevision||0;
    const result=await rpc('collabSave',payload);
    if(!collabContext(target,generation)||!result)continue;
    if(Number.isFinite(result.revision))target.collabRevision=result.revision;
    target.collabUpdatedBy=result.updatedBy||env.user;target.collabUpdatedAt=result.updatedAt||now();
    target.collabQueued=!!result.queued;target.collabError=result.error||''
   }catch(e){if(collabContext(target,generation))target.collabError=e.message}
  }
 }finally{collabBusy=false}
}
function applyCollab(remote){
 if(!remote||!remote.revision)return false;const p=proj();if(!p||p.demo)return false;
 const rev=Number(remote.revision)||0;if(rev<(p.collabRevision||0))return false;
 try{if(remote.tasks&&remote.tasks!=='null'&&rev>(p.collabRevision||0))p.tasks=JSON.parse(remote.tasks);p.collabReviews=remote.reviews?JSON.parse(remote.reviews):[];}catch(e){p.collabError='NAS 协作数据格式无效。';return false}
 p.collabRevision=rev;p.collabUpdatedBy=remote.updatedBy||'';p.collabUpdatedAt=remote.updatedAt||'';p.collabQueued=!!remote.queued;p.collabError=remote.error||'';saved=JSON.stringify(db);return true;
}
async function syncCollabRead(){
 if(!collabEnabled())return false;
 const p=proj(),generation=nasView.generation,key=collabKey(p);
 try{
  const remote=await rpc('collabRead',{project:key});
  if(!collabContext(p,generation)||proj()!==p||remote?.projectId!==key||saving)return false;
  const changed=applyCollab(remote);
  if(changed&&page==='tasks'&&!$('dialog').open)render();
  return changed
 }catch(e){if(collabContext(p,generation))p.collabError=e.message;return false}
}
async function collabTick(){
 if(!collabEnabled()||collabBusy||Date.now()-collabLast<25000)return;collabLast=Date.now();
 const p=proj(),generation=nasView.generation;
 try{
  await rpc('collabFlush',{project:collabKey(p)});
  if(collabContext(p,generation)&&proj()===p)await syncCollabRead()
 }catch(e){if(collabContext(p,generation))p.collabError=e.message}
}
window.taskVersions=()=>proj().commits.slice().reverse().map(c=>({id:c.id,title:c.title}));
window.openTaskVersion=id=>{if(byId(id))run(()=>action('show',id))};
window.readTasks=()=>proj().tasks?structuredClone(proj().tasks):null;
window.saveTasks=async data=>{proj().tasks=structuredClone(data);await persist();return true};
window.taskCollab=()=>{const p=proj();return {enabled:collabEnabled(),revision:p?.collabRevision||0,updatedBy:p?.collabUpdatedBy||'',updatedAt:p?.collabUpdatedAt||'',queued:!!p?.collabQueued,error:p?.collabError||''}};
window.isDemo=()=>!!proj().demo;window.projectName=()=>proj().name;
function skin(s){
 const dark=s.mode==='dark'||(s.mode==='system'&&matchMedia('(prefers-color-scheme: dark)').matches);
 const r=document.documentElement;r.classList.toggle('dark',dark);
 let hex=s.accent;
 const lum=k=>[1,3,5].map(i=>parseInt(k.slice(i,i+2),16)).reduce((a,v,i)=>a+v*[.299,.587,.114][i],0);
 // Keep custom text colors legible on the workspace and on primary controls.
 const tint=(k,f,t)=>'#'+k.slice(1).match(/../g).map(x=>Math.round(t+parseInt(x,16)*f).toString(16).padStart(2,'0')).join('');
 if(dark&&lum(hex)<155)hex=tint(hex,.36,160);
 if(!dark&&lum(hex)>110)hex=tint(hex,110/lum(hex),0);
 for(const [k,v] of Object.entries({blue:hex,on:lum(hex)>146?'#10243b':'white',fs:s.font+'px',panel:s.background,rh:({compact:63,standard:76,relaxed:86}[s.density])+'px'}))r.style.setProperty('--'+k,v);
}
async function preferences(){skin(db.skin);await rpc('prefs',{tray:db.tray?'yes':'no',interval:db.interval})}
function resetView(){page='tree';filter=focusFile=query='';bookmarkOnly=false;selected=proj()?work().head:'';lastTime=err=''}
const sections={tree:'版本历史',file:'项目文件',meeting:'设计评审',check:'审核与发布',tasks:'任务大厅',nas:'NAS 共享',sw:'SW 保存保护',modules:'扩展模块'};
function branchWorkStatus(p,b,lookup=new Map(p.commits.map(c=>[c.id,c]))){
 const pending=p.reviews.filter(r=>r.status==='待审核'&&lookup.get(r.ref)?.b===b.id).length;
 let head=lookup.get(b.head),autos=0;
 while(head?.auto&&head.b===b.id&&autos<p.commits.length){autos++;head=lookup.get(head.parents[0])}
 const stale=b.id!=='main'&&b.base!==p.branches.find(x=>x.id==='main').head;
 return {count:p.commits.filter(c=>c.b===b.id).length,pending,autos,stale};
}
function engineeringSummary(p){
 const main=branch('main'),pending=p.reviews.filter(r=>r.status==='待审核').length,head=byId(work().head);
 const {autos:autoCount,stale}=branchWorkStatus(p,work());
 const files=(head?.changes||[]).map(x=>x.p),types={part:0,assembly:0,drawing:0,exchange:0,other:0};
 files.forEach(f=>{const k=cadKind(f);if(k in types)types[k]++});
 const warnings=[];
 if(stale)warnings.push('主线已更新，送审前请对比');
 if(pending)warnings.push(pending+' 项待审核');
 if(autoCount)warnings.push(autoCount+' 个小版本待整理');
 if(types.assembly)warnings.push('请复核装配引用和配套图纸');
 return {main,pending,autoCount,head,files,types,warnings,release:p.releases.find(r=>r.ref===main.head)};
}
function engineeringModal(){
 const p=proj(),s=engineeringSummary(p),counts=`${s.types.part} 零件 · ${s.types.assembly} 装配体 · ${s.types.drawing} 工程图${s.types.exchange?' · '+s.types.exchange+' 份交换文件':''}${s.types.other?' · '+s.types.other+' 份配套文件':''}`;
 const warnings=s.warnings.length?s.warnings.map(x=>tag(x,'amber','clock')).join(' '):tag('暂无提醒','good','ok');
 modal('工程摘要',`<div class="engineering-summary"><div class="metric"><small>主线</small><b>${esc(s.main.head)}</b><span>${esc(s.release?.name||'当前主线未发布')}</span></div><div class="metric"><small>${work().draft?'工作副本 · 未建分支':'当前工作分支'}</small><b>${esc(work().name)}</b><span>${esc(s.head.id)} · 共 ${s.head.count} 个文件</span></div><div class="metric"><small>本节点文件变更</small><b>${s.files.length} 项</b><span>${esc(counts)}</span></div><div class="metric"><small>项目待审核</small><b>${s.pending} 项</b><span>${s.autoCount?'旧版小版本待整理 '+s.autoCount+' 个':'待上传 '+(localDiff()?.changes.length||0)+' 项'}</span></div></div><h3>工程门禁提示</h3><div class="row wrap">${warnings}</div><p class="hint">文件统计基于工作目录对应的已存版本，待上传变更另计。请在 SolidWorks 中复核实际装配关系、尺寸、公差和工程图。</p>`,btn('engineeringReview','打开审核','check')+btn('engineeringFiles','查看当前文件','file')+btn('cancel','完成','','primary'));
}
function shortcutModal(){
 modal('工程师快捷操作','<div class="shortcut-list"><div><kbd>Ctrl</kbd> + <kbd>K</kbd><span>打开本窗口</span></div><div><kbd>F5</kbd><span>检查当前工作目录</span></div><div><kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>R</kbd><span>回到版本历史并刷新</span></div><div><kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>V</kbd><span>核对并上传变更</span></div><div><kbd>Esc</kbd><span>关闭当前窗口</span></div></div><p class="hint">输入文字或打开对话框时暂停快捷操作。刷新只检查文件变化。上传需要手动确认。</p>',btn('cancel','完成','','primary'));
}
function chromeUI(){
 const p=proj();
 for(const item of document.querySelectorAll('#rail .navtitle,#rail [data-act=demo],#rail [data-act=settings],#last,#refresh'))item.hidden=!p;
 document.querySelector('[data-act=feedback]').innerHTML=icon('feedback')+'快速反馈';
 document.querySelector('#rail [data-act=exit]').innerHTML=icon('exit');
 accountLabel();
 if(!p)return;
 $('switcher').innerHTML=`<button data-act="switch">${icon('box')}<div class="grow"><b class="ell">${esc(p.name)}</b><small>${p.demo?'示例项目':p.remote?'已绑定远端':'本地项目'}</small></div>${icon('down')}</button>`;
 const n=p.reviews.filter(r=>r.status==='待审核').length;
 const nav=['tree','file','meeting','check','tasks','sw','nas'];if(env.modules?.length)nav.push('modules');
 $('nav').innerHTML=nav.map(k=>`<button class="${page===k?'active':''}" data-act="${k}">${icon(k==='modules'?'box':k)}${sections[k]}${k==='tree'&&!p.demo?'<span class="badge work-count" hidden></span>':''}${k==='nas'?'<span class="badge" id="queueBadge" hidden></span>':''}${k==='check'&&n?'<span class="badge">'+n+'</span>':''}</button>`).join('');
 $('nav').insertAdjacentHTML('beforeend','<button id="remoteNav" data-act="remoteOpen"></button>');remoteBadge();
 document.querySelector('[data-act=demo]').innerHTML=icon('demo')+(guide?'继续引导':'新手引导');
 document.querySelector('[data-act=demo]').classList.toggle('active',!!guide);
 document.querySelector('[data-act=settings]').innerHTML=icon('settings')+'设置';
 queueStatus();swBadge();
 $('crumb').innerHTML=icon('file')+`<span class="muted ell">${esc(p.name)}</span>`+icon('right')+`<b>${sections[page]}</b>`;
 if(!p.demo)$('crumb').innerHTML+=btn('git','Git 版本库','tree','small');
 else if(canMigrate())$('crumb').innerHTML+=btn('migrate','复制旧版项目','copy','small');
 $('refresh').hidden=page==='tasks'||page==='modules';$('refresh').innerHTML=icon('refresh')+(p.demo?'刷新':'检查变更');
 if(page==='nas'){
  $('crumb').innerHTML=icon('nas')+'<span>团队共享</span>'+icon('right')+'<b>NAS 共享</b>';
  $('refresh').innerHTML=icon('refresh')+'立即刷新'
 }
 if(page==='sw')$('refresh').innerHTML=icon('refresh')+(swView?.preview?'重新读取':'读取 SW');
 updateStatus()
}
function updateStatus(){
 if(page==='sw'){swStatus();return}
 if(page==='nas'){nasStatus();return}
 $('refresh').disabled=false;
 const p=proj();$('last').classList.toggle('alert',!!err);
 $('last').textContent=err?'检查失败 · 点击查看':p.demo?'示例数据 · 仅本机':(p.auto?'监测中 · '+db.interval+' 秒复查':'手动检查')+(lastTime?' · '+lastTime:'');
 $('last').title=err||'';$('last').style.cursor=err?'pointer':'default';
 $('last').onclick=()=>{if(err)modal('检查变更失败','<p>'+esc(err)+'</p>',btn('cancel','知道了'))};
}
const topBar=(sub,actions)=>`<div class="pagehead"><div class="grow"><h1>${sections[page]}</h1><p class="ell">${esc(sub)}</p></div><div class="row">${actions}</div></div>`;
let guide=null;
function guideIntro(){
 const removed=projectRemoved('sample');
 modal('新手引导 · 手持终端',`<p>用上壳开孔调整练习一次完整的设计变更。你会在平时使用的页面中完成操作。</p>
 <div class="note">查看文件 → 从主线分支 → 提交与送审 → 审核合入 → 发布正式版</div>
 <p class="hint">${removed?'开始时将从已移除列表恢复示例项目。':''}练习记录保存在本机示例项目中。文件变更使用示例数据，无需打开 SolidWorks，不会上传到 NAS。随时可以退出。</p>`,
 btn('cancel','取消')+btn('guideStart',removed?'恢复示例并开始':'开始练习','demo','primary'))
}
async function beginGuide(){
 const origin=proj()?.id;
 let p=db.projects.find(x=>x.id==='sample');
 if(p&&!p.demo)throw Error('示例项目编号被占用，无法开始。');
 if(!p){p=sample();db.projects.push(p)}
 if(projectRemoved(p.id))db.removedProjects=db.removedProjects.filter(x=>x!==p.id);
 await activate(p.id);
 startGuideRound(origin);
 render()
}
function startGuideRound(origin,round=1){
 guide={origin,round,seen:false,branches:new Set(proj().branches.map(b=>b.id)),releases:proj().releases.length};
 resetView();selected=branch('main').head
}
function finishGuideRound(){
 if(!guide||!proj()?.demo||guideState().cmd!=='guideExit')return false;
 const {origin,round}=guide;
 startGuideRound(origin,round+1);
 return true
}
function markGuideTarget(root,target){
 const old=root.querySelector('.guide-target');
 if(old===target)return;
 old?.classList.remove('guide-target');
 target?.classList.add('guide-target')
}
function markGuideDialog(){
 const dialog=$('dialog');
 if(!guide||!dialog.open)return;
 const selector={new:'newOK',commit:'sendCommit',approve:'approveOK',release:'releaseOK'}[guideState().cmd];
 const button=selector&&dialog.querySelector('[data-act='+selector+']');
 if(!button)return;
 const field=dialog.querySelector('#title');
 const check=dialog.querySelector('.release-checklist input[id^=releaseCheck]:not(:checked):not(:disabled)');
 markGuideTarget(dialog,field&&!field.value.trim()?field:check?.closest('label')||button)
}
$('dialog').addEventListener('input',markGuideDialog);
function markGuidePage(){
 if(!guide)return;
 const s=guideState();
 let target=null;
 if(s.cmd==='cadLinks')target=$('fileRows')?.querySelector('[data-act=cadLinks].primary');
 if(s.cmd==='approve')target=Array.from($('page').querySelectorAll('[data-act=approve]')).find(el=>el.dataset.id===s.id);
 if(s.cmd==='release'||s.cmd==='commit'||s.cmd==='new'&&current().id===branch('main').head||s.cmd==='apply'&&current().id===s.id)
  target=$('page').querySelector('[data-act='+s.cmd+']');
 markGuideTarget($('page'),target);
 markGuideTarget($('nav'),['file','check'].includes(s.cmd)?$('nav').querySelector('[data-act='+s.cmd+']'):null)
}
function guideState(){
 const p=proj(),main=branch('main').head,b=work();
 const step=(i,title,hint,label,cmd,id)=>({i,title,hint,label,cmd,id});
 if(!guide.seen)return page==='file'
  ?step(1,'核对上壳的配套工程图','点击上壳.SLDPRT 行的「关联文件」，查看同名工程图。实际引用路径需在 SolidWorks 中确认。','查看关联文件','cadLinks')
  :step(1,'查看项目文件','从主线 '+main+' 找到上壳.SLDPRT，核对它的编码和配套工程图。','查看文件','file');
 if(guide.branches.has(b.id))return step(2,'从主线开始设计','以 '+main+' 为起点，输入练习分支名称。实际项目会先取出副本，首次上传才建分支。','从 '+main+' 新建','new');
 const c=byId(b.head),r=p.reviews.find(x=>x.ref===c.id);
 if(c.b!==b.id||r?.status==='已驳回')return step(3,'提交上壳修改',r?.reason?'按驳回理由修改后重新送审。'+r.reason:'填写修改说明，例如“上壳开孔加宽 0.5 mm”，然后选择「提交并申请合并」。','提交版本','commit');
 if(!r)return step(3,'申请合并',c.id+' 已保存到练习分支。提交申请后由负责人审核。','申请合并','apply',c.id);
 if(r.status==='待审核'&&r.base===main)return page==='check'
  ?step(4,'以负责人身份审核','核对 '+c.id+' 的改动，确认后合入 '+main+'。合入不会自动发布。','审核 '+c.id,'approve',r.id)
  :step(4,'查看合并申请',c.id+' 已送审。进入审核与发布，查看待审核记录。','查看审核','check');
 if(r.status!=='已合入'||r.result!==main)return step(2,'主线已有新版本','从最新主线另开练习分支，保留之前的记录。','新建分支','new');
 const release=p.releases.slice(guide.releases).find(x=>x.ref===main);
 return release?step(5,'练习完成','已将 '+c.id+' 合入 '+main+' 并发布「'+release.name+'」。练习记录已留在示例项目。','完成练习','guideExit')
 :step(5,'发布正式版',main+' 已合入。填写版本名称和用途，逐项核对示例发布清单。','发布正式版','release')
}
function drawGuide(){
 const bar=$('guideBar');
 if(!proj()?.demo||proj().id!=='sample')guide=null;
 bar.hidden=!guide;
 if(!guide){bar.replaceChildren();markGuideTarget($('page'),null);markGuideTarget($('nav'),null);return}
 const s=guideState();
 const advanced=s.i>guide.lastStep;
 guide.lastStep=s.i;
 const stages=['核图','分支','提交','审核','发布'];
 requestAnimationFrame(markGuidePage);
 bar.innerHTML=`<div class="guide-flow" aria-label="本机练习，第 ${s.i} 步，共 5 步">${stages.map((name,j)=>`<span class="${j+1===s.i?'current':j+1<s.i?'done':''} ${advanced&&j===s.i-2?'just-done':''}"><i>${j+1<s.i?'✓':j+1}</i>${name}</span>`).join('')}</div>
 <div class="grow guide-caption"><b>${guide.round>1&&s.cmd==='file'?'✓ 上轮已完成 · ':''}${esc(s.title)}</b><small>${esc(s.hint)}</small></div>${btn('guideNext',s.label,'right','primary small')}${btn('guideExit',guide.origin&&guide.origin!==proj().id?'回原项目':'退出引导','','link small')}`
}
async function guideNext(){
 if(!guide||!proj()?.demo||proj().id!=='sample')return;
 const {cmd,id}=guideState();
 if(cmd==='file')selected=branch('main').head;
 if(cmd==='cadLinks'){
  const i=codeFiles.findIndex(f=>f.p==='上壳.SLDPRT');
  if(i<0)return toast('请等待文件清单加载完成。');
  return action(cmd,i)
 }
 if(cmd==='new'||cmd==='apply'){
  resetView();selected=cmd==='new'?branch('main').head:id;render()
 }
 await action(cmd,id);
 if(cmd==='new'&&$('title'))$('title').placeholder='上壳开孔练习 '+proj().branches.length;
 if(cmd==='commit'&&$('title'))$('title').placeholder='例如：上壳开孔加宽 0.5 mm'
}
function render(){
 const v=++versionOfView;
 drawGuide();chromeUI();armWorkCheck();drawWorkChanges();
 if(!proj())return emptyWorkspace();
 const embedded=page==='tasks';
 $('page').classList.toggle('embedded',embedded);
 if(embedded){
  const f=document.createElement('iframe');f.title=sections[page];$('page').replaceChildren(f);
  let content=new TextDecoder().decode(Uint8Array.from(atob(resource[page]),x=>x.charCodeAt(0)));
  if(page==='tasks'){
   const dark=document.documentElement.classList.contains('dark');
   content=content.replace('@media(prefers-color-scheme:dark)',dark?'@media all':'@media not all')
     .replace('</style>','html:root{--blue:'+getComputedStyle(document.documentElement).getPropertyValue('--blue')+';font-size:'+Number(db.skin.font)+'px}button.primary{color:'+getComputedStyle(document.documentElement).getPropertyValue('--on')+'}</style>');
  }
  f.srcdoc=content;return
 }
 if(page==='meeting')meetingPage(v);if(page==='tree')historyPage();if(page==='file')run(()=>filesPage(v));if(page==='check')reviewPage();if(page==='nas')nasPage();if(page==='modules')modulesPage();if(page==='sw')swPage();
}
async function modulesPage(){
 const rows=env.modules||[];
 $('page').innerHTML=topBar('按工作需要启用工具，模块仅在打开时加载。',btn('openModules','打开模块目录','file'))+
 rows.filter(m=>m.bundled).map(previewCard).join('')+
 `<div class="pane padded"><h3>外部模块</h3><p class="hint">沙箱中的第三方页面无法读取项目文件，也没有 NAS、Git 或系统命令权限。</p>
 <div class="stack">${rows.filter(m=>!m.bundled).map(m=>`<div class="option"><div class="grow"><b>${esc(m.name)}</b><small>${esc(m.id)} · v${esc(m.version)}${m.verified?' · 已校验':' · 未提供校验值'}</small><p>${esc(m.description||'')}</p></div>${btn('moduleOpen','打开','right','small',m.id)}</div>`).join('')||empty('暂无外部模块。安装后重新打开 PartTree 即可识别。')}</div></div>`;
}
async function openModule(id){
 if(id==='sw-preview')return openModelPreview();
 const content=await wait('正在打开扩展模块…',()=>rpc('moduleContent',{module:id}));
 const f=document.createElement('iframe');f.title='扩展模块';f.sandbox='allow-scripts';f.srcdoc=content;$('page').replaceChildren(f);
}
function historyPage(){
 const p=proj();
 const s=engineeringSummary(p);
 $('page').innerHTML=topBar((work().draft?'工作副本 · 未建分支':'工作分支')+'  /  '+work().name+'     ·     '+publishedBranches(p).length+' 条分支   ·   '+p.commits.length+' 个版本',btn('import','导入项目','file')+btn('new',p.demo?'新建分支':'新建工作副本','tree')+btn('commit',p.demo?'提交版本':'上传变更',p.demo?'save':'up','primary'))+workBanner()+
 `<div class="engineering-strip"><span>主线 <b>${esc(s.main.head)}</b> ${s.release?'已发布':'未发布'}</span><span>工作版本 <b>${esc(s.head.id)}</b><span class="wide"> · ${s.head.count} 个文件</span></span><span title="零件 ${s.types.part} · 装配体 ${s.types.assembly} · 工程图 ${s.types.drawing} · 交换文件 ${s.types.exchange} · 配套文件 ${s.types.other}">${s.head.b==='main'?s.head.id+' 变更':s.head.auto?'旧版记录':'上次上传'} <b>${s.files.length}</b> 项</span>
 <span class="grow ell ${s.warnings.length?'engineering-warning':''}" title="${esc(s.warnings.join(' · '))}">${s.warnings.length?icon('clock')+' '+esc(s.warnings.join(' · ')):'暂无审核提醒'}</span>${btn('engineering','工程摘要','right','link small')}</div>`+
 `<div class="split"><div class="pane timeline"><div class="toolbar">
 <select id="branchFilter" aria-label="筛选分支"><option value="">全部分支</option>${publishedBranches(p).map(b=>'<option value="'+esc(b.id)+'" '+(b.id===filter?'selected':'')+'>'+esc(b.name)+'</option>').join('')}</select>
 <div class="find">${icon('search')}<input id="query" type="search" placeholder="版本、文件、编码或提交人" aria-label="搜索版本、文件、编码或提交人" value="${esc(query)}"></div>
 ${btn('bookmarks',bookmarkOnly?'显示全部':'关键节点','tag','small')}${focusFile?btn('clearFile','项目视角','close','small'):btn('file','按文件查看','box','small')}</div>
 ${focusFile?'<div class="note ell" title="'+esc(focusFile)+'">文件历史　'+esc(focusFile)+'</div>':''}
 <div class="headings"><div>分支图</div><div>版本与变更</div><div>作者 / 时间</div></div>
 <div id="list" class="scroll"></div></div><div class="pane detail" id="detail"></div></div>`;
 const info=$('page').querySelector('.pagehead p');
 info.innerHTML=(work().draft?'工作副本　':'工作分支　')+btn('switchWork',work().name,'down','link branchName')+(work().draft?' · 未建分支':'')+
    ' <span class="wide"> · '+publishedBranches(p).length+' 条分支</span> · '+p.commits.length+' 个版本';
 if(!p.demo)info.innerHTML+='　'+btn('folder','打开目录','file','link wide',p.work);
 if(work().resolution&&!work().resolution.completed){
  const button=document.querySelector('.engineering-strip .grow');
  button.innerHTML=btn('resolutionInfo','待整理 '+work().resolution.version+' · 查看目录','merge','link small')
 }
 drawWorkChanges();
 $('query').oninput=e=>{query=e.target.value;graph()};
 $('branchFilter').onchange=e=>{filter=e.target.value;graph()};graph();
}
function graph(){
 const p=proj(), map=new Map(p.branches.map((b,i)=>[b.id,i]));
 const codes=query?new Map(p.codes.map(x=>[fileKey(x.p),x.code])):null;
 let rows=p.commits.slice().reverse().filter(c=>(!filter||c.b===filter||branch(filter)?.head===c.id)&&(!bookmarkOnly||p.bookmarks?.includes(c.id))&&(!focusFile||c.changes.some(x=>x.p===focusFile))&&(!query||[c.id,c.title,c.user,c.remoteSource?.author,c.originOid,branch(c.b).name,...c.changes.flatMap(x=>[x.p,codes.get(fileKey(x.p))])].join(' ').toLowerCase().includes(query.trim().toLowerCase())));
 const active=[...new Set(rows.map(c=>c.b))].sort((a,b)=>map.get(a)-map.get(b));
 const width=Math.min(innerWidth<1060?88:140,Math.max(74,50+active.length*16));
 $('list').parentElement.style.setProperty('--graph',width+'px');
 if(!rows.length){$('list').innerHTML=empty('没有符合条件的版本');$('detail').innerHTML=empty('没有匹配的版本')+btn('clearFile','清除全部筛选','close','subtle');return}
 if(!rows.some(c=>c.id===selected))selected=rows[0].id;
 const h=parseInt(getComputedStyle(document.documentElement).getPropertyValue('--rh')),x=b=>active.length===1?width/2:19+(width-38)*active.indexOf(b)/(active.length-1),y=i=>(i+.5)*h;
 const palette=document.documentElement.classList.contains('dark')?['#75abff','#50c9b2','#c699ff','#f5bb75','#ff94ae','#86c6eb']:colors;
 const color=b=>palette[map.get(b)%palette.length],idx=new Map(rows.map((c,i)=>[c.id,i]));
 let lines='',dots='';
 rows.forEach((c,i)=>{
  const xx=x(c.b),yy=y(i),col=color(c.b);
  for(const parent of (gitCache.get(p.id)?.parents[c.id]||c.parents)){
   const j=idx.get(parent);if(j==null)continue;
   const b=rows[j].b,x0=x(b),y0=y(j),joint=c.parents.length>1,stroke=joint?color(b):col;
   const start=joint?yy+h*.78:y0-h*.22, end=joint?yy+h*.22:y0-h*.78;
   const seg=x0===xx?`L${xx} ${yy}`:`V${start} C${x0} ${(start+end)/2} ${xx} ${(start+end)/2} ${xx} ${end}V${yy}`;
   lines+=`<path d="M${x0} ${y0}${seg}" stroke="${stroke}" stroke-width="2.3"/>`;
   if(x0!==xx)lines+=`<path d="M${xx-3} ${yy+16}l3 -5 3 5" stroke="${stroke}" stroke-width="1.7"/>`;
  }
  if(c.id===selected)dots+=`<circle cx="${xx}" cy="${yy}" r="11" fill="${col}" opacity=".16"/>`;
  dots+=`<circle cx="${xx}" cy="${yy}" r="${c.parents.length>1?6:4.7}" fill="${c.id===selected?col:'var(--paper)'}" stroke="${col}" stroke-width="2.5"/>`;
  if(c.parents.length>1)dots+=`<circle cx="${xx}" cy="${yy}" r="2.5" fill="${col}"/>`;
 });
 const html=rows.map((c,i)=>{
  const source=c.remoteSource?.author&&c.b!=='main'?c.remoteSource:null;
  const author=source?.author||c.user,stamp=source?.time||c.time;
  const release=p.releases.find(r=>r.ref===c.id),approval=p.reviews.find(r=>r.ref===c.id&&r.status==='待审核');
  return `<button class="commit ${c.id===selected?'sel':''}" data-act="node" data-id="${esc(c.id)}"><span></span><div class="grow"><span class="ctitle ell" title="${esc(c.title)}">${esc(c.title)}</span>
  <div class="tags"><span class="mono">${esc(c.id)}</span><span class="tag" style="--tag:${color(c.b)}">${icon(c.parents.length>1?'merge':'tree')}<span class="ell">${esc(branch(c.b).name)}</span></span>${p.bookmarks?.includes(c.id)?tag('关键节点','good','tag'):''}${c.engineering?tag(engineeringLabel(engineeringTypes,c.engineering.type),'gray'):''}${release?tag('正式版','good','tag'):approval?tag('待审核','amber'):c.auto?tag('自动','gray'):''}</div></div>
  <div class="by grow"><div class="ell" title="${esc(source?author+' · 本机接收人 '+c.user:c.user)}">${esc(author)}</div><small>${fmt(stamp)}</small></div></button>`;
 }).join('');
 const old=$('list').scrollTop;
 $('list').innerHTML=`<div class="graph"><svg class="lanes" width="${width}" height="${rows.length*h}" fill="none" stroke-linejoin="round" stroke-linecap="round">${lines+dots}</svg>${html}</div>`;
 $('list').scrollTop=old;
 const y0=idx.get(selected)*h;
 if(y0<old||y0+h>old+$('list').clientHeight)$('list').scrollTop=Math.max(0,y0-($('list').clientHeight-h)/2);
 details()
}

function art(){
 const holes=[[12,12],[196,12],[12,101],[196,101],[56,92],[152,92]].map(([x,y])=>`<circle cx="${x}" cy="${y}" r="7" fill="#afc3da" stroke="#7491b1"/><circle cx="${x}" cy="${y}" r="4" fill="#36577a" stroke="#f9fcff" stroke-width="2"/>`).join('');
 return `<div class="illustration"><svg viewBox="0 0 340 188" aria-label="上壳结构示意"><defs>
 <linearGradient id="top" x1="0" y1="0" x2="1" y2="1"><stop stop-color="#fff"/><stop offset="1" stop-color="#bacee5"/></linearGradient>
 <linearGradient id="side"><stop stop-color="#809dbf"/><stop offset=".56" stop-color="#b3c9de"/><stop offset=".62" stop-color="#6a8fb5"/><stop offset="1" stop-color="#496b94"/></linearGradient></defs>
 <g transform="matrix(.85 -.34 .82 .45 34 81)" stroke-linejoin="round" stroke="#557694" stroke-width="1.2">
 <rect y="0" width="208" height="113" rx="16" transform="translate(-35 37)" fill="#26486a" opacity=".1" stroke="none"/>
 ${[32,29,26,23,20,17,14,11,8,5,2].map((n,i)=>`<rect x="-${n}" y="${n}" width="208" height="113" rx="16" fill="url(#side)" stroke="${i===0||i===3?'#587493':'none'}"/>`).join('')}
 <rect width="208" height="113" rx="16" fill="url(#top)"/><rect x="4" y="4" width="200" height="105" rx="13" fill="none" stroke="#fff" stroke-width="2"/>
 <rect x="32" y="18" width="144" height="62" rx="8" fill="#3d5f84" stroke="#fff" stroke-width="2"/><path d="M33 44 53 23H166Q172 23 172 30V76H40Q33 76 33 69Z" fill="#83a5c8"/>
 <path d="M33 54 56 29H158Q163 29 163 36V78H40Q33 78 33 69Z" fill="var(--panel)"/>${holes}
 <rect x="76" y="87" width="56" height="10" rx="5" fill="#587ba1" stroke="#f8fbff" stroke-width="2"/><path d="M77 95h52" stroke="#abc5de" stroke-width="3"/>
 </g></svg><small>示例结构</small></div>`
}
// One set of CAD labels for file picking and presentation. Other files stay in the project.
const cadExtension=path=>path.match(/\.[^.\\/]+$/)?.[0].toLowerCase()||'';
const cadFormat=path=>env?.cadFormats?.[cadExtension(path)]||'';
const cadKind=path=>({PRT:'part',ASM:'assembly',DRW:'drawing'})[cadFormat(path)]||(cadFormat(path)?'exchange':'other');
const swPreviewable=path=>['part','assembly','drawing'].includes(cadKind(path));
const cadLabel=path=>({part:'零件',assembly:'装配体',drawing:'工程图'})[cadKind(path)]||cadFormat(path)||'配套文件';
const cadTypeOptions='<option value="">全部类型</option><option value="part">零件</option><option value="assembly">装配体</option><option value="drawing">工程图</option><option value="exchange">交换文件</option><option value="STEP">STEP / STP</option><option value="other">配套文件</option>';
const matchCadType=(path,kind)=>!kind||cadKind(path)===kind||cadFormat(path)===kind;
function fileIcon(path){
 const format=cadFormat(path),exchange=!swPreviewable(path);
 const kind=format==='Parasolid'||format==='ACIS'?cadExtension(path).slice(1).toUpperCase():format||cadExtension(path).slice(1,7).toUpperCase()||'文件';
 return `<span class="ext${exchange?' exchange':''}" style="color:${exchange?'var(--blue)':kind==='ASM'?'#169880':kind==='PRT'?'#4383e3':'#b17a23'}">${esc(kind)}</span>`
}
const baseName=path=>path.split(/[\\/]/).at(-1).toLowerCase();
const stemName=path=>baseName(path).replace(/\.[^.]+$/,'');
function grouped(items,key){
 const map=new Map();
 for(const item of items){const id=key(item);if(!id)continue;if(!map.has(id))map.set(id,[]);map.get(id).push(item)}
 return map;
}
function cadPeers(entries,file,index=grouped(entries,x=>stemName(x.p))){
 return (index.get(stemName(file.p))||[]).filter(x=>x!==file&&cadFormat(x.p)&&cadFormat(file.p)&&cadFormat(x.p)!==cadFormat(file.p));
}
const codeKey=f=>(f.code||'').trim().toUpperCase();
function projectMatches(owner){
 if(owner.demo)return ()=>[];
 const items=listedProjects().filter(p=>p!==owner&&!p.demo).flatMap(p=>(p.codes||[]).map(f=>({p,f})));
 const names=grouped(items,x=>baseName(x.f.p)),codes=grouped(items,x=>codeKey(x.f));
 return file=>[...new Set([...(names.get(baseName(file.p))||[]),...(codes.get(codeKey(file))||[])].map(x=>x.p))];
}
const relatedProjects=(owner,file)=>projectMatches(owner)(file);
function rememberSharedDecision(file,mode){
 const p=proj();p.sharedDecisions??={};p.sharedDecisions[file.id||file.p]={mode,time:now(),file:file.p,projects:relatedProjects(p,file).map(x=>x.id)};
}
const fact=(k,v)=>`<div class="fact"><span>${esc(k)}</span><span>${esc(v)}</span></div>`;
const engineeringTypes=[['structure','结构改动'],['dimension','尺寸与公差'],['material','材料与表面'],['assembly','装配关系'],['drawing','工程图'],['process','工艺与制造'],['other','其他']];
const engineeringImpacts=[['low','低'],['medium','中'],['high','高']];
const engineeringChecks=[['pending','待验证'],['verified','已验证'],['na','不适用']];
const engineeringLabel=(list,key)=>list.find(x=>x[0]===key)?.[1]||key||'未填写';
const releaseChecks=[['model','模型已重建，特征树和材料无错误'],['references','装配体外部引用已核对'],['drawing','工程图、标题栏和版本标记已核对'],['bom','BOM、材料和制造要求已核对'],['owner','项目负责人已确认发布范围']];
// Work out the relation from the verified local DAG. The source's display
// number and timestamp may coincide with an unrelated local submission.
function workRelation(p,other){
 const parents=gitCache.get(p.id)?.parents||Object.fromEntries(p.commits.map(c=>[c.id,c.parents]));
 const ancestors=id=>{
  const found=new Set(),next=[id];
  while(next.length){
   const tip=next.pop();
   if(found.has(tip))continue;
   found.add(tip);next.push(...parents[tip]||[])
  }
  return found
 };
 const a=ancestors(work().head),b=ancestors(other.id);
 const left=[...a].filter(i=>!b.has(i)).length,right=[...b].filter(i=>!a.has(i)).length;
 return {left,right,included:a.has(other.id),label:a.has(other.id)?'工作分支已包含':left?'双方都有新提交':'对方有新提交'}
}
function details(){
 const c=current(),p=proj(),b=branch(c.b),r=p.reviews.find(r=>r.ref===c.id),pub=p.releases.find(r=>r.ref===c.id);
 const relation=b.tracking?workRelation(p,c):null;
 const mergeable=relation&&!relation.included;
 const foot=(p.demo?(r&&r.status!=='待审核'?'':btn('file','项目文件','file')):btn('copy','取出副本','copy'))+
 (mergeable?btn('workMerge','合并到新副本','merge','primary',c.id):b.tracking?btn('new','创建工作副本','tree','primary'):c.b==='main'?btn('check','审核与发布','tag','primary'):r?.status==='待审核'?btn('check','查看审核','check','primary'):!r&&!c.auto?btn('apply','申请合并','merge','primary'):btn('file','版本文件','file','primary'));
 $('detail').innerHTML=`<div class="dhead row between"><h3 class="mono">${esc(c.id)}</h3><button class="icon-btn marker ${p.bookmarks?.includes(c.id)?'marked':''}" data-act="toggleBookmark" aria-pressed="${!!p.bookmarks?.includes(c.id)}" title="${p.bookmarks?.includes(c.id)?'取消关键节点':'标为关键节点'}">${icon('tag')}关键节点</button>${btn('meetingOpen','版本对比','meeting','link small',c.id)}</div><div class="scroll padded">
 <div class="row wrap">${tag(b.name,'','tree')}${b.tracking?tag('只读','gray'):''}${r?tag(r.status,r.status==='已合入'?'good':'amber'):''}${pub?tag(pub.name,'good','tag'):''}</div>
 <h2>${esc(c.title)}</h2><small>${b.tracking?'本机接收人　':''}${esc(c.user)}　·　${new Date(c.time).toLocaleString('zh-CN',{hour12:false})}</small>
 ${relation?`<div class="sync-relation"><div class="row wrap">${tag(relation.label,relation.included?'good':relation.left?'amber':'')}<small>与工作版本 ${esc(work().head)} 相比</small></div>
 <div class="row wrap"><span>本机独有 <b>${relation.left}</b></span><span>对方独有 <b>${relation.right}</b></span><small>按提交计</small></div>
 <div class="row wrap">${btn('remoteCompareWork','对比文件','meeting','link small',c.id)}${mergeable?btn('new','只用此版工作','tree','link small'):''}</div></div>`:''}
 ${p.demo?art():'<div class="divider"></div>'+fact('Git 提交',oidOf(c).slice(0,12))+(c.hasSw===false?'<small>本版无原生 SW 模型，可取出副本查看文件。</small>':'')+'<div class="row wrap">'+(previewEnabled()&&c.hasSw!==false?btn('previewVersion','模型预览','eye','small link'):'')+btn('nasShare','共享此版本到 NAS','nas','small link')+'</div>'}
 ${fact('来源版本',c.parents.join(' + ')||'初始快照')}${fact('文件总量',c.count+' 个　·　'+size(c.bytes))}
 ${c.engineering?`<div class="engineering-detail"><b>工程变更</b><div class="row wrap">${tag(engineeringLabel(engineeringTypes,c.engineering.type),'','check')}${tag('影响 '+engineeringLabel(engineeringImpacts,c.engineering.impact),c.engineering.impact==='high'?'amber':'gray')}${tag(engineeringLabel(engineeringChecks,c.engineering.verification),c.engineering.verification==='verified'?'good':'amber')}</div>${c.engineering.reason?'<small>变更原因　'+esc(c.engineering.reason)+'</small>':''}${c.engineering.scope?'<small>影响范围　'+esc(c.engineering.scope)+'</small>':''}${c.engineering.evidence?'<small>验证方法　'+esc(c.engineering.evidence)+'</small>':''}</div>`:''}
 ${remoteOriginDetail(c)}
 ${c.received?'<div class="engineering-detail"><b>NAS 接收来源</b><small>'+esc(c.received.project+' · '+c.received.branch+' · '+c.received.version)+'</small><small>共享署名　'+esc(c.received.author)+'</small><small>来源 Git　'+esc(c.received.oid.slice(0,12))+'</small></div>':''}
 ${c.resolved?'<div class="engineering-detail"><b>人工整理 · '+esc(c.resolved.main)+' + '+esc(c.resolved.version)+'</b>'+Object.entries(c.resolved.choices).map(([file,v])=>'<small>'+esc(file+' · '+(c.resolved.work?workLabels:resolutionLabels)[v])+'</small>').join('')+'</div>':''}
 ${c.sharedChecks?.length?'<div class="engineering-detail"><b>共用件处理记录</b>'+c.sharedChecks.map(x=>'<small>'+esc(x.file+' · '+impactLabels[x.mode]+' · '+x.names.join('、'))+'</small>').join('')+'</div>':''}
 ${!p.demo&&b.path?fact('工作目录',b.path)+btn('folder','打开目录','file','link small',b.id):''}
 ${r?.reason?'<div class="note">驳回理由　'+esc(r.reason)+'</div>':''}
 <div class="divider"></div><div class="row between"><h4>本次变更 · ${c.changes.length}</h4>${btn('file','全部文件','right','link small')}</div>
 ${c.changes.slice(0,30).map(x=>`<div class="fileline">${fileIcon(x.p)}<span class="grow ell" title="${esc(x.p)}">${esc(x.p.split('\\').at(-1))}</span>${tag(x.op,x.op==='移除'?'amber':x.op==='新增'?'good':'gray')}</div>`).join('')}
 ${c.changes.length>30?'<small>仅显示前 30 项</small>':''}
 </div><div class="foot">${foot}</div>`;
}
async function filesPage(v,keep=false){
 const p=proj(),c=current(),atHead=c.id===work().head;
 const previous=keep&&$('findFile')?{q:$('findFile').value,kind:$('fileTypeFilter').value,top:$('fileRows').scrollTop,
  active:document.activeElement===$('findFile'),start:$('findFile').selectionStart,end:$('findFile').selectionEnd}:null;
 $('page').innerHTML=topBar(c.id+'  /  '+c.title,(atHead?'':btn('engineeringFiles','工作版本 '+work().head,'refresh','small'))+btn('tree','返回历史','tree')+(p.demo?'':btn('copy','取出 '+c.id,'copy')+(atHead?btn('commit','上传变更','up','primary'):'')))+workBanner()+
 `<div class="pane timeline grow"><div class="toolbar"><div class="find">${icon('search')}<input type="search" id="findFile" placeholder="查找文件或编码"></div><select id="fileTypeFilter" aria-label="文件类型">${cadTypeOptions}</select><div class="grow"></div><small id="fileCounter"></small></div><div class="scroll" id="fileRows">${empty('正在读取清单…')}</div></div>`;
 drawWorkChanges();
 if(previous){
  $('findFile').value=previous.q;$('fileTypeFilter').value=previous.kind;
  if(previous.active){$('findFile').focus({preventScroll:true});$('findFile').setSelectionRange(previous.start,previous.end)}
 }
 const entries=p.demo?p.files:await rpc('files',refOf(c));
 if(v!==versionOfView)return;
 const codes=new Map(p.codes.map(x=>[fileKey(x.p),x]));
 const savedFiles=entries.map(f=>({...codes.get(fileKey(f.p)),...f}));
 const stems=grouped(savedFiles,x=>stemName(x.p));
 let matchProject=projectMatches(p);
 const draw=()=>{
  const q=$('findFile').value.trim().toLowerCase(),kind=$('fileTypeFilter').value;
  const diff=atHead?localDiff():null,changes=diff?.changes||[],byPath=new Map(savedFiles.map(f=>[f.p,f]));
  $('page').querySelector('.pagehead p').textContent=changes.length?'当前工作目录 · 对比 '+c.id:c.id+'  /  '+c.title;
  const edits=new Set(changes.map(x=>x.p));
  codeFiles=changes.map(x=>({...byPath.get(x.p),...x})).concat(savedFiles.filter(f=>!edits.has(f.p)));
  let visible=0,bytes=0;
  $('fileRows').innerHTML=`<table class="table filetable"><thead><tr><th>文件 / 相对路径</th><th>自定义编码</th><th>关联项目</th><th>关联 CAD</th><th>大小</th><th>操作</th></tr></thead><tbody>${codeFiles.map((f,i)=>{
   if(!matchCadType(f.p,kind)||![f.p,f.id,f.code].join(' ').toLowerCase().includes(q))return '';
   visible++;if(f.op!=='移除')bytes+=f.size;
   if(f.op)return `<tr class="work-file"><td><div class="fileline">${fileIcon(f.p)}<span>${esc(f.p)}</span></div></td><td>${esc(f.code||'—')}</td><td colspan="2">${tag('待上传 · '+f.op,f.op==='新增'?'good':'amber')}</td><td>${f.op==='移除'?'—':size(f.size)}</td><td>${btn('workDetails','查看变更','up','link small')}</td></tr>`;
   const related=matchProject(f),decision=p.sharedDecisions?.[f.id||f.p],peers=cadPeers(codeFiles,f,stems);
   return `<tr><td><div class="fileline">${fileIcon(f.p)}<span>${esc(f.p)}</span></div></td><td>${btn('code',f.code||'设置编码','','link',i)}</td><td>${related.length?btn('sharedImpact',decision?.mode==='clone'?'待另存为新件':related.length+' 个关联项目','clock','small amber',i):tag('本项目','gray')}</td><td>${peers.length?btn('cadLinks',peers.length+' 个关联文件','merge',guide&&!guide.seen&&f.p==='上壳.SLDPRT'?'small primary':'small',i):tag('未发现','gray')}</td><td style="white-space:nowrap">${size(f.size)}</td><td><div class="row wrap file-actions">${!p.demo&&previewEnabled()&&swPreviewable(f.p)?btn('previewFile','预览','eye','small',i):''}${btn('focus','文件历史','tree','small',i)}</div></td></tr>`
  }).join('')}</tbody></table>`;
  $('fileCounter').textContent=`${visible} / ${codeFiles.length} 项 · ${size(bytes)}${changes.length?' · 工作目录':''}`;
  if(!visible)$('fileRows').innerHTML=empty('没有符合条件的文件')+'<div class="empty">'+btn('clearFiles','清除筛选','close')+'</div>';
  $('fileRows').scrollTop=0;if(guide)markGuidePage();
 };
 $('fileRows').addEventListener('workChanges',()=>{
  if(v!==versionOfView)return;
  const top=$('fileRows').scrollTop;draw();$('fileRows').scrollTop=top
 });
 $('fileRows').addEventListener('projectsChanged',()=>{
  const scroll=$('fileRows').scrollTop;
  matchProject=projectMatches(p);
  draw();
  $('fileRows').scrollTop=scroll
 });
 $('findFile').oninput=draw;$('fileTypeFilter').onchange=draw;draw();
 if(previous)$('fileRows').scrollTop=previous.top
}
function reviewPage(){
 const p=proj(), main=branch('main'),shared=(p.collabReviews||[]).filter(x=>!p.reviews.some(y=>y.id===x.id));
 const rows=p.reviews.slice().reverse().map(r=>{
  const c=byId(r.ref);
  return `<div class="review"><div class="grow"><div class="row">${tag(r.status,r.status==='待审核'?'amber':r.status==='已合入'?'good':'gray')}<span class="mono muted">${esc(c.id)} → ${esc(r.base)}</span>${c.engineering?tag(engineeringLabel(engineeringTypes,c.engineering.type),'gray'):''}</div><h3>${esc(c.title)}</h3><small>${esc(branch(c.b).name)}　·　${esc(c.user)}　·　${fmt(r.time)}</small>${c.engineering?'<small>影响 '+esc(engineeringLabel(engineeringImpacts,c.engineering.impact))+'　·　'+esc(engineeringLabel(engineeringChecks,c.engineering.verification))+'</small>':''}${r.result?'<small>'+(r.status==='已替代'?'整理后合入':'合入节点')+'　'+esc(r.result)+'</small>':''}${r.decidedBy?'<small>审核人　'+esc(r.decidedBy)+' · '+esc(fmt(r.decidedAt))+'</small>':''}${r.reason?'<small>驳回理由　'+esc(r.reason)+'</small>':''}</div>
 <div class="row wrap">${btn('meetingOpen','对比','meeting','small',c.id)+btn('show','详情','','small',c.id)}${r.status==='待审核'&&isOwner(p)?btn('reject','驳回','','small danger',r.id)+btn('approve','审核合入','merge','small primary',r.id):''}</div></div>`
 }).join('');
 const sharedNote=shared.length?'<div class="note"><b>NAS 协作审核记录</b><div class="stack">'+shared.map(x=>'<div class="row"><span class="grow">'+esc(x.ref||'未知版本')+'　'+esc(x.status||'未知状态')+'</span><small>'+esc(x.decidedBy||'待处理')+'</small></div>').join('')+'</div><small>这些记录来自其他客户端。请先在「NAS 共享」取出对应版本，再在本机项目中继续审核。</small></div>':'';
 $('page').innerHTML=topBar('负责人 '+ownerOf(p)+'   ·   当前主线 '+main.head,isOwner(p)?btn('release','发布正式版','tag','primary'):btn('settings','负责人设置','settings'))+sharedNote+
  (!isOwner(p)?'<div class="note">此存档仅供设计和送审。请从版本详情选择共享，让负责人在其项目中核对后合入、发布。</div>':'')+
 '<h3>合并申请</h3><div class="pane" style="flex:none">'+(rows||empty('暂无申请。可从分支的手动提交节点申请合并。'))+'</div><h3>正式版本</h3><div class="pane" style="flex:none">'+
 (p.releases.slice().reverse().map(releaseRow).join('')||empty('暂无正式版，合入主线后可单独发布。'))+'</div>';
}
function codeChanges(p,changes){
 const known=new Set(p.codes.map(c=>fileKey(c.p)));
 for(const x of changes)if(!known.has(fileKey(x.p))&&x.op!=='移除'){p.codes.push({p:x.p,id:'PT-'+uid(),code:''});known.add(fileKey(x.p))}
}
function nextId(main=false,p=proj()){
 const items=p.commits.filter(c=>c.id.startsWith(main?'R':'S'));return (main?'R':'S')+String(Math.max(0,...items.map(c=>+c.id.slice(1)))+1).padStart(2,'0')
}
function addReview(c){
 if(branch(c.b).tracking)throw Error('请从远端版本创建工作副本，核对后再提交审核。');
 if(c.auto||c.b==='main'||proj().reviews.some(r=>r.ref===c.id))throw Error('只能为未送审的手动分支版本发起申请。');
 proj().reviews.push({id:uid(),ref:c.id,base:c.base||branch(c.b).base,status:'待审核',time:now()})}
function addCommit(data,title,auto,apply){
 const p=proj(),b=work(),last=byId(b.head);
 const c={...data,base:b.base,id:nextId(),b:b.id,title,user:who(),parents:[last.id],time:now(),auto};
 p.commits.push(c);b.head=c.id;codeChanges(p,c.changes);
 if(apply)addReview(c);return c;
}
// Working changes are deliberately outside the serialized project. A result
// belongs only to the signed-in project, folder token and parent it inspected.
const workChanges=new Map();
const publishedBranches=p=>p.branches.filter(b=>!b.draft);
const workKey=(p=proj(),b=work())=>[p.id,b.id,b.token,b.head].join('/');
const localDiff=()=>workChanges.get(workKey());
const workBanner=()=>proj().demo?'':'<div id="workBar" class="work-bar" aria-live="polite" hidden></div>';
let armTimer,watchScope='',lastWatchError=0;
function resetWorkChecks(){
 clearTimeout(armTimer);watchScope='';workChanges.clear();lastWatchError=0
}
function armWorkCheck(){
 const p=proj();
 if(!p||p.demo||!p.auto){watchScope='';clearTimeout(armTimer);return}
 const key=workKey();
 if(watchScope===key)return;
 watchScope=key;clearTimeout(armTimer);
 const start=()=>{
  if(!db||watchScope!==key||!proj()?.auto||workKey()!==key)return;
  if(busy||watching||saving||$('dialog').open||document.body.classList.contains('locked')){armTimer=setTimeout(start,700);return}
  run(()=>scan(true))
 };
 armTimer=setTimeout(start,800)
}
function drawWorkChanges(){
 const p=proj();if(!p||p.demo)return;
 const data=localDiff(),rows=data?.changes||[],n=rows.length;
 for(const el of document.querySelectorAll('.work-count')){
  el.hidden=!n;el.textContent=n;el.title=n+' 项工作目录变更待上传'
 }
 const bar=$('workBar');if(!bar)return;
 bar.hidden=!n;
 if(!n){bar.replaceChildren();return}
 const first=rows[0],label=n===1?first.op+' '+first.p:rows.slice(0,3).map(f=>f.p).join('、')+(n>3?' …':'');
 const status=['新增','修改','移除'].map(op=>{const total=rows.filter(x=>x.op===op).length;return total?op+' '+total:''}).filter(Boolean).join(' · ');
 bar.innerHTML=`<b>${icon('up')} 待上传 ${n} 项</b><span class="ell grow" title="${esc(label)}">${esc(label)}</span><span class="wide">${esc(status)}</span>${btn('workDetails','查看变更','right','link small')}`
}
function showWorkChanges(){
 const data=localDiff(),b=work();
 if(!data?.changes?.length)return toast('当前没有待上传的变更。');
 modal('待上传的变更',`<div class="row wrap">${tag(b.name,'','tree')}<b>对比 ${esc(b.head)} · ${data.changes.length} 项</b></div>
 <div class="hint">${esc(b.path)}</div><div class="work-list">${data.changes.map(changeLine).join('')}</div>
 <p class="hint">文件仍在工作目录中。检查不会保存版本或上传文件。${b.draft?'首次上传后才会创建分支。':'上传后更新当前分支。'}主线仍需审核。</p>`,
 btn('cancel','关闭')+btn('folder','打开目录','file','',b.id)+btn('commit','上传变更','up','primary'))
}
const changeLine=x=>`<div class="fileline">${fileIcon(x.p)}<span class="grow">${esc(x.p)}</span>${tag(x.op,x.op==='移除'?'amber':x.op==='新增'?'good':'gray')}</div>`;
function rememberWork(data){
 const key=workKey(),before=workChanges.get(key);
 if(data.changes?.length)workChanges.set(key,data);else workChanges.delete(key);
 if(before?.key===localDiff()?.key)return false;
 drawWorkChanges();
 if(page==='file')$('fileRows')?.dispatchEvent(new Event('workChanges'));
 return true
}
async function scan(background){
 if(watching)return;const p=proj();
 if(p.demo){render();toast('示例项目已刷新');return}
 const b=work(),last=byId(b.head);
 watching=true;
 const row=background?null:backgroundTransfer('读取 Git 历史',p.name);
 try{
  if(!background)await loadLog(p);
  const data=await rpc('inspect',{token:b.token,key:last.key,background:background?'yes':'no'},row?.update);
  if(data.deferred||!db||p!==proj()||b!==work()||b.head!==last.id||saving||$('dialog').open)return;
  lastWatchError=0;err='';lastTime=new Date().toLocaleTimeString('zh-CN',{hour12:false});
  const changed=rememberWork(data);
  if(changed||!background)toast(data.changes?.length?data.changes.length+' 项变更待上传，尚未创建版本。':'工作目录与 '+last.id+' 一致。')
 }catch(e){err=e.message;lastWatchError=Date.now();if(!background)warn(e)}
 finally{row?.close();watching=false;if(proj())updateStatus()}
}
let picking=null,actionId='',draft=null;
async function pick(fixture=''){
 closeModal();
 if(!env.gitVersion)throw Error('请先将 Git for Windows 安装到标准目录，重启后再导入项目。');
 const a=await rpc('pick',env.test?{fixture}:{});if(!a)return;
 const exists=db.projects.find(p=>p.branches.some(b=>b.token===a.token));
 if(exists&&projectRemoved(exists.id)){removedProjectList(exists.id);return}
 if(exists){await activate(exists.id);toast('已打开登记该目录的项目。');return}
 picking=a;
 modal('导入本地项目',field('项目名称',`<input type="text" id="title" maxlength="60" value="${esc(a.name)}">`)+`<div class="note">${esc(a.path)}</div><p class="hint">初始版本包含本目录及子目录的 SW、STEP、STP、图纸、表格和其他普通文件。排除临时文件、隐藏项及程序等。请核对目录范围。之后只在手动上传变更时创建工作分支。</p><label class="row"><input type="checkbox" id="auto" checked>监测文件变化，每 ${db.interval} 秒复查，只提醒、不保存</label>`,confirmButtons('importOK','建立初始版本'))
}
function required(id='title'){const s=$(id).value.trim();if(!s)throw Error('请填写必填内容。');return s}
async function activate(id){
 if(!listedProjects().some(p=>p.id===id))throw Error('请先从「已移除」恢复项目。');
 db.current=id;await persist({localOnly:true});closeModal();resetView();render()
}
async function importOK(){
 const name=required(),auto=$('auto').checked,a=picking;
 closeModal();
 await wait('正在校验文件并建立初始快照…',async progress=>{
  const data=await rpc('capture',{token:a.token,key:''},progress);
  progress({stage:'建立初始版本和 Git 索引'});
  const p={id:uid(),collabId:stableCollabId(name),name,auto,demo:false,owner:env.user,codePattern:'',work:'a',codes:[],branches:[{id:'main',name:'主线',head:'R01'},{...a,name:'个人设计',id:'a',draft:true,head:'R01',base:'R01'}],commits:[{...data,id:'R01',title:'导入初始项目文件',user:env.user,time:now(),b:'main',parents:[]}],reviews:[],releases:[]};
  codeChanges(p,data.changes);db.projects.push(p);await activate(p.id);toast('已保存初始版本，收录 '+data.count+' 个文件。')
 })
}
function selectWork(){
 const p=proj();return field('工作目录与分支',`<select id="work">${p.branches.slice(1).filter(b=>!b.tracking).map(b=>`<option value="${b.id}" ${b.id===p.work?'selected':''}>${esc(b.name)}${b.draft?' · 未建分支':''}</option>`).join('')}</select>`)
}
async function beginCommit(){
 const p=proj(),b=work(),last=byId(b.head);
 let ref=last;
 while(ref?.auto&&ref.b===b.id)ref=byId(ref.parents[0]);
 if(!ref)throw Error('找不到分支基准，请检查历史。');
 let diff=p.demo?{key:uid(),changes:[{p:p.files[1].p,op:'修改'}],count:7,bytes:last.bytes}:await wait('正在读取工作目录并比对版本…',progress=>rpc('inspect',{token:b.token,key:ref.key},progress));
 if(!p.demo&&ref!==last&&!diff.changes.length&&diff.key!==last.key){
  // A legacy automatic tip can itself be reverted to a previous manual
  // version. Compare the disk against that tip so the revert can be uploaded.
  ref=last;
  diff=await wait('正在核对旧版小版本…',progress=>rpc('inspect',{token:b.token,key:last.key},progress))
 }
 if(!p.demo&&ref===last)rememberWork(diff);
 if(!diff.changes.length&&!(b.resolution?.work&&!b.resolution.completed)){toast('工作目录与上次上传一致，无需重复上传。');return}
 draft={project:p.id,b:b.id,head:last.id,base:ref.id,data:diff,address:env.nas,generation:nasView.generation};
 const typeOptions=engineeringTypes.map(x=>`<option value="${x[0]}">${x[1]}</option>`).join('');
 const impactOptions=engineeringImpacts.map(x=>`<option value="${x[0]}" ${x[0]==='medium'?'selected':''}>${x[1]}</option>`).join('');
 const checkOptions=engineeringChecks.map(x=>`<option value="${x[0]}" ${x[0]==='pending'?'selected':''}>${x[1]}</option>`).join('');
 const dest=p.demo?'':`<div class="upload-plan">
  <div class="row wrap">${b.draft?'<div class="grow">'+field('上传后新建分支','<input id="uploadBranch" maxlength="36" value="'+esc(b.name)+'">')+'</div>':'<div class="grow">'+field('更新当前分支',tag(b.name,'','tree'))+'</div>'}
  <div class="grow">${field('上传到',`<select id="uploadTarget"><option value="local">本机版本库 · 仅本机</option>${env.nas?'<option value="nas">NAS 共享目录 + 本机版本库</option>':''}</select>`)}</div></div>
  <div class="hint" id="uploadNotice"></div></div>`;
 modal(p.demo?'提交版本':'上传变更',`<div class="hint">${p.demo?'演示提交 · 不读取实际文件':'工作目录　'+esc(b.path)}</div>`+dest+
 '<div id="commitPreview"></div>'+
 field('修改说明','<textarea id="title" rows="2" maxlength="240" placeholder="说明本次修改内容"></textarea>')+
 `<div class="row wrap"><div class="grow">${field('变更类型',`<select id="changeType">${typeOptions}</select>`)}</div><div class="grow">${field('影响等级',`<select id="changeImpact">${impactOptions}</select>`)}</div><div class="grow">${field('验证状态',`<select id="changeVerification">${checkOptions}</select>`)}</div></div>`+
 `<details class="engineering-template"><summary>填写设计变更记录（推荐）</summary><div class="stack">${field('变更原因','<input type="text" id="changeReason" maxlength="180" placeholder="为什么要改，例如干涉、强度或客户要求">')}${field('影响范围','<input type="text" id="changeScope" maxlength="180" placeholder="涉及哪些零件、装配关系、工程图或工艺">')}${field('验证方法','<input type="text" id="changeEvidence" maxlength="180" placeholder="如何验证，例如装配试装、测量或评审记录">')}</div></details>`+
 '<p class="hint">确认时重新核对文件，上传不改变主线。送审将登记合并申请。</p>',
 btn('cancel','取消')+btn('sendCommit','提交并申请合并')+btn('onlyCommit','仅提交','up','primary'));
 if(b.resolution&&!b.resolution.completed){
  const r=b.resolution;
  $('commitPreview').insertAdjacentHTML('beforebegin','<label class="note row"><input id="resolutionCheck" type="checkbox">已在 SolidWorks 核对 '+esc(r.main)+' 与 '+esc(r.version)+' 的文件取舍、手工修改和装配引用</label>')
 }
 if(!p.demo){
  const target=$('uploadTarget');
  target.onchange=()=>{
   const remote=target.value==='nas';
   $('uploadNotice').textContent=remote?'比对 JSON 清单，只传新增或内容改变的文件。完整版本、相对路径、署名和说明将共享到 '+env.nas+'。有该目录读取权限的成员均可取用。':'仅写入本机版本库。'+(env.nas?'可切换到 NAS 共享目录。':'如需团队共享，请先在「NAS 共享」设置地址。');
   $('dialog').querySelector('[data-act=onlyCommit]').textContent=remote?'上传到 NAS':'上传到本机库';
   $('dialog').querySelector('[data-act=sendCommit]').textContent=remote?'上传到 NAS 并送审':'上传到本机库并送审'
  };
  target.onchange()
 }
 drawDraft()
}
const impactLabels={shared:'继续共用',clone:'计划另存为新件',separate:'同名或同编码，实际独立'};
function drawDraft(){
 const p=proj(),diff=draft.data;
 const index=new Map(p.codes.map(f=>[fileKey(f.p),f])),find=projectMatches(p);
 draft.impacts=[];
 if(!p.demo)for(const change of diff.changes){
  const f=index.get(fileKey(change.p))||change,related=find(f);
  if(related.length)draft.impacts.push({file:f.p,projects:related.map(x=>x.id),names:related.map(x=>x.name)})
 }
 $('commitPreview').innerHTML=`<div class="note preview-files"><b>对比 ${esc(draft.base)} · ${diff.changes.length} 项变更</b>　目标版本共 ${diff.count} 个文件 · ${size(diff.bytes)}${diff.changes.map(changeLine).join('')}</div>`+
 (draft.impacts.length?`<div class="stack impact-check"><h3>请核对跨项目使用范围</h3><p class="hint">同名或同编码仅作为线索。决定只记入本次变更，不会改名、写回其他项目或修改 SolidWorks 引用。另存新件需在 SolidWorks 中完成并核对。</p>
 ${draft.impacts.map((x,i)=>field(x.file+'　·　'+x.names.join('、'),`<select id="impact-${i}"><option value="">请选择处理方式</option>${Object.entries(impactLabels).map(([v,t])=>`<option value="${v}">${esc(t)}</option>`).join('')}</select>`)).join('')}</div>`:'')
}
async function commitOK(apply){
 const title=required();
 const p=proj(),b=work();
 if(!draft||p.id!==draft.project||draft.b!==b.id||b.head!==draft.head)throw Error('工作分支已改变，请重新提交。');
 if(!p.demo){
  const fresh=await wait('正在复核上传前的文件状态…',progress=>rpc('inspect',{token:b.token,key:byId(draft.base).key},progress));
  if(draft.base===b.head)rememberWork(fresh);
  if(fresh.key!==draft.data.key){
   draft.data=fresh;drawDraft();$('changeVerification').value='pending';if($('resolutionCheck'))$('resolutionCheck').checked=false;
   $('commitPreview').scrollIntoView({block:'nearest'});
   throw Error(fresh.changes.length?'填写期间文件又发生变化。预览已更新，说明已保留，请重新核对后再提交。':'文件已恢复到基准版本，没有可提交的变更。')
  }
  if(!fresh.count)throw Error('工作目录已空。请先核对目录，已有版本不会被覆盖。');
  if(!fresh.changes.length&&!(b.resolution?.work&&!b.resolution.completed))throw Error('当前没有可提交的变更。')
 }
 if($('resolutionCheck')&&!$('resolutionCheck').checked)throw Error('请在 SolidWorks 完成人工整理核对后勾选确认。');
 const sharedChecks=draft.impacts.map((x,i)=>{
  const el=$('impact-'+i),mode=el.value;
  if(!mode){el.focus();throw Error('请为可能跨项目使用的文件选择处理方式。')}
  return {...x,mode}
 });
 const engineering={type:$('changeType')?.value||'other',impact:$('changeImpact')?.value||'medium',verification:$('changeVerification')?.value||'pending',reason:$('changeReason')?.value.trim()||'',scope:$('changeScope')?.value.trim()||'',evidence:$('changeEvidence')?.value.trim()||''};
 const oldKey=workKey(),destination=$('uploadTarget')?.value||'local';
 if(destination==='nas'&&(!draft.address||draft.address!==env.nas||draft.generation!==nasView.generation))throw Error('NAS 地址已更改，请重新核对目标。');
 if(b.draft){
  const name=required('uploadBranch');
  if(p.branches.some(x=>x!==b&&x.name.toLowerCase()===name.toLowerCase()))throw Error('分支名称已存在。');
  b.name=name;delete b.draft
 }
 const c=addCommit({...draft.data,engineering,sharedChecks},title,false,apply);
 if(b.resolution&&!b.resolution.completed){
  c.parents.push(b.resolution.version);
  c.resolved={main:b.resolution.main,version:b.resolution.version,ancestor:b.resolution.ancestor,work:b.resolution.work,choices:b.resolution.choices};
  b.resolution.completed=c.id
 }
 if(sharedChecks.length){
  p.sharedDecisions??={};const codes=new Map(p.codes.map(f=>[f.p,f.id]));
  for(const item of sharedChecks)p.sharedDecisions[codes.get(item.file)||item.file]={...item,time:c.time}
 }
 const remote=destination==='nas';
 const upload=p.demo?null:{...refOf(c),token:b.token,destination,address:draft.address,generation:draft.generation};
 let delta='';
 await wait(remote?'正在准备 NAS 增量上传…':'正在校验并写入本机版本库…',progress=>persist({upload,localOnly:!apply,progress:update=>{
  if(update.unit==='nasDelta')delta=' · '+deltaLabel(update);
  progress(update)
 }}));
 workChanges.delete(oldKey);if(remote)nasView.last='';
 draft=null;closeModal();resetView();render();
 toast((p.demo?'已保存 ':remote?'已上传至 NAS 和本机库 ':'已上传至本机库 ')+c.id+(apply?'，已提交审核':'')+delta)
}
async function newBranch(){
 const name=required(),p=proj(),c=current();
 if(p.branches.some(b=>b.name.toLowerCase()===name.toLowerCase()))throw Error('分支名称已存在。');
 closeModal();
 const copy=p.demo?{}:await wait('正在取出工作副本…',progress=>rpc('copy',{...refOf(c),branch:'yes'},progress));
 if(!copy)return;
 const id=uid();
 const base=c.b==='main'?c.id:branch(c.b).head===c.id?branch(c.b).base:(p.commits.slice().reverse().find(m=>m.b==='main'&&m.parents.includes(c.id))?.id||c.base||branch(c.b).initialBase||branch(c.b).base);
 p.branches.push({...copy,id,name,head:c.id,base,draft:!p.demo});p.work=id;
 await persist();resetView();render();
 if(!p.demo)modal('工作副本已就绪','<p>请在以下目录继续设计，并在 SolidWorks 中核对引用。首次上传后创建分支。</p><div class="note">'+esc(copy.path)+'</div>',btn('cancel','完成')+btn('folder','打开目录','file','primary',id));else toast('已切换至 '+name)
}
async function decide(approve){
 const p=proj(),r=p.reviews.find(x=>x.id===actionId),c=byId(r.ref),m=branch('main'),b=branch(c.b);
 requireOwner(p);
 if(r.status!=='待审核')throw Error('申请已处理。');
 if(approve){
  if(r.base!==m.head)throw Error('主线已更新，请从当前主线新建分支，人工核对改动后再提交。');
  const id=nextId(true);
  p.commits.push({...c,id,b:'main',parents:[m.head,r.ref],time:now(),user:decisionUser(p),title:'合入 · '+c.title,auto:false});
  const merged=p.commits.at(-1);
  delete merged.originOid;delete merged.originRecord;
  m.head=id;r.status='已合入';r.result=id;b.initialBase??=b.base;b.base=id;
  if(c.resolved&&$('closeSource')?.checked){
   const previous=p.reviews.find(x=>x.ref===c.resolved.version&&x.status==='待审核');
   if(previous)Object.assign(previous,{status:'已替代',result:id,decidedBy:decisionUser(p),decidedAt:now()})
  }
 }else{
  const reason=required();
  r.status='已驳回';r.reason=reason;
  r.taskId=addFollowup(p,c,'修改 '+c.id+' · '+c.title,reason,p.demo?ownerOf(p):env.user,'合并驳回').id;
 }
 r.decidedBy=decisionUser(p);r.decidedAt=now();
 await persist();closeModal();render();toast(approve?'已合入 '+m.head+'，正式版需另行发布。':'已生成修改待办，见任务大厅。')
}

function settings(){
 const p=proj(),s=db.skin;
 modal('本机设置',selectWork()+`<div class="note" id="workpath"></div>
 <div class="row between"><label class="row"><input type="checkbox" id="auto" ${p.auto?'checked':''} ${p.demo?'disabled':''}>监测工作目录，仅提醒</label><label class="row"><input style="width:84px" type="number" id="interval" min="5" max="3600" value="${db.interval}"> 秒</label></div>
 ${p.demo?field('模拟负责人','<select id="owner"><option>项目负责人</option><option>设计师 A</option><option>设计师 B</option></select>'):field('项目负责人 · GitHub 用户名','<input id="owner" type="text" maxlength="39" spellcheck="false" autocomplete="off">')+
 `<div class="hint">登录人 ${esc(env.user)}。本机由负责人审核、发布。指定其他用户名后，本机暂停审核和发布，仍可保存、共享送审版本。账号存档相互独立，设置不会转移文件或变更 NAS 权限。
 <label id="confirmOwner" class="row" hidden><input type="checkbox" id="ownerChange">确认更换本机负责人并记录交接</label>
 ${p.ownerHistory?.length?'<details><summary>查看 '+p.ownerHistory.length+' 次交接</summary>'+p.ownerHistory.slice().reverse().map(e=>'<div>'+esc(fmt(e.time)+' · '+e.actor+' 将 '+e.previous+' 改为 '+e.owner)+'</div>').join('')+'</details>':''}</div>`}
 ${field('自定义编码正则','<input type="text" id="codePattern" maxlength="160" spellcheck="false" placeholder="留空表示不限制，例如 ^PT-[0-9]{2}-[0-9]{3}$">')}
 ${!p.demo?'<div class="hint">多人协作项目标识　<span class="mono">'+esc(collabKey(p))+'</span>　同一项目的成员应使用相同项目名称。需要区分同名项目时请分开存放。</div>':''}
 <label class="row"><input id="tray" type="checkbox" ${db.tray?'checked':''}>关闭窗口时最小化到托盘</label>
 <div class="row between"><h3>外观</h3>${btn('skinIn','导入 JSON','','link small')}${btn('skinOut','导出 JSON','','link small')}</div>
 <div class="row">${['工程蓝','松石绿','石墨橙'].map((x,i)=>btn('preset',x,'','small grow',i)).join('')}</div>
 <div class="row wrap">
 ${field('模式','<select id="mode"><option value="system">跟随系统</option><option value="light">浅色</option><option value="dark">深色</option></select>')}
 ${field('主题色','<input type="color" id="accent">')}${field('示意背景','<input type="color" id="background">')}
 ${field('字号','<select id="font"><option>12</option><option>13</option><option>14</option><option>16</option></select>')}
 ${field('间距','<select id="density"><option value="compact">紧凑</option><option value="standard">标准</option><option value="relaxed">宽松</option></select>')}
 </div><small>本机存档　${esc(env.home)}</small><p class="hint">快捷操作　Ctrl+K 打开快捷键，F5 检查变更，Ctrl+Shift+R 返回历史并刷新，Ctrl+Shift+V 核对并上传变更。</p>`,btn('openData','存档目录','file','link small')+btn('shortcuts','快捷键','','link small')+btn('license','组件许可','','link small')+'<div class="grow"></div>'+confirmButtons('prefs','保存设置'));
 $('work').onchange=()=>$('workpath').textContent=p.demo?'当前为示例项目。导入本机项目后可定时检查文件。':branch($('work').value).path;
 $('work').onchange();$('owner').value=ownerOf(p);
 if(!p.demo)$('owner').oninput=()=>{$('confirmOwner').hidden=$('owner').value.trim().toLowerCase()===ownerOf(p).toLowerCase();$('ownerChange').checked=false};
 $('codePattern').value=p.codePattern||'';setSkinFields(s);
 for(const k of ['mode','accent','background','font','density'])$(k).oninput=()=>skin(formSkin())
}
function setSkinFields(s){
 if(s.format!=='PartTree.Skin.1'||!['system','light','dark'].includes(s.mode)||![12,13,14,16].includes(+s.font)||!['compact','standard','relaxed'].includes(s.density)||![s.background,s.accent].every(x=>/^#[0-9a-f]{6}$/i.test(x)))throw Error('不支持的皮肤文件，请检查格式。');
 for(const k of ['mode','accent','background','font','density'])$(k).value=s[k];skin(formSkin())
}
function formSkin(){return {format:'PartTree.Skin.1',mode:$('mode').value,accent:$('accent').value,background:$('background').value,font:+$('font').value,density:$('density').value}}
function usageFlow(start){
 const sections=['接入项目','接收更新','上传变更','审核发布','全图'];
 const boxes=[0,1,2,3].map(i=>[16,144+i*648,1248,632]).concat([[0,0,1280,2784]]);
 const alt=[
  '本机项目可直接导入。空工作区点中央的连接远端仓库，已有项目点远端仓库。选择共享项目或普通 CAD 文件夹，核对后再拉取。',
  '默认每 30 秒检查一次。可在远端仓库跟随选定路线，也可在 NAS 共享收取分支。遇到新的分叉时暂停自动拉取，请核对路线。',
  '保存或添加项目文件后仅提示待上传。选择本机库或 NAS，首次上传成功后建立分支。NAS 默认比对 JSON 清单，仅传新增或内容变化的文件。',
  '申请合并后由负责人审核。冲突时人工整理并重新送审，驳回生成待办。合入主线后单独发布正式版，可导出交付包。'
 ];
 modal('使用流程图 · PartTree '+env.appVersion,
  '<div id="usageMap"><div class="row wrap guide-tabs">'+sections.map((name,i)=>btn('flowStep',name,'','small',i)).join('')+
  '<div class="grow"></div>'+btn('flowZoom','放大','search','small')+'</div><div id="flowScroll"><img id="flowImage" alt=""></div></div>');
 const map=$('usageMap'),image=$('flowImage');
 let source=new TextDecoder().decode(Uint8Array.from(atob(resource.workflow),ch=>ch.charCodeAt(0)));
 if(document.documentElement.classList.contains('dark')){
  source=source.replace('</style>',':root{--bg:#101925;--paper:#192536;--ink:#f0f5fc;--muted:#c2d1e4;--line:#3c516c;--soft:#202f42;--blue:#99c7ff;--sky:#203b5b;--green:#79e4c8;--mint:#143e3d;--amber:#ffc683;--sand:#423426;--arrow:#96aecb}</style>')
 }
 map.selectStep=i=>{
  if(!boxes[i])return;
  const box=boxes[i];map.dataset.step=i;
  for(const b of map.querySelectorAll('[data-act=flowStep]'))b.setAttribute('aria-pressed',String(+b.dataset.id===i));
  const sheet=source.replace('width="1280" height="2784" viewBox="0 0 1280 2784"',`width="${box[2]}" height="${box[3]}" viewBox="${box.join(' ')}"`);
  image.alt=alt[i]||alt.join(' ');image.style.aspectRatio=box[2]+'/'+box[3];
  image.src='data:image/svg+xml;charset=utf-8,'+encodeURIComponent(sheet);$('flowScroll').scrollTo(0,0)
 };
 map.selectStep(start)
}
async function action(a,id){
 if(a==='cancelLogin')return cancelLogin();
 if(a==='exit'&&document.body.classList.contains('locked'))return rpc('exit');
 if(busy||saving||watching&&a!=='cancel')return toast('正在处理项目，请稍候。');
 if(busy||saving)return;
 if(a==='exit')return rpc('exit');
 if(a==='signIn'||a==='browserLogin')return loginGitHub(a==='browserLogin');
 if(!db||document.body.classList.contains('locked'))return;
 if(a==='account'||a==='signOut'||a.startsWith('feedback'))return communityAction(a,id);
 if(a.startsWith('remote'))return remoteAction(a,id);
 if(a.startsWith('preview'))return previewAction(a,id);
 switch(a){
 case 'demo':return guide?guideNext():guideIntro();
 case 'guideStart':return beginGuide();
 case 'guideNext':return guideNext();
 case 'guideExit':{
  const origin=guide?.origin;guide=null;
  if(origin&&origin!==proj()?.id&&listedProjects().some(x=>x.id===origin))return activate(origin);
  render();return
 }
 case 'usageFlow':return usageFlow(!proj()||proj().demo?0:page==='check'||page==='meeting'?3:page==='file'?2:proj().remote||page==='nas'?1:0);
 case 'flowStep':return $('usageMap')?.selectStep(+id);
 case 'flowZoom':{
  const zoomed=$('flowScroll').classList.toggle('zoomed');
  $('usageMap').querySelector('[data-act=flowZoom]').innerHTML=icon('search')+(zoomed?'适应宽度':'放大');return
 }
 case 'cancel':return closeModal();
 case 'switch':return projectPicker();
 case 'choose':return activate(id);
 case 'import':return pick();
 case 'importOK':return importOK();
 case 'migrate':return modal('从 0.1 复制本机项目','<p>复制所有实际项目的历史、文件存档、任务和编码，并在新版中建立独立 Git 仓库。旧版数据和设计文件保持原样。</p><div class="note">存档会额外占用本机空间。工作目录仍指向原位置，新版暂时关闭自动检查。复制过程请保持旧库不变。</div><small>仅在新版尚未导入实际项目时提供此操作，示例数据与界面设置不会复制。</small>',confirmButtons('migrateOK','复制项目并建立 Git 历史'));
 case 'migrateOK':{
  if(!canMigrate())throw Error('当前库已有本机项目。');
  closeModal();
  return wait('正在复制存档、校验文件并重建 Git 历史…',async()=>{
   const old=JSON.parse(await rpc('legacy'));
   const real=old.projects.filter(x=>!x.demo);
   if(!real.length)throw Error('旧版尚未导入实际项目。');
   for(const x of real){x.auto=false;db.projects.push(x)}
   await activate(real.find(x=>x.id===old.current)?.id||real[0].id);
   toast('已复制 '+real.length+' 个项目，当前使用手动检查。')
  })
 }
 case 'projectBack':return projectPicker(id);
 case 'projectBin':case 'trashBack':return removedProjectList(id);
 case 'trashOne':case 'trashAll':return confirmTrash(id,a==='trashAll');
 case 'trashCommit':return $('dialog').querySelector('[data-act=trashCommit]')?.submitTrash?.();
 case 'trashRetry':return retryTrash();
 case 'projectRemove':return confirmProjectRemoval(db.projects.find(p=>p.id===id));
 case 'projectRestore':case 'projectRemoveOK':return updateProjectList(db.projects.find(p=>p.id===id),a==='projectRestore')
 }
 if(!proj())return;
 const p=proj(),c=current(),m=branch('main');
 if(Object.hasOwn(sections,a)){closeModal();if(a==='meeting')chooseMeeting();if(a==='tree'){query=filter=focusFile='';bookmarkOnly=false}page=a;render();return}
 if(a.startsWith('meeting'))return meetingAction(a,id);
 if(/^sw[A-Z]/.test(a)||(page==='sw'&&a==='refresh'))return swAction(a);
 if(['approve','approveOK','release','releaseOK','reject','rejectOK'].includes(a))requireOwner(p);
 if(a.startsWith('nas')||(page==='nas'&&a==='refresh'))return nasAction(a,id);
 switch(a){
 case 'settings':settings();break;
 case 'shortcuts':shortcutModal();break;
 case 'engineering':engineeringModal();break;
 case 'engineeringReview':closeModal();page='check';render();break;
 case 'engineeringFiles':closeModal();selected=work().head;page='file';render();break;
 case 'license':modal('PartTree '+env.appVersion+' · 第三方组件','<h3>'+esc(env.gitVersion||'Git for Windows 未安装')+'</h3><h3>Microsoft WebView2 SDK</h3><pre style="white-space:pre-wrap;font-size:12px">'+esc(await rpc('license'))+'</pre>',btn('cancel','关闭'));break;
 case 'git':await openLog();break;
 case 'githubSettings':await githubSettings();break;
 case 'githubSave':{
  const p=proj();await rpc('githubSet',{project:p.id,remote:$('githubRemote').value});closeModal();toast('GitHub 仓库地址已保存。');break;
 }
 case 'githubCheck':{
  const p=proj(),remote=$('githubRemote').value;const check=await wait('正在检查 GitHub 远端…',()=>rpc('githubCheck',{project:p.id,remote}));
  $('formerr').textContent='远端连接成功，发现 '+check.heads+' 个分支引用和 '+check.tags+' 个正式版标签。';break;
 }
 case 'githubPush':{
  const p=proj();await rpc('githubSet',{project:p.id,remote:$('githubRemote').value});closeModal();await wait('正在推送 GitHub 分支和标签…',progress=>rpc('githubPush',{project:p.id},progress));toast('GitHub 分支和正式版标签已同步。');break;
 }
 case 'switchWork':modal('切换工作目录','<p class="hint">未上传的文件仍在各自目录。首次上传后建立分支，主线通过审核更新。</p>'+p.branches.slice(1).filter(b=>!b.tracking).map(b=>{const s=branchWorkStatus(p,b);return `<button data-act="activateWork" data-id="${esc(b.id)}" class="option ${b.id===p.work?'chosen':''}"><div class="grow"><b>${esc(b.name)}　·　${esc(b.head)}${b.draft?' · 未建分支':''}</b><small>${esc(b.path||'示例分支')}　·　${s.count} 个本地版本</small><small>${s.stale?'主线已更新':'基于当前主线'}${s.pending?' · 待审核 '+s.pending+' 项':''}${s.autos?' · 待整理 '+s.autos+' 个':''}</small></div>${icon(b.id===p.work?'ok':'right')}</button>`}).join(''),btn('cancel','取消'));break;
 case 'activateWork':if(!branch(id)||branch(id).tracking||id==='main')throw Error('请选择本机工作分支。');p.work=id;await persist();closeModal();resetView();render();break;
 case 'preset':setSkinFields(presets[id]);break;
 case 'skinIn':{const s=await rpc('skinIn');if(s)setSkinFields(JSON.parse(s));break}
 case 'skinOut':if(await rpc('skinOut',{value:JSON.stringify(formSkin(),null,2)}))$('formerr').textContent='已导出皮肤文件。';break;
 case 'prefs':{
  if(!$('interval').checkValidity()||!$('interval').value)throw Error('间隔需为 5 至 3600 秒的整数。');
  const owner=$('owner').value.trim(),prior=ownerOf(p),handoff=!p.demo&&owner.toLowerCase()!==prior.toLowerCase();
  if(!p.demo&&(!/^[a-z\d](?:[a-z\d-]{0,37}[a-z\d])?$/i.test(owner)||owner.includes('--')))throw Error('请填写有效的 GitHub 用户名。');
  if(handoff&&!$('ownerChange').checked)throw Error('请勾选确认负责人变更。');
  const pattern=$('codePattern').value.trim();await codeRule(pattern);
  if(handoff)(p.ownerHistory??=[]).push({previous:prior,owner,actor:env.user,time:now()});
  const changed=p.work!==$('work').value;p.work=$('work').value;p.auto=$('auto').checked;
  db.interval=+$('interval').value;db.tray=$('tray').checked;p.owner=owner;p.codePattern=pattern;db.skin=formSkin();await persist();await preferences();closeModal();if(changed)resetView();render();toast('设置已保存');break
 }
 case 'openData':await rpc('openDir');break;
 case 'openModules':await rpc('openModules');break;
 case 'moduleOpen':await openModule(id);break;
 case 'folder':await rpc('openDir',{token:branch(id).token});break;
 case 'refresh':await scan(false);if(p.remote)await remoteCheck(p);break;
 case 'workDetails':return showWorkChanges();
 case 'commit':closeModal();await beginCommit();break;
 case 'sendCommit':case 'onlyCommit':await commitOK(a==='sendCommit');break;
 case 'node':selected=id;graph();if(guide)markGuidePage();break;
 case 'bookmarks':bookmarkOnly=!bookmarkOnly;graph();{const button=document.querySelector('[data-act=bookmarks]');if(button)button.innerHTML=icon('tag')+(bookmarkOnly?'显示全部':'关键节点')}break;
 case 'toggleBookmark':{p.bookmarks??=[];if(p.bookmarks.includes(c.id))p.bookmarks=p.bookmarks.filter(x=>x!==c.id);else p.bookmarks.push(c.id);await persist();render();toast(p.bookmarks.includes(c.id)?'已标记为关键节点':'已取消关键节点');break}
 case 'focus':bookmarkOnly=false;focusFile=codeFiles[id].p;filter=query='';page='tree';render();break;
 case 'clearFile':bookmarkOnly=false;focusFile=filter=query='';render();break;
 case 'showExisting':closeModal();resetView();selected=id;render();break;
 case 'show':resetView();selected=id;render();$('list')?.querySelector('.sel')?.scrollIntoView({block:'nearest'});break;
 case 'copy':{
  const v=await wait('正在校验并取出文件…',progress=>rpc('copy',refOf(c),progress));
  if(v)modal('已取出 '+c.id+' 的副本','<div class="note">'+esc(v.path)+'</div><p class="hint">目录结构已保留。请在 SolidWorks 中核对装配体和工程图的外部引用。</p>',btn('cancel','完成','','primary'));
  break
 }
 case 'clearFiles':$('findFile').value='';$('fileTypeFilter').value='';$('findFile').oninput();$('findFile').focus();break;
 case 'code':{
  const f=codeFiles[id];actionId=id;
  modal('文件编码','<b>'+esc(f.p)+'</b><div class="note">内部编码　'+esc(f.id)+'</div>'+field('自定义编码',`<input type="text" maxlength="60" id="title" value="${esc(f.code)}">`)+(p.codePattern?'<p class="hint">当前项目规则　'+esc(p.codePattern)+'</p>':'')+'<p class="hint">编码仅保存到本机索引。修改编码不会更改文件名、路径或 SolidWorks 属性。移动或重命名会按新文件登记。</p>',confirmButtons('codeOK','保存编码'));break
 }
 case 'codeOK':{
  const value=$('title').value.trim(), f=codeFiles[actionId];
  if(value&&!await codeRule(p.codePattern,value))throw Error('编码不符合当前项目正则规则。');
  if(value&&p.codes.some(x=>x.id!==f.id&&x.code.toUpperCase()===value.toUpperCase()))throw Error('项目中已有相同编码。');
  p.codes.find(x=>x.id===f.id).code=value;await persist();closeModal();render();break
 }
 case 'sharedImpact':{
  const f=codeFiles[id],related=relatedProjects(p,f);actionId=id;
  if(!related.length)throw Error('没有找到其他项目中的同编码或同名文件。');
  modal('共用零件影响分析',`<b>${esc(f.p)}</b><p class="hint">这个文件可能同时用于以下项目。修改前先决定继续共用，或在当前项目另存为新件。</p><div class="stack">${related.map(x=>`<div class="option"><div class="grow"><b>${esc(x.name)}</b><small>${esc((x.codes||[]).find(c=>(f.code&&c.code===f.code)||baseName(c.p)===baseName(f.p))?.p||'已登记关联')}</small></div>${tag('可能受影响','amber','clock')}</div>`).join('')}</div>`,btn('sharedUse','继续共用','ok')+btn('sharedClone','标记另存为新件','copy')+btn('cancel','稍后'));
  break;
 }
 case 'sharedUse':{
  const f=codeFiles[actionId];rememberSharedDecision(f,'shared');await persist();closeModal();render();toast('已记录继续共用，修改会沿用当前零件编码。');break;
 }
 case 'sharedClone':{
  const f=codeFiles[actionId];rememberSharedDecision(f,'clone');await persist();closeModal();render();toast('已标记另存为新件，请从版本详情取出副本后再修改。');break;
 }
 case 'cadLinks':{
  const f=codeFiles[id],peers=cadPeers(codeFiles,f);
  if(guide&&!guide.seen&&p.demo&&f.p==='上壳.SLDPRT'){guide.seen=true;drawGuide()}
  modal('关联 CAD 文件核对',`<b>${esc(f.p)}</b><p class="hint">以下文件与当前文件使用相同名称主体，可能是配套的模型、工程图或交换文件。请在 SolidWorks 中确认实际引用路径。</p><div class="stack">${peers.map(x=>`<div class="option"><div class="grow"><b>${esc(x.p)}</b><small>${esc(cadLabel(x.p))}</small></div>${fileIcon(x.p)}</div>`).join('')}</div><div class="note">PartTree 保留文件名和引用关系，不会自动改写 SolidWorks 外部引用。</div>`,btn('cancel','完成','','primary'));
  break;
 }
 case 'new':modal('从 '+c.id+(p.demo?' 新建分支':' 新建工作副本'),field(p.demo?'分支名称':'副本名称（上传时可改）','<input type="text" id="title" maxlength="36" placeholder="例如：上壳方案 B">')+`<p class="hint">${p.demo?'从选定的示例节点分出一条新分支。':'请选择原工作目录以外的位置。软件会生成并切换到独立工作副本。上传变更后才会创建 Git 分支。'}</p>`,confirmButtons('newOK',p.demo?'创建分支':'选择存放位置'));break;
 case 'newOK':await newBranch();break;
 case 'apply':addReview(c);await persist();render();toast('已提交审核。');break;
 case 'reject':actionId=id;modal('驳回并生成修改待办',field('驳回理由（必填）','<textarea rows="4" id="title" maxlength="500" placeholder="请说明需要修改的内容"></textarea>')+'<small>将创建关联送审版本的修改待办，保留驳回理由及操作人。</small>',confirmButtons('rejectOK','驳回并创建待办'));break;
 case 'approve':{
  actionId=id;const r=p.reviews.find(x=>x.id===id),ref=byId(r.ref);
  if(!p.demo){
   const d=await wait('Git 正在查找共同版本并比对文件…',()=>rpc('compare',refOf(ref)));
   const blocked=r.base!==d.main||d.mainOnly>0||d.conflicts>0;
   resolutionDraft=blocked?{...d,project:p.id,review:r.id}:null;
   const supersede=ref.resolved&&p.reviews.find(x=>x.ref===ref.resolved.version&&x.status==='待审核');
   const rows=d.rows.map(x=>`<div class="fileline diff-row" data-kind="${esc(x.kind)}">${fileIcon(x.path)}<span class="grow" style="overflow-wrap:anywhere">${esc(x.path)}</span>${tag(x.kind,['双方改动','仅主线'].includes(x.kind)?'amber':'gray')}</div>`).join('');
   modal('审核合入主线',`<h3>${esc(ref.title)}</h3><div class="note">共同版本 ${esc(d.ancestor)}　·　主线 ${esc(d.main)}　·　送审 ${esc(d.version)}</div>
    <div class="row wrap">${tag(d.rows.length+' 个文件有差异')}${tag(d.conflicts+' 个双方改动',d.conflicts?'amber':'good')}${tag(d.mainOnly+' 个仅主线改动',d.mainOnly?'amber':'good')}</div>
    <div class="row diff-filters">${btn('diffFilter','全部','','small chosen','all')}${btn('diffFilter','双方改动','','small','双方改动')}${btn('diffFilter','仅主线','','small','仅主线')}${btn('diffFilter','送审侧','','small','送审')}</div>
    <div style="max-height:26vh;overflow:auto" id="diffRows">${rows||empty('两个版本的文件内容相同')}</div>
    ${!blocked&&supersede?`<label class="note row"><input type="checkbox" id="closeSource" checked>同时将原申请 ${esc(supersede.ref)} 标记为已替代，保留记录，不生成重复待办。</label>`:''}
    <p class="${blocked?'error':'hint'}">${blocked?'主线已变化或有待核对的修改，已停止合入。请从最新主线另开分支，手工整理后重新送审。':'合入后主线采用送审节点的全部文件，保留两个父版本。请在 SolidWorks 中核对装配关系。'}</p>`,
    blocked?btn('cancel','返回')+(d.rows.length?btn('resolve','人工整理','merge','primary'):''):confirmButtons('approveOK','确认合入'));break
  }
  modal('审核合入主线',`<h3>${esc(ref.title)}</h3><div class="note">${esc(ref.id)}　→　${esc(m.head)}　·　${ref.count} 个文件</div><p>采用送审节点的完整文件清单作为新主线。历史版本保留，不覆盖任何工作目录。请先核对文件差异。</p>`,confirmButtons('approveOK','确认合入'));break
 }
 case 'resolve':requireOwner(p);return openResolution();
 case 'workMerge':return mergeWork(id);
 case 'resolveCreate':if(!resolutionDraft?.work)requireOwner(p);return makeResolution();
 case 'resolutionInfo':return showResolution(work());
 case 'approveOK':await decide(true);break;
 case 'rejectOK':await decide(false);break;
 case 'diffFilter':{
  const value=id||'all';document.querySelectorAll('.diff-row').forEach(row=>{const kind=row.dataset.kind;row.hidden=value!=='all'&&(value==='送审'?['送审新增','送审修改','送审移除'].indexOf(kind)<0:kind!==value)});
  document.querySelectorAll('.diff-filters button').forEach(b=>b.classList.toggle('chosen',b.dataset.id===value));break;
 }
 case 'release':return prepareRelease();
 case 'releaseOK':return finishRelease();
 case 'delivery':case 'deliverySave':return deliveryAction(a,id);
 }
}
document.addEventListener('click',e=>{const b=e.target.closest('button[data-act]');if(b&&!b.disabled)run(()=>action(b.dataset.act,b.dataset.id))});
document.addEventListener('keydown',e=>{
 if(e.key==='F1'&&db&&!document.body.classList.contains('locked')&&!e.defaultPrevented&&!e.isComposing){
  e.preventDefault();if(!$('dialog').open)run(()=>action('usageFlow'));return
 }
 if(!proj()||document.body.classList.contains('locked'))return;
 const mod=e.ctrlKey||e.metaKey,key=e.key.toLowerCase();
 if(e.defaultPrevented||e.isComposing||e.altKey)return;
 if($('dialog').open||busy||saving||e.target.closest?.('input,textarea,select,[contenteditable]')){
  if(e.key==='F5'||(mod&&['k','r'].includes(key)))e.preventDefault();
  return
 }
 if(mod&&key==='k'){e.preventDefault();run(()=>action('shortcuts'));return}
 if(mod&&e.shiftKey&&key==='r'){e.preventDefault();run(async()=>{page='tree';resetView();render();await action('refresh')});return}
 if(mod&&e.shiftKey&&key==='v'&&!$('dialog').open&&page==='tree'){e.preventDefault();run(()=>action('commit'));return}
 if(e.key==='F5'&&!$('dialog').open){e.preventDefault();run(()=>action('refresh'))}
});
async function enterWorkspace(){
 env=await rpc('init');nasView.generation=env.nasGeneration||0;saved=env.state;
 db=saved?JSON.parse(saved):{schema:1,tray:true,interval:30,skin:presets[0],current:'sample',projects:[sample()]};
 if(!saved)await persist();
 await preferences();resetView();
 await run(()=>queueCall('nasQueue'));
 if(proj()&&!proj().demo){try{await loadLog(proj())}catch(e){err=e.message;warn(e)}}
 if(collabEnabled())await syncCollabRead();
 render();document.body.classList.remove('locked');$('gate').replaceChildren();
 if(env.trashCleaning)toast('有存档仍被占用。请在「切换项目」的回收站中重试清理。');
 beginFeedbackSync()
}
const ready=startAccount();
ready.catch(e=>loginPage('',e.message));
