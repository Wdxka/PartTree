'use strict';
// This page reads two pinned manifests. It never reuses the work folder as
// the source of a comparison, including when the user has unsaved changes.
const meetingState={project:'',left:'',right:'',q:'',op:'',kind:'',rows:[],ready:false};
function chooseMeeting(target=current().id,base=''){
 const p=proj(),r=byId(target),main=branch('main').head;
 const lastRelease=p.releases.slice().reverse().find(x=>x.ref!==target);
 const from=base||(target!==main?main:lastRelease?.ref||r.parents[0]||target);
 Object.assign(meetingState,{project:p.id,left:from,right:target,q:'',op:'',kind:'',rows:[],ready:false})
}
function openMeeting(target,base){
 chooseMeeting(target,base);closeModal();page='meeting';render()
}
function sampleEntries(p,c){
 const chain=[],lookup=new Map(p.commits.map(x=>[x.id,x]));
 for(let i=c;i&&chain.length<=lookup.size;i=lookup.get(i.parents[0]))chain.push(i);
 const seen=new Map();
 for(const item of chain.reverse())for(const change of item.changes)seen.set(change.p,item.id);
 return p.files.map(f=>({...f,h:f.h+'-'+seen.get(f.p)}))
}
const manifestAt=(p,c)=>p.demo?Promise.resolve(sampleEntries(p,c)):rpc('files',{project:p.id,version:c.id,key:c.key});
const fileKey=s=>s.replaceAll('/','\\').toLowerCase();
const indexByStem=entries=>grouped(entries,x=>stemName(x.p));
function compareManifests(left,right){
 const a=new Map(left.map(f=>[fileKey(f.p),f])),b=new Map(right.map(f=>[fileKey(f.p),f]));
 const index=indexByStem(right),rows=[];
 for(const key of new Set([...a.keys(),...b.keys()])){
  const x=a.get(key),y=b.get(key),file=y||x,path=file.p,kind=cadKind(path);
  const op=!x?'新增':!y?'移除':x.h!==y.h?'修改':x.p!==y.p?'路径大小写':'相同';
  if(op==='相同')continue;
  const drawings=(index.get(stemName(path))||[]).filter(f=>cadKind(f.p)==='drawing');
  let note='';
  if((kind==='part'||kind==='assembly')&&drawings.some(d=>a.get(fileKey(d.p))?.h===d.h))note='同名工程图未变';
  if(!y&&kind!=='drawing')note=drawings.length?'仍有同名工程图':'复核引用';
  if(kind==='drawing'&&!y)note='核对出图范围';
  if(kind==='assembly'&&y&&!note)note='复核装配引用';
  if(y&&(kind==='part'||kind==='assembly')){
   const stale=(index.get(stemName(path))||[]).some(f=>cadKind(f.p)==='exchange'&&a.get(fileKey(f.p))?.h===f.h);
   if(stale)note=[note,'同名交换文件未变'].filter(Boolean).join(' · ')
  }
  rows.push({p:path,op,kind,note,before:x,after:y})
 }
 return rows.sort((a,b)=>Number(!!b.note)-Number(!!a.note)||a.p.localeCompare(b.p,'zh-CN',{numeric:true}))
}
function meetingChoices(value){
 return proj().commits.slice().reverse().map(c=>`<option value="${esc(c.id)}" ${c.id===value?'selected':''}>${esc(c.id+' · '+branch(c.b).name+' / '+c.title)}</option>`).join('')
}
function meetingPage(v){
 const p=proj(),s=meetingState;
 if(s.project!==p.id||!byId(s.left)||!byId(s.right))chooseMeeting();
 const a=byId(s.left),b=byId(s.right),e=b.engineering;
 s.ready=false;s.rows=[];
 $('page').innerHTML=topBar(p.demo?'示例项目 · 使用模拟变更演示文件比对':'按两个已保存快照逐文件核对 · 不修改主线和工作目录',
  btn('meetingHistory','评审记录','clock')+btn('meetingNote','记录结论','check','primary'))+
 `<div class="pane pair-select">
 ${field('基准版本','<select id="reviewLeft">'+meetingChoices(a.id)+'</select>')}
 ${btn('meetingSwap','互换','','small')}
 ${field('评审版本','<select id="reviewRight">'+meetingChoices(b.id)+'</select>')}
 </div>
 <div class="meeting-body">
 <div class="pane timeline">
  <div id="reviewCounts" class="row wrap"></div>
  <div class="toolbar wrap">
   <div class="find">${icon('search')}<input id="reviewSearch" type="search" aria-label="搜索变更文件" placeholder="路径或文件名" value="${esc(s.q)}"></div>
   <select id="reviewKind" aria-label="文件类型">${cadTypeOptions}</select>
   <select id="reviewOp" aria-label="变更范围"><option value="">全部变更</option><option>修改</option><option>新增</option><option>移除</option><option>路径大小写</option><option>需复核</option></select>
  </div>
  <div id="meetingDiff" class="scroll">${empty('正在核对两个版本的文件清单…')}</div>
  <div class="diff-foot"><small id="diffTotal"></small><small>同名提示仅供排查。实际引用与几何请在 SolidWorks 中确认。</small></div>
 </div>
 <div class="pane scroll padded review-brief">
  <div class="row between">${tag(b.id,'','tree')}${btn('show','定位版本','right','link small',b.id)}</div>
  <h2>${esc(b.title)}</h2><small>${esc(b.user)} · ${fmt(b.time)}</small>
  ${e?fact('变更类型',engineeringLabel(engineeringTypes,e.type))+fact('影响等级',engineeringLabel(engineeringImpacts,e.impact))+fact('验证状态',engineeringLabel(engineeringChecks,e.verification))+fact('变更原因',e.reason||'未记录')+fact('影响范围',e.scope||'未记录')+fact('验证方法',e.evidence||'未记录'):'<p class="hint">此节点未附设计变更记录。</p>'}
  <div class="divider"></div><h3>本次对比的结论</h3>
  ${meetingNotes(p).slice(0,2).map(minutesRow).join('')||'<p class="hint">暂无结论。记录结论后可转为修改待办。</p>'}
 </div></div>`;
 const record=document.querySelector('[data-act=meetingNote]');record.disabled=true;
 for(const [id,key] of [['reviewLeft','left'],['reviewRight','right']]){
  $(id).onchange=ev=>{s[key]=ev.target.value;s.q=s.op=s.kind='';render()}
 }
 for(const [id,key] of [['reviewKind','kind'],['reviewOp','op'],['reviewSearch','q']]){
  $(id).value=s[key];$(id).oninput=ev=>{s[key]=ev.target.value;if(s.ready)drawComparison()}
 }
 if(a.id===b.id){
  $('meetingDiff').innerHTML=empty(p.commits.length<2?'有第二个版本后即可比较文件变更。':'请选择两个不同的版本。');return
 }
 loadComparison(p,a,b,v)
}
async function loadComparison(p,a,b,v){
 const s=meetingState;
 try{
  const left=await manifestAt(p,a);
  if(v!==versionOfView)return;
  const right=await manifestAt(p,b);
  if(v!==versionOfView)return;
  s.rows=compareManifests(left,right);s.ready=true;
  $('reviewCounts').innerHTML=`<b>${esc(a.id)} → ${esc(b.id)}</b>`+['修改','新增','移除','路径大小写'].map(op=>{
   const n=s.rows.filter(r=>r.op===op).length;
   return !n&&op==='路径大小写'?'':tag(op+' '+n,n&&op==='移除'?'amber':n&&op==='新增'?'good':'gray')
  }).join('')+`<span class="grow"></span><small>共 ${right.length} 个文件</small>`;
  document.querySelector('[data-act=meetingNote]').disabled=false;drawComparison()
 }catch(e){
  if(v===versionOfView)$('meetingDiff').innerHTML=empty(e.message)+btn('meetingReload','重新读取','refresh','small')
 }
}
function drawComparison(){
 const s=meetingState,q=s.q.trim().toLowerCase();
 const visible=s.rows.filter(x=>matchCadType(x.p,s.kind)&&(!s.op||(s.op==='需复核'?x.note:s.op===x.op))&&x.p.toLowerCase().includes(q));
 $('diffTotal').textContent='显示 '+visible.length+' / '+s.rows.length+' 项变更';
 $('meetingDiff').innerHTML=visible.length?`<table class="table"><thead><tr><th>文件 / 相对路径</th><th>变更</th><th>基准 → 评审</th></tr></thead><tbody>${visible.map(x=>`<tr>
  <td><div class="fileline">${fileIcon(x.p)}<span>${esc(x.p)}</span></div>${x.note?'<small class="caution">'+esc(x.note)+'</small>':''}</td>
  <td>${tag(x.op,x.op==='移除'?'amber':x.op==='新增'?'good':'')}${!proj().demo&&previewEnabled()&&swPreviewable(x.p)?btn('previewChange','预览','eye','link small',x.p):''}</td>
  <td class="diff-size">${x.before?size(x.before.size):'—'} → ${x.after?size(x.after.size):'—'}${!proj().demo&&x.op==='修改'&&size(x.before.size)===size(x.after.size)?'<small class="mono" title="内容校验值已变化">'+esc(x.before.h.slice(0,8))+' → '+esc(x.after.h.slice(0,8))+'</small>':''}</td></tr>`).join('')}</tbody></table>`:empty(s.rows.length?'当前筛选没有匹配项。':'两个版本文件内容相同。')
}
const meetingNotes=p=>(p.minutes||[]).filter(x=>x.left===meetingState.left&&x.right===meetingState.right).reverse();
function minutesRow(n){
 const task=proj().tasks?.tasks.find(t=>t.id===n.taskId);
 return `<article class="minutes-row"><div class="row wrap">${tag(n.result,n.result==='需修改'?'amber':n.result==='通过'?'good':'gray')}<b>${esc(n.left)} → ${esc(n.right)}</b>
 <small>${esc(n.user)} · ${fmt(n.time)}</small></div><p>${esc(n.note)}</p>
 ${task?btn('meetingTask',task.id+' · '+task.assignee+' · '+({active:'进行中',review:'待审核',done:'已完成',open:'待认领'}[task.stage]||''),'tasks','link small',task.id):''}</article>`
}
function addFollowup(p,c,title,reason,actor,action){
 const d=p.tasks??={schema:1,nextId:1,tasks:[],swaps:[],seedDemo:!!p.demo};
 const id=d.seedDemo?'FIX-'+uid().slice(0,8):'T-'+String(d.nextId++).padStart(3,'0');
 const task={id,title,description:reason,reason,assignee:c.user,creator:actor,sourceRef:c.id,parentId:'',stage:'active',start:'',due:'',delivery:'',history:[{action,actor,detail:reason,time:now()}]};
 d.tasks.push(task);return task
}
async function meetingAction(a,id){
 const p=proj(),s=meetingState;
 if(a==='meetingOpen')return openMeeting(id||current().id);
 if(a==='meetingPair'){const n=p.minutes.find(x=>x.id===id);return openMeeting(n.right,n.left)}
 if(a==='meetingSwap'){[s.left,s.right]=[s.right,s.left];s.op='';render();return}
 if(a==='meetingReload'){render();return}
 if(a==='meetingHistory'){
  const log=(p.minutes||[]).slice().reverse();
  return modal('评审记录',log.map(x=>minutesRow(x)+btn('meetingPair','查看这组对比','right','link small',x.id)).join('')||empty('当前项目还没有评审记录。'),btn('cancel','完成','','primary'))
 }
 if(a==='meetingTask'){jumpTask=id;return action('tasks')}
 if(!s.ready||s.project!==p.id||s.left===s.right)throw Error('请先选择两个版本并完成读取。');
 const c=byId(s.right);
 if(a==='meetingNote'){
  modal('记录评审结论',`<b>${esc(s.left)} → ${esc(s.right)} · ${esc(c.title)}</b>`+
   field('结论','<select id="meetingResult"><option>待验证</option><option>需修改</option><option>通过</option></select>')+
   field('评审纪要（必填）','<textarea rows="4" maxlength="1000" id="minutesNote" placeholder="例如，接插件与开孔单侧间隙不足 0.3 mm，请补充极限尺寸核对。"></textarea>')+
   `<p class="hint">“需修改”会为 ${esc(c.user)} 创建一条待办。结论保存在本机，合入和发布需在审核页单独操作。</p>`,confirmButtons('meetingSave','保存结论'));return
 }
 if(a==='meetingSave'){
  const note=required('minutesNote'),result=$('meetingResult').value;
  const item={id:uid(),left:s.left,right:s.right,note,result,time:now(),user:who()};
  if(result==='需修改')item.taskId=addFollowup(p,c,'评审修改 '+c.id+' · '+c.title,note,item.user,'评审转待办').id;
  (p.minutes??=[]).push(item);
  await persist();closeModal();render();toast(item.taskId?'已创建待办 '+item.taskId:'评审结论已保存')
 }
}
let jumpTask='';
window.initialTask=()=>{const id=jumpTask;jumpTask='';return id};

