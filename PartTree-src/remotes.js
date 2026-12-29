'use strict';
// Remote state is scoped to the signed-in account and the exact project object.
// Only a completed pull advances the tracking ref. Polls never change the work ref.
let remoteViews=new WeakMap(),remoteSession=0,remoteRunning=null,remoteForm=null,remotePolling=false;
const remoteView=p=>{
 if(!remoteViews.has(p))remoteViews.set(p,{last:'',result:null,error:'',alert:'',working:''});
 return remoteViews.get(p)
};
const remoteTrack=p=>p.branches.find(b=>b.tracking&&b.id===p.remote?.tracking);
const remoteBase=p=>p.commits.find(c=>c.id===(remoteTrack(p)?.head||p.branches.find(b=>b.id===p.work)?.head));
const remoteValid=(p,r)=>!!env&&!!db&&db.projects.includes(p)&&!projectRemoved(p.id)&&p.remote===r;
const remotePending=p=>p.remote&&!!remoteView(p).result?.changed;
const remoteName=s=>s.kind==='share'?'PartTree 共享项目':'普通 CAD 文件夹';
const remoteAutoText='自动拉取到只读分支';
const remoteStamp=t=>t&&!isNaN(Date.parse(t))?fmt(t):'';
function resetRemotes(){
 remoteRunning?.row?.close();
 remoteViews=new WeakMap();remoteSession++;nasView.fetch=null;remoteRunning=remoteForm=null;remotePolling=false
}
function remoteLabel(p){
 if(!p?.remote)return '';
 const s=remoteView(p);
 return s.working||((s.error||s.result?.notice||s.result?.older)?'待核对':s.result?.changed?('更新 '+s.result.snapshot.changes.length):p.remote.auto?'自动拉取':'已绑定')
}
function remoteBadge(){
 const p=proj(),button=$('remoteNav');
 if(!button||!p)return;
 const state=remoteLabel(p);
 button.innerHTML=icon('cloud')+'远端仓库'+(state?'<span class="remote-badge '+(remotePending(p)||state==='待核对'?'attention':'')+'">'+esc(state)+'</span>':'');
 button.title=p.remote?remoteView(p).error||remoteView(p).result?.notice||p.remote.source.root:'连接 NAS 或查看 GitHub 版本清单'
}
async function openRemoteNotice(project){
 if(!db||!env||document.body.classList.contains('locked'))return;
 const p=listedProjects().find(item=>item.id===project);
 if(!p?.remote)return;
 if(busy||saving||watching||$('dialog').open)return toast(p.name+' 有远端消息，请在操作完成后查看。');
 $('toast').hidden=true;
 if(p!==proj())await activate(p.id);
 if(proj()===p&&p.remote)remotePanel(p)
}
function remoteAlert(p,text){
 const message=p.name+' · '+text;
 toast(message);
 const link=document.createElement('button');
 link.type='button';link.textContent='查看';link.onclick=()=>run(()=>openRemoteNotice(p.id));
 $('toast').append(link);
 rpc('remoteNotify',{message,project:p.id}).catch(()=>{})
}
const remotePanelVisible=p=>$('dialog').open&&$('remoteCurrent')?.dataset.project===p.id&&proj()===p;
function remoteProgress(request,update){
 const job=remoteRunning;
 if(!job||request!==job.request||job.cancelled||job.session!==remoteSession)return;
 job.progress=update;job.row?.update(update);
 if(job.panel?.isConnected||job.p&&remotePanelVisible(job.p)){
  const host=$('remoteProgress');
  if(!host)return;
  // Keep the meter above the scroll area, even when the user confirmed
  // from the bottom of a long file list. The cancel action stays visible.
  if(host.parentElement!==$('dialog'))$('dialog').querySelector('.dhead').after(host);
  showTransfer(host,update)
 }
}
function applyingRemote(job){
 job.applying=true;
 remoteProgress(job.request,{stage:'更新本机版本记录'});
 if(job.panel?.isConnected||job.p&&remotePanelVisible(job.p)){
  $('dialog').querySelectorAll('[data-act=cancel],[data-act=remoteAbort]').forEach(button=>{
   if(job.controls&&!job.controls.includes(button))job.controls.push(button);
   button.disabled=true
  })
 }
}
function remoteClose(){
 if(remoteRunning?.manual&&remoteRunning.panel?.isConnected){
  if(remoteRunning.applying)return false;
  remoteRunning.cancelled=true;
  rpc('remoteCancel').catch(()=>{})
 }
 return true
}
async function remoteJob(p,label,manual,fn){
 if(remoteRunning)throw Error('正在'+remoteRunning.label+'，请稍后再试。');
 const job=remoteRunning={label,manual,session:remoteSession,p,cancelled:false,request:uid()};
 const state=p&&remoteView(p);
 if(!manual&&label.includes('下载'))job.row=backgroundTransfer('正在自动拉取',p?.name||'');
 if(state){state.working=label.includes('下载')?'拉取中':'检查中';remoteBadge()}
 if(manual){
  const panel=job.panel=$('dialog').querySelector('.remote-panel');
  if(panel){
   job.controls=[...$('dialog').querySelectorAll('input:enabled,textarea:enabled,select:enabled,button:enabled:not([data-act=cancel])')];
   job.controls.forEach(b=>b.disabled=true);
   panel.setAttribute('aria-busy','true');
   $('formerr').textContent='';
   job.back=$('dialog').querySelector('.actions [data-act=cancel]');
   if(job.back){job.original=job.back.innerHTML;job.back.textContent='取消操作'}
   else if(!$('dialog').querySelector('.actions [data-act=remotePullOlder]')){
    job.stop=document.createElement('button');job.stop.dataset.act='cancel';job.stop.textContent='取消操作';$('dialog').querySelector('.actions').prepend(job.stop)
   }
   remoteProgress(job.request,{stage:label+'…'})
  }
 }
 try{return await fn(job)}
 catch(e){if(!job.cancelled)throw e}
 finally{
  job.row?.close();
  if(remoteRunning===job)remoteRunning=null;
  if(state)state.working='';
  if(job.panel?.isConnected){
   job.panel.removeAttribute('aria-busy');job.controls.forEach(b=>b.disabled=false);
   if(job.back)job.back.innerHTML=job.original;job.stop?.remove();
   if($('remoteProgress'))$('remoteProgress').hidden=true
  }
  if(job.session===remoteSession){
   remoteBadge();
   if(job.cancelled&&!manual&&p&&remotePanelVisible(p)&&p.remote)remotePanel(p)
  }
 }
}
const remoteLive=job=>job.session===remoteSession&&!job.cancelled&&!!env&&!!db;
function remoteFrame(content){return '<div class="remote-panel"><div id="remoteProgress" hidden></div>'+content+'</div>'}
function remoteKindTab(k,active,title,caption){
 return `<button type="button" data-act="remoteKind" data-id="${k}" aria-pressed="${k===active}">${icon(k==='share'?'nas':'file')}<span><b>${title}</b><small>${caption}</small></span>${k===active?icon('ok'):''}</button>`
}
async function remoteSetup(p=null){
 if(!env.gitVersion)throw Error('请先安装 Git for Windows，重启后再连接。');
 if(p?.demo)throw Error('示例项目无法绑定远端，请从切换项目窗口连接。');
 const r=p?.remote;
 const d=remoteForm={p,r,kind:'share',root:env.nas||'',repo:'',gitBranch:'main',sourceId:'',branch:'',list:null,result:null,auto:!!r?.auto};
 if(r)Object.assign(d,r.source);
 else if(p){const gh=await rpc('githubInfo',{project:p.id});if(remoteForm!==d||p!==proj())return;d.repo=gh.remote||''}
 remoteWizard(d)
}
function remoteLocationMarkup(d,share){
 const v=d.location;
 const entry=`<div class="source-path">
 <div class="row between wrap"><label for="remoteRoot"><b>${share?'NAS 共享根目录':'NAS 工程文件夹'}</b></label>
 <div class="row wrap">${env.nas?btn('remoteHome','返回已设 NAS','nas','link small'):''}${btn('remotePickCad','选 CAD 文件定位','search','small')}${btn('remotePick','浏览文件夹','file','small source-browse')}</div></div>
 <div class="row"><textarea class="grow" id="remoteRoot" rows="1" autocomplete="off" spellcheck="false" maxlength="1024" placeholder="粘贴共享路径或映射盘路径，按 Enter 查看" title="${esc(d.root)}">${esc(d.root)}</textarea>${btn('remoteInspect','查看目录','eye')}</div>`;
 const tip=share?'选包含 PartTree-v1 的上级目录。普通工程可直接选 CAD 文件定位。':'选工程根目录，或用 STEP、总装等文件定位。拉取范围包括整个目录及子目录。';
 if(!v)return entry+`<small id="remotePathTip">${tip}</small></div>`;
 const count=v.assemblies+v.parts+v.drawings+v.exchange+v.other;
 const change=share&&!v.shared?btn('remoteKind','改用普通 CAD 文件夹','right','link small','folder'):
  !share&&v.shared?btn('remoteKind','改用共享项目','right','link small','share'):'';
 const row=(v.sample?`<div class="row source-example">${fileIcon(v.sample)}<span class="ell" title="${esc(v.sample)}">${esc(v.sample)}</span><small>${v.selected?'定位文件':'本层文件'}</small></div>`:'');
 const status=share?(v.shared?'已识别 PartTree 共享目录':'此层未找到 PartTree-v1'):(v.selected?'已定位到文件夹':'已选择工程目录');
 const summary=`<div class="source-summary" id="sourceSummary" aria-live="polite">
  <div class="row source-head">${icon(v.shared?'nas':'file')}<b class="ell" title="${esc(v.root)}">${esc(v.name)}</b>
   ${tag(status,share&&!v.shared?'amber':'good')}<div class="grow"></div>
   ${v.parent?btn('remoteUp','上一级','up','link small'):''}
  </div>
  ${v.adjusted?'<small>已返回 PartTree-v1 的上级目录。</small>':''}
  ${count||!share?`<div class="row wrap source-counts"><span>本层${v.truncated?'前 500 项':''}</span>${tag('装配体 '+v.assemblies,'good')+tag('零件 '+v.parts)+tag('工程图 '+v.drawings,'amber')+(v.exchange?tag('交换文件 '+v.exchange):'')+(v.other?tag('配套文件 '+v.other,'gray'):'')}<span>子文件夹 ${v.folders}${v.truncated?' 以上':''}</span></div>`:''}
  ${row}
  ${v.children.length?`<div class="row source-children" id="sourceChildren">
   ${v.children.slice(0,3).map((name,i)=>`<button type="button" class="source-child small" data-act="remoteDown" data-id="${i}" title="${esc(name)}">${icon('file')}<span class="ell">${esc(name)}</span></button>`).join('')}
   ${v.children.length>3?btn('remoteMore','更多目录','down','small link'):''}
  </div>`:''}
  ${v.truncated?'<small>预览仅列出前 500 项，可用「浏览文件夹」查找其余内容。</small>':''}
  <div class="row wrap between"><small class="grow">${share?(v.shared?(d.list?'请核对下方的项目名、分支和版本。':'点「读取共享项目」选择项目与分支。'):'可进入子文件夹或切换来源。'):'将对比本目录及子目录中的 CAD、表格、文档和其他普通文件。请先核对范围。'}</small>${change}</div>
 </div>`;
 return entry+summary+`<small hidden id="remotePathTip">${tip}</small></div>`
}
function remoteInvalidate(d){
 d.location=null;d.anchor=d.branch=d.sourceId='';d.result=null;
 $('sourceSummary')?.remove();$('remotePathTip').hidden=false;
 if(d.list){
  d.list=null;$('dialog').querySelector('.remote-list')?.remove();
  if(d.kind==='share'){
   $('dialog').querySelector('.actions [data-act=remoteBrowse]:not(.primary)')?.remove();
   const b=$('dialog').querySelector('.actions .primary');b.dataset.act='remoteBrowse';b.innerHTML=icon('nas')+'读取共享项目'
  }
  showRemoteBranches(d)
 }
}
async function inspectLocation(path,viaFile=false){
 const d=remoteFields();
 if(!path?.trim())throw Error('请填写路径，或点「浏览文件夹」选择工程。');
 const v=await remoteJob(null,'查看目录',true,async job=>{
  const data=await rpc('remoteInspect',{root:path,request:job.request});
  if(remoteLive(job))return data
 });
 if(!v||remoteForm!==d)return;
 if(v.root.toLowerCase()!==d.root.toLowerCase()||v.selected||viaFile||v.adjusted)remoteInvalidate(d);
 d.location=v;d.root=v.root;
 if(v.selected||viaFile)d.kind='folder';
 if(v.adjusted)d.kind='share';
 remoteWizard(d);
 $('sourceSummary')?.scrollIntoView({block:'nearest'})
}
async function remotePickLocation(file){
 const d=remoteFields(),input=$('remoteRoot');
 const path=await remoteJob(null,'打开 Windows 选择窗口',true,async job=>{
  const choice=await rpc(file?'remotePickCad':'remotePick',{root:d.root,kind:d.kind});
  if(remoteLive(job))return choice
 });
 if(!path||remoteForm!==d||!input.isConnected||!$('dialog').open)return;
 return inspectLocation(path,file)
}
function remoteMoreFolders(){
 const v=remoteForm.location,area=$('sourceChildren');
 if(!v||!area)return;
 area.classList.add('expanded');
 area.innerHTML='<input id="sourceFind" type="search" placeholder="搜索当前层级的子文件夹" aria-label="搜索子文件夹"><div class="source-results" id="sourceResults"></div>';
 const find=$('sourceFind'),list=$('sourceResults');
 const fill=()=>{
  const term=find.value.trim().toLowerCase();
  list.innerHTML=v.children.map((n,i)=>n.toLowerCase().includes(term)?
    `<button class="small source-child" type="button" title="${esc(n)}" data-act="remoteDown" data-id="${i}">${icon('file')}<span class="ell">${esc(n)}</span></button>`:'').join('')||'<small>未找到匹配目录</small>'
 };
 find.oninput=fill;fill();find.focus()
}
function remotePathShortcut(){
 const value=$('remoteRoot').value.trim().replace(/["\s\\/]+$/,'');
 return !!cadFormat(value)||/[\\/]PartTree-v1$/i.test(value)
}
function remoteWizard(d){
 const share=d.kind==='share',rows=d.list?.rows||[];
 let choose=rows.findIndex(x=>x.id===d.anchor);
 if(choose<0)choose=rows.findIndex(x=>x.record.projectId===d.sourceId&&x.record.branch===d.branch);
 const list=share&&d.list?`<div class="remote-list">${rows.length?field('共享项目与分支 · '+rows.length+' 项',`<select id="remoteBranch">${rows.map(({id,record:r},i)=>`<option value="${i}" ${i===choose?'selected':''}>${esc([d.list.forks?.[id]?'分叉 · '+r.project:r.project,r.branch,r.version,r.author,r.oid.slice(0,9)].join('  ·  '))}</option>`).join('')}</select>`)+'<div id="remoteRoute"></div>':'<p class="hint">未找到共享版本。请选择含 PartTree-v1 的上级目录，或切换到普通 CAD 文件夹。</p>'}${d.list.rejected?'<small>已跳过 '+d.list.rejected+' 条异常记录。</small>':''}</div>`:'';
 const needsList=share&&!d.list?.rows?.length;
 modal(d.p?(d.r?'更改远端来源':'绑定当前项目'):'连接远端仓库',remoteFrame(`
  ${d.p?'<div class="row">'+tag(d.p.name,'','box')+'<small>与本机 '+esc(remoteBase(d.p).id)+' 对比</small></div>':''}
  <div class="remote-kinds">${remoteKindTab('share',d.kind,'PartTree 共享项目','已有 PartTree-v1 共享库')}${remoteKindTab('folder',d.kind,'普通 CAD 文件夹','SW、STEP 和配套文件')}</div>
  ${remoteLocationMarkup(d,share)}
  ${list}
  <div class="remote-gh"><div class="row">${icon('tree')}<b>GitHub 版本清单</b>${tag('可选','gray')}<div class="grow"></div>${btn('remoteBranches','读取分支','refresh','link small')}</div>
  <div class="remote-fields">${field('CAD 项目仓库',`<input id="remoteRepo" spellcheck="false" placeholder="账号/仓库名 或 GitHub 地址" value="${esc(d.repo)}">`)}
  ${field('分支',`<input id="remoteGitBranch" spellcheck="false" placeholder="main" value="${esc(d.gitBranch||'main')}">`)}</div>
  <div id="remoteChoices" hidden></div>
  <small>读取该分支的 version.json 和 manifest.json，项目文件从 NAS 拉取。留空时仅对比 NAS。</small></div>
  <p class="hint">${icon('eye')} 仅查看来源，确认后才下载到本机。不会修改 NAS 或原有上传设置。</p>
 `),btn('cancel','取消')+(share&&d.list?.rows?.length?btn('remoteBrowse','重新读取','refresh'):'')+btn(needsList?'remoteBrowse':'remoteCompare',needsList?'读取共享项目':'拉取对比',needsList?'nas':'refresh','primary'));
 showRemoteBranches(d);
 $('remoteRepo').addEventListener('input',()=>{d.refs=null;showRemoteBranches(d)});
 const route=()=>{
  const row=rows[$('remoteBranch').value],r=row.record,n=d.list.forks?.[row.id];
  $('remoteRoute').innerHTML=`<small>${esc(r.title)} · ${esc(remoteStamp(r.time))} · 项目 #${esc(r.projectId.slice(0,8))}</small>`+
   (n?`<div class="remote-warning"><b>同名分支有 ${n} 条路线</b> · 确认后只跟随所选路线，其他路线仍会保留。</div>
   <div class="route-options" role="group" aria-label="选择后续跟随的路线">${rows.map(({record:item,id},i)=>{
    if(item.projectId!==r.projectId||item.branch!==r.branch)return '';
    return `<button type="button" aria-pressed="${id===row.id}" data-route="${i}">${icon(id===row.id?'ok':'tree')}<span class="grow"><span class="row wrap"><b>${esc(item.author)}</b><span>${esc(item.version)}</span><span class="mono">${esc(item.oid.slice(0,9))}</span></span><small>${esc(item.title)}</small></span></button>`
   }).join('')}</div>`:'');
  $('remoteRoute').querySelectorAll('[data-route]').forEach(button=>button.onclick=()=>{
   const index=button.dataset.route;
   $('remoteBranch').value=index;route();showRemoteBranches(d);
   $('remoteRoute').querySelector('[data-route="'+index+'"]')?.focus({preventScroll:true})
  })
 };
 if($('remoteBranch')){route();$('remoteBranch').addEventListener('change',()=>{route();showRemoteBranches(d)})}
 $('remoteGitBranch').addEventListener('input',()=>{if($('remoteGitChoice'))$('remoteGitChoice').value=''});
 const path=$('remoteRoot');
 const home=$('dialog').querySelector('[data-act=remoteHome]');
 const resizePath=()=>{
  if(home)home.hidden=path.value.trim()===env.nas;
  path.style.height='auto';path.style.height=(path.scrollHeight+2)+'px'
 };
 path.addEventListener('paste',e=>{
  const value=e.clipboardData?.getData('text/plain')?.trim();
  if(!value||path.disabled)return;
  if(/[\r\n]/.test(value)||value.length>path.maxLength){
   e.preventDefault();$('formerr').textContent=value.length>path.maxLength?'路径过长，请选用更短的共享路径。':'请一次粘贴一个文件或文件夹地址。';return
  }
  if(!/^"?(?:[a-z]:[\\/]|\\\\)/i.test(value))return;
  e.preventDefault();
  path.setRangeText(value,0,path.value.length,'end');
  path.dispatchEvent(new Event('input',{bubbles:true}))
 });
 path.addEventListener('input',()=>{
  $('formerr').textContent='';
  if(/[\r\n]/.test(path.value))path.value=path.value.trim().replace(/[\r\n]+/g,' ');
  path.title=path.value;remoteInvalidate(d);resizePath()
 });
 resizePath();
 path.addEventListener('keydown',e=>{
  if(e.key==='Enter'&&!e.isComposing){e.preventDefault();if(!remoteRunning)run(()=>action('remoteInspect'))}
 });
 if(path.value)path.setSelectionRange(path.value.length,path.value.length)
}
function showRemoteBranches(d){
 const box=$('remoteChoices');box.replaceChildren();box.hidden=!d.refs;
 if(!d.refs)return;
 if(!d.refs.length){box.innerHTML='<small>此仓库尚无可读分支，请先从 PartTree 推送一个版本。</small>';return}
 const oid=d.list?.rows?.[$('remoteBranch')?.value]?.record.oid;
 const rows=d.refs.slice().sort((a,b)=>(b.oid===oid)-(a.oid===oid));
 box.innerHTML=field('选择 GitHub 分支 · '+rows.length+(rows.length>=500?' 项，未列出时请手填':''),`<select id="remoteGitChoice"><option value="">选择后填入分支名</option>${rows.map(x=>`<option value="${esc(x.name)}" ${x.name===$('remoteGitBranch').value?'selected':''}>${esc((oid===x.oid?'与 NAS 提交一致 · ':'')+x.name+' · '+x.oid.slice(0,9))}</option>`).join('')}</select>`);
 $('remoteGitChoice').onchange=e=>{if(e.target.value)$('remoteGitBranch').value=e.target.value}
}
async function remoteBranches(){
 const d=remoteFields();
 if(!d.repo)throw Error('请先填写 CAD 项目的 GitHub 仓库。');
 const refs=await remoteJob(null,'读取 GitHub 分支',true,async job=>{
  const rows=await rpc('remoteBranches',{request:job.request,repo:d.repo});
  if(remoteLive(job))return rows
 });
 if(!refs||remoteForm!==d)return;
 d.refs=refs;showRemoteBranches(d);$('remoteGitChoice')?.focus()
}
function remoteFields(){
 const d=remoteForm;
 d.root=$('remoteRoot').value.trim();d.repo=$('remoteRepo').value.trim();d.gitBranch=$('remoteGitBranch').value.trim()||'main';
 const row=d.list?.rows?.[$('remoteBranch')?.value];
 if(row){d.sourceId=row.record.projectId;d.branch=row.record.branch;d.anchor=row.id}
 return d
}
async function remoteBrowse(){
 const d=remoteFields();
 if(!d.root)throw Error('请填写或选择 NAS 共享根目录。');
 if(remotePathShortcut()&&!d.location)return inspectLocation(d.root);
 const list=await remoteJob(null,'读取共享项目',true,async job=>{
  const data=await rpc('remoteBrowse',{root:d.root});
  if(remoteLive(job))return data
 });
 if(!list||remoteForm!==d)return;
 d.list=list;d.root=list.root;remoteWizard(d);
 if($('remoteBranch'))$('remoteBranch').focus()
}
function remoteSource(d){
 const {kind,root,sourceId,branch,repo,gitBranch}=d;
 return {kind,root,sourceId,branch,repo,gitBranch}
}
function remoteSame(a,b){
 return a.kind===b.kind&&a.root.toLowerCase()===b.root.toLowerCase()&&a.sourceId===b.sourceId&&a.branch===b.branch
}
async function remoteCompare(){
 const d=remoteFields(),p=d.p;
 if(!d.root)throw Error('请填写或选择 NAS 目录。');
 if(remotePathShortcut()&&!d.location)return inspectLocation(d.root);
 if(d.kind==='share'&&!$('remoteBranch'))return remoteBrowse();
 const result=await remoteJob(p,d.repo?'读取 GitHub 清单并核对 NAS':'读取 NAS 并对比文件',true,async job=>{
  const v=await rpc('remoteCheck',{request:job.request,source:JSON.stringify(remoteSource(d)),previous:p?remoteBase(p).key:'',project:p?.id||'',picked:d.kind==='share'?d.anchor:''});
  if(remoteLive(job))return v
 });
 if(!result||remoteForm!==d)return;
 const exists=db.projects.find(x=>x!==p&&x.remote&&remoteSame(x.remote.source,result.source));
 if(exists){
  if(projectRemoved(exists.id))return removedProjectList(exists.id);
  return modal('这个来源已绑定','<p>已连接到「'+esc(exists.name)+'」，可以在该项目中检查更新。</p>',btn('remoteBack','返回')+btn('choose','打开项目','box','primary',exists.id))
 }
 d.result=result;Object.assign(d,result.source);
 remotePreview(d)
}
function remoteSummary(v){
 const s=v.source,i=v.info;
 return `<div class="remote-summary"><div class="row">${icon(s.kind==='share'?'nas':'file')}<b class="grow ell" title="${esc(v.name)}">${esc(v.name||remoteName(s))}</b>${tag(i.version,'','tree')}</div>
  <small>${esc(s.root)}${s.branch?'　·　'+esc(s.branch):''}</small>
  ${s.repo?'<small>GitHub　'+esc(s.repo+' / '+s.gitBranch+'　·　'+i.oid.slice(0,9))+'</small>':''}
  ${i.author?'<small>'+esc([i.author,remoteStamp(i.time),i.title].filter(Boolean).join('　·　'))+'</small>':''}</div>`
}
function remoteDiff(v){
 if(v.paused)return '<div class="remote-warning" role="status"><b>已暂停自动拉取</b><p>'+esc(v.notice)+'</p>'+btn('remoteRoutes','选择共享路线','tree','small')+'</div>';
 const files=v.snapshot.changes,n=op=>files.filter(c=>c.op===op).length;
 return `<div class="remote-diff">
  <div class="row wrap between"><b>${v.changed?(!v.previous?'待拉取的 CAD 文件':files.length?'CAD 文件有更新':'文件内容相同，保留独立提交'):'CAD 文件已是最新'}</b><small>共 ${v.snapshot.count} 个文件 · ${size(v.snapshot.bytes)}</small></div>
  ${files.length?`<div class="row wrap">${tag('新增 '+n('新增'),'good')}${tag('修改 '+n('修改'))}${tag('移除 '+n('移除'),'amber')}<div class="grow"></div><small>预计下载 ${size(v.download)}</small></div>
    ${files.length>10?'<input id="remoteSearch" type="search" placeholder="按相对路径或变更类型筛选" aria-label="筛选变更">':''}
    <div class="remote-files" id="remoteFiles"></div>`:''}
  ${v.fetch?.byContent?'<p class="remote-warning">仅找到清单一致的主线 '+esc(v.fetch.basis)+'，请确认它就是共同基准。</p>':''}
  ${v.older?'<p class="remote-warning">远端版本早于上次拉取的版本，可能已回退。自动拉取已暂停，请先核对。</p>':''}
  ${v.notice?'<p class="remote-warning">'+esc(v.notice)+' 已暂停拉取。</p>':''}</div>`
}
function remoteRows(v){
 const list=$('remoteFiles');if(!list)return;
 const show=()=>{
  const q=($('remoteSearch')?.value||'').toLowerCase(),files=v.snapshot.changes.filter(c=>(c.p+c.op).toLowerCase().includes(q));
  let offset=0;
  list.innerHTML=files.length?'':empty('没有匹配的文件');
  function append(){
   list.querySelector('button')?.remove();
   const chunk=files.slice(offset,offset+80);offset+=chunk.length;
   list.insertAdjacentHTML('beforeend',chunk.map(c=>`<div class="row">${fileIcon(c.p)}<span class="grow">${esc(c.p)}</span>${tag(c.op,c.op==='移除'?'amber':c.op==='新增'?'good':'gray')}</div>`).join(''));
   if(offset<files.length){list.insertAdjacentHTML('beforeend','<button class="link small" type="button">显示更多 · 余 '+(files.length-offset)+' 项</button>');list.querySelector('button').onclick=append}
  }
  append()
 };
 $('remoteSearch')?.addEventListener('input',show);show()
}
function remotePreview(d){
 const v=d.result;
 modal('确认远端来源',remoteFrame(remoteSummary(v)+remoteDiff(v)+(v.ready?`
  ${!d.p?field('本机项目名称',`<input type="text" id="remoteTitle" maxlength="60" value="${esc((v.name||'远端项目').slice(0,60))}">`):''}
  <label class="row"><input type="checkbox" id="remoteAuto" ${d.auto?'checked':''}>${remoteAutoText}</label>
  <p class="hint">${d.p?'远端更新独立保存，不改动当前设计。':'选择本机父目录后，会新建工作副本并保留目录结构。'}后续默认只提醒。开启自动拉取也不会覆盖工作目录或合入主线。</p>`:'')),
  btn('remoteBack','返回修改')+(v.ready?btn('remoteConfirm',d.p?(v.changed?'绑定并拉取':'确认绑定'):'选择位置并拉取','copy','primary'):btn('cancel','稍后再试')));
 remoteRows(v)
}
function remotePanel(p){
 if(!p.remote)return remoteSetup(p);
 const r=p.remote,s=r.source,state=remoteView(p),v=state.result,b=remoteTrack(p),c=remoteBase(p),active=remoteRunning?.p===p;
 if(!b||!c)throw Error('远端分支记录不完整，请核对本机版本库。');
 const status=state.working||state.error&&'上次检查失败'||v?.paused&&'待选择路线'||v?.notice&&'等待同步'||v?.older&&'版本回退'||v?.changed&&'有更新'||v&&'已是最新'||'待检查';
 const apply=!active&&!state.error&&v?.ready&&v.changed&&v.ticket&&v.previous===c.key;
 const body=`<div class="remote-current" id="remoteCurrent" data-project="${esc(p.id)}">
  <div class="row"><b class="grow ell">${esc(p.name)}</b>${tag(status,state.error||v?.notice||v?.older?'amber':v?.changed?'':'good')}</div>
  <small>${esc(remoteName(s))}　·　${esc(s.root)}${s.branch?'　·　'+esc(s.branch):''}</small>
  ${s.repo?'<small>GitHub　'+esc(s.repo+' / '+s.gitBranch)+'</small>':''}
  <div class="row wrap">${btn('remoteHistory','本机远端分支 '+c.id,'tree','small')}${c.id!==work().head?btn('remoteMeeting','与工作版本对比','meeting','link small')+(branch(c.b)?.tracking&&!workRelation(p,c).included?btn('workMerge','合并到新副本','merge','small',c.id):''):''}<div class="grow"></div>${btn('remoteEdit','更改来源','settings','link small')}</div>
 </div>
 <div class="row between wrap remote-options"><div class="grow"><b>${r.auto?'自动拉取':'仅提醒我'}</b><small>每 ${db.interval} 秒检查　·　${state.last?'上次检查 '+remoteStamp(state.last):'上次同步 '+remoteStamp(r.syncedAt)}</small></div>${btn(r.auto?'remoteAutoOff':'remoteAutoOn',r.auto?'关闭自动拉取':'开启自动拉取','','small')}</div>
 ${state.error?'<p class="remote-warning">'+esc(state.error)+' 已保留本地版本。下次检查会重试。</p>':''}
 ${v&&!state.error?`${v.info.author?'<small>'+esc([v.info.version,v.info.author,remoteStamp(v.info.time),v.info.oid?.slice(0,9),v.info.title].filter(Boolean).join(' · '))+'</small>':''}${remoteDiff(v)}`:''}
 <p class="hint">更新只进入只读分支。收取后可断网对比，或在独立副本中合并。主线、当前目录及未保存的修改均不受影响。</p>
 <div class="row wrap between">${btn('remoteDetach','解除绑定','','link danger small')}${btn('remoteWork','从 '+c.id+' 创建工作副本','tree','link small')}</div>`;
 modal('远端仓库',remoteFrame(body),btn('cancel',apply?'稍后':'关闭')+btn('remoteRefresh','拉取对比','refresh',apply?'':'primary')+(apply?btn('remotePull','拉取更新','copy','primary'):''));
 if(v&&!state.error)remoteRows(v);
 if(active){
  remoteProgress(remoteRunning.request,remoteRunning.progress||{stage:remoteRunning.label+'…'});
  $('dialog').querySelectorAll('button:not([data-act=cancel])').forEach(b=>b.disabled=true);
  if(!remoteRunning.manual&&!remoteRunning.applying)$('dialog').querySelector('.actions').insertAdjacentHTML('beforeend',btn('remoteAbort','取消本次操作','close'))
 }
}
function remoteNewBranch(p,from,label='NAS 远端'){
 const stem=label.slice(0,30);
 let name=stem,n=1;
 while(p.branches.some(b=>b.name.toLowerCase()===name.toLowerCase()))name=stem+' '+(++n);
 const base=from.b==='main'?from.id:(from.base||p.branches.find(b=>b.id===from.b)?.base||'R01');
 const b={id:uid(),name,head:from.id,base,tracking:true};
 p.branches.push(b);return b
}
const remoteIdentity=v=>v.info.sharedOid?{originOid:v.info.sharedOid,originRecord:v.info.record}:{};
const confirmedSource=v=>v.source.kind==='share'?{...v.source,anchor:v.info.record}:v.source;
const remoteOrigin=v=>({version:v.info.version,author:v.info.author,time:v.info.time,title:v.info.title,oid:v.info.oid||'',record:v.info.record||'',branch:v.source.branch||v.source.gitBranch||'',repo:v.source.repo});
function remoteOriginDetail(c){
 const o=c.remoteSource;
 if(!o)return '';
 return '<div class="engineering-detail"><b>远端来源</b><small>'+esc([o.repo,o.branch,o.version,o.oid?.slice(0,9)].filter(Boolean).join(' · '))+'</small>'+
  (o.author?'<small>'+esc([o.author,remoteStamp(o.time),o.title].filter(Boolean).join(' · '))+'</small>':'')+'</div>'
}
function remoteMark(p,v){
 const state=remoteView(p);
 state.last=now();state.error='';state.alert='';
 state.result={...v,fetch:null,ticket:'',previous:v.key,changed:false,download:0,snapshot:{...v.snapshot,changes:[]}};
 remoteBadge()
}
function remoteAppend(p,b,v){
 const c={...v.snapshot,id:nextId(false,p),b:b.id,base:b.base,user:env.user,time:now(),parents:[b.head],auto:false,
  title:'拉取远端 · '+v.info.version+' · '+v.snapshot.changes.length+' 个文件变更',remoteSource:remoteOrigin(v)};
 p.commits.push(c);b.head=c.id;codeChanges(p,c.changes);return c
}
// Resolve a validated topological plan into fresh local S labels. A fork
// always gets its own ref. An existing ref only advances from its exact tip.
function applyFetched(p,v,preferred=null){
 const plan=v.fetch,nodes=new Map(p.commits.map(c=>[c.id,c]));
 if(!plan)throw Error('请重新核对共享版本。');
 if(plan.existing){
  const node=nodes.get(plan.existing);
  if(!node||node.key!==v.key)throw Error('已收取的版本有变化，请刷新。');
  return {node,tracking:p.branches.find(b=>b.tracking&&b.head===node.id)}
 }
 let tracking,node;
 const aliases=new Map();
 for(const step of plan.steps){
  const parents=step.parents.map(id=>aliases.get(id)||nodes.get(id));
  if(!parents[0]||parents.some(c=>!c)||step.snapshot?.key!==step.key)throw Error('版本来源不完整，请重新对比。');
  const from=parents[0],atTip=b=>b?.tracking&&b.head===from.id;
  tracking=atTip(preferred)?preferred:p.branches.find(b=>atTip(b)&&b.id!==p.remote?.tracking&&b.peer===v.source.sourceId&&b.line===step.branch&&b.peerRoot===v.source.root);
  if(!tracking)tracking=remoteNewBranch(p,from,step.author+' · '+step.branch);
  Object.assign(tracking,{peer:v.source.sourceId,line:step.branch,peerRoot:v.source.root});
  const origin=remoteOrigin({...v,info:step,source:{...v.source,branch:step.branch}});
  node={...step.snapshot,id:nextId(false,p),b:tracking.id,base:tracking.base,user:env.user,time:now(),parents:parents.map(c=>c.id),auto:false,
   title:('收取 '+step.version+' · '+step.title).slice(0,240),originOid:step.oid,originRecord:step.record,remoteSource:origin};
  p.commits.push(node);tracking.head=node.id;aliases.set(step.oid,node);codeChanges(p,node.changes)
 }
 if(node?.originOid!==v.info.sharedOid||node.key!==v.key)throw Error('收取目标已变化，请重新确认。');
 return {node,tracking}
}
function attachShared(p,v,current){
 const result=applyFetched(p,v,current);
 if(result.tracking)return result.tracking;
 return current?.head===result.node.id?current:remoteNewBranch(p,result.node)
}
function remoteSafe(p,r,previous){
 return remoteValid(p,r)&&remoteBase(p)?.key===previous&&!saving&&!busy&&!watching
}
async function remoteConfirm(){
 const d=remoteForm,v=d.result,p=d.p,auto=$('remoteAuto').checked,name=p?p.name:required('remoteTitle');
 if(!v.ready||p&&(!remoteSafe(p,d.r,v.previous)||p!==proj()))throw Error('本机版本已改变，请重新对比。');
 const result=await remoteJob(p,'校验并下载 CAD 文件',true,async job=>{
  const payload=v.changed?await rpc('remotePull',{request:job.request,ticket:v.ticket,previous:v.previous}):{view:v};
  if(!payload||!remoteLive(job))return;
  if(p&&(!remoteSafe(p,d.r,v.previous)||p!==proj()))throw Error('本机项目已切换，请重新对比。');
  applyingRemote(job);
  const data=payload.view,stamp=now();
  let project=p,tracking;
  if(!p){
   const first={...data.snapshot,...remoteIdentity(data),id:'R01',title:'远端初始版本 · '+data.info.version,user:env.user,time:stamp,b:'main',parents:[],remoteSource:remoteOrigin(data)};
   project={id:uid(),shareId:data.source.kind==='share'?data.source.sourceId:undefined,collabId:stableCollabId(name),name,auto:true,remoteClone:true,demo:false,owner:env.user,codePattern:'',work:'a',codes:[],
    branches:[{id:'main',name:'主线',head:'R01'},{id:'a',name:'个人设计',draft:true,head:'R01',base:'R01',path:payload.path,token:payload.token}],
    commits:[first],reviews:[],releases:[]};
   codeChanges(project,first.changes);tracking=remoteNewBranch(project,first);
   db.projects.push(project);db.current=project.id
  }else{
   if(data.fetch)tracking=attachShared(p,data,d.r&&remoteSame(d.r.source,data.source)?remoteTrack(p):null);
   else{
    tracking=d.r&&remoteSame(d.r.source,data.source)?remoteTrack(p):remoteNewBranch(p,remoteBase(p));
    if(data.changed)remoteAppend(p,tracking,data)
   }
  }
  project.remote={tracking:tracking.id,source:confirmedSource(data),auto,syncedAt:stamp};
  await persist({localOnly:true});remoteMark(project,data);
  return {project,path:payload.path}
 });
 if(!result)return;
 remoteForm=null;closeModal();resetView();render();
 if(p)return remotePanel(p);
 modal('远端仓库已连接',`<p>已拉取 ${v.snapshot.count} 个 CAD 文件。请从以下本机目录打开设计并核对 SolidWorks 引用。</p><div class="note">${esc(result.path)}</div><small>每 ${db.interval} 秒检查更新。${auto?'自动拉取到只读分支。':'发现变化后会先通知你。'}</small>`,
 btn('cancel','完成')+btn('remoteOpen','查看绑定','cloud')+btn('folder','打开工作目录','file','primary','a'))
}
async function remoteReceive(p,manual){
 const r=p.remote,state=remoteView(p),v=state.result;
 if(!r||!v?.ready||!v.changed||!v.ticket||!remoteSafe(p,r,v.previous))throw Error('请先重新拉取对比。');
 try{
  const c=await remoteJob(p,'校验并下载 CAD 文件',manual,async job=>{
   const payload=await rpc('remotePull',{request:job.request,ticket:v.ticket,previous:v.previous});
   if(!payload||!remoteLive(job)||!remoteValid(p,r))return;
   if(!remoteSafe(p,r,v.previous)||(!manual&&(!r.auto||$('dialog').open&&!remotePanelVisible(p)))){
    state.result=null;state.error='检查期间本机状态已变化，请重新拉取对比。';return
   }
   if(payload.view.key!==v.key||!remoteTrack(p))throw Error('远端版本已变化，请重新对比。');
   applyingRemote(job);
   let created;
   if(payload.view.fetch){
    const b=attachShared(p,payload.view,remoteTrack(p));
    r.tracking=b.id;r.source=confirmedSource(payload.view);created=remoteBase(p)
   }else created=remoteAppend(p,remoteTrack(p),payload.view);
   r.syncedAt=now();await persist({localOnly:true});remoteMark(p,payload.view);
   return created
  });
  if(!c&&state.result===v){state.result=null;remoteBadge()}
  if(!manual&&remotePanelVisible(p))remotePanel(p);
  if(!c)return;
  if(p===proj()&&page==='tree'&&(manual||!$('dialog').open&&!query&&!filter&&!focusFile&&document.activeElement?.tagName!=='INPUT'))render();
  if(manual){
   modal('已拉取到 '+c.id,`<p>${c.changes.length} 个文件变更已保存到「${esc(remoteTrack(p).name)}」。当前工作目录保持原样。</p><p class="hint">可先与本机工作版本 ${esc(work().head)} 对比，再选择是否从新版继续设计。</p>`,
    btn('cancel','完成')+btn('remoteHistory','查看版本','tree')+btn('remoteMeeting','对比工作版本','meeting')+btn('remoteWork','创建工作副本','copy','primary'))
  }else remoteAlert(p,'已自动拉取到 '+c.id+'，工作目录保持原样。')
 }catch(e){
  if(remoteValid(p,r)){state.error=e.message;remoteBadge();if(remotePanelVisible(p))remotePanel(p)}
  if(manual)throw e;
  if(state.alert!==v.key+'/failed'&&remoteValid(p,r)){state.alert=v.key+'/failed';remoteAlert(p,'自动拉取未完成，请打开远端仓库查看。')}
 }
}
async function remoteCheck(p,manual=false){
 const r=p?.remote;
 if(!r||!remoteValid(p,r)||(!manual&&remoteRunning))return;
 const prev=remoteBase(p).key,state=remoteView(p);
 let result;
 try{
  result=await remoteJob(p,'检查远端版本',manual,async job=>{
   const data=await rpc('remoteCheck',{request:job.request,source:JSON.stringify(r.source),project:p.id,previous:prev,poll:manual?'no':'yes'});
   if(remoteLive(job))return data
  })
 }catch(e){
  if(remoteValid(p,r)){
   state.last=now();state.error=e.message;state.result=null;remoteBadge();
   if(remotePanelVisible(p))remotePanel(p)
  }
  return
 }
 if(!result||!remoteValid(p,r)||remoteBase(p).key!==prev)return;
 result.older=r.source.kind!=='share'&&result.changed&&Date.parse(result.info?.time)<Date.parse(remoteBase(p)?.remoteSource?.time);
 state.result=result;state.last=now();state.error='';remoteBadge();
 if(remotePanelVisible(p))remotePanel(p);
 if(manual)return;
 if(result.changed&&result.ready&&!result.older&&r.auto&&!$('dialog').open&&remoteSafe(p,r,prev)){
  await remoteReceive(p,false);return
 }
 if(!result.changed&&!result.notice){state.alert='';return}
 const marker=result.paused?result.notice:result.key+(result.ready?'/ready':'/waiting');
 if(state.alert!==marker){
  state.alert=marker;remoteAlert(p,result.paused?result.notice:result.older?'远端版本可能已回退，请核对后手动拉取。':result.ready?result.snapshot.changes.length+' 个 CAD 文件有更新，请打开远端仓库对比。':'GitHub 与 NAS 尚未同步，已暂停拉取。')
 }
}
async function remoteTick(only=null){
 if(remotePolling||remoteRunning||!env||!db||busy||saving||$('dialog').open)return;
 const session=remoteSession;
 remotePolling=true;
 try{
  for(const p of (only?[only]:listedProjects().filter(x=>x.remote).sort((a,b)=>(b===proj())-(a===proj())))){
   if(session!==remoteSession||remoteRunning||busy||saving||$('dialog').open)break;
   await remoteCheck(p)
  }
 }finally{if(session===remoteSession)remotePolling=false}
}
async function remoteAction(a,id){
 const p=proj(),r=p?.remote;
 switch(a){
 case 'remoteConnect':return remoteSetup();
 case 'remoteCompareWork':return openMeeting(id,work().head);
 case 'remoteOpen':return p&&!p.demo?remotePanel(p):remoteSetup();
 case 'remoteEdit':return remoteSetup(p);
 case 'remoteRoutes':await remoteSetup(p);return remoteBrowse();
 case 'remoteKind':{
  const d=remoteFields();d.kind=id;remoteWizard(d);return
 }
 case 'remotePick':return remotePickLocation(false);
 case 'remotePickCad':return remotePickLocation(true);
 case 'remoteInspect':return inspectLocation($('remoteRoot').value);
 case 'remoteUp':return inspectLocation(remoteForm.location?.parent);
 case 'remoteDown':{
  const v=remoteForm.location,n=v?.children[Number(id)];
  if(n)return inspectLocation(v.root+'\\'+n);
  return
 }
 case 'remoteMore':return remoteMoreFolders();
 case 'remoteHome':return inspectLocation(env.nas);
 case 'remoteBrowse':return remoteBrowse();
 case 'remoteBranches':return remoteBranches();
 case 'remoteCompare':return remoteCompare();
 case 'remoteBack':return remoteWizard(remoteForm);
 case 'remoteConfirm':return remoteConfirm();
 }
 if(!r)return;
 switch(a){
 case 'remoteAbort':{
  if(remoteRunning?.p===p&&!remoteRunning.applying){
   remoteRunning.cancelled=true;await rpc('remoteCancel')
  }
  return
 }
 case 'remoteRefresh':return remoteCheck(p,true);
 case 'remotePull':
  if(remoteView(p).result?.older)return modal('确认拉取较早的版本？',remoteFrame('<p>远端可能已回退。确认后会追加一个版本，保留此前的历史和本机设计。</p>'),btn('remoteOpen','取消')+btn('remotePullOlder','仍然拉取','copy','primary'));
  return remoteReceive(p,true);
 case 'remotePullOlder':return remoteReceive(p,true);
 case 'remoteHistory':closeModal();return action('show',remoteBase(p).id);
 case 'remoteMeeting':return openMeeting(remoteBase(p).id,work().head);
 case 'remoteWork':closeModal();resetView();selected=remoteBase(p).id;render();return action('new');
 case 'remoteAutoOn':return modal('开启自动拉取？','<p>检查到新的 CAD 文件时，自动下载并校验，保存在本项目的只读远端分支。</p><p class="hint">工作目录与主线保持不变。清单不匹配或断网时暂停，恢复后重试。</p>',btn('remoteOpen','取消')+btn('remoteAutoYes','确认开启','copy','primary'));
 case 'remoteAutoYes':case 'remoteAutoOff':r.auto=a==='remoteAutoYes';await persist({localOnly:true});remoteBadge();remotePanel(p);return;
 case 'remoteDetach':return modal('解除远端绑定？','<p>停止检查和自动拉取。已拉取的版本、工作副本和图纸全部保留，NAS 与 GitHub 内容不变。</p>',btn('remoteOpen','取消')+btn('remoteDetachYes','解除绑定','','danger'));
 case 'remoteDetachYes':delete p.remote;await persist({localOnly:true});remoteViews.delete(p);closeModal();render();toast('已解除远端绑定，保留本机版本。');return
 }
}
