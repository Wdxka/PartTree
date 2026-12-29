'use strict';
let loginTimer,loginCancelling=false;
let syncTimer, backgroundSync=false, reportKey='', feedbackWorking=false;
const githubMark='<svg width="19" height="19" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M12 .7A11.5 11.5 0 0 0 8.36 23.1c.58.11.79-.25.79-.55v-2.13c-3.21.7-3.89-1.36-3.89-1.36-.52-1.34-1.28-1.69-1.28-1.69-1.05-.72.08-.7.08-.7 1.16.09 1.77 1.19 1.77 1.19 1.03 1.76 2.7 1.25 3.36.95.1-.75.4-1.25.73-1.54-2.57-.3-5.27-1.29-5.27-5.69 0-1.26.45-2.29 1.19-3.1-.12-.29-.52-1.46.11-3.05 0 0 .98-.31 3.17 1.18a11.1 11.1 0 0 1 5.77 0c2.2-1.49 3.17-1.18 3.17-1.18.64 1.59.24 2.76.12 3.05a4.5 4.5 0 0 1 1.19 3.1c0 4.41-2.71 5.39-5.29 5.68.42.36.78 1.06.78 2.14v3.15c0 .31.21.67.8.56A11.5 11.5 0 0 0 12 .7Z"/></svg>';
function accountLabel(){
 $('user').textContent=env.user;$('avatar').textContent=env.user[0].toUpperCase();
 $('accountState').textContent=env.offline?'GitHub · 离线':'GitHub 账号';
 $('accountBtn').title='@'+env.user+' · 查看账号或退出登录'
}
function loginPage(name='',problem=''){
 guide=null;$('guideBar').hidden=true;$('guideBar').replaceChildren();
 clearInterval(syncTimer);clearInterval(loginTimer);loginCancelling=false;
 document.body.classList.add('locked');closeModal();
 swView=null;swBusy=false;
 resetRemotes();collabWrites.clear();collabLast=0;
 db=env=null;saved=query=filter=focusFile=selected=lastTime=err=reportKey=actionId='';versionOfView++;
 resetWorkChecks();codeFiles=[];draft=picking=resolutionDraft=incoming=null;gitCache.clear();
 Object.assign(meetingState,{project:'',left:'',right:'',q:'',op:'',kind:'',rows:[],ready:false});
 Object.assign(nasView,{expanded:new Set(),progress:null,queue:emptyQueue(),queueError:'',checking:false,sending:'',generation:-1,loading:false,last:'',error:'',rows:[],rejected:0,query:'',draft:null,request:nasView.request+1});
 for(const id of ['transferShelf','page','dialog','switcher','crumb','last','avatar','user','nav','toast'])$(id).replaceChildren();
 $('toast').hidden=true;
 $('gate').innerHTML=`<div class="loginPanel"><div class="blueprint">
 <div class="brand">${document.querySelector('#rail .brand').innerHTML}</div>
 <svg viewBox="0 0 300 256" class="exploded" aria-hidden="true">
 <defs>
  <path id="plate" fill-rule="evenodd" d="M49 0 119 0Q132 0 132 13V98Q132 110 120 110H12Q0 110 0 98V30L30 0ZM104 56a38 38 0 1 0-76 0a38 38 0 1 0 76 0ZM19 27a5 5 0 1 0-10 0a5 5 0 1 0 10 0ZM122 13a5 5 0 1 0-10 0a5 5 0 1 0 10 0ZM19 96a5 5 0 1 0-10 0a5 5 0 1 0 10 0ZM122 96a5 5 0 1 0-10 0a5 5 0 1 0 10 0Z"/>
  <g id="assemblyPart" stroke-width="1.4"><use href="#plate" transform="matrix(.91 .5 -.91 .5 140 14)" fill="#173966"/><use href="#plate" transform="matrix(.91 .5 -.91 .5 140 4)" /></g>
 </defs>
 <g stroke="#5695e4" fill="#264d80"><use href="#assemblyPart" y="105"/></g>
 <g stroke="#85b9fa" stroke-dasharray="4 5" opacity=".8"><path d="M65 59v142m169-142v142M150 7v235"/></g>
 <g stroke="#6ca9fc" fill="#3566a3"><use href="#assemblyPart" y="56"/></g>
 <g stroke="#c1dcff" fill="#649feb"><use href="#assemblyPart" y="6"/></g>
 <path stroke="#9ac5f7" d="M186 34l31-19h60M98 203l-34 20H21" fill="none"/><g fill="#cfe6ff"><circle cx="186" cy="34" r="3"/><circle cx="98" cy="203" r="3"/></g>
 </svg><strong>机械版本管理</strong></div>
 <div class="signin"><h1>登录 PartTree</h1><p class="hint">使用 GitHub 账号记录版本和提交反馈。</p>
 ${field('GitHub 用户名','<input type="text" id="loginName" autocapitalize="off" autocomplete="username" maxlength="39" spellcheck="false" placeholder="输入你的 GitHub 用户名">')}
 <button class="ghButton" data-act="signIn">${githubMark} 使用 GitHub 登录</button>
 <p role="status" aria-live="polite" id="loginInfo" class="hint"></p>
 <div class="row between loginActions"><button data-act="browserLogin" class="link small">用浏览器重新授权</button><button data-act="cancelLogin" hidden>取消登录</button><button data-act="exit" class="link small">退出程序</button></div>
 <small>首次登录的账号会沿用这台电脑的旧项目。其他账号使用独立存档。</small>
 </div></div>`;
 const input=$('loginName');input.value=name;input.focus();
 input.onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing&&!busy)run(()=>loginGitHub())};
 loginInfo(problem||'优先核验本机的 GitHub 授权。需要时会打开系统浏览器。',!!problem);
}
function loginInfo(s,bad=false){if(!$('loginInfo'))return;$('loginInfo').className=bad?'error':'hint';$('loginInfo').textContent=s}
function loginProgress(stage,seconds=0){
 clearInterval(loginTimer);
 if(!$('loginInfo')||loginCancelling)return;
 const label=({stored:'正在读取本机 GitHub 授权',browser:'请切换到浏览器完成 GitHub 授权。未弹出时可取消后重试',verify:'正在向 GitHub 核验账号',opening:'已验证身份，正在打开本机项目…',resume:'正在检查上次登录…'})[stage];
 if(!label)return;
 const cancel=$('gate').querySelector('[data-act=cancelLogin]');
 if(cancel){cancel.hidden=stage==='opening';cancel.disabled=false}
 const deadline=Date.now()+seconds*1000;
 const tick=()=>{
  const left=Math.max(0,Math.ceil((deadline-Date.now())/1000));
  loginInfo(label+(seconds?(left?' · 还可等待 '+left+' 秒':' · 正在结束等待…'):''));
  if(!left)clearInterval(loginTimer)
 };
 tick();if(seconds)loginTimer=setInterval(tick,1000)
}
async function cancelLogin(){
 if(loginCancelling||!$('loginInfo'))return;
 loginCancelling=true;clearInterval(loginTimer);
 const cancel=$('gate').querySelector('[data-act=cancelLogin]');
 if(cancel)cancel.disabled=true;
 loginInfo('正在取消本次登录…');
 try{if(!await rpc('cancelLogin'))loginInfo('登录步骤已结束，正在返回…')}
 finally{loginCancelling=false}
}
async function startAccount(){
 $('gate').innerHTML='<div class="loginPanel"><div class="signin" style="grid-column:1/-1"><h2>PartTree</h2><p id="loginInfo" role="status"></p><div class="row"><button data-act="cancelLogin">取消登录</button><button data-act="exit">退出程序</button></div></div></div>';
 loginProgress('resume');
 try{
  const a=await rpc('resume');
  if(!a.user)return loginPage(a.remembered,a.remembered?'请重新登录 GitHub。':'');
  loginProgress('opening');await enterWorkspace()
 }finally{clearInterval(loginTimer)}
}
async function loginGitHub(browser=false){
 const input=$('loginName');if(!input||busy)return;
 const name=input.value.trim().replace(/^@/,'');
 if(!name)return loginInfo('请填写 GitHub 用户名。',true);
 busy=true;input.disabled=true;loginCancelling=false;
 const button=$('gate').querySelector('[data-act=signIn]'),other=$('gate').querySelector('[data-act=browserLogin]'),cancel=$('gate').querySelector('[data-act=cancelLogin]');
 button.disabled=true;other.hidden=true;
 loginProgress(browser?'browser':'stored',browser?120:15);
 try{await rpc('signIn',{login:name,browser:browser?'yes':'no'});loginProgress('opening');await enterWorkspace()}
 catch(e){loginInfo(e.message,true)}
 finally{
  clearInterval(loginTimer);busy=loginCancelling=false;input.disabled=button.disabled=other.hidden=false;cancel.hidden=true;
  if(input.isConnected)input.focus()
 }
}
const reportStates={draft:'草稿',queued:'待发送',failed:'未送达',unknown:'结果待确认',sent:'已提交'};
const reportType=k=>k==='bug'?'报告问题':'功能建议';
const reportTag=x=>tag(x.state==='sent'?'#'+x.number:reportStates[x.state],x.state==='sent'?'good':x.state==='draft'?'gray':'amber');
function reportForm(item={}){
 reportKey=item.id||uid().replaceAll('-','');
 modal('快速反馈',`<div class="row between"><b class="row">${githubMark} ${esc(env.feedbackRepo)}</b>${tag('公开 Issues','amber')}</div>
 <div class="feedbackTabs">
 <label><input type="radio" name="feedbackType" value="bug" ${item.type!=='feature'?'checked':''}>${icon('feedback')}报告问题</label>
 <label><input type="radio" name="feedbackType" value="feature" ${item.type==='feature'?'checked':''}>${icon('plus')}功能建议</label></div>
 ${field('标题','<input id="feedbackTitle" type="text" maxlength="150" autocomplete="off">')}
 ${field('详细说明','<textarea id="feedbackDetail" maxlength="12000" rows="5"></textarea>')}
 <div class="hint">使用 <b>@${esc(env.user)}</b> 公开提交，末尾附 PartTree ${esc(env.appVersion)}。请勿填写图纸、路径或其他内部资料。断网时已确认的反馈会在联网后补发。</div>`,
 btn('feedbackList','我的反馈','clock','link small')+'<div class="grow"></div>'+btn('feedbackSave','存草稿')+btn('feedbackSend','公开提交 Issue','','primary'));
 const title=$('feedbackTitle'),detail=$('feedbackDetail');title.value=item.title||'';detail.value=item.detail||'';
 const update=()=>{
  const bug=document.querySelector('[name=feedbackType]:checked').value==='bug';
  title.placeholder=bug?'哪一步出了问题？':'你希望增加什么功能？';
  detail.placeholder=bug?'请写下操作步骤、实际结果和预期结果。':'你在什么场景下需要它？希望怎样操作？';
 };
 for(const r of document.querySelectorAll('[name=feedbackType]'))r.onchange=update;
 update()
}
function reportResult(x){
 const sent=x.state==='sent',queued=x.state==='queued';
 modal(sent?'已提交 Issue #'+x.number:reportStates[x.state],`<div class="row between"><b>${esc(env.feedbackRepo)}</b>${reportTag(x)}</div>
 <div class="stack"><h3>${esc(reportType(x.type))} · ${esc(x.title||'无标题')}</h3><div class="note reportBody">${esc(x.detail)}</div></div>
 <p class="hint">${esc(x.message||(sent?'你可以在 GitHub 上继续讨论和查看进度。':'草稿只保存在本机。'))}</p>`,
 btn('feedbackList','我的反馈','clock','link small')+'<div class="grow"></div>'+btn('cancel','完成')+
 (queued?btn('feedbackHold','撤回到草稿','','primary',x.id):x.state==='failed'?btn('feedbackEdit','修改后重试','','primary',x.id):btn('feedbackOpen',sent?'查看 Issue':'核对 Issues','right','primary',x.id)))
}
async function reportList(){
 const rows=await rpc('feedbackList');
 modal('我的反馈',`<div class="row between"><small>此账号在本机的记录</small>${btn('feedbackOpen','前往 Issues','right','link small')}</div>
 <div class="stack">${rows.map(x=>`<button class="option row" data-act="feedbackEdit" data-id="${esc(x.id)}"><div class="grow"><b class="ell">${esc(x.title||'无标题')}</b><small>${reportType(x.type)}　${fmt(x.updated)}</small></div>${reportTag(x)}${icon('right')}</button>`).join('')||empty('暂无反馈，草稿和提交记录会保存在这里。')}</div>`,
 btn('cancel','关闭')+btn('feedback','新建反馈','plus','primary'))
}
async function feedbackRpc(cmd,data={}){
 const response=await rpc(cmd,data);
 if(!response.login){
  loginPage(env.user,'GitHub 授权已失效，反馈已保存在本机。重新登录后可在「我的反馈」中查看。');
  return null
 }
 env.offline=response.offline;accountLabel();
 return response.item
}
async function syncReports(){
 if(!db||busy||backgroundSync||saving||watching||$('dialog').open||pending.size)return;
 backgroundSync=true;
 const row=backgroundTransfer('同步反馈到 GitHub');
 try{
  const item=await feedbackRpc('feedbackSync');
  if(item&&item.state!=='queued')toast(item.state==='sent'?'反馈已同步到 GitHub · #'+item.number:'请在「我的反馈」中查看提交结果。')
 }finally{row.close();backgroundSync=false}
}
function beginFeedbackSync(){
 clearInterval(syncTimer);
 if(!env.test)syncTimer=setInterval(()=>run(syncReports),60000)
}
async function communityAction(a,id){
 if(a==='account'){
  modal('GitHub 账号',`<div class="row">${githubMark}<h3>@${esc(env.user)}</h3>${tag(env.offline?'离线使用':'已登录',env.offline?'amber':'good')}</div>
   <p>新建版本和提交反馈会使用这个账号。NAS 访问仍由 Windows 账户控制。</p>
   <p class="hint">退出只清除 PartTree 的登录状态，保留本机项目、反馈记录及 Git Credential Manager 中的凭据。</p>`,
   btn('signOut','退出登录','','danger')+btn('cancel','完成','','primary'));return
 }
 if(backgroundSync)return toast('正在同步反馈，请稍候。');
 if(a==='signOut'){await wait('正在退出登录…',()=>rpc('signOut'));loginPage();return}
 if(a==='feedback')return reportForm();
 if(feedbackWorking)return;
 feedbackWorking=true;
 const dialog=$('dialog');
 const blocked=Array.from(dialog.querySelectorAll('button,input,textarea'));
 const cancel=e=>e.preventDefault();
 dialog.addEventListener('cancel',cancel);
 try{
  if(a==='feedbackSend'||a==='feedbackSave'){
   const send=a==='feedbackSend',type=document.querySelector('[name=feedbackType]:checked').value;
   const title=$('feedbackTitle').value.trim(),detail=$('feedbackDetail').value.trim();
   if((send&&(!title||!detail))||(!title&&!detail))throw Error(send?'请填写标题和详细说明。':'请先填写草稿。');
   blocked.forEach(b=>b.disabled=true);
   $('formerr').textContent='';
   const button=dialog.querySelector('[data-act='+a+']');button.textContent=send?'提交中…':'保存中…';
   const submit=()=>feedbackRpc(a,{reportId:reportKey,type,title,detail});
   const item=send?await wait('提交反馈到 GitHub…',submit):await submit();
   if(!item)return;
   if(item.state==='draft'){closeModal();toast('草稿已保存到「我的反馈」。');return}
   return reportResult(item)
  }
  if(a==='feedbackList')return await reportList();
  if(a==='feedbackOpen')return await rpc(a,{reportId:id||''});
  if(a==='feedbackHold'||a==='feedbackEdit'){
   const x=await feedbackRpc(a==='feedbackHold'?a:'feedbackGet',{reportId:id});
   if(x)return x.state==='draft'||x.state==='failed'?reportForm(x):reportResult(x)
  }
 }finally{
  feedbackWorking=false;blocked.forEach(b=>b.disabled=false);dialog.removeEventListener('cancel',cancel);
  if($('feedbackTitle')){
   dialog.querySelector('[data-act=feedbackSend]').textContent='公开提交 Issue';
   dialog.querySelector('[data-act=feedbackSave]').textContent='存草稿'
  }
 }
}