const deliveryStages=['打样','试产','量产','其他'];
async function prepareRelease(){
 const p=proj(),c=byId(branch('main').head);
 const files=await wait('正在读取主线清单…',()=>manifestAt(p,c));
 const index=new Map(p.codes.map(x=>[fileKey(x.p),x]));
 const blank=files.filter(f=>!index.get(fileKey(f.p))?.code).length;
 const kinds=new Set(files.map(f=>cadKind(f.p)));
 const skipKeys=new Set();
 if(!kinds.has('assembly'))skipKeys.add('references');
 if(!kinds.has('drawing')&&!files.some(f=>['DXF','DWG'].includes(cadFormat(f.p))))skipKeys.add('drawing');
 const remaining=p.reviews.filter(r=>r.status==='待审核').length;
 modal('发布正式版',`<div class="row wrap">${tag(c.id,'','tree')}<b>${esc(p.name)}</b>${tag(files.length+' 个文件','gray')}</div>
 <div class="row"><div class="grow">${field('发布名称','<input type="text" id="title" maxlength="64" placeholder="例如 V1.0">')}</div>
 ${field('用途','<select id="releaseStage">'+deliveryStages.map(x=>'<option>'+x+'</option>').join('')+'</select>')}</div>
 <p class="hint">正式版锁定主线快照与文件编码。${remaining?'另有 '+remaining+' 条待审申请，未纳入本次发布。':''}${blank?'有 '+blank+' 个文件尚未设置自定义编码。':''}</p>
 <div class="release-checklist">${releaseChecks.map(([id,label])=>`<div class="row between"><label><input type="checkbox" id="releaseCheck-${id}"><span>${esc(label)}</span></label>${skipKeys.has(id)?`<label class="hint"><input type="checkbox" id="skip-${id}">不涉及</label>`:''}</div>`).join('')}</div>
 <p class="hint">检查结果由负责人填写。目录内的设计表、贴图等配套文件也会交付。请核对资料范围及项目外部引用。</p>`,confirmButtons('releaseOK','确认发布'));
 $('releaseStage').dataset.ref=c.id;
 for(const key of skipKeys){
  const item=$('releaseCheck-'+key),skip=$('skip-'+key);
  skip.onchange=()=>{if(skip.checked)item.checked=false;item.disabled=skip.checked}
 }
}
async function finishRelease(){
 const p=proj(),name=required(),stage=$('releaseStage').value,c=byId(branch('main').head);
 if(c.id!==$('releaseStage').dataset.ref)throw Error('主线已改变，请重新核对。');
 if(p.releases.some(r=>r.name.toLowerCase()===name.toLowerCase()))throw Error('发布名称已经存在。');
 const checklist=Object.fromEntries(releaseChecks.map(([key])=>[key,$('releaseCheck-'+key).checked]));
 const skipped=releaseChecks.map(([key])=>key).filter(key=>$('skip-'+key)?.checked);
 const missing=releaseChecks.filter(([key])=>!checklist[key]&&!skipped.includes(key));
 if(missing.length)throw Error('请先完成发布检查，尚有 '+missing.length+' 项。');
 const files=await wait('正在锁定主线与文件编码…',()=>manifestAt(p,c));
 const index=new Map(p.codes.map(x=>[fileKey(x.p),x]));
 const codes=files.map(f=>{
  const x=index.get(fileKey(f.p));
  if(!x?.id)throw Error('文件缺少内部编码。'+f.p);
  return {p:f.p,id:x.id,code:x.code||''}
 });
 p.releases.push({name,stage,ref:c.id,time:now(),publishedBy:p.demo?ownerOf(p):env.user,checklist,skipped,codes});
 await persist();closeModal();
 const completed=finishGuideRound();
 render();toast(completed?'✓ 练习完成 · 已发布 '+name+'，新手任务已重置':'已发布 '+name+' · '+c.id)
}
function releaseRow(r){
 const p=proj(),i=p.releases.indexOf(r);
 const n=releaseChecks.filter(([key])=>r.checklist?.[key]).length;
 return `<div class="review wrap">${tag(r.stage||'正式版','good','tag')}<div class="grow">
 <b>${esc(r.name)}</b><small>${esc(r.ref)} · ${fmt(r.time)}${r.publishedBy?' · '+esc(r.publishedBy):''}</small>
 ${r.checklist?`<small>已确认 ${n} 项${r.skipped?.length?' · 不涉及 '+r.skipped.length+' 项':''}</small>`:''}</div>
 <div class="row wrap">${btn('show','版本详情','','small',r.ref)}${p.demo?'':btn('delivery','导出交付包','copy','small',i)}</div></div>`
}
async function deliveryAction(a,id){
 const p=proj(),index=Number(id),r=p.releases[index];
 if(!r||p.demo)throw Error('请先选择本机项目的正式版。');
 const c=byId(r.ref);
 if(a==='delivery'){
  modal('导出工程交付包',`<div class="row wrap">${tag(r.stage||'正式版','good','tag')}<b>${esc(r.name)} · ${esc(c.id)}</b></div>
  <div class="note">${esc(p.name)} · ${c.count} 个文件 · ${size(c.bytes)}<br>Git ${esc(oidOf(c).slice(0,12))}</div>
  <p>ZIP 包含 CAD 原文件、相对路径、文件清单、校验值、发布人和交付说明。${r.codes?'文件编码以发布时为准。':'该正式版没有历史编码，编码列将留空。'}</p>
  <p class="hint">导出到本机新文件。不会上传到 GitHub 或 NAS。对外发送前请检查项目保密要求和外部引用。</p>`,
  btn('cancel','取消')+btn('deliverySave','选择目录并导出','copy','primary',index));return
 }
 const result=await wait('正在生成 ZIP 并逐文件回读校验…',progress=>rpc('delivery',{...refOf(c),release:index},progress));
 if(!result)return;
 modal('交付包已校验',tag(result.count+' 个文件 · '+size(result.bytes),'good','ok')+
  `<div class="note">${esc(result.path)}</div><div><small>ZIP 的 SHA-256</small><div class="mono" id="deliveryHash">${esc(result.sha256)}</div></div>
  <p class="hint">请完整解压，在 SolidWorks 中复核装配体和工程图实际引用的文件。</p>`,btn('cancel','完成','','primary'))
}

