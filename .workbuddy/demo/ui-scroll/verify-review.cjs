// Verify the actual portable deliverable, real UI contexts, and canvas space.
const fs=require('node:fs'),path=require('node:path'),{pathToFileURL}=require('node:url');
const {chromium}=require('C:/Users/lz/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
(async()=>{
 const browser=await chromium.launch({headless:true,channel:'msedge'}),errors=[],results=[];let checks=0;
 const check=(ok,label)=>{if(!ok)throw Error(label);checks++};
 try{
  for(const [width,height] of [[1280,900],[720,1280],[390,844],[320,568]]){
   const page=await browser.newPage({viewport:{width,height}});
   page.on('pageerror',e=>errors.push(e.message));page.on('console',m=>{if(m.type()==='error')errors.push(m.text())});page.on('requestfailed',r=>errors.push(r.url()));
   await page.goto(pathToFileURL(path.join(__dirname,'../all-ui-native-standalone.html')).href);
   for(const name of ['overview','country-history','chronicle','country-index','history-tables','kingdom-succession','lineage','clan-tree','kinship']){
    await page.selectOption('#page',name);const f=page.frameLocator('#preview');await f.locator('h1').waitFor({state:'attached'});
    const canvas=['lineage','clan-tree','kinship'].includes(name);if(canvas)await f.locator('.graph-node').first().waitFor();
    const layout=await f.locator('body').evaluate(()=>{
     const b=document.querySelector('.folio-body,.scroll'),frame=document.querySelector('.folio,.stage'),v=document.querySelector('#viewport');
     return {noOverflow:document.documentElement.scrollWidth<=innerWidth&&b.scrollWidth<=b.clientWidth,readerHeight:b.clientHeight,embeddedFrame:getComputedStyle(frame,'::before').borderImageSource.startsWith('url("data:image/png'),localScripts:!document.querySelector('script[src],link[rel=stylesheet]'),viewportHeight:v?.clientHeight,canvasRatio:v?v.clientHeight/innerHeight:null,frameBorder:parseFloat(getComputedStyle(frame,'::before').borderLeftWidth),focusVisible:(()=>{const e=document.querySelector('.graph-node.selected');if(!e)return true;const r=e.getBoundingClientRect(),rect=v.getBoundingClientRect(),p=b.getBoundingClientRect();return r.top>=Math.max(rect.top,p.top)&&r.bottom<=Math.min(rect.bottom,p.bottom)&&r.left>=rect.left&&r.right<=rect.right})()};
    });
    check(layout.noOverflow,name+' '+width+' outer overflow');check(layout.embeddedFrame&&layout.localScripts,name+' '+width+' embedded assets');check(layout.readerHeight>=85,name+' '+width+' reader area');check(layout.focusVisible,name+' '+width+' complete focused card');
    if(canvas){check(layout.frameBorder<=10,name+' thin canvas frame');check(layout.canvasRatio>=(width<=400?.6:.73),name+' '+width+' canvas space '+layout.canvasRatio);check(await f.locator('.canvas-info').evaluate(e=>!e.open),'explanation drawer closed');}
    if(name==='history-tables'){check(await f.locator('body').getAttribute('data-context')==='clan','clan owns history');check(await f.locator('[role=tab]').count()===0,'no invented combined tabs');check(await f.locator('.context-tabs a').count()===3,'actual clan navigation');check(await f.locator('[data-record]').count()===6,'clan records');}
    if(name==='kingdom-succession'){check(await f.locator('body').getAttribute('data-context')==='kingdom','kingdom owns succession');check(await f.locator('.context-tabs,[role=tab]').count()===0,'no clan tabs in kingdom');await f.locator('#table-scope').selectOption('all');check(await f.locator('[data-record]').count()===6,'kingdom all scope');}
    if(width===1280&&['chronicle','history-tables','kingdom-succession','lineage'].includes(name))await page.screenshot({path:path.resolve(__dirname,'../../shots/ui-native-review-'+name+'-1280x900.png')});
    results.push({name,width,height,...layout});
   }
   await page.selectOption('#page','overview');let f=page.frameLocator('#preview');await f.locator('a[href="history-tables.html"]').click();await f.locator('body[data-context=clan]').waitFor();check(await page.locator('#page').inputValue()==='history-tables','gallery clan route');await f.locator('.back').click();await f.locator('a[href="kingdom-succession.html"]').click();await f.locator('body[data-context=kingdom]').waitFor();check(await page.locator('#page').inputValue()==='kingdom-succession','gallery kingdom route');await f.locator('a[href="chronicle.html"]').first().click();await f.locator('#scope-select').waitFor();await f.locator('a[href="kingdom-succession.html"]').click();await f.locator('body[data-context=kingdom]').waitFor();checks++;
   await page.selectOption('#page','lineage');f=page.frameLocator('#preview');await f.locator('.graph-node').first().waitFor();
   await f.locator('.canvas-info > summary').click();await f.locator('#detail').click();check(await f.locator('#detail-dialog').isVisible(),'drawer detail');await f.locator('#detail-close').click();await f.locator('.canvas-info > summary').click();
   if(width<=390){await f.locator('.compact-canvas-options > summary').click();await f.locator('#person-search').fill('101');await f.locator('#search-form button').click();check(await f.locator('#focus-name').textContent()==='陈守玄','compact search');await f.locator('#person-search').press('Escape');check(!await f.locator('.compact-canvas-options').evaluate(e=>e.open),'compact Escape');}
   await page.close();
  }
  check(errors.length===0,'portable errors '+errors.join(';'));const report={checkedAt:new Date().toISOString(),checks,failures:0,errors,results,scope:'Final portable HTML only. Clan and kingdom contexts stay separate; canvas area checked; fictional data; no Unity proof.'};fs.writeFileSync(path.resolve(__dirname,'../../shots/ui-native-portable-checks.json'),JSON.stringify(report,null,2));console.log(JSON.stringify({checkedAt:report.checkedAt,checks,failures:0,errors,combinations:results.length,canvas:results.filter(r=>r.name==='lineage').map(r=>({width:r.width,height:r.height,viewportHeight:r.viewportHeight,ratio:r.canvasRatio}))}));
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
