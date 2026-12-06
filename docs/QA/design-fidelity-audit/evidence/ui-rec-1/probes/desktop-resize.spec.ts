import {test,expect} from '@playwright/test';
import {writeFileSync,mkdirSync} from 'node:fs';
import {enter,setState,tr} from '../repo/src/frontend/e2e-geometry/harness';
import {MockApi,PASSWORD} from '../repo/src/frontend/e2e/mockApi';

const sizes=[[2560,1440],[1920,1080],[1600,900],[1366,768],[1280,720],[1024,768],[960,600],[800,500],[2560,1440]];
const out='../desktop-resize';mkdirSync(out,{recursive:true});
for(const locale of ['ar','en'] as const){
 test(`unsaved editor resize ${locale}`,async({page})=>{
  await page.setViewportSize({width:2560,height:1440});
  await enter(page,locale,'journal');
  const t=tr(locale);
  const draft=page.getByLabel(t('jrn.description'),{exact:true}).first();
  const notes='Resize fixture · FX-007';
  await draft.fill(notes);
  await page.getByLabel(t('jrn.debit'),{exact:true}).first().fill('125.5');
  await draft.focus();
  await draft.evaluate(el=>{(el as HTMLInputElement).setSelectionRange(2,8);});
  const requests:string[]=[];
  page.on('request',req=>{if(/\/company\/journal/.test(req.url())&&['POST','PUT','PATCH','DELETE'].includes(req.method()))requests.push(req.method());});
  const states=[];
  for(const state of ['none','calc','combined'] as const){
   await setState(page,state);
   await draft.focus();await draft.evaluate(el=>{(el as HTMLInputElement).setSelectionRange(2,8);});
   for(const [width,height] of sizes){
    await page.setViewportSize({width,height});
    await page.waitForTimeout(100);
    await expect(draft).toHaveValue(notes);
    const evidence=await page.evaluate(()=>{
     const wrap=document.querySelector<HTMLElement>('.jrn-grid-wrap')!;
     const wr=wrap.getBoundingClientRect();
     const windowWidth=innerWidth,windowHeight=innerHeight;
     const original=wrap.scrollLeft;
     wrap.scrollLeft=0;const start=wrap.scrollLeft;
     wrap.scrollLeft=document.dir==='rtl'?-1e5:1e5;const end=wrap.scrollLeft;
     wrap.scrollLeft=original;
     const content=document.querySelector<HTMLElement>('#content')!;
     const field=document.activeElement as HTMLInputElement|null;
     const calc=document.querySelector('[data-testid=calculator]')?.getBoundingClientRect();
     const actions=document.querySelector('.jrn-actions')?.getBoundingClientRect();
     return {windowWidth,windowHeight,dir:document.documentElement.dir,nav:document.querySelector('.app-shell')?.getAttribute('data-nav-mode'),
      main:Math.round(content.getBoundingClientRect().width),wrapClient:wrap.clientWidth,wrapScroll:wrap.scrollWidth,scrollStart:start,scrollEnd:end,railBottom:Math.round(wr.bottom),documentScrollWidth:document.documentElement.scrollWidth,
      verticalDocument:document.documentElement.scrollHeight>innerHeight,focus:field?.getAttribute('id'),selection:[field?.selectionStart,field?.selectionEnd],
      calc:calc?{top:Math.round(calc.top),bottom:Math.round(calc.bottom)}:null,actions:actions?{top:Math.round(actions.top),bottom:Math.round(actions.bottom)}:null};
    });
    states.push({state,width,height,...evidence});
    if([2560,1600,1024,960,800].includes(width))await page.screenshot({path:`${out}/journal-${locale}-${state}-${width}x${height}.png`});
   }
  }
  expect(requests).toEqual([]);
  writeFileSync(`${out}/journal-${locale}.json`,JSON.stringify(states,null,2));
 });
 test(`many populated rows resize ${locale}`,async({page})=>{
  const api=new MockApi('web');api.seedManyAccounts(60);
  await page.setViewportSize({width:2560,height:1440});
  await api.install(page);await page.goto('/');
  const t=tr(locale);
  if(locale==='en')await page.locator('.auth-lang button').click();
  await page.getByLabel(t('login.user')).fill('amal');await page.getByLabel(t('login.password')).fill(PASSWORD);
  await page.getByRole('button',{name:t('login.submit')}).click();
  await page.getByRole('button',{name:locale==='ar'?'شركة الأمل':'Amal Co'}).click();
  await page.evaluate(()=>location.hash='/company/accounts');await expect(page.getByText('7059').first()).toBeVisible();
  await setState(page,'calc');await setState(page,'combined');
  const metrics=[];
  for(const [width,height] of sizes){
   await page.setViewportSize({width,height});await page.waitForTimeout(100);
   const payload=await page.locator('#content').evaluate(content=>{
    const measured=[...content.querySelectorAll<HTMLElement>('.table-wrap,.dt-wrap')].map(e=>{
     const b=e.getBoundingClientRect();
     const initial=e.scrollLeft;const dir=getComputedStyle(e).direction;
     e.scrollLeft=0;const start=e.scrollLeft;e.scrollLeft=dir==='rtl'?-1e6:1e6;const end=e.scrollLeft;e.scrollLeft=initial;
     return {width:e.clientWidth,scrollWidth:e.scrollWidth,height:e.clientHeight,scrollHeight:e.scrollHeight,railBottom:Math.round(b.bottom),start,end,focusable:e.tabIndex>=0};
    });
    return {measurements:measured,rows:content.querySelectorAll('tbody tr').length,globalH:document.documentElement.scrollWidth,globalV:document.documentElement.scrollHeight};
   });
   metrics.push({width,height,...payload});
   if([2560,1366,960,800].includes(width))await page.screenshot({path:`${out}/accounts-combined-${locale}-${width}x${height}.png`});
  }
  writeFileSync(`${out}/accounts-combined-${locale}.json`,JSON.stringify(metrics,null,2));
 });
}
