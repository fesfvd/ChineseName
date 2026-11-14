const {chromium}=require('C:/Users/lz/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
const {pathToFileURL}=require('node:url');
const path=require('node:path'),fs=require('node:fs');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 const failures=[],results=[];
 try{
 for(const size of [{width:1440,height:1000},{width:420,height:900}]){
  for(const file of ['lineage.html','clan-tree.html','kinship.html']){
   const page=await browser.newPage({viewport:size});const errors=[];page.on('pageerror',e=>errors.push(e.message));
   await page.goto(pathToFileURL(path.join(__dirname,file)).href);await page.waitForSelector('.graph-node');
   const initial=await page.evaluate(()=>({nodes:document.querySelectorAll('.graph-node').length,unique:new Set([...document.querySelectorAll('.graph-node')].map(n=>n.dataset.node)).size,bodyWidth:document.documentElement.scrollWidth,windowWidth:innerWidth,focus:document.querySelector('#focus-name').textContent,zoom:document.querySelector('#zoom-label').textContent,viewportWidth:document.querySelector('#viewport').clientWidth,canvasInside:document.querySelector('.folio-body').contains(document.querySelector('#viewport'))}));
   if(initial.nodes!==initial.unique)failures.push(file+': duplicate nodes');if(initial.bodyWidth>size.width)failures.push(file+': horizontal body overflow '+initial.bodyWidth);
   await page.locator('#zoom-in').click();if(await page.locator('#zoom-label').textContent()==='100%')failures.push(file+': zoom failed');
   await page.locator('#reset-view').click();await page.locator('#viewport').focus();
   const before=await page.locator('#scene').evaluate(e=>e.style.transform);await page.keyboard.press('ArrowRight');const after=await page.locator('#scene').evaluate(e=>e.style.transform);if(before===after)failures.push(file+': keyboard pan failed');
   await page.locator('#reset-view').click();const canvasRect=await page.locator('#viewport').boundingBox();const dragBefore=await page.locator('#scene').evaluate(e=>e.style.transform);await page.mouse.move(canvasRect.x+8,canvasRect.y+8);await page.mouse.down();await page.mouse.move(canvasRect.x+48,canvasRect.y+28,{steps:4});await page.mouse.up();if(dragBefore===await page.locator('#scene').evaluate(e=>e.style.transform))failures.push(file+': pointer pan failed');await page.locator('#reset-view').click();await page.locator('.graph-node.selected').dblclick();if(!await page.locator('#detail-dialog').evaluate(e=>e.open))failures.push(file+': double click failed');await page.locator('#detail-close').click();await page.locator('.graph-node.selected').focus();await page.keyboard.press('Shift+Enter');if(!await page.locator('#detail-dialog').evaluate(e=>e.open))failures.push(file+': keyboard detail failed');await page.locator('#detail-close').click();await page.locator('.canvas-info > summary').click();await page.locator('#detail').click();if(!await page.locator('#detail-dialog').evaluate(e=>e.open))failures.push(file+': detail failed');await page.locator('#detail-close').click();
   if(file==='lineage.html'){
    await page.locator('#person-search').fill('101');await page.locator('#search-form button').click();if(await page.locator('#focus-name').textContent()!=='陈守玄')failures.push('search dead focus failed');if(!await page.locator('#locate').isDisabled())failures.push('dead locate enabled');
    await page.locator('#back-focus').click();if(await page.locator('#focus-name').textContent()!=='陈知远')failures.push('back focus failed');
    await page.locator('.advanced-controls summary').click();await page.locator('#branch').click();await page.locator('#spouses').click();await page.locator('#siblings').click();await page.locator('#up-more').click();
    await page.locator('#locate').click();if(!(await page.locator('#canvas-status').textContent()).includes('没有连接游戏地图'))failures.push('mock locate disclosure failed');
   }
   await page.locator('.sample-settings summary').click();await page.locator('#fixture').selectOption('unknown');if(await page.locator('.graph-node').count()!==1)failures.push(file+': unknown invented nodes');if(await page.locator('.parent-line').count()!==0)failures.push(file+': unknown invented edges');
   if(file==='clan-tree.html'&&!(await page.locator('#count-label').textContent()).includes('0 大宗 · 1 小宗'))failures.push('orphan promoted to major');
   await page.locator('#fixture').selectOption('empty');if(!await page.locator('#empty-state').isVisible())failures.push(file+': empty state missing');
   await page.locator('#fixture').selectOption('normal');await page.reload();await page.waitForSelector('.graph-node');await page.locator('.folio-body').evaluate(e=>e.scrollTop=0);
   const focusVisible=await page.locator('.graph-node.selected').evaluate(e=>{const f=e.getBoundingClientRect(),b=document.querySelector('.folio-body').getBoundingClientRect(),v=document.querySelector('#viewport').getBoundingClientRect();return f.top>=Math.max(b.top,v.top)&&f.bottom<=Math.min(b.bottom,v.bottom)&&f.left>=v.left&&f.right<=v.right;});if(!focusVisible)failures.push(file+': initial focus clipped');
   console.log(JSON.stringify({file,width:size.width,focusVisible,bodyHeight:await page.locator('.folio-body').evaluate(e=>e.clientHeight),viewport:await page.locator('#viewport').boundingBox(),focusCard:await page.locator('.graph-node.selected').boundingBox()}));
   await page.screenshot({path:path.join(__dirname,'canvas-'+file.replace('.html','')+'-'+size.width+'.png'),fullPage:true});
   results.push({file,width:size.width,...initial,errors});if(errors.length)failures.push(file+': script errors '+errors.join(';'));
   await page.close();
  }
 }
 }finally{await browser.close();}
 const report={checkedAt:new Date().toISOString(),results,failures,scope:'Local fictional relationship canvas interactions only; no Unity or real save proof.'};fs.writeFileSync(path.resolve(__dirname,'../../shots/ui-native-canvas-checks.json'),JSON.stringify(report,null,2));console.log(JSON.stringify(report,null,2));if(failures.length)process.exitCode=1;
})().catch(e=>{console.error(e);process.exitCode=1;});