// Resolve at file granularity. A feature-level combination is left to the CAD editor.
let resolutionDraft=null;
const resolutionLabels={main:'保留主线',source:'采用送审',manual:'在 SolidWorks 中手工处理'};
const workLabels={main:'保留本机',source:'采用对方',manual:'在 SolidWorks 中手工处理'};
const resolutionCurrent=plan=>plan&&plan.project===proj().id&&(plan.work?plan.work===work().id&&work().head===plan.main:plan.main===branch('main').head);
async function mergeWork(version){
 const p=proj(),b=work(),main=b.head,source=byId(version);
 if(!source||!branch(source.b)?.tracking||p.demo)throw Error('请选择已收取的只读版本。');
 if(b.resolution&&!b.resolution.completed)throw Error('请先完成当前整理分支，或切换到其他工作分支。');
 const d=await wait('核对工作目录和两个版本的共同来源…',progress=>rpc('workComparison',{project:p.id,main,version,token:b.token},progress));
 resolutionDraft={...d,project:p.id,work:b.id};
 openResolution()
}
function openResolution(){
 const plan=resolutionDraft;
 if(!resolutionCurrent(plan))throw Error('分支有变化，请重新对比。');
 const pair=!!plan.work,left=pair?'本机':'主线',right=pair?'对方':'送审',labels=pair?workLabels:resolutionLabels;
 const kind=x=>!pair?x.kind:x.kind==='仅主线'?'仅本机'+(!x.mainHash?'移除':!x.originalHash?'新增':'修改'):x.kind.replace('送审','对方');
 const proposed=(pair?'合并 ':'整理 ')+plan.version+' 到 '+plan.main;
 let name=proposed,n=1;
 while(proj().branches.some(b=>b.name===name))name=proposed+' '+(++n);
 const options=(item,i)=>{
  const initial=item.kind==='双方改动'?'':item.kind==='仅主线'?'main':'source';
  return `<select class="pick-side" id="side-${i}" aria-label="${esc(item.path)} 处理方式">
   <option value="">请明确选择</option>${Object.entries(labels).map(([v,t])=>`<option value="${v}" ${initial===v?'selected':''}>${esc(t)}${(v==='main'&&!item.mainHash)||(v==='source'&&!item.reviewHash)?'（移除文件）':''}</option>`).join('')}</select>`
 };
 const rows=plan.rows.map((x,i)=>`<div class="pick-row" data-both="${x.kind==='双方改动'}">
  <div class="grow"><b>${esc(x.path)}</b>
  <small>${esc(kind(x))} · ${left} ${esc(x.mainHash?.slice(0,8)||'无文件')} · ${right} ${esc(x.reviewHash?.slice(0,8)||'无文件')}</small></div>${options(x,i)}</div>`).join('');
 modal(pair?'合并到新工作副本':'人工整理冲突',`<div class="row wrap">${tag('共同版本 '+plan.ancestor,'gray') }${tag(left+' '+plan.main)}${tag(right+' '+plan.version,'amber')}</div>
  ${pair?`<p class="hint">${esc(work().name)}　＋　${esc(branch(byId(plan.version).b).name)}　·　双方改动 ${plan.conflicts} 项</p>`:''}
  ${field('工作副本名称',`<input id="resolutionName" type="text" maxlength="36" value="${esc(name)}">`)}
  <div class="row between wrap"><b id="pickCount"></b><label class="row"><input type="checkbox" id="pickBoth">仅看双方改动</label></div>
  <div id="resolutionRows">${rows||'<div class="note">两边的文件内容相同，可以记录一次合并来保留两条历史。</div>'}</div>
  <p class="hint">单方变更默认沿用改动侧。手工处理会以${left}文件起步，${left}已删除时使用${right}文件，另取出完整${right}目录供对照。请在 SolidWorks 中逐件核对引用。</p>
  <p class="note">在所选位置生成独立副本，原目录与主线都保留。上传后再建分支。${pair?'提交后记录两个父版本，合入主线仍需负责人审核。':'原申请仍需负责人处理。'}</p>`,btn('cancel','暂不处理')+btn('resolveCreate','选择位置并创建副本','tree','primary'));
 const recount=()=>{
  const picks=[...$('resolutionRows').querySelectorAll('select')],left=picks.filter(x=>!x.value).length;
  $('pickCount').textContent=`共 ${picks.length} 项 · ${left} 项待选择 · ${picks.filter(x=>x.value==='manual').length} 项手工处理`;
  for(const row of $('resolutionRows').children)row.hidden=$('pickBoth').checked&&row.dataset.both!=='true'
 };
 $('resolutionRows').onchange=$('pickBoth').onchange=recount;recount()
}
async function makeResolution(){
 const plan=resolutionDraft,p=proj(),name=required('resolutionName');
 if(!resolutionCurrent(plan))throw Error('版本信息已更新，请重新对比。');
 if(p.branches.some(b=>b.name.toLowerCase()===name.toLowerCase()))throw Error('分支名称已存在。');
 const choices=Object.create(null);
 plan.rows.forEach((x,i)=>{
  const picker=$('side-'+i);
  if(!picker.value){$('pickBoth').checked=false;$('pickBoth').onchange();picker.focus();throw Error('请选择文件的处理方式。'+x.path)}
  choices[x.path]=picker.value
 });
 const {project,main,version,ancestor,review}=plan;
 const copy=await wait('正在核对 Git 快照并生成独立工作副本…',progress=>rpc(plan.work?'resolveWork':'resolveFiles',{project,main,version,ancestor,review,token:plan.work?work().token:'',choices:JSON.stringify(choices)},progress));
 if(!copy)return;
 const id=uid(),base=plan.work?work().base:main,resolution={main,version,ancestor,review,work:plan.work,choices,reference:copy.reference};
 p.branches.push({id,name,draft:true,token:copy.token,path:copy.path,head:main,base,resolution});
 p.work=id;
 try{await persist({localOnly:!!plan.work})}catch(e){throw Error('分支未保存。副本已保留在 '+copy.path+'。'+e.message)}
 resolutionDraft=null;closeModal();resetView();render();
 showResolution(work())
}
function showResolution(b){
 const r=b.resolution,manual=Object.keys(r.choices).filter(k=>r.choices[k]==='manual');
 modal('整理工作副本',`<h3>${esc(b.name)} · ${esc(r.main)} + ${esc(r.version)}</h3>
 <div class="note"><b>工作目录</b><br>${esc(b.path)}</div>
 ${r.reference?'<div class="note"><b>'+(r.work?'对方':'送审')+'对照目录</b><br>'+esc(r.reference)+'</div>':''}
 ${manual.length?'<div class="stack"><b>需在 SolidWorks 手动处理</b>'+manual.map(k=>'<span>'+esc(k)+'</span>').join('')+'</div>':''}
 <p class="hint">请在 SolidWorks 中确认实际引用位置。只在工作目录进行修改，核对完成后上传变更并申请合入主线。</p>`,btn('cancel','完成')+btn('folder','打开工作目录','file','primary',b.id))
}
