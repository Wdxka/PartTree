'use strict';
// Ephemeral session state only. No CAD paths or recovery settings are included
// in the project JSON, NAS records, Git commits or issue payloads.
let swView=null,swBusy=false;
function swBadge(){
 const item=$('nav').querySelector('[data-act=sw]');if(!item)return;
 item.classList.toggle('swArmed',!!swView?.armed);
 item.classList.toggle('swWarning',!!swView?.warn);
 item.title=swView?.status||'连接正在运行的 SOLIDWORKS 2024'
}
function swStatus(){
 $('refresh').disabled=swBusy;
 $('refresh').innerHTML=icon('refresh')+(swBusy?'读取中…':swView?.preview?'重新读取':'读取 SW');
 $('last').classList.toggle('alert',!!swView?.warn);
 $('last').textContent=swBusy?'正在联系 SW':swView?.preview?'上次读取 '+swView.preview.readAt:'未连接';
 $('last').title='仅在手动读取或已启用的空闲检查时连接';$('last').style.cursor='default';$('last').onclick=null
}
function receiveSw(result){
 if(!db||document.body.classList.contains('locked'))return;
 swView=result;swBadge();
 if(page==='sw'&&proj()){swPage();swStatus()}
 else if(result.warn)toast(result.status)
}
function swRecoveryText(r){
 if(!r)return '尚未读取';
 if(!r.enabled||r.interval<=0)return '未开启';
 return r.mode===2?'每 '+r.interval+' 分钟':r.mode===1?'每 '+r.interval+' 次更改':'未知恢复单位'
}
function swPage(){
 const s=swView||{},p=s.preview,d=p?.document,r=p?.recovery,allowed=!!p?.relative;
 const file=allowed?p.relative:d?.title||'未选择文档';
 const hint=p?d.reason||['','零件','装配体','工程图'][d.type]+' · '+size(p.bytes)+' · '+(d.dirty?'有未保存修改':'无待保存修改'):'在 SW 中激活要保护的文档，然后读取当前状态。';
 const rActive=r?.enabled&&r.interval>0;
 const recoveryDetail=r?.directory?'恢复目录　'+r.directory:r?'SW 未返回恢复目录，请在「工具 → 选项 → 备份/恢复」核对。':'读取后可核对 SW 的恢复设置。';
 const stage=s.armed?tag('本次会话已开启','good','ok'):tag('未开启','gray');
 const status=s.status?`<p id="swMessage" role="status" class="${s.warn?'swIssue':'swNotice'}">${esc(s.status)}</p>`:'';
 $('page').innerHTML=topBar('SOLIDWORKS 2024　·　仅连接本机已运行的实例',btn('swHelp','崩溃后怎样恢复','clock','small'))+
 `<div class="swLayout">
 <section class="pane swCurrent">
  <div class="swDocIcon">${icon('box')}</div>
  <div class="grow"><div class="row wrap"><small>活动文档${p?' · '+esc(p.readAt):''}</small>
  ${p?tag('SW '+p.revision,'gray'):''}</div><h2 id="swFile">${esc(file)}</h2><p class="hint">${esc(hint)}</p></div>
  <div class="row wrap">${allowed?btn('swHistory','文件历史','tree','small'):!p?btn('swRead','读取当前文档','refresh','primary'):btn('swRead','重新读取','refresh','small')}</div>
 </section>
 ${status}
 <div class="swCards">
  <section class="pane swCard">
   <div class="row between"><h3 class="row">${icon('sw')} SW 自动恢复</h3>${tag('全局设置','gray')}</div>
   <h2 id="swRecovery" class="${rActive?'swOK':''}">${esc(swRecoveryText(r))}</h2>
   <p>由 SW 定期写入恢复信息。崩溃后可尝试找回未保存的修改，原文件仍需保存。</p>
   <p class="hint">${esc(recoveryDetail)}</p>
   <div class="row wrap swButtons">${r&&!s.armed?btn('swRecoverForm',rActive?'调整恢复间隔':'开启自动恢复','settings','small'):s.armed?'<small>停止自动保存后可调整恢复设置。</small>':''}</div>
  </section>
  <section class="pane swCard">
   <div class="row between"><h3 class="row">${icon('save')} 空闲自动保存</h3>${stage}</div>
   <h2 id="swMode">${s.armed?'每 '+s.minutes+' 分钟检查':'只保存指定文档'}</h2>
   <p>${s.armed?'已绑定　'+esc(s.target):'只在键鼠空闲 45 秒且文档有修改时写回。SW 忙碌时延后，写回前在本机留一份副本。'}</p>
   <p class="hint">${s.armed?'下次检查约 '+esc(s.next)+'　·　上次自动保存 '+esc(s.lastSaved||'暂无'):proj().demo?'请先导入本地项目，再读取工作分支中的文档。':'当前工作分支　'+esc(work().name)}</p>
   <div class="row wrap swButtons">${s.armed?btn('swStop','停止自动保存','','danger'):allowed?btn('swArmForm','设置自动保存','clock','primary'):''}
   ${btn('swBackups','本机副本','file','small')}</div>
  </section>
 </div>
 <div class="swFoot">${icon('clock')}<span>停用时不定时访问 SW。自动保存只写回工作文件。PartTree 仅提示变化，需手动上传才能建分支或更新版本。</span></div>
 </div>`;
 if(swBusy)for(const b of $('page').querySelectorAll('[data-act^=sw]'))if(!['swHelp','swStop','swBackups'].includes(b.dataset.act))b.disabled=true
}
async function swRequest(cmd,data={}){
 if(swBusy&&cmd!=='swStop')return;
 const owner=env;
 swBusy=true;
 if(page==='sw'){swStatus();swPage()}
 try{
  const result=await rpc(cmd,data);
  if(owner!==env)return;
  if(cmd==='swArm'||cmd==='swRecover')closeModal();
  receiveSw(result);
  if(cmd==='swRead'&&page!=='sw'&&!result.warn)toast('已读取 SW 状态。')
 }finally{swBusy=false;if(owner===env&&page==='sw'){swStatus();swPage()}}
}
async function swAction(a){
 const p=swView?.preview;
 if(a==='refresh'||a==='swRead')return swRequest('swRead');
 if(a==='swStop')return swRequest('swStop');
 if(a==='swBackups')return rpc('swBackups');
 if(a==='swHistory'&&p?.relative){
  resetView();focusFile=proj().codes.find(x=>x.p.toLowerCase()===p.relative.toLowerCase())?.p||p.relative;render();return
 }
 if(a==='swHelp')return modal('崩溃后怎样恢复',`<div class="stack">
 <h3>1　先找回未保存的修改</h3><p>重新启动 SW，在「文档恢复」中打开候选文件，先另存到独立目录。恢复信息取决于 SW 自身设置和最后一次成功写入的时间。</p>
 <h3>2　保留一份可以回退的文件</h3><p>「本机副本」保留每个文档上次自动写回前的磁盘文件。也可从 PartTree 版本历史取出完整项目副本。</p>
 <h3>3　核对后再继续设计</h3><p>比较修改时间与关键尺寸，检查装配引用、工程图和重建结果。确认后再决定是否替换工作副本。</p></div>
 <div class="note">副本只保留单个文件，没有一起复制引用件。不要直接在恢复目录中继续设计。</div>`,btn('swBackups','打开本机副本','file')+btn('cancel','知道了','','primary'));
 if(!p)throw Error('请重新读取当前文档。');
 if(a==='swRecoverForm'){
  const r=p.recovery,n=r.mode===2&&r.interval>=1&&r.interval<=120?r.interval:5;
  return modal('设置 SW 自动恢复',`<p>当前设置　<b>${esc(swRecoveryText(r))}</b></p>
  ${field('保存恢复信息的间隔（1 至 120 分钟）',`<input id="swMinutes" type="number" min="1" max="120" step="1" required value="${n}">`)}
  <div class="note">确认后会更改 SW 的全局选项，影响所有文档，退出 PartTree 后继续生效。恢复目录和备份选项保持原样。</div>
  <p class="hint">间隔越短，频繁写盘的机会越多。大装配体建议先观察现有设置的表现。</p>`,confirmButtons('swRecover','确认开启并应用'))
 }
 if(a==='swArmForm'&&p.relative){
  const assembly=p.document.type===2;
  return modal('启用空闲自动保存',`<div class="note"><small>本次仅限　${esc(proj().name)} / ${esc(work().name)}</small><h3>${esc(p.relative)}</h3></div>
  ${field('检查间隔',`<select id="swMinutes">${[3,5,10,15].map(n=>`<option value="${n}" ${n===5?'selected':''}>${n} 分钟</option>`).join('')}</select>`)}
  <p>键鼠空闲 45 秒后，仅在这个文档为活动窗口且有修改时保存。切换工作分支、退出账号、退出 PartTree 或重启 SW 后需重新启用。</p>
  <p class="hint">保存前保留一份上次磁盘文件。手动保存或其他程序改写文件后，自动保存会停止，需重新核对。</p>
  ${assembly?'<label class="row"><input type="checkbox" id="swAssembly">我了解大装配体保存可能短暂停顿，关联件需另行保存。</label>':''}
  <label class="row"><input type="checkbox" id="swConsent">允许 SW 将修改写回这个本机工作文件</label>`,confirmButtons('swArm','启用自动保存'))
 }
 if(a==='swArm'||a==='swRecover'){
  const n=$('swMinutes');if(!n||!n.checkValidity()||!n.value)throw Error('请填写有效的分钟数。');
  if(a==='swArm'&&!$('swConsent')?.checked)throw Error('请确认允许写回指定文件。');
  if(a==='swArm'&&p.document.type===2&&!$('swAssembly')?.checked)throw Error('请确认装配体保存的影响。');
  return wait('正在核对 SW 状态…',()=>swRequest(a,{ticket:p.ticket,minutes:+n.value,assembly:$('swAssembly')?.checked?'yes':'no',confirmed:'yes'}))
 }
}
