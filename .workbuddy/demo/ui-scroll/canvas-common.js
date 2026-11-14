/* Local fictional fixtures only. No game, network, storage, or export APIs. */
(() => {
'use strict';
const kind = document.body.dataset.canvas;
const $ = id => document.getElementById(id);
// Canvas owns the space. Explanations, fixture switches and secondary actions are a drawer.
const canvasBody=document.querySelector('.folio-body');
const info=document.createElement('details');info.className='canvas-info';
const infoSummary=document.createElement('summary');infoSummary.textContent='说明 · 虚构样稿';
const infoBody=document.createElement('div');infoBody.className='canvas-info-body';
const legend=document.querySelector('.canvas-legend');if(legend)infoBody.append(legend);
for(const child of [...canvasBody.children])if(!child.matches('.canvas-intro,.canvas-frame,.search-results'))infoBody.append(child);
info.append(infoSummary,infoBody);canvasBody.append(info);
info.addEventListener('keydown',e=>{if(e.key==='Escape'){info.open=false;infoSummary.focus();}});
// Keep the canvas visible on compact screens; secondary controls open above it.
const toolbar=document.querySelector('.folio-header > .toolbar');
const options=document.createElement('details');options.className='compact-canvas-options';
const summary=document.createElement('summary');summary.textContent='操作';
const optionBody=document.createElement('div');optionBody.className='compact-canvas-options-body';
const originalControls=[...toolbar.children];
options.append(summary,optionBody);
const compact=matchMedia('(max-width:400px)');
const syncOptions=()=>{$('reset-view').textContent=compact.matches?'复位':'视图复位';if(compact.matches){for(const control of originalControls)if(control.getAttribute('aria-label')!=='画布视图')optionBody.append(control);toolbar.append(options);options.open=false;}else{for(const control of originalControls)toolbar.append(control);options.remove();}};syncOptions();compact.addEventListener('change',syncOptions);
options.addEventListener('keydown',e=>{if(e.key==='Escape'&&compact.matches){options.open=false;summary.focus();}});
const people = [
 {id:101,name:'陈守玄',sex:'男',g:1,b:18,d:93,clan:'陈氏大宗',role:'始祖',spouse:102},
 {id:102,name:'罗素蘅',sex:'女',g:1,b:21,d:99,clan:'罗氏',role:'始祖配偶',spouse:101},
 {id:201,name:'陈景和',sex:'男',g:2,b:45,d:128,f:101,m:102,clan:'陈氏大宗',role:'历任宗子',spouse:202},
 {id:202,name:'沈宜宁',sex:'女',g:2,b:48,d:132,clan:'沈氏',role:'配偶',spouse:201},
 {id:203,name:'陈景平',sex:'男',g:2,b:51,d:137,f:101,m:102,clan:'陈氏东支',role:'分支始祖',spouse:204},
 {id:204,name:'许清仪',sex:'女',g:2,b:55,d:141,clan:'许氏',role:'配偶',spouse:203},
 {id:301,name:'陈怀瑾',sex:'男',g:3,b:77,d:159,f:201,m:202,clan:'陈氏大宗',role:'历任宗子',spouse:302},
 {id:302,name:'林静初',sex:'女',g:3,b:82,d:164,clan:'林氏',role:'配偶',spouse:301},
 {id:303,name:'陈怀序',sex:'男',g:3,b:84,d:166,f:201,m:202,clan:'陈氏南支',role:'分支始祖'},
 {id:304,name:'陈怀朔',sex:'男',g:3,b:90,d:171,f:203,m:204,clan:'陈氏东支',role:'历任宗子'},
 {id:401,name:'陈知远',sex:'男',g:4,b:113,f:301,m:302,clan:'陈氏大宗',role:'现任宗子',spouse:402},
 {id:402,name:'陆闻溪',sex:'女',g:4,b:116,clan:'陆氏',role:'配偶',spouse:401},
 {id:403,name:'陈知微',sex:'女',g:4,b:118,f:301,m:302,clan:'陈氏大宗',role:'同胞'},
 {id:404,name:'陈知衡',sex:'男',g:4,b:121,f:303,clan:'陈氏南支',role:'成员'},
 {id:405,name:'陈知礼',sex:'男',g:4,b:124,f:304,clan:'陈氏东支',role:'现任宗子'},
 {id:501,name:'陈时安',sex:'男',g:5,b:145,f:401,m:402,clan:'陈氏大宗',role:'长子'},
 {id:502,name:'陈时宁',sex:'女',g:5,b:149,f:401,m:402,clan:'陈氏大宗',role:'长女'},
 {id:503,name:'陈时恪',sex:'男',g:5,b:152,f:404,clan:'陈氏南支',role:'成员'}
];
const clans = [
 {id:1,name:'陈氏大宗',g:1,tier:1,founder:'陈守玄',chief:'陈知远',members:36,royal:'澄国'},
 {id:2,name:'陈氏东支',g:2,tier:2,parent:1,founder:'陈景平',chief:'陈知礼',members:19},
 {id:3,name:'陈氏南支',g:3,tier:2,parent:1,founder:'陈怀序',chief:'陈知衡',members:12},
 {id:4,name:'陈氏东川支',g:3,tier:2,parent:2,founder:'陈怀朔',chief:'陈时朔',members:8},
 {id:5,name:'陈氏临泽支',g:4,tier:2,parent:2,founder:'陈知润',chief:'未记录',members:6},
 {id:6,name:'陈氏南浦支',g:4,tier:2,parent:3,founder:'陈知衡',chief:'陈时恪',members:9}
];
let fixture='normal', focus=kind==='clan'?2:401, up=2, down=2, spouses=true, siblings=true, branch=false, overview=false;
let history=[], visible=[], positioned=[], tx=0,ty=0,zoom=1, drag=null, timer=null, suppress=false;
const scene=$('scene'), viewport=$('viewport'), pool=()=>kind==='clan'?clans:people;
const say=text=>$('canvas-status').textContent=text;
const years=p=>p.b+'—'+(p.d||'今');
const parents=p=>[p.f,p.m].filter(Boolean);
const descendants=id=>{const found=new Set([id]);let changed=true;while(changed){changed=false;people.forEach(p=>{if(!found.has(p.id)&&parents(p).some(v=>found.has(v))){found.add(p.id);changed=true;}});}return found;};
const ancestors=id=>{const found=new Set([id]);let q=[id];while(q.length){const n=people.find(p=>p.id===q.pop());if(n)parents(n).forEach(v=>{if(!found.has(v)){found.add(v);q.push(v);}});}return found;};
function fixturePool(){
 if(fixture==='empty')return [];
 if(fixture==='unknown')return kind==='clan'?[{id:90,name:'陈氏旧支',g:4,tier:2,parent:89,parentName:'父宗已不在现存氏族中',founder:'未记录',chief:'陈知远',members:7}]:[{id:901,name:'陈溯',sex:'男',g:0,b:129,clan:'氏族未记录',role:'父母失载'}];
 return pool();
}
function lookup(id){return fixturePool().find(n=>n.id===Number(id));}
function relevant(){
 const all=fixturePool(), f=lookup(focus);if(!f)return [];
 if(kind==='clan')return all;
 if(kind==='kin'){
  const ids=new Set([f.id]);let cursor=f;
  for(let i=0;i<3;i++){const parent=all.find(p=>p.id===(cursor.f||cursor.m));if(!parent)break;ids.add(parent.id);parents(cursor).forEach(id=>ids.add(id));cursor=parent;}
  if(f.spouse)ids.add(f.spouse);
  all.filter(p=>p.id!==f.id&&parents(p).length&&parents(p).some(id=>parents(f).includes(id))).slice(0,4).forEach(p=>ids.add(p.id));
  all.filter(p=>parents(p).includes(f.id)).slice(0,4).forEach(p=>ids.add(p.id));
  return all.filter(p=>ids.has(p.id));
 }
 if(overview)return all.filter(p=>spouses||p.f||p.m||p.id===101);
 const desc=descendants(f.id), anc=ancestors(f.id);
 let list=all.filter(p=>p.g>=f.g-up&&p.g<=f.g+down);
 if(branch)list=list.filter(p=>desc.has(p.id)||anc.has(p.id));
 if(!siblings)list=list.filter(p=>p.id===f.id||!parents(p).some(id=>parents(f).includes(id)));
 if(!spouses)list=list.filter(p=>p.f||p.m||p.id===101||p.id===f.id);
 return list;
}
function apply(){scene.style.transform='translate('+tx+'px,'+ty+'px) scale('+zoom+')';$('zoom-label').textContent=Math.round(zoom*100)+'%';}
function center(id=focus){const p=positioned.find(n=>n.id===id);if(!p)return;tx=viewport.clientWidth/2-(p.x+p.w/2)*zoom;ty=viewport.clientHeight/2-(p.y+p.h/2)*zoom;apply();}
function setZoom(value){const next=Math.max(.8,Math.min(1.6,value));const x=viewport.clientWidth/2,y=viewport.clientHeight/2;tx=x-(x-tx)*next/zoom;ty=y-(y-ty)*next/zoom;zoom=next;apply();}
function placeNodes(){
 if(kind==='clan'){
  const w=212,h=172,stride=264,gap=64;
  const children=id=>visible.filter(p=>p.parent===id);
  const breadth=p=>Math.max(w,children(p.id).reduce((sum,c,i)=>sum+breadth(c)+(i?gap:0),0));
  positioned=[];
  function arrange(p,left,depth){const span=breadth(p);positioned.push({...p,x:left+(span-w)/2,y:40+depth*stride,w,h,depth});let cursor=left;children(p.id).forEach(child=>{arrange(child,cursor,depth+1);cursor+=breadth(child)+gap;});}
  let left=80;visible.filter(p=>!visible.some(v=>v.id===p.parent)).forEach(p=>{arrange(p,left,0);left+=breadth(p)+gap;});
  return [...new Set(positioned.map(p=>p.depth))];
 }
 const rows=new Map();visible.forEach(p=>{if(!rows.has(p.g))rows.set(p.g,[]);rows.get(p.g).push(p);});
 const generations=[...rows.keys()].sort((a,b)=>a-b);positioned=[];
 generations.forEach((g,ri)=>{const row=rows.get(g),w=kind==='clan'?212:142,h=kind==='clan'?172:174,gap=kind==='clan'?70:36;
  row.forEach((p,i)=>positioned.push({...p,x:90+i*(w+gap)+(Math.max(...[...rows.values()].map(r=>r.length))-row.length)*(w+gap)/2,y:42+ri*(h+64),w,h}));
 });
 return generations;
}
function path(svg,a,b,spouse=false){
 const x1=spouse?a.x+a.w:a.x+a.w/2,y1=spouse?a.y+a.h/2:a.y+a.h;
 const x2=spouse?b.x:b.x+b.w/2,y2=spouse?b.y+b.h/2:b.y;
 const line=document.createElementNS('http://www.w3.org/2000/svg','path');
 line.setAttribute('d',spouse?'M'+x1+','+y1+' L'+x2+','+y2:'M'+x1+','+y1+' V'+((y1+y2)/2)+' H'+x2+' V'+y2);
 line.setAttribute('class',spouse?'spouse-line':'parent-line');line.dataset.from=a.id;line.dataset.to=b.id;svg.append(line);
}
function render(recenter=true){
 visible=relevant();scene.replaceChildren();const gens=placeNodes();
 $('empty-state').hidden=visible.length>0;viewport.hidden=visible.length===0;
 const f=lookup(focus);
 $('focus-name').textContent=f?f.name:'暂无可考记录';
 $('focus-note').textContent=!f?'此样例没有可显示的记录。':kind==='clan'?(f.tier<2?'大宗':'小宗')+' · 始祖 '+f.founder+' · '+(f.parentName||'连接只表示父宗归属'):(fixture==='unknown'?'上三代失载：谱系自本世起。未知世次与父母不作推定。':f.clan+' · 第 '+f.g+' 世 · '+years(f)+' · '+(f.d?'已故，仍可浏览亲属':'在世'));
 $('scope-label').textContent=kind==='lineage'?(overview?'全图导航 · 点击人物回到局部':'上 '+up+' / 下 '+down+' 代'):(kind==='kin'?'上三代 · 本世 · 子女':'父宗 → 支宗');
 $('count-label').textContent=kind==='clan'?((visible.filter(p=>p.tier<2).length)+' 大宗 · '+visible.filter(p=>p.tier>=2).length+' 小宗 · 共 '+visible.length+' 族'):'当前 '+visible.length+' 人 · 一人一节点';
 if($('locate')){$('locate').disabled=!f||!!f.d; $('locate').title=!f?'没有所选人物':f.d?'已故人物不能地图定位':'仅演示提示，不操作游戏';$('locate-note').textContent=f&&f.d?'已故：地图定位不可用。':'';}
 if($('back-focus'))$('back-focus').disabled=!history.length;
 if(!visible.length)return;
 const width=Math.max(...positioned.map(p=>p.x+p.w))+60,height=Math.max(...positioned.map(p=>p.y+p.h))+50;
 scene.style.width=width+'px';scene.style.height=height+'px';
 const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('width',width);svg.setAttribute('height',height);svg.classList.add('graph-links');svg.setAttribute('aria-hidden','true');scene.append(svg);
 positioned.forEach(n=>{const ids=kind==='clan'?[n.parent]:parents(n);ids.filter(Boolean).forEach(id=>{const p=positioned.find(a=>a.id===id);if(p)path(svg,p,n);});
  if(kind!=='clan'&&n.spouse&&n.id<n.spouse){const s=positioned.find(p=>p.id===n.spouse);if(s)path(svg,n,s,true);}
 });
 gens.forEach(g=>{const p=positioned.find(n=>kind==='clan'?n.depth===g:n.g===g),label=document.createElement('div');label.className='generation-rail';label.style.top=p.y+'px';label.textContent=kind==='clan'?(g===0?'父宗':'支宗') :kind==='kin'?(g===f.g?'本世':g<f.g?['','父母','祖辈','曾祖辈'][f.g-g]||'祖辈':'子女'):g>0?'第 '+g+' 世':'世次失载';scene.append(label);});
 positioned.forEach(p=>{
 const button=document.createElement('button');button.type='button';button.className='graph-node '+(kind==='clan'?'clan-node '+(p.tier<2?'major':'minor'):'person-node '+(p.d?'deceased':'living'))+(p.id===focus?' selected':'');button.dataset.node=p.id;
 button.style.left=p.x+'px';button.style.top=p.y+'px';button.style.width=p.w+'px';button.style.height=p.h+'px';button.setAttribute('aria-pressed',p.id===focus?'true':'false');
 const strong=document.createElement('strong');strong.textContent=p.name;
 if(kind==='clan'){
 const tag=document.createElement('span');tag.className='node-tag';tag.textContent=(p.tier<2?'大宗':'小宗')+(p.royal?' · '+p.royal+'君统':'');button.append(tag,strong);
 [['始祖',p.founder],['宗子',p.chief],['成员',p.members+' 人']].forEach(([k,v])=>{const s=document.createElement('span');s.className='clan-field';s.textContent=k+'　'+v;button.append(s);});
 }else{
 const head=document.createElement('span');head.className='portrait';head.setAttribute('aria-hidden','true');head.textContent=p.name.slice(0,1);
 const sex=document.createElement('span');sex.className='sex';sex.textContent=p.sex;button.append(head,sex,strong);
 const life=document.createElement('span');life.className='life';life.textContent=years(p)+' · '+(p.d?'已故':'在世');
 const role=document.createElement('span');role.className='node-tag';role.textContent=p.role;
 const clan=document.createElement('span');clan.className='node-clan';clan.textContent=p.clan;button.append(life,role,clan);
 }
 button.title=p.name+' · 单击换焦点；双击查看'+(kind==='clan'?'氏族':'人物')+'样例详情';
 button.addEventListener('click',e=>{if(suppress)return;if(e.detail===0){select(p.id,true);return;}clearTimeout(timer);timer=setTimeout(()=>select(p.id,true),280);});
 button.addEventListener('dblclick',()=>{clearTimeout(timer);details(p.id);});
 button.addEventListener('keydown',e=>{if(e.key==='Enter'&&e.shiftKey){e.preventDefault();details(p.id);} });
 button.addEventListener('focus',()=>{if(!button.matches(':focus-visible'))return;const r=button.getBoundingClientRect(),v=viewport.getBoundingClientRect();if(r.right>v.right||r.left<v.left||r.bottom>v.bottom||r.top<v.top)center(p.id);});
 scene.append(button);
 });
 if(recenter)center();else apply();
}
function select(id,push){if(!lookup(id))return;if(push&&focus!==id)history.push(focus);focus=id;overview=false;render();scene.querySelector('[data-node="'+id+'"]')?.focus({preventScroll:true});say('焦点：'+lookup(id).name+'。可继续浏览已记录关系。');}
function details(id=focus){const p=lookup(id);if(!p)return;const box=$('detail-content');box.replaceChildren();$('detail-title').textContent=p.name+' · '+(kind==='clan'?'氏族':'人物')+'样例详情';
 const entries=kind==='clan'?[['氏族 ID',p.id],['宗级',p.tier<2?'大宗':'小宗'],['始祖',p.founder],['宗子',p.chief],['父宗',p.parentName||(lookup(p.parent)?.name)||'无父宗记录'],['成员',p.members+' 人']]:[['人物 ID',p.id],['性别',p.sex],['生卒',years(p)],['状态',p.d?'已故':'在世'],['氏族',p.clan],['身份',p.role],['父',lookup(p.f)?.name||'未记录'],['母',lookup(p.m)?.name||'未记录']];
 entries.forEach(([k,v])=>{const dt=document.createElement('dt'),dd=document.createElement('dd');dt.textContent=k;dd.textContent=v;box.append(dt,dd);});
 $('detail-dialog').showModal();
}
$('detail-close').onclick=()=>$('detail-dialog').close();
$('detail').onclick=()=>details();
$('reset-view').onclick=()=>{zoom=1;center();say('视图已复位；人物文字保持可读，可拖动画布查看边缘。');};
$('zoom-in').onclick=()=>setZoom(zoom*1.2);$('zoom-out').onclick=()=>setZoom(zoom/1.2);
if($('home'))$('home').onclick=()=>{history=[];focus=fixture==='unknown'?(kind==='clan'?90:901):kind==='clan'?2:401;overview=false;zoom=1;render();say('已回到打开时的焦点。');};
if($('locate'))$('locate').onclick=()=>say('样稿演示：游戏内将定位 '+lookup(focus).name+'；当前 HTML 没有连接游戏地图。');
if($('back-focus'))$('back-focus').onclick=()=>{const id=history.pop();if(id){focus=id;render();say('已返回上一焦点。');}};
if($('founder'))$('founder').onclick=()=>{if(fixture==='unknown'){say('始祖资料缺失，无法回到始祖；不会用当前人物替代。');return;}select(101,true);};
if($('overview'))$('overview').onclick=()=>{overview=!overview;render();say(overview?'全图仅供导航。保持可读字号，拖动查看；选择人物恢复局部。':'已返回局部代际视图。');};
['up-less','up-more','down-less','down-more'].forEach(id=>{if($(id))$(id).onclick=()=>{if(id==='up-less')up=Math.max(0,up-1);if(id==='up-more')up=Math.min(6,up+1);if(id==='down-less')down=Math.max(0,down-1);if(id==='down-more')down=Math.min(6,down+1);overview=false;render();say('代际范围已调整：上 '+up+' / 下 '+down+'（各至多 6 代）。');};});
['spouses','siblings','branch'].forEach(id=>{if($(id))$(id).onclick=()=>{if(id==='spouses')spouses=!spouses;if(id==='siblings')siblings=!siblings;if(id==='branch')branch=!branch;$(id).setAttribute('aria-pressed',String(id==='spouses'?spouses:id==='siblings'?siblings:branch));render();};});
if($('search-form'))$('search-form').onsubmit=e=>{e.preventDefault();const query=$('person-search').value.trim();const results=$('search-results');results.replaceChildren();if(!query){say('请输入已记录人物的姓名或 ID。');return;}const matches=fixturePool().filter(p=>p.name.includes(query)||String(p.id)===query);if(!matches.length){say('没有匹配的已记录人物；未知人物不会补造。');return;}matches.forEach(p=>{const b=document.createElement('button');b.type='button';b.textContent=p.name+' #'+p.id;b.onclick=()=>select(p.id,true);results.append(b);});select(matches[0].id,true);say('找到 '+matches.length+' 人；已聚焦首个结果。');};
$('fixture').onchange=e=>{fixture=e.target.value;history=[];focus=fixture==='unknown'?(kind==='clan'?90:901):kind==='clan'?2:401;overview=false;zoom=1;if($('search-results'))$('search-results').replaceChildren();render();say('已切换本地虚构样例：'+e.target.selectedOptions[0].textContent+'。');};
viewport.addEventListener('wheel',e=>{e.preventDefault();e.stopPropagation();setZoom(zoom*(e.deltaY<0?1.1:1/1.1));},{passive:false});
viewport.addEventListener('pointerdown',e=>{if(e.button!==0&&e.button!==1)return;drag={x:e.clientX,y:e.clientY,tx,ty,moved:false};});
viewport.addEventListener('pointermove',e=>{if(!drag)return;const dx=e.clientX-drag.x,dy=e.clientY-drag.y;if(Math.abs(dx)+Math.abs(dy)>5){drag.moved=true;clearTimeout(timer);viewport.classList.add('dragging');tx=drag.tx+dx;ty=drag.ty+dy;apply();}});
function endDrag(){if(drag?.moved){suppress=true;setTimeout(()=>suppress=false,40);}drag=null;viewport.classList.remove('dragging');}
window.addEventListener('pointerup',endDrag);viewport.addEventListener('pointercancel',endDrag);
viewport.addEventListener('keydown',e=>{if(e.target!==viewport)return;const moves={ArrowLeft:[70,0],ArrowRight:[-70,0],ArrowUp:[0,70],ArrowDown:[0,-70]};if(moves[e.key]){e.preventDefault();tx+=moves[e.key][0];ty+=moves[e.key][1];apply();}if(e.key==='Home'){e.preventDefault();zoom=1;center();}});
new ResizeObserver(()=>{if(!drag)center();}).observe(viewport);
render();
})();
