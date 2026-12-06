import {test,expect} from '@playwright/test';
import {writeFileSync,mkdirSync} from 'node:fs';
import {enter,measure,setState,LOCALES,WORKSPACE_VIEWPORTS,SCREENS,STATES,type Screen} from '../repo/src/frontend/e2e-geometry/harness';
for(const locale of LOCALES)for(const vp of WORKSPACE_VIEWPORTS)test(`geometry ${locale} ${vp.name}`,async({page})=>{
 await page.setViewportSize(vp);
 const folder=`../geometry-results/${locale}-${vp.name}`;mkdirSync(folder,{recursive:true});
 const results=[];
 for(const screen of Object.keys(SCREENS) as Screen[]){
  await page.context().clearCookies();
  await page.goto('about:blank');
  await enter(page,locale,screen);
  for(const state of STATES){
   await setState(page,state);
   const metrics=await measure(page);
   const editor=await page.evaluate(()=>{
    const box=(s:string)=>{const b=document.querySelector(s)?.getBoundingClientRect();return b?{w:Math.round(b.width),h:Math.round(b.height),y:Math.round(b.top)}:null;};
    return {header:box('.jrn-card-header'),date:box('[data-field-size=s] input[type=date]'),description:box('.jrn-head-fields [data-field-size=fluid] input'),lines:box('.jrn-grid'),wrap:box('.jrn-grid-wrap')};
   });
   await page.screenshot({path:`${folder}/${screen}-${state}.png`,animations:'disabled'});
   results.push({screen,state,...metrics,...editor});
  }
  // Start the next fixture in a new browser session so older routes, credentials and tool prefs cannot persist.
  await page.evaluate(()=>localStorage.clear());
  await page.unrouteAll({behavior:'wait'});
 }
 expect(results).toHaveLength(12);writeFileSync(`${folder}/metrics.json`,JSON.stringify(results,null,2));
});
