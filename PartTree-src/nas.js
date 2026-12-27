const nasView={loading:false,last:'',error:'',rows:[],rejected:0,query:'',draft:null,generation:0,request:0};
const nasName=()=>{const p=String(env.nas||'').replace(/[\\/]+$/,'');const a=p.split(/[\\/]/);return a.at(-1)||'NAS 共享'};
const nasSyncState=()=>!env.nas?['未配置','amber']:nasView.loading?['同步中','gray']:nasView.error?['离线缓存','amber']:['已连接','good'];
function nasStatus(){
 const n=nasView;
 $('last').classList.toggle('alert',!!n.error);
 $('last').onclick=null;$('last').style.cursor='default';$('last').title=n.error;
 $('last').textContent=n.loading?'正在读取 NAS…':n.error?'NAS 读取失败':n.last?'上次刷新 '+n.last:'等待读取';
 if(!env.nas)$('last').textContent='尚未配置 NAS';
 $('refresh').disabled=n.loading
}
function nasList(){
 if(page!=='nas'||!$('nasRows'))return;
 const n=nasView,q=n.query.toLowerCase().trim();
 const rows=n.rows.filter(({record:r})=>[r.project,r.version,r.branch,r.title,r.author,r.oid].join(' ').toLowerCase().includes(q));
 $('nasCount').textContent=n.error&&!n.last?'共享列表不可用':rows.length+(n.error?' 个缓存版本':' 个共享版本');
 $('nasInfo').textContent=[n.error?(n.last?'当前显示 '+n.last+' 的缓存。':'')+n.error:'',n.rejected?'已跳过 '+n.rejected+' 条异常记录。':''].join(' ').trim();
 $('nasInfo').hidden=!$('nasInfo').textContent;
 const scroll=$('nasRows').scrollTop;
 $('nasRows').innerHTML=rows.length?`<table class="table"><thead><tr><th>项目与版本</th><th>分支 / 提交人</th><th>提交时间</th><th>文件</th><th>操作</th></tr></thead><tbody>
 ${rows.map(({id,record:r})=>`<tr><td><div class="row wrap">${tag(r.version)}<b>${esc(r.project)}</b></div><div>${esc(r.title)}</div><small class="mono">${esc(r.oid.slice(0,12))}</small></td>
 <td>${esc(r.branch)}<small>${esc(r.author)}</small></td><td>${esc(new Date(r.time).toLocaleString('zh-CN',{hour12:false}))}</td>
 <td>${r.count} 件<small>${size(r.bytes)}</small></td><td>${btn('nasTake','取出副本','copy','small',id)}</td></tr>`).join('')}</tbody></table>`:
 empty(n.error?'暂时无法读取共享列表':q?'未找到匹配的版本':n.loading?'正在读取版本记录…':n.rejected?'没有通过校验的版本记录，请检查共享库。':'目录已连接，尚未共享版本。请从本地项目的版本详情中选择要共享的版本。');
 $('nasRows').scrollTop=scroll;
 for(const b of document.querySelectorAll('[data-act="nasCheck"],[data-act="nasTake"],[data-act="nasShare"]'))b.disabled=n.loading||!!n.error&&b.dataset.act!=='nasCheck';
 nasStatus()
}
async function reloadNas(timed=false){
 if(!env.nas)return;
 if(nasView.loading)return;
 const generation=nasView.generation,request=++nasView.request;
 nasView.loading=true;nasList();
 try{
  const result=await rpc('nasList',{poll:timed&&!nasView.error?'yes':'no',generation});
  if(generation!==nasView.generation||request!==nasView.request)return;
  nasView.rows=result.rows.sort((a,b)=>Date.parse(b.record.time)-Date.parse(a.record.time));
  nasView.last=new Date().toLocaleTimeString('zh-CN',{hour12:false});nasView.error='';nasView.rejected=result.rejected;
 }catch(e){if(generation===nasView.generation&&request===nasView.request)nasView.error=e.message}
 finally{if(generation===nasView.generation&&request===nasView.request){nasView.loading=false;nasList();if(page!=='nas')$('refresh').disabled=false}}
}
function nasPage(){
 if(!env.nas){
  $('page').innerHTML=topBar('设置共享目录后，团队成员就能共享和取出版本。','')+
   '<div class="pane padded stack"><h3>尚未配置 NAS</h3><p class="hint">请选择团队共享目录。连接使用当前 Windows 账户的访问权限。</p><div>'+btn('nasAddress','设置地址','nas','primary')+'</div></div>';
  return
 }
 const p=proj(),sync=nasSyncState();
 $('page').innerHTML=topBar('本页每 '+db.interval+' 秒读取版本列表。仅在取出时下载文件。',btn('nasCheck','测试读写','check')+(p.demo?btn('tree','返回版本历史','tree','primary'):btn('nasShare','共享 '+current().id,'save','primary')))+
 `<div class="pane padded row between wrap">
 <div class="grow"><div class="row">${icon('nas')}<b>${esc(env.test?'隔离测试目录':nasName())}</b>${tag('Windows 共享','gray')}${tag(sync[0],sync[1])}</div><p class="mono" style="margin-top:7px;overflow-wrap:anywhere">${esc(env.nas)}</p><small>自动刷新每 ${db.interval} 秒，可点击右上角立即刷新。当前 Windows 账户用于访问共享目录。</small></div>
 <div class="row">${btn('nasAddress','更改地址','settings','small')}<small>${env.test?'仅本机测试':'断网时保留上次缓存'}</small></div>
 </div>
 <div class="note" id="nasInfo" hidden></div>
 <div class="pane timeline grow"><div class="toolbar"><div class="find">${icon('search')}<input type="search" id="nasFind" placeholder="搜索项目、分支、版本或提交人" value="${esc(nasView.query)}"></div><div class="grow"></div><small id="nasCount"></small></div><div class="scroll" id="nasRows"></div></div>
 <small>共享文件对有目录权限的成员可见。取出后请在 SolidWorks 中核对引用，原工作目录不会被覆盖。</small>`;
 $('nasFind').oninput=e=>{nasView.query=e.target.value;nasList()};
 if(nasView.loading)nasList();else return reloadNas()
}
async function nasAction(a,id){
 if(!env.nas&&(a==='refresh'||a==='nasShare'))a='nasAddress';
 if(a==='refresh')return reloadNas();
 if(a==='nasAddress'){
  modal('NAS 地址设置',`<p>填写共享根目录。PartTree 会在该目录下使用 <span class="mono">PartTree-v1</span> 文件夹。</p>
   ${field('共享根目录','<input type="text" id="nasAddressInput" maxlength="1024" spellcheck="false">')}
   <p class="hint">支持 UNC 路径、映射网络盘和本机目录。切换地址不会搬移或上传已有项目。</p>
   <div class="row"><button type="button" data-act="nasBrowse">浏览文件夹</button><button type="button" data-act="nasAddressTest">测试连接</button><span class="grow"></span></div>`,
   btn('cancel','取消')+btn('nasAddressSave','保存','','primary'));
  $('nasAddressInput').value=env.nas;return;
 }
 if(a==='nasBrowse'){
  const path=await rpc('nasPick');if(path&&$('nasAddressInput'))$('nasAddressInput').value=path;return;
 }
 if(a==='nasAddressTest'){
  const address=$('nasAddressInput')?.value||'';
  const result=await wait('正在测试指定地址…',()=>rpc('nasAddressCheck',{address,generation:nasView.generation}));
  if($('formerr'))$('formerr').textContent=result.ok?'连接、读写和独占访问测试通过。':(result.detail||'地址不可用。');return;
 }
 if(a==='nasAddressSave'){
  const address=$('nasAddressInput')?.value||'';
  const changed=await rpc('nasSet',{address});
  env.nas=changed.address;nasView.generation=changed.generation;nasView.loading=false;nasView.last='';nasView.error='';nasView.rows=[];nasView.rejected=0;nasView.query='';nasView.draft=null;nasView.request++;
  closeModal();render();toast(changed.exists?'NAS 地址已切换。':'地址已保存，当前无法连接，联网后可刷新。');return;
 }
 if(nasView.loading)throw Error('正在读取 NAS，请稍候。');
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
  nasView.draft={...refOf(c),generation:nasView.generation};
  modal('共享所选版本',`<h3>${esc(p.name)}　·　${esc(c.id)}　·　${esc(branch(c.b).name)}</h3>
  <p>${esc(c.title)}</p><div class="note">${esc(env.nas)}<br>${c.count} 个文件　·　${size(c.bytes)}</div>
  <p>将所选版本的 CAD 文件、相对路径、提交人和版本说明复制至此目录。有读取权限的成员可以取用。</p>
  <p class="hint">只共享这个版本，不传其他历史、任务或本机工作路径。后续修改需要再次选择共享。</p>`,confirmButtons('nasSend','确认共享'));return
 }
 if(a==='nasSend'){
  const ref=nasView.draft;
  if(!ref||ref.generation!==nasView.generation||ref.project!==proj().id||ref.version!==current().id)throw Error('所选版本或 NAS 地址有变化，请重新选择。');
  nasView.draft=null;closeModal();
  await wait('正在校验文件并上传至 NAS…',()=>rpc('nasShare',{...ref,generation:nasView.generation}));
  nasView.query='';page='nas';render();toast('版本 '+ref.version+' 已共享到 NAS。');return
 }
 if(a==='nasTake'){
  const row=nasView.rows.find(x=>x.id===id);
  if(!row)throw Error('请先刷新版本列表。');
  const path=await wait('正在从 NAS 取出并校验副本…',()=>rpc('nasTake',{sharedId:id,generation:nasView.generation}));
  if(path)modal('已取出 '+row.record.version,'<div class="note">'+esc(path)+'</div><p class="hint">文件已按共享清单校验。请先核对装配体和工程图的外部引用。</p>',btn('cancel','完成','','primary'))
 }
}
