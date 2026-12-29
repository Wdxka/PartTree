let incoming=null;
const emptyQueue=()=>({items:[],rules:[]});
const nasView={expanded:new Set(),queue:emptyQueue(),queueError:'',sending:'',checking:false,loading:false,last:'',error:'',rows:[],rejected:0,query:'',draft:null,generation:0,request:0};
const nasName=()=>{const p=String(env.nas||'').replace(/[\\/]+$/,'');const a=p.split(/[\\/]/);return a.at(-1)||'NAS 共享'};
const nasSyncState=()=>!env.nas?['未配置','amber']:nasView.sending?['正在上传','gray']:nasView.loading?['正在读取','gray']:nasView.error?[nasView.last?'离线缓存':'无法连接','amber']:nasView.last?['已连接','good']:['等待读取','gray'];
const onThisNas=item=>!!item&&item.root.toLowerCase()===env.nas.toLowerCase();
const readyToSend=item=>onThisNas(item)&&db.projects.some(p=>p.id===item.project)&&!projectRemoved(item.project);
// Upgraded queues may contain old automatic snapshots. Keep them visible,
// but only an explicit retry can send one of those snapshots.
const legacyQueued=i=>db.projects.find(p=>p.id===i.project)?.commits.find(c=>c.id===i.version)?.auto===true;
const autoRule=()=>nasView.queue.rules.find(r=>r.project===proj().id);
function queueStatus(){
 const n=nasView,items=n.queue.items,paused=items.filter(x=>!readyToSend(x)||legacyQueued(x)).length,failed=items.filter(x=>readyToSend(x)&&x.error).length;
 const badge=$('queueBadge');
 if(badge){badge.hidden=!items.length&&!n.queueError;badge.textContent=n.queueError?'!':String(items.length);badge.title=n.queueError||items.length+' 个待传版本'}
 if(page!=='nas'||!proj()||!$('queueLine'))return;
 const rule=autoRule();
 const info=n.queueError||[n.sending?'正在发送 '+(items.find(i=>i.id===n.sending)?.version||''):'待传 '+items.length+' 项',failed?failed+' 项待重试':'',paused?paused+' 项已暂停':''].filter(Boolean).join(' · ');
 $('queueLine').innerHTML=`<span class="grow ell" title="${esc(info)}">${esc(info)}</span>`+
  (!proj().demo&&rule?btn('nasAuto','旧版自动共享已停用','settings','small'):'')+
  btn('nasPending','查看队列','right','small');
 for(const el of document.querySelectorAll('[data-act=nasAddress],[data-act=nasAuto],[data-act=nasShare],[data-act=nasCheck],[data-act=nasTake],[data-act=nasBranch],[data-act=nasFetch]'))
  el.disabled=!!n.sending||n.checking||(n.loading&&['nasShare','nasCheck','nasTake','nasBranch','nasFetch'].includes(el.dataset.act))||(!!n.error&&['nasTake','nasBranch','nasFetch'].includes(el.dataset.act));
}
function deltaLabel(u){
 return '新增上传 '+u.count+' 个文件 · '+transferSize(u.total)+'，复用 '+u.index+' 个已有内容（清单另计）'
}
async function queueCall(cmd,data={}){
 const n=nasView,generation=n.generation;
 if(n.checking||n.sending)throw Error('正在处理共享队列，请稍候。');
 const item=cmd==='nasUpload'&&n.queue.items.find(x=>x.id===data.item);
 if(cmd==='nasUpload')n.sending=data.item;else n.checking=true;
 const context=item?item.name+' · '+item.version:'';
 const row=item?backgroundTransfer('准备共享到 NAS',context):null;
 const report=row?update=>{
  if(generation!==n.generation||n.sending!==data.item)return;
  if(update.unit==='nasDelta')item.delta=deltaLabel(update);
  row.update(update);n.progress={update,context};
  if($('dialog').open)showTransfer($('queueProgress'),update,context)
 }:null;
 queueStatus();
 try{
  const result=await rpc(cmd,{...data,generation},report);
  if(generation!==n.generation||!env)throw Error('账号或共享地址已变更，请重新操作。');
  n.queue=result;n.queueError='';
  return result
 }catch(e){
  if(generation===n.generation&&cmd==='nasQueue')n.queueError=e.message;
  throw e
 }finally{
  row?.close();
  if(generation===n.generation){
   n.checking=false;n.sending='';n.progress=null;
   if(env)queueStatus();
   if(env&&item&&$('dialog').open&&$('queueProgress'))pendingDialog()
  }
 }
}
function pendingDialog(){
 const n=nasView;
 const items=n.queue.items.map(i=>{
  const active=readyToSend(i),sending=n.sending===i.id,canEdit=!n.sending&&!n.checking&&!n.loading;
  return `<div class="note stack"><div class="row wrap"><b>${esc(i.name)} · ${esc(i.version)}</b>${tag(sending?'上传中':projectRemoved(i.project)?'项目已移除，暂停':!active?'地址变更，暂停':legacyQueued(i)?'旧自动版本，待确认':i.error?'待重试':'等待发送',!active||i.error?'amber':'gray')}</div>
  <span>${esc(i.title)}</span><small>${esc(i.root)}<br>Git ${esc(i.oid.slice(0,12))} · ${esc(fmt(i.added))}</small>
  ${i.error?'<span class="error">上次失败　'+esc(i.error)+'</span>':''}
  ${canEdit?'<div class="row">'+(active?btn('nasRetry',legacyQueued(i)?'确认上传':'立即重试','refresh','small',i.id):'')+btn('nasDrop','取消待传','','small danger',i.id)+'</div>':''}</div>`
 }).join('');
 modal('NAS 待传队列',`<div id="queueProgress" hidden></div><p class="hint">只向确认过的地址发送。恢复项目并切回相应地址后继续，每个刷新周期尝试一个已确认的版本。旧自动版本需手动确认上传。取消待传会保留本地版本及已共享文件。</p>${n.queueError?'<p class="error">'+esc(n.queueError)+'</p>':''}${items||empty('没有待传版本')}`,btn('nasRecheck','重新读取','refresh')+btn('cancel','完成','','primary'));
 $('dialog').querySelector('[data-act=nasRecheck]').disabled=!!n.sending||n.checking;
 if(n.progress)showTransfer($('queueProgress'),n.progress.update,n.progress.context)
}
async function uploadItem(item){
 const n=nasView;
 if(projectRemoved(item?.project))throw Error('请先从「已移除」恢复项目。');
 if(!onThisNas(item))throw Error('当前地址与待传目标不一致。');
 const pending=queueCall('nasUpload',{item:item.id});nasList();
 const result=await pending,failed=result.items.find(x=>x.id===item.id);
 if(failed){toast(item.version+' 已保留在本机队列，请查看失败原因。');nasList();return false}
 if(page==='nas')await reloadNas(true);
 else n.last='';
 return true
}
async function serviceNas(timed=true){
 const n=nasView;
 if(!env?.nas||n.loading||n.sending||n.checking)return;
 if(n.queueError)await queueCall('nasQueue');
 const item=n.queue.items.find(i=>readyToSend(i)&&!legacyQueued(i));
 if(page!=='nas'&&!item)return;
 await reloadNas(timed);
 if(item&&!n.error&&readyToSend(item)&&!$('dialog').open&&!n.sending&&n.queue.items.some(i=>i.id===item.id))await uploadItem(item)
}
function nasStatus(){
 const n=nasView;
 $('last').classList.toggle('alert',!!n.error);
 $('last').onclick=null;$('last').style.cursor='default';$('last').title=n.error;
 $('last').textContent=n.loading?'正在读取 NAS…':n.error?'NAS 读取失败':n.last?'上次刷新 '+n.last:'等待读取';
 if(!env.nas)$('last').textContent='尚未配置 NAS';
 $('refresh').disabled=n.loading||!!n.sending;
 if($('nasState'))$('nasState').innerHTML=tag(...nasSyncState());
 queueStatus()
}
function nasList(){
 if(page!=='nas'||!proj()||!$('nasRows'))return;
 const n=nasView,q=n.query.toLowerCase().trim();
 const rows=n.rows.filter(({record:r})=>[r.project,r.version,r.branch,r.title,r.author,r.oid].join(' ').toLowerCase().includes(q));
 const groups=new Map();
 for(const row of rows){
  const key=row.record.projectId;
  if(!groups.has(key))groups.set(key,[]);
  groups.get(key).push(row)
 }
 $('nasCount').textContent=n.error&&!n.last?'共享列表不可用':groups.size+' 个项目 · '+rows.length+(n.error?' 个缓存版本':' 个共享版本');
 $('nasInfo').textContent=[n.error?(n.last?'当前显示 '+n.last+' 的缓存。':'')+n.error:'',n.rejected?'已跳过 '+n.rejected+' 条异常记录。':''].join(' ').trim();
 $('nasInfo').hidden=!$('nasInfo').textContent;
 const p=proj(),ids=db.git?.[p.id]||{},known=new Map();
 for(const c of p.commits){
  if(ids[c.id])known.set(ids[c.id],c);
  if(c.originOid)known.set(c.originOid,c)
 }
 const fetchAction=(id,r)=>{
  if(p.demo)return '';
  const c=known.get(r.oid);
  return c&&c.key===r.key?btn('showExisting','本机 '+c.id,'ok','small link',c.id):btn('nasFetch','收取分支','cloud','small',id)
 };
 const scroll=$('nasRows').scrollTop;
 const focused=document.activeElement?.closest('[data-act=nasToggle]')?.dataset.id;
 const groupRows=([key,list])=>{
  const open=!!q||n.expanded.has(key),name=list[0].record.project;
  const heading=list.length>1&&!q
   ?`<button type="button" class="nas-toggle" data-act="nasToggle" data-id="${esc(key)}" aria-expanded="${open}" aria-label="${open?'收起':'展开'} ${esc(name)} 的 ${list.length} 个版本">${icon('right')}<b>${esc(name)}</b><span>${list.length} 版</span></button>`
   :`<b>${esc(name)}</b>`;
  return (open?list:list.slice(0,1)).map(({id,record:r},i)=>`<tr class="${i?'nas-older':'nas-recent'}"><td>
   ${i?'':heading}
   <div class="nas-version">${tag(r.version)}<span>${esc(r.title)}</span></div>
   <small class="mono">${esc(r.oid.slice(0,12))}</small></td>
   <td>${esc(r.branch)}<small>${esc(r.author)}</small></td><td>${esc(new Date(r.time).toLocaleString('zh-CN',{hour12:false}))}</td>
   <td>${r.count} 件<small>${size(r.bytes)}</small></td><td><div class="row wrap nas-actions">${fetchAction(id,r)}${btn('nasTake','取出副本','','small link',id)}${p.demo?'':btn('nasBranch','接为工作分支','','small link',id)}</div></td></tr>`).join('')
 };
 $('nasRows').innerHTML=rows.length?`<table class="table"><thead><tr><th>项目与版本</th><th>分支 / 提交人</th><th>提交时间</th><th>文件</th><th>操作</th></tr></thead><tbody>
 ${Array.from(groups,groupRows).join('')}</tbody></table>`:
 empty(n.error?'暂时无法读取共享列表':q?'未找到匹配的版本':n.loading?'正在读取版本记录…':n.rejected?'没有通过校验的版本记录，请检查共享库。':'目录已连接，尚未共享版本。请从本地项目的版本详情中选择要共享的版本。');
 $('nasRows').scrollTop=scroll;
 if(focused)$('nasRows').querySelector('[data-act=nasToggle][data-id="'+CSS.escape(focused)+'"]')?.focus({preventScroll:true});
 nasStatus()
}
async function reloadNas(timed=false){
 if(!env.nas)return;
 if(nasView.loading||nasView.sending)return;
 const generation=nasView.generation,request=++nasView.request;
 const row=timed?null:backgroundTransfer('读取 NAS 共享列表',nasName());
 nasView.loading=true;nasList();
 try{
  const result=await rpc('nasList',{poll:timed&&!nasView.error?'yes':'no',generation});
  if(generation!==nasView.generation||request!==nasView.request)return;
  nasView.rows=result.rows.sort((a,b)=>Date.parse(b.record.time)-Date.parse(a.record.time));
  nasView.last=new Date().toLocaleTimeString('zh-CN',{hour12:false});nasView.error='';nasView.rejected=result.rejected;
 }catch(e){if(generation===nasView.generation&&request===nasView.request)nasView.error=e.message}
 finally{
  row?.close();
  if(generation===nasView.generation&&request===nasView.request){nasView.loading=false;nasList();if(page!=='nas')$('refresh').disabled=false}
 }
}
function nasPage(){
 if(!env.nas){
  $('page').innerHTML=topBar('设置共享目录后，团队成员就能共享和取出版本。','')+
   '<div class="pane padded stack"><h3>尚未配置 NAS</h3><p class="hint">请选择团队共享目录。连接使用当前 Windows 账户的访问权限。</p><div>'+btn('nasAddress','设置地址','nas','primary')+'</div></div>';
  return
 }
 const p=proj();
 $('page').innerHTML=topBar('本页每 '+db.interval+' 秒刷新。先收取到只读分支，随后可离线合并。',btn('nasCheck','测试读写','check')+(p.demo?btn('tree','返回版本历史','tree','primary'):btn('nasShare','共享 '+current().id,'save','primary')))+workBanner()+
 `<div class="pane padded row between wrap">
 <div class="grow"><div class="row">${icon('nas')}<b>${esc(env.test?'隔离测试目录':nasName())}</b>${tag('Windows 共享','gray')}<span id="nasState">${tag(...nasSyncState())}</span></div><p class="mono" style="margin-top:7px;overflow-wrap:anywhere">${esc(env.nas)}</p><small>自动刷新每 ${db.interval} 秒，可点击右上角立即刷新。当前 Windows 账户用于访问共享目录。</small></div>
 <div class="row">${btn('nasAddress','更改地址','settings','small')}<small>${env.test?'仅本机测试':'断网时保留上次缓存'}</small></div>
 </div>
 <div class="row queue-line" id="queueLine"></div>
 <div class="note" id="nasInfo" hidden></div>
 <div class="pane timeline grow"><div class="toolbar"><div class="find">${icon('search')}<input type="search" id="nasFind" placeholder="搜索项目、分支、版本或提交人" value="${esc(nasView.query)}"></div><div class="grow"></div><small id="nasCount"></small></div><div class="scroll" id="nasRows"></div></div>
 <small>共享文件对有目录权限的成员可见。取出后请在 SolidWorks 中核对引用，原工作目录不会被覆盖。</small>`;
 drawWorkChanges();
 $('nasFind').oninput=e=>{nasView.query=e.target.value;nasList()};
 if(nasView.loading||nasView.sending||nasView.checking)nasList();else return reloadNas()
}
async function nasAction(a,id){
 if(a==='nasToggle'){
  const expanded=nasView.expanded;
  if(expanded.has(id))expanded.delete(id);else expanded.add(id);
  nasList();return
 }
 if(!env.nas&&(a==='refresh'||a==='nasShare'))a='nasAddress';
 if(a==='refresh'){await serviceNas(false);await syncCollabRead();if(proj()?.remote)await remoteCheck(proj());return;}
 if(a==='nasPending')return pendingDialog();
 if(a==='nasRecheck'){await queueCall('nasQueue');return pendingDialog()}
 if(a==='nasRetry'){const item=nasView.queue.items.find(i=>i.id===id);closeModal();if(await uploadItem(item))toast(item.version+' 已共享到 NAS。');return}
 if(a==='nasDrop'){await queueCall('nasCancel',{item:id});return pendingDialog()}
 if(a==='nasAuto'){
  modal('已停用自动共享','<p>发现文件变化只会在本机提醒。此前的自动共享设置不再生效，已加入待传队列的版本可单独管理。</p>',btn('cancel','关闭')+btn('nasAutoOff','移除旧设置','','primary'));return
 }
 if(a==='nasAutoOff'){
  await queueCall('nasRule',{project:proj().id,enabled:'no'});
  closeModal();queueStatus();toast('已移除旧版自动共享设置。');return
 }
 if(a==='nasAddress'){
  modal('NAS 地址设置',`<p>填写共享根目录。PartTree 会在该目录下使用 <span class="mono">PartTree-v1</span> 文件夹。</p>
   ${field('共享根目录','<input type="text" id="nasAddressInput" maxlength="1024" spellcheck="false">')}
   <p class="hint">支持 UNC 路径、映射网络盘和本机目录。切换地址不会搬移或上传已有项目。</p>
   <div class="row"><button type="button" data-act="nasBrowse">浏览文件夹</button><button type="button" data-act="nasAddressTest">测试连接</button><span class="grow"></span></div>`,
   btn('cancel','取消')+btn('nasAddressSave','保存','','primary'));
  $('nasAddressInput').value=env.nas;return;
 }
 if(a==='nasBrowse'){
  const path=await rpc('nasPick',{address:$('nasAddressInput')?.value||''});if(path&&$('nasAddressInput'))$('nasAddressInput').value=path;return;
 }
 if(a==='nasAddressTest'){
  const address=$('nasAddressInput')?.value||'';
  const result=await wait('正在测试指定地址…',()=>rpc('nasAddressCheck',{address,generation:nasView.generation}));
  if($('formerr'))$('formerr').textContent=result.ok?'连接、读写和独占访问测试通过。':(result.detail||'地址不可用。');return;
 }
 if(a==='nasAddressSave'){
  const address=$('nasAddressInput')?.value||'';
  const changed=await rpc('nasSet',{address});
  env.nas=changed.address;const currentProject=proj();if(currentProject){currentProject.collabRevision=0;currentProject.collabReviews=[];currentProject.collabQueued=false;currentProject.collabError=''};nasView.expanded.clear();nasView.generation=changed.generation;nasView.loading=false;nasView.last='';nasView.error='';nasView.rows=[];nasView.rejected=0;nasView.query='';nasView.draft=null;nasView.request++;if(currentProject&&!currentProject.demo)syncCollabRead();
  closeModal();render();toast('已保存共享地址，其他地址的待传版本将暂停。');return;
 }
 if(nasView.loading||nasView.sending)throw Error('正在访问 NAS，请稍候。');
 if(a==='nasCheck'){
  const check=await wait('正在测试读写和独占访问…',()=>rpc('nasCheck',{generation:nasView.generation}));
  modal('NAS 读写测试',tag(check.ok?'基础检查通过':'请检查访问权限',check.ok?'good':'amber')+
   '<div class="note">'+esc(env.nas)+'</div>'+
   [['write','写入与读回'],['rename','同目录重命名'],['createNew','同名创建保护'],['exclusive','独占访问'],['replace','文件替换（可选）'],['cleaned','清理测试目录']].map(([k,t])=>`<div class="row between">${t}${check[k]?tag('通过','good','ok'):tag('未通过','amber')}</div>`).join('')+
   '<p class="hint">'+esc(check.detail)+'</p>',btn('cancel','完成','','primary'));return
 }
 if(a==='nasShare'){
  const p=proj(),c=current();
  if(p.demo)throw Error('示例项目没有实际文件，请先导入本地工程。');
  const count=localDiff()?.changes.length||0;
  nasView.draft={...refOf(c),oid:oidOf(c),generation:nasView.generation};
  modal('共享所选版本',`<h3>${esc(p.name)}　·　${esc(c.id)}　·　${esc(branch(c.b).name)}</h3>
  <p>${esc(c.title)}</p><div class="note">${esc(env.nas)}<br>版本总量 ${c.count} 个文件　·　${size(c.bytes)}（含复用文件）</div>
  ${p.shareId&&c.b==='main'?'<div class="note">这份主线来自本机副本，将共享为「副本主线 · '+esc(p.id.slice(0,10))+'」，原项目的主线订阅保持不变。</div>':''}
  <div class="note"><b>仅共享已存版本 ${esc(c.id)}</b>，不含工作目录中尚未上传的修改。${count?'<br>当前工作目录有 '+count+' 项变更待上传。':''}</div>
  <p>默认只比对 JSON 清单，上传新增或内容改变的文件。改名、移除只更新版本清单。共享记录包含相对路径、提交人和版本说明。</p>
  <label class="row"><input type="checkbox" id="nasVerifyAll">完整校验并补传缺失文件（怀疑 NAS 文件丢失时使用）</label>
  <p class="hint">共享所选快照及关联提交编号。其他历史图纸、任务和本机路径不会上传。断网时保留在本机队列，联网后自动重试。</p>`,btn('cancel','取消')+(count?btn('commit','改为上传变更','up'):'')+btn('nasSend','确认共享 '+esc(c.id),'','primary'));return
 }
 if(a==='nasSend'){
  const ref=nasView.draft;
  if(!ref||ref.generation!==nasView.generation||ref.project!==proj().id||ref.version!==current().id)throw Error('所选版本或 NAS 地址有变化，请重新选择。');
  const result=await queueCall('nasEnqueue',{...ref,verifyAll:$('nasVerifyAll')?.checked?'yes':'no'});
  const item=result.items.find(i=>onThisNas(i)&&i.project===ref.project&&i.oid===ref.oid&&i.version===ref.version);
  nasView.draft=null;closeModal();nasView.query='';
  const offline=!!nasView.error;
  const transfer=offline?null:uploadItem(item);
  if(page!=='nas'){page='nas';render()}
  if(!transfer){toast(ref.version+' 已加入待传队列，联网后将自动重试。');return}
  if(await transfer)toast('版本 '+ref.version+' 已共享。'+(item.delta||''));return
 }
 if(a==='nasFetch')return previewFetch(id);
 if(a==='nasFetchOK')return confirmFetch();
 if(a==='nasBranch')return incomingDialog(id);
 if(a==='nasReceive')return receiveBranch();
 if(a==='nasTake'){
  const row=nasView.rows.find(x=>x.id===id);
  if(!row)throw Error('请先刷新版本列表。');
  const path=await wait('正在从 NAS 取出并校验副本…',progress=>rpc('nasTake',{sharedId:id,generation:nasView.generation},progress));
  if(path)modal('已取出 '+row.record.version,'<div class="note">'+esc(path)+'</div><p class="hint">文件已按共享清单校验。请先核对装配体和工程图的外部引用。</p>',btn('cancel','完成','','primary'))
 }
}

