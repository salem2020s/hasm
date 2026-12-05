const langs = {en:{name:'English',dir:'ltr',index:0,version:1},ar:{name:'العربية',dir:'rtl',index:1,version:1},de:{name:'Deutsch',dir:'ltr',index:2,version:0}};
const query = new URLSearchParams(location.search);
const first = Object.hasOwn(langs,query.get('lang')) ? query.get('lang') : 'en';
const state = {
 user:first, company:'ar', installer:'en', output:'de', region:'de-AT', page:'journal', form:'general', platform:'standalone',
 enable:{en:true,ar:true,de:false}, selected:{en:true,ar:true,de:true}, initial:'ar', memo:'', filter:'any',
 panels:{info:false,learn:false,calc:false}, calculator:'0', fallback:false, checked:false, importStep:'mapping', mapping:'noMapping',
 menu:null, transfer:'signed', source:'packed', status:''
};
if(first==='de') langs.de.version=1;
const app=document.querySelector('#app'), dialog=document.querySelector('#dialog');
const lang = () => live(state.user || state.company || state.initial);
const live = id => langs[id]?.version ? id : 'en';
const label = (key,id=lang()) => messages[key]?.[langs[id].index] ?? messages[key]?.[0] ?? '';
const esc = value => String(value??'').replace(/[&<>"']/g,ch=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[ch]));
const bdi = value => `<bdi dir="ltr">${esc(value)}</bdi>`;
const text = (key,id=lang()) => messages[key]?.[langs[id].index] == null ? `<span lang="en" dir="ltr">${esc(label(key,'en'))}</span>` : esc(label(key,id));
const button = (action,key,attrs='',id=lang()) => `<button type="button" data-action="${action}" ${attrs}>${text(key,id)}</button>`;
const options = (values,selected) => values.map(([id,title])=>`<option value="${id}" ${selected===id?'selected':''}>${esc(title)}</option>`).join('');
const select = (id,key,values,selected,l=lang()) => `<label class="field">${text(key,l)}<select id="${id}">${options(values,selected)}</select></label>`;
const languageOptions = (predicate=()=>true) => Object.entries(langs).filter(([id])=>predicate(id)).map(([id,v])=>[id,v.name]);
const table = (heads,rows) => `<div class="table"><table><thead><tr>${heads.map(x=>`<th scope="col">${x}</th>`).join('')}</tr></thead><tbody>${rows.map(r=>`<tr>${r.map(c=>`<td>${c}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`;
const amount = number => bdi(new Intl.NumberFormat(state.region,{minimumFractionDigits:3,maximumFractionDigits:3}).format(number)+' JOD');
const dateSample = () => bdi(new Intl.DateTimeFormat(state.region,{dateStyle:'medium',timeZone:'UTC'}).format(new Date('2026-03-31T12:00:00Z')));
const values = (keys,id=lang()) => keys.map(k=>[k,label(k,id)]);
const navIds=['journal','accounts','commercial','inventory','reports','imports'];
const menuIds={file:['imports','migration'],view:['calc','info','learn','prefs'],go:['palette',...navIds.slice(0,5)],tools:['languages','wizard'],help:['learn','fallbackDemo']};
let modalFocus=null, lastMenu=null;
function announce(key) {
 state.status=key;
 document.querySelector('#announce').textContent=label(key);
 const status=document.querySelector('#visible-status');
 if(status)status.textContent=label(key);
}
function focusSnapshot() {
 const el=document.activeElement;
 return {id:el?.id,action:el?.dataset.action,where:el?.closest('main')?'main':el?.closest('aside')?'aside':el?.closest('.quick')?'.quick':'',start:el?.selectionStart,end:el?.selectionEnd};
}
function restore(f) {
 const node=(f.id&&document.getElementById(f.id))||(f.action&&document.querySelector(`${f.where} [data-action="${f.action}"]`));
 if(node){node.focus({preventScroll:true});if(typeof f.start==='number')node.setSelectionRange?.(f.start,f.end);}
}
function render() {
 const saved=focusSnapshot(), l=lang();
 document.documentElement.lang=l;document.documentElement.dir=langs[l].dir;
 document.querySelector('#skip').textContent=label('skip');
 const menus=Object.keys(menuIds).map(key=>`<div class="menu-anchor">${button('menu:'+key,key,`id="menu-${key}" aria-expanded="${state.menu===key}"`)}
 ${state.menu===key?`<div class="popup">${menuIds[key].map(id=>button(id,id)).join('')}</div>`:''}</div>`).join('');
 app.innerHTML=`<header class="mast"><div class="identity"><img alt="" src="hasm-mark.png"><strong>${text('product')}</strong><bdi>${text('companyName')}</bdi></div>
 <div class="row"><span class="subtle">${text('synthetic')}</span>${button('prefs','languages','id="language-shortcut"')}</div></header>
 <nav class="menu" aria-label="${label('lab')}">${menus}<div class="quick">${button('palette','palette')}${button('calc','calc')}${button('info','info')}</div></nav>
 <div class="workspace ${Object.values(state.panels).some(Boolean)?'tools-open':''}">
 <nav class="side" aria-label="${label('navigation')}">${[...navIds,'languages','wizard'].map(id=>button(id,id,`id="nav-${id}" ${state.page===id?'aria-current="page"':''}`)).join('')}</nav>
 <main id="content" tabindex="-1">${workspaceTabs()}<div class="page-head"><h1>${text(state.page)}</h1>${['journal','accounts','commercial','inventory'].includes(state.page)?`<span class="chip">${text('year')} ${bdi('2026')}</span>`:''}</div>${content()}</main>
 <aside aria-label="${label('panels')}" ${Object.values(state.panels).some(Boolean)?'':'hidden'}>${tools()}</aside></div>
 <footer><span>${text('year')} ${bdi('2026')} · ${bdi('JOD')}</span><span id="visible-status">${state.status?text(state.status):''}</span></footer>`;
 if(!dialog.open)restore(saved);
}
function workspaceTabs() {
 const opened=['journal','accounts','reports'];
 if(!opened.includes(state.page))return '';
 return `<div role="tablist" class="tabs" aria-label="${label('workspace')}">${opened.map(p=>button(p,p,`id="work-${p}" role="tab" aria-selected="${p===state.page}" aria-controls="work-panel" tabindex="${p===state.page?0:-1}"`)).join('')}</div>`;
}
function wrapped(html){return ['journal','accounts','reports'].includes(state.page)?`<section role="tabpanel" id="work-panel" aria-labelledby="work-${state.page}">${html}</section>`:html;}
function finishForm(tab) {
 return `<div role="tablist" class="tabs form" aria-label="${label('entry')}">${['general','lines','history'].map(k=>button('form:'+k,k,`id="form-${k}" role="tab" aria-selected="${state.form===k}" aria-controls="form-panel" tabindex="${state.form===k?0:-1}"`)).join('')}</div>
 <section role="tabpanel" id="form-panel" aria-labelledby="form-${state.form}">${tab}</section>`;
}
function content() {
 const columns = keys => keys.map(k=>text(k));
 const journalRows=[[bdi('1100'),text('cash'),amount(1250.125),amount(0)],[bdi('4100'),text('revenue'),amount(0),amount(1250.125)]];
 if(state.page==='journal')return wrapped(`<div class="card"><div class="row"><span class="chip">${text('draft')}</span>${bdi('JV-1048')}${button('check','check','class="primary"')}</div>
 ${select('status-filter','filter',values(['any','draft','posted']),state.filter)}
 ${finishForm(state.form==='lines'?table(columns(['code','account','debit','credit']),journalRows):state.form==='history'?`<p>${text('draft')} · ${dateSample()}</p>`:
 `<div class="fields"><label class="field">${text('memo')}<input id="memo" value="${esc(state.memo)}" ${state.checked&&!state.memo.trim()?'aria-invalid="true" aria-describedby="memo-error"':''}></label><label class="field">${text('reference')}<input id="ref" dir="ltr" value="JV-1048" readonly></label></div>`)}
 ${state.checked&&!state.memo.trim()?`<p id="memo-error" class="error">${text('missingMemo')}</p>`:''}
 ${table(columns(['code','account','debit','credit']),journalRows)}</div>`);
 if(state.page==='accounts')return wrapped(`<div class="card">${table(columns(['code','name','status']),[[bdi('0110'),text('cash'),text('posted')],[bdi('4100'),text('revenue'),text('posted')]])}</div>`);
 if(state.page==='commercial')return `<div class="card">${table(columns(['reference','invoice','date','amount']),[[bdi('SI-014'),text('office'),dateSample(),amount(1250.125)]])}</div>`;
 if(state.page==='inventory')return `<div class="card">${table(columns(['item','warehouse','quantity','unit']),[[text('stock'),bdi('WH-01'),bdi(new Intl.NumberFormat(state.region).format(1500)),text('pieces')]])}</div>`;
 if(state.page==='reports'){
   const reportLang=live(state.output||state.company);
   return wrapped(`<div class="card">${select('report-lang','output',[['',label('inherit')],...languageOptions(id=>langs[id].version||id===state.output)],state.output)}
   <p>${text('outputTemplate')} · <bdi>trial-balance / v1</bdi></p>
   ${state.output&&reportLang!==state.output?`<p class="notice">${text('requested')} · <bdi>${langs[state.output].name}</bdi> · ${text('resolved')} · <bdi>${langs[reportLang].name}</bdi></p>`:''}
   <div class="report" lang="${reportLang}" dir="${langs[reportLang].dir}"><h2>${text('trial',reportLang)}</h2>${table(['account','debit','credit'].map(k=>text(k,reportLang)),journalRows.map((r,i)=>[text(i?'revenue':'cash',reportLang),...r.slice(2)]))}</div>
   <p class="subtle">${text('issued')} · <bdi>TB-012 / ar / v1</bdi></p></div>`);
 }
 if(['imports','migration'].includes(state.page))return importPage();
 if(state.page==='wizard')return installer();
 return languagesPage();
}
function tools(){
 return (state.panels.info?`<section class="card"><h2>${text('info')}</h2><p>${text('infoHelp')}</p><p>${text('exact')} ${bdi('1250.125 JOD')}</p></section>`:'')+
 (state.panels.learn?`<section class="card"><h2>${text('learn')}</h2><p>${text('focusHelp')}</p></section>`:'')+
 (state.panels.calc?`<section class="card"><h2>${text('calc')}</h2><output id="calc-value" dir="ltr">${esc(state.calculator)}</output><div class="keys" dir="ltr">${['7','8','9','C','4','5','6','+','1','2','3','=','0','.'].map(k=>`<button data-action="key:${k}">${k}</button>`).join('')}</div></section>`:'');
}
function installer(){
 const l=state.installer;
 return `<section class="card" lang="${l}" dir="${langs[l].dir}">
 <div class="fields">${select('platform','platform',values(['standalone','winServer','linuxServer'],l),state.platform,l)}
 ${select('installer-lang','installerLanguage',languageOptions(),l,l)}</div>
 <h2>${text('enabledLanguages',l)}</h2><p>${text('offline',l)}</p>
 <p class="subtle">${text('sizing',l)}</p>
 <div class="choices">${Object.entries(langs).map(([id,v])=>`<label><input id="enabled-${id}" type="checkbox" ${state.selected[id]?'checked':''} ${id!=='de'?'disabled':''}> <bdi lang="${id}">${v.name}</bdi> · ${text(id==='en'?'required':id==='ar'?'maintained':'optional',l)} <span class="subtle">${packSizes[id].map(n=>n.toLocaleString('en')).join(' / ')} B</span></label>`).join('')}</div>
 ${select('install-default','initialDefault',languageOptions(id=>state.selected[id]),state.initial,l)}
 ${button('apply-install','next','class="primary"',l)}</section>`;
}
function languagesPage(){
 const titles=['languages','status','version','coverage'].map(k=>text(k));
 const rows=Object.entries(langs).map(([id,v])=>[
 `<bdi lang="${id}">${v.name}</bdi> <span class="subtle">${id.toUpperCase()}</span>`,text(v.version?'installed':'available'),(v.version?bdi('1.'+(v.version-1)):'—')+`<br><span class="subtle">${text('compatible')}</span>`,
 bdi(Math.round(Object.values(messages).filter(m=>m[v.index]!=null).length/Object.keys(messages).length*100)+'%'),
 `<div class="row">${button('pack:'+id,v.version?'update':'install',`id="pack-${id}"`)}${v.version?button('remove:'+id,'remove',`id="remove-${id}"`):''}</div>`
 ]);
 return `<div class="card language-list">${table([...titles,text('settings')],rows)}<p class="subtle">${text('simFile')}</p></div>`;
}
function importPage(){
 const stage=state.importStep;
 return `<div class="card"><p>${text('sourceFormat')} · ${text('generic')}</p>
 <div class="row">${['mapping','validation','reconciliation'].map(k=>button('stage:'+k,k,`id="stage-${k}" aria-pressed="${stage===k}"`)).join('')}</div>
 ${stage==='mapping'?table([text('sourceColumn'),text('targetField')],[[bdi('ACCOUNT_CODE'),select('mapping-field','targetField',values(['noMapping','account']),state.mapping)]])
 :stage==='validation'?`<p class="${state.mapping==='noMapping'?'error':'notice'}">${text(state.mapping==='noMapping'?'missingField':'valid')}</p>`
 :`<p class="error">${text('discrepancy')}</p>${table([text('account'),text('amount')],[[bdi('0110'),amount(-50)]])}`}
 ${state.fallback&&stage==='mapping'?`<p class="notice">${text('fallbackLabel')} · ${text('fallbackTerm')}</p>`:''}</div>`;
}
function show(key,html) {
 if(!dialog.open)modalFocus=focusSnapshot();
 dialog.innerHTML=`<header><h2 id="modal-heading" tabindex="-1">${text(key)}</h2>${button('close','close')}</header><div class="modal-body">${html}</div>`;
 if(!dialog.open)dialog.showModal();
 dialog.querySelector('h2').focus();
}
function prefs(){
 const active=id=>!!langs[id].version;
 show('prefs',`<div class="fields">
 ${select('ui-lang','language',[['',label('inherit')],...languageOptions(active)],state.user)}
 ${select('company-lang','company',languageOptions(active),state.company)}
 ${select('region','regional',[['de-AT','Deutsch (Österreich)'],['de-DE','Deutsch (Deutschland)'],['en-GB','English (United Kingdom)'],['ar-JO','العربية (الأردن)']],state.region)}
 </div><p>${text('dateSample')} · ${dateSample()}</p><p>${text('formatSample')} · ${amount(1250.125)}</p><p>${text('jurisdiction')} · ${text('jurisdictionValue')}</p>
 <p>${text('requested')} · <bdi>${langs[state.user||state.company].name}</bdi> · ${text('resolved')} · <bdi>${langs[lang()].name}</bdi></p>`);
}
function packageDialog(id) {
 state.package=id;
 show(langs[id].version?'update':'install',`<p><bdi lang="${id}">${langs[id].name}</bdi></p>
 ${select('source','source',values(['packed','local','approved']),state.source)}
 ${state.source==='local'?`<label class="field">${text('local')}<input type="file" id="local-pack" accept=".zip,.hasmlang"></label><p class="subtle">${text('simFile')}</p>`:''}
 ${select('transfer','fixture',values(['signed','tampered','mismatch','interrupted']),state.transfer)}
 ${state.packError?`<p role="alert" class="error">${text(state.packError)}</p>`:''}
 ${button('verify','verify','class="primary"')}`);
}
const norm=value=>value.toLowerCase().normalize('NFKD').replace(/[\p{M}ـ]/gu,'');
function palette() {
 show('palette',`<label class="field">${text('search')}<input id="query" type="search" autocomplete="off"></label><div id="results"></div>`);
 const field=document.querySelector('#query');
 const update=()=>{
   const q=norm(field.value).trim();
   const ids=[...new Set(Object.values(menuIds).flat())].filter(k=>k!=='palette'&&messages[k].some(s=>s&&norm(s).includes(q)));
   document.querySelector('#results').innerHTML=ids.length?ids.map(k=>button(k,k)).join(' '):`<p>${text('noMatch')}</p>`;
 };
 field.addEventListener('input',update);update();field.focus();
}
dialog.addEventListener('close',()=>restore(modalFocus??{}));
document.addEventListener('input',e=>{if(e.target.id==='memo')state.memo=e.target.value;});
document.addEventListener('change',e=>{
 const {id,value,checked}=e.target;
 const fields={'ui-lang':'user','company-lang':'company','report-lang':'output','region':'region','platform':'platform','installer-lang':'installer','install-default':'initial','status-filter':'filter','mapping-field':'mapping','source':'source','transfer':'transfer'};
 if(id.startsWith('enabled-')){state.selected[id.slice(8)]=checked;if(!state.selected[state.initial])state.initial='en';render();return;}
 if(!fields[id])return;
 state[fields[id]]=value;
 if(['source','transfer'].includes(id)){state.packError=null;packageDialog(state.package);document.getElementById(id)?.focus();return;}
 const fromPrefs=['ui-lang','company-lang','region'].includes(id);
 render();
 if(fromPrefs){prefs();document.getElementById(id)?.focus();}
});
function navigate(to){state.page=to;render();document.querySelector('#content').focus();}
document.addEventListener('click',e=>{
 const b=e.target.closest('button[data-action]');
 if(!b){if(state.menu&&!e.target.closest('.menu')){state.menu=null;render();}return;}
 const [a,arg]=b.dataset.action.split(':');
 if(a==='menu'){
   state.menu=state.menu===arg?null:arg;lastMenu=arg;render();
   (state.menu?document.querySelector('.popup button'):document.getElementById('menu-'+arg))?.focus();
   return;
 }
 if(state.menu){state.menu=null;render();document.getElementById('menu-'+lastMenu)?.focus();}
 if(a==='close'){dialog.close();return;}
 if(a==='prefs'){prefs();return;}
 if(a==='palette'){palette();return;}
 if(a==='pack'){state.packError=null;state.source='packed';state.transfer='signed';packageDialog(arg);return;}
 if(a==='verify'){
   state.packError={tampered:'badDigest',mismatch:'badVersion',interrupted:'badTransfer'}[state.transfer];
   if(state.packError){packageDialog(state.package);return;}
   langs[state.package].version++;dialog.close();render();announce('verified');return;
 }
 if(a==='remove'){
   if(arg==='en'||arg==='ar'){show('remove',`<p class="error">${text(arg==='en'?'blockedFallback':'blockedCore')}</p>`);return;}
   if(arg===state.user||arg===state.company||arg===state.output||arg===lang()||arg===state.initial){show('remove',`<p class="error">${text('blockedUse')}</p>`);return;}
   show('remove',`<p>${text('removal')}</p>${button('confirm-remove:'+arg,'confirm','class="primary"')}`);return;
 }
 if(a==='confirm-remove'){langs[arg].version=0;dialog.close();render();announce('removed');return;}
 if(['info','learn','calc'].includes(a)){if(dialog.open)dialog.close();state.panels[a]=!state.panels[a];render();return;}
 if(a==='form'){state.form=arg;render();document.getElementById('form-'+arg)?.focus();return;}
 if(a==='stage'){state.importStep=arg;render();return;}
 if(a==='fallbackDemo'){if(dialog.open)dialog.close();state.fallback=true;state.importStep='mapping';navigate('imports');return;}
 if(a==='check'){state.checked=true;render();if(state.memo.trim())announce('valid');else document.querySelector('#memo')?.focus();return;}
 if(a==='apply-install'){
    for(const id of Object.keys(langs)){if(state.selected[id])langs[id].version ||= 1;}
    render();announce('configured');return;
 }
 if(a==='key'){
   if(arg==='C')state.calculator='0';
   else if(arg==='='){
     const parts=/^([0-9.]+)\+([0-9.]+)$/.exec(state.calculator);
     if(parts)state.calculator=String(Number(parts[1])+Number(parts[2]));
   } else if(state.calculator.length<20)state.calculator=(state.calculator==='0'&&/^\d$/.test(arg)?'':state.calculator)+arg;
   document.querySelector('#calc-value').textContent=state.calculator;return;
 }
 if([...navIds,'wizard','languages','migration'].includes(a)){if(dialog.open)dialog.close();navigate(a);}
});
document.addEventListener('keydown',e=>{
 if(e.key==='Escape'&&state.menu&&!dialog.open){state.menu=null;render();document.getElementById('menu-'+lastMenu)?.focus();return;}
 if(e.ctrlKey&&e.altKey&&e.code==='KeyK'&&!e.isComposing&&!e.getModifierState('AltGraph')&&!e.target.matches('input,select,textarea')&&!dialog.open){e.preventDefault();palette();return;}
 if(dialog.open&&dialog.querySelector('#query')&&['ArrowUp','ArrowDown'].includes(e.key)){
    e.preventDefault();const p=[dialog.querySelector('#query'),...dialog.querySelectorAll('#results button')],i=p.indexOf(e.target);
    p[(i+(e.key==='ArrowDown'?1:p.length-1))%p.length].focus();return;
 }
 if(e.target.matches('[role=tab]')&&['ArrowLeft','ArrowRight','Home','End'].includes(e.key)){
   e.preventDefault();const tabs=[...e.target.parentElement.querySelectorAll('[role=tab]')], index=tabs.indexOf(e.target);
   const delta=(e.key==='ArrowRight')===(langs[lang()].dir==='ltr')?1:-1;
   const next=e.key==='Home'?0:e.key==='End'?tabs.length-1:(index+delta+tabs.length)%tabs.length;
   const id=tabs[next].id;tabs[next].click();document.getElementById(id)?.focus();return;
 }
 if(e.target.closest('.popup')&&['ArrowDown','ArrowUp','Home','End'].includes(e.key)){
   e.preventDefault();const list=[...e.target.closest('.popup').querySelectorAll('button')],i=list.indexOf(e.target);
   list[e.key==='Home'?0:e.key==='End'?list.length-1:(i+(e.key==='ArrowDown'?1:list.length-1))%list.length]?.focus();
 }
});
render();
