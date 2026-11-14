// Browser smoke check; no game process or player data access.
const fs=require('node:fs'),path=require('node:path');
const {pathToFileURL}=require('node:url');
const {chromium}=require('C:/Users/lz/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
(async()=>{
 const root=path.resolve(__dirname,'../..'),out=path.join(root,'.workbuddy/shots');
 const scrollVariant=process.argv.includes('--scroll'),name=scrollVariant?'country-history-scroll':'country-history';
 let html=fs.readFileSync(path.join(__dirname,name+'.html'),'utf8');
 for(const [name,mime] of [['backdrop.jpg','image/jpeg'],['windowBig.png','image/png']])html=html.replaceAll('assets/'+name,'data:'+mime+';base64,'+fs.readFileSync(path.join(__dirname,'assets',name)).toString('base64'));
 const standalone=path.join(__dirname,name+'-standalone.html');fs.writeFileSync(standalone,html);
 const browser=await chromium.launch({headless:true,channel:'msedge'});
 const results=[],errors=[];let checks=0;
 const check=(ok,label)=>{if(!ok)throw Error(label);checks++};
 try{
  for(const [width,height] of [[1280,900],[720,1280],[390,844],[320,568]]){
   const page=await browser.newPage({viewport:{width,height}});
   page.on('pageerror',e=>errors.push(e.message));page.on('console',m=>{if(m.type()==='error')errors.push(m.text())});
   page.on('requestfailed',r=>errors.push(r.url()+' '+r.failure()?.errorText));
   await page.goto(pathToFileURL(standalone).href);await page.evaluate(()=>document.fonts.ready);
   const layout=await page.evaluate(()=>{const s=document.getElementById('scroll'),a=document.getElementById('article');return {pageOverflow:document.documentElement.scrollWidth>innerWidth,readerOverflow:s.scrollWidth>s.clientWidth,readerHeight:s.clientHeight,sections:a.querySelectorAll('.chapter').length,fonts:{song:document.fonts.check('18px SimSun'),kai:document.fonts.check('26px "LXGW WenKai"')}}});
   check(!layout.pageOverflow&&!layout.readerOverflow,'overflow at '+width);check(layout.sections===6,'six sections');check(layout.readerHeight>120,'reader height');
   if(scrollVariant){
    const shape=await page.evaluate(()=>{const stage=document.querySelector('.stage'),p=getComputedStyle(stage,'::before'),rollers=[...document.querySelectorAll('.roller')].map(e=>e.getBoundingClientRect());return {allInside:rollers.every(b=>b.left>=4&&b.right<=innerWidth-4&&b.top>=5&&b.bottom<=innerHeight-5),protrusion:parseFloat(p.left)-parseFloat(getComputedStyle(document.querySelector('.roller')).left),unobstructed:document.querySelector('.topline').getBoundingClientRect().top>rollers[0].bottom&&document.querySelector('.footer').getBoundingClientRect().bottom<rollers[1].top}});
    check(shape.allInside,'rollers and end caps fit viewport');check(shape.protrusion>=9,'rollers extend beyond page');check(shape.unobstructed,'rollers do not overlap controls');layout.scrollShape=shape;
   }
   await page.screenshot({path:path.join(out,name+'-'+width+'x'+height+'-overview.png')});
   if(width>760)await page.locator('[data-chapter="timeline"]').click();else await page.selectOption('#jump','timeline');
   await page.waitForFunction(()=>document.getElementById('position').textContent.startsWith('纪年'));
   check(await page.locator('#position').textContent()==='纪年 · 4 / 6','timeline navigation');
   const alignment=await page.evaluate(()=>Math.abs(document.getElementById('timeline').getBoundingClientRect().top-document.getElementById('scroll').getBoundingClientRect().top));check(alignment<4,'chapter top alignment');
   await page.screenshot({path:path.join(out,name+'-'+width+'x'+height+'-timeline.png')});
   await page.locator('#scroll').focus();const before=await page.locator('#scroll').evaluate(e=>e.scrollTop);await page.keyboard.press('PageDown');await page.waitForFunction(y=>document.getElementById('scroll').scrollTop>y,before);checks++;await page.waitForTimeout(350);
   await page.locator('#to-top').click();check(await page.locator('#scroll').evaluate(e=>e.scrollTop)===0,'return top');
   await page.selectOption('#polity','liang');check(await page.locator('#title').textContent()==='梁国史','polity title');check((await page.locator('#timeline').textContent()).includes('第 96—184 年'),'polity timeline');check(await page.locator('.name-row').count()===3,'whole-country names');
   await page.selectOption('#polity','missing');check(await page.locator('#export').isDisabled(),'empty export disabled');check(await page.locator('#title').textContent()==='国史未载','empty state');
   await page.selectOption('#polity','song');await page.locator('#chronicle').click();check(await page.locator('#dialog').isVisible(),'preview dialog');await page.keyboard.press('Tab');check(await page.locator('#dialog-close').evaluate(e=>e===document.activeElement),'modal focus');await page.keyboard.press('Escape');check(await page.locator('#dialog').isHidden(),'escape closes dialog');check(await page.locator('#chronicle').evaluate(e=>e===document.activeElement),'restore focus');
   await page.locator('#export').click();check((await page.locator('#dialog-text').textContent()).includes('不读取存档'),'export mock explicit');await page.keyboard.press('Escape');
   await page.locator('#review-toggle').click();await page.locator('#notes').click();check(await page.locator('body').evaluate(e=>e.classList.contains('notes')),'notes toggle');
   await page.locator('#font-size').fill('22');await page.locator('#line-height').fill('2');check(await page.locator('#article').evaluate(e=>getComputedStyle(e).fontSize)==='22px','font-size tweak');
   check(await page.locator('#scroll').evaluate(e=>e.scrollWidth<=e.clientWidth),'large type no horizontal overflow');await page.keyboard.press('Escape');check(await page.locator('#review').isHidden(),'escape settings');
   results.push({width,height,...layout});await page.close();
  }
  check(errors.length===0,'browser console/resources clean: '+errors.join(';'));
  const report={checkedAt:new Date().toISOString(),checks,failures:0,errors,viewports:results,scope:'Standalone HTML only. Fictional fixtures; no Unity, real save, export-to-disk or manual-touch proof.'};
  fs.writeFileSync(path.join(out,name+'-browser-checks.json'),JSON.stringify(report,null,2));console.log(JSON.stringify(report,null,2));
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