function incomingDialog(id){
 const p=proj(),r=nasView.rows.find(x=>x.id===id)?.record;
 if(!r||p.demo)throw Error('请先打开本机项目并刷新共享列表。');
 const matches=p.commits.filter(c=>c.b==='main'&&c.key===r.baseKey);
 const basis=matches.length===1&&matches[0];
 const existing=p.commits.find(c=>c.key===r.key);
 const info=`<div class="note"><b>${esc(r.project)} · ${esc(r.branch)} · ${esc(r.version)}</b><p>${esc(r.title)}</p>
 <small>共享记录署名　${esc(r.author)} · Git ${esc(r.oid.slice(0,12))} · ${r.count} 个文件</small></div>`;
 incoming=null;
 if(!basis||existing){
  const reason=existing?'本机已有相同内容的版本 '+existing.id+'，无需重复接入。':matches.length>1?'多个主线版本内容相同，请使用「收取分支」核对来源。':!r.baseKey?'此记录缺少工作分支基准。可取出副本单独核对。':'本机项目没有内容一致的主线基准。请切换项目，或取出副本单独核对。';
  modal('接为工作分支',info+'<p>'+esc(reason)+'</p>',btn('cancel','返回')+(existing?btn('showExisting','查看本机版本','tree','primary',existing.id):btn('nasTake','取出副本','copy','primary',id)));
  return
 }
 incoming={sharedId:id,project:p.id,basis:basis.id,generation:nasView.generation,key:r.key};
 const name=(r.author+' · '+r.branch+' '+r.version).slice(0,36);
 modal('接为工作分支',info+`<p>当前项目　<b>${esc(p.name)}</b><br>清单匹配主线　<b>${esc(basis.id)}</b> · 当前主线 ${esc(branch('main').head)}</p>
 ${basis.id!==branch('main').head?'<p class="caution">来源基准早于当前主线，合入前需要人工核对差异。</p>':''}
 ${field('本机分支名称',`<input type="text" id="incomingName" maxlength="36" value="${esc(name)}">`)}
 <p class="hint">在新目录取出并校验文件，记录接收人和原共享来源。共享记录署名由发送端提供。请先确认来源可信及装配引用，接入后单独申请审核。</p>`,confirmButtons('nasReceive','选择位置并接入'))
}
async function receiveBranch(){
 const p=proj(),draft=incoming,name=required('incomingName');
 if(!draft||draft.generation!==nasView.generation||p.id!==draft.project)throw Error('项目或地址已变化，请重新选择。');
 if(p.branches.some(b=>b.name.toLowerCase()===name.toLowerCase()))throw Error('分支名称已存在。');
 const result=await wait('正在核对本机基准、取出并校验新分支…',progress=>rpc('nasAdopt',draft,progress));
 if(!result)return;
 const {record:r,snapshot,path,token}=result;
 if(r.baseKey!==byId(draft.basis).key||r.key!==snapshot.key||!snapshot.changes.length)throw Error('清单与来源不一致，已停止创建分支。');
 const id=uid();
 p.branches.push({id,name,path,token,head:draft.basis,base:draft.basis});
 p.work=id;
 const received={author:r.author,project:r.project,version:r.version,branch:r.branch,oid:r.oid,record:draft.sharedId};
 const node=addCommit({...snapshot,received},('接收 '+r.version+' · '+r.title).slice(0,240),false,false);
 try{await persist()}catch(e){throw Error('接收记录保存失败，取出的副本位于 '+path+'。'+e.message)}
 incoming=null;closeModal();resetView();render();
 modal('接收分支已就绪',`<p>${esc(name)} · ${esc(node.id)}　${node.changes.length} 个文件变更</p><div class="note">${esc(path)}</div>
 <p class="hint">已切换到新工作分支，主线保持原样。请核对文件和 SolidWorks 引用。</p>`,btn('cancel','完成')+btn('folder','打开目录','file','',id)+btn('meetingOpen','对比主线','meeting','primary',node.id))
}

function fetchValid(d){
 return d&&d.p===proj()&&d.generation===nasView.generation&&d.work===work()&&d.head===work().head&&
  d.count===d.p.commits.length&&d.session===remoteSession&&d.root===env.nas&&!projectRemoved(d.p.id)
}
async function previewFetch(id){
 const p=proj(),row=nasView.rows.find(x=>x.id===id),r=row?.record;
 if(!r||p.demo||nasView.error)throw Error('请打开本机项目，刷新 NAS 后再选择版本。');
 if(remoteRunning)throw Error('正在检查远端，请稍后再收取。');
 const d={p,root:env.nas,generation:nasView.generation,session:remoteSession,work:work(),head:work().head,count:p.commits.length};
 const source={kind:'share',root:d.root,sourceId:r.projectId,branch:r.branch};
 modal('收取共享分支',remoteFrame('<p>'+esc(r.project+' · '+r.version+' · '+r.author)+'</p><p class="hint">读取来源和文件清单，核对共同版本…</p>'),btn('cancel','取消'));
 try{
  const v=await remoteJob(p,'核对共享版本关系',true,async job=>{
   const data=await rpc('remoteCheck',{request:job.request,source:JSON.stringify(source),previous:byId(d.head).key,project:p.id,
    picked:id,history:'yes',generation:d.generation});
   if(remoteLive(job))return data
  });
  if(!v||!fetchValid(d))return;
  const f=v.fetch;
  if(!f||v.info.record!==id||v.key!==r.key)throw Error('共享记录与预览不一致，请重新选择。');
  if(f.existing)return action('showExisting',f.existing);
  d.view=v;
  const trail=f.steps.map(x=>`<div class="row"><span class="mono">${esc(x.version)}</span><span class="grow ell" title="${esc(x.title)}">${esc(x.title)}</span><small>${esc(x.author)} · ${esc(x.oid.slice(0,9))}</small></div>`).join('');
  modal('收取到只读分支',remoteFrame(remoteSummary(v)+`
   <div class="row wrap">${tag('起点 '+f.basis,'gray','tree')}${tag('收取 '+f.steps.length+' 版') }${tag(f.objects+' 份新内容 · '+size(v.download),'good')}</div>
   <div class="fetch-trail">${trail}</div>
   <b>与本机「${esc(work().name)}」${esc(d.head)} 对比</b>`+remoteDiff(v)+
   '<p class="hint">收取所列共享快照后，可在断网时查看和合并。保留当前目录与未提交的修改，不发起审核。</p>'),
   btn('cancel','取消')+btn('nasFetchOK','确认收取','cloud','primary'));
  nasView.fetch=d;
  remoteRows(v)
 }catch(e){
  if(!fetchValid(d))return;
  modal('未收取这个版本','<div class="note">'+esc(r.project+' · '+r.branch+' · '+r.version)+'</div><p>'+esc(e.message)+'</p>',btn('cancel','返回')+btn('nasTake','单独取出副本','copy','primary',id))
 }
}
async function confirmFetch(){
 const d=nasView.fetch,v=d?.view;
 if(!v?.ticket||!fetchValid(d))throw Error('项目或 NAS 已变化，请重新选择。');
 const savedNode=await remoteJob(d.p,'收取并校验共享版本',true,async job=>{
  const result=await rpc('remotePull',{request:job.request,ticket:v.ticket,previous:v.previous});
  if(!remoteLive(job))return;
  if(!fetchValid(d)||nasView.fetch!==d||result.view.info.record!==v.info.record)throw Error('项目或 NAS 已变化，未保存版本。');
  applyingRemote(job);
  const {node}=applyFetched(d.p,result.view);
  await persist({localOnly:true});return node
 });
 if(!savedNode)return;
 nasView.fetch=null;closeModal();resetView();selected=savedNode.id;render();
 modal('已收取 '+v.fetch.steps.length+' 个版本',`<div class="row wrap">${tag('只读 · '+savedNode.id,'good') }<b>${esc(branch(savedNode.b).name)}</b></div>
  <p>可离线对比或在新目录整理。工作分支仍为「${esc(work().name)}」${esc(d.head)}，主线保持 ${esc(branch('main').head)}。</p>`,
  btn('cancel','查看分支图')+btn('remoteCompareWork','对比文件','meeting','',savedNode.id)+btn('workMerge','合并到新副本','merge','primary',savedNode.id))
}
