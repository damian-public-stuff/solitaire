'use strict';
const $ = selector => document.querySelector(selector);
const suitNames = ['clubs','diamonds','hearts','spades'];
const rankNames = ['','Ace','2','3','4','5','6','7','8','9','10','Jack','Queen','King'];
const describe = c => rankNames[c.rank] + ' of ' + suitNames[c.suit];
const reduceMotion = matchMedia('(prefers-reduced-motion: reduce)');
const table = $('#table');
const playArea = $('#play');
const tableWindow = $('#table-window');
const px = n => n.toFixed(2) + 'px';
const pos = (x,y) => 'left:'+px(x)+';top:'+px(y);
const cardsIn = (s,key) => {
  switch(key[0]){
    case 't': return s.tableau[+key.slice(1)];
    case 'f': return s.foundations[+key.slice(1)];
    case 'c': return s.cells[+key.slice(1)];
    case 'w': return s.waste;
    default: return [];
  }
};
const getPile = key => table.querySelector('[data-pile="'+key+'"]');
const movable = (from,count) => legal.filter(a => a.type==='move' && a.from===from && a.count===count);
let legal = [], selection = null, pointer = null, noticeTimer, hintTimer;
let finishSequence = [];
let checkRevision=0, blockedState=null;
const faceCache = new Map();
function faceSVG(c,largeIndex) {
  const key = [settings.deck,c.rank,c.suit,largeIndex].join('-');
  if(!faceCache.has(key)) faceCache.set(key,CardArt.face(c.rank,c.suit,settings.deck,false,largeIndex));
  return faceCache.get(key);
}
// Stacked cards use a real line of text. A ten gets the same font size as an ace.
function stackLabel(c,space,width){
  const rank=({1:'A',11:'J',12:'Q',13:'K'})[c.rank] || c.rank;
  const size=Math.min(space*.9,width*((settings.large||width<74) ? .35 : .245),settings.large?42:32);
  return '<span class="rank-strip" style="height:'+px(space)+';font-size:'+px(size)+';color:'+
    (c.suit===1||c.suit===2?'#b92f2d':'#20262a')+'">'+rank+CardArt.suit(c.suit)+'</span>';
}
function message(text,delay=2700) {
  clearTimeout(noticeTimer);
  const notice=$('#notice');
  notice.textContent=text;
  notice.classList.toggle('show',!!text);
  noticeTimer=setTimeout(()=>notice.classList.remove('show'),delay);
}
function tableLayout(s) {
  const w=playArea.clientWidth, h=playArea.clientHeight;
  const n=s.tableau.length, mobile=w<=690, short=h<400;
  const gapFactor=mobile ? .085 : n===7 ? .235 : n===8 ? .165 : .14;
  const extra=s.mode==='klondike' ? 0 : short ? 21 : 38;
  const available=h-extra-(mobile && !short?44:0);
  const normalGap=s.mode==='klondike' ? Math.max(short?31:45,Math.min(67,h*.085)) : Math.min(45,available*.065);
  const targetWidth=w*(mobile?.958:w<1050?.94:n===7?.825:.89);
  const base=Math.max(20,Math.min(targetWidth/(n+(n-1)*gapFactor),(available-normalGap)/(n===8?4.78:n===10?4.35:4.43),196));
  const counts=s.tableau.map(column=>{
    const covered=column.slice(0,-1);
    const faces=covered.filter(c=>c.up).length;
    return {faces,backs:covered.length-faces};
  });
  // Size the table once for this viewport and game. A deal can change the
  // spacing within a pile, but never the card size or the table's origin.
  const minUp=mobile?23:short?16:settings.large?24:20;
  const reserve=minUp*(s.mode==='freecell'?13:11);
  const margin=Math.min(36,available*.05);
  const tight=Math.max(0,Math.min(1,(reserve+2.8*base+normalGap+margin-available)/(.55*base)));
  const gapY=normalGap*(s.mode==='klondike'?1:1-.45*tight);
  const cw=base*(1-.125*tight), ch=cw*1.4, step=base*(1+gapFactor);
  const upperWidth=cw*(1-(s.mode==='freecell'?.14:0)*tight);
  const upperHeight=1.4*upperWidth, width=cw+(n-1)*step;
  const naturalDown=mobile?Math.min(32,cw*.6):cw*.218;
  const naturalUp=Math.max(minUp,mobile?Math.min(34,cw*.61):cw*(settings.large?.41:.31));
  const maxSpace=Math.max(0,available-ch-upperHeight-gapY-margin);
  const spacing=counts.map(({faces,backs})=>{
    const down=backs?Math.min(naturalDown,Math.max(cw*.075,(maxSpace-faces*naturalUp)/backs)):0;
    const up=faces?Math.max(minUp,Math.min(naturalUp,(maxSpace-backs*down)/faces)):0;
    return {up,down,reach:faces*up+backs*down};
  });
  const reach=Math.max(...spacing.map(p=>p.reach));
  const height=upperHeight+ch+gapY+maxSpace;
  const top=Math.max(4,margin*.48);
  return {cw,ch,step,width,height,left:(w-width)/2,top,spacing,gapY,upperHeight,upperWidth,available,scroll:reach>maxSpace+.1};
}
function renderTable(effect='none', origin) {
  checkRevision++;
  cancelGesture();
  clearChoice();
  const s=game.state, mode=s.mode, layout=tableLayout(s);
  const {cw,ch,step,width,height,left,top,spacing,gapY,upperHeight,upperWidth}=layout;
  const animated=!reduceMotion.matches && effect!=='none';
  const old=new Map();
  if(animated && effect!=='start'){
    table.querySelectorAll('.card').forEach(el=>old.set(el.dataset.id,{
      rect:el.getBoundingClientRect(),hidden:el.classList.contains('face-down'),
      pile:el.parentElement.dataset.pile,top:el.offsetTop
    }));
    if(origin) for(const [id,rect] of origin) old.set(id,{rect,hidden:false});
  }
  table.style.cssText=pos(left,top)+';width:'+px(width)+';height:'+px(height)+';--cw:'+px(cw)+';--ch:'+px(ch);
  table.style.setProperty('--upper-width',px(upperWidth));
  table.style.setProperty('--upper-height',px(upperHeight));
  tableWindow.classList.toggle('scrolling',layout.scroll);
  tableWindow.style.height=px(layout.available);
  const layoutY=upperHeight+gapY;
  let html='';
  function start(key,x,y,cls='') {
    html+='<div class="pile '+cls+'" data-pile="'+key+'" style="'+pos(x,y)+'">';
  }
  function slot(label,content='',cls='',active=true) {
    html+='<button class="slot '+cls+'" aria-label="'+label+'" '+(active?'':'disabled tabindex="-1"')+'>'+content+'</button>';
  }
  function card(c,x,y,count,accessible,covered=false,stock=false,peek=0) {
    const label=stock ? (mode==='spider'?'Deal next row, '+s.stock.length/10+' rows left':'Draw three, '+s.stock.length+' cards left') : c.up ? describe(c)+(count>1?', '+count+' cards':'') : 'Face down';
    const cls=(c.up?'face-up':'face-down')+(covered?' covered':'');
    html+='<button class="card '+cls+'" data-id="'+c.id+'" data-count="'+count+'" style="'+pos(x,y)+'" aria-label="'+label+'" '+(accessible?'':'tabindex="-1" aria-disabled="true"')+'>'+
      (!c.up?'<span class="back-art"></span>':covered?stackLabel(c,peek,cw):faceSVG(c,settings.large||cw<74))+'</button>';
  }
  function end(){html+='</div>';}
  if(mode!=='freecell'){
    start('stock',0,0,'stock'+(s.stock.length<=3?' thin':''));
    if(s.stock.length){
      card(s.stock.at(-1),0,0,1,true,false,true);
      html+='<span class="badge">'+(mode==='spider'?s.stock.length/10:s.stock.length)+'</span>';
    } else if(s.waste.length) slot('Recycle waste',icon('reset'),'recycle');
    else slot('Empty stock','','',false);
    end();
  }
  if(mode==='klondike'){
    start('w',step,0,'waste');
    if(!s.waste.length) slot('Empty waste','','',false);
    const fan=s.waste.slice(-3);
    fan.forEach((c,i)=>card(c,i*cw*(cw<74?.38:.28),0,1,i===fan.length-1));
    end();
    const controlsWidth=Math.max(136,step+cw);
    const canDraw=s.stock.length?'':'disabled';
    html+='<div class="draw-controls" style="'+pos(0,ch+4)+';width:'+px(controlsWidth)+';height:'+px(gapY-4)+'">'+
      '<button class="small-action" data-draw="3" '+canDraw+' title="Draw three (Space)">'+icon('three')+'Draw 3</button>'+
      '<button class="small-action" data-draw="1" '+canDraw+' title="Draw one (1) · Moves this deal out of Draw 3 records">'+icon('one')+'Draw 1</button></div>';
  }
  if(mode==='freecell'){
    s.cells.forEach((cell,i)=>{
      start('c'+i,i*step+(cw-upperWidth)/2,0,'cell');
      if(cell.length)card(cell[0],0,0,1,true);
      else slot('Free cell '+(i+1),'','free');
      end();
    });
  }
  if(mode!=='spider'){
    [3,2,0,1].forEach((suit,i)=>{
      const pile=s.foundations[suit];
      start('f'+suit,(s.tableau.length-4+i)*step+(cw-upperWidth)/2,0,'foundation');
      if(pile.length) card(pile.at(-1),0,0,1,true);
      else slot('Foundation for '+suitNames[suit],CardArt.suit(suit));
      end();
    });
  } else {
    for(let i=0;i<8;i++){
      start('done'+i,(2+i)*step,0,'completed');
      if(s.completed[i])card(s.completed[i][0],0,0,1,false);
      else slot('Empty run '+(i+1),'<span class="king">K</span>','run',false);
      end();
    }
  }
  s.tableau.forEach((column,i)=>{
    start('t'+i,step*i,layoutY,'column');
    if(!column.length)slot('Empty column '+(i+1),'','empty-table');
    const {up,down}=spacing[i];
    let y=0;
    column.forEach((c,j)=>{
      card(c,0,y,column.length-j,c.up,j<column.length-1,false,up);
      y+=c.up?up:down;
    });
    end();
  });
  table.innerHTML=html;
  legal=game.result==='playing'?Solitaire.moves(s):[];
  if(animated) animateCards(effect,old,layout);
  refreshHUD();
  if(effect==='start' || effect==='redo' || effect==='move' || effect==='recycle' || effect==='draw')checkForLoop(false,effect==='start');
}
function animateCards(effect,old,layout){
  const stockRect=getPile('stock')?.getBoundingClientRect();
  const intro=effect==='start';
  const all=[...table.querySelectorAll('.card')];
  const measurements=all.map(el=>el.getBoundingClientRect());
  all.forEach((el,i)=>{
    const rect=measurements[i], prior=old.get(el.dataset.id);
    if(el.parentElement.classList.contains('stock'))return;
    const source=prior?.rect || (intro || effect==='draw' || effect==='deal' ? stockRect : null);
    const dx=source?source.left-rect.left:0, dy=source?source.top-rect.top:-layout.ch*.3;
    const reveal=prior?.hidden&&el.classList.contains('face-up');
    if(!reveal && prior && prior.pile===el.parentElement.dataset.pile && el.parentElement.classList.contains('column')){
      const shift=prior.top-el.offsetTop;
      if(shift)el.animate([{transform:'translateY('+px(shift)+')'},{transform:'none'}],{duration:155,easing:'ease-out'});
      return;
    }
    if((reveal || ((effect==='deal'||effect==='draw') && !prior)) && !settings.flat){
      const back=document.createElement('span');
      back.className='back-art';
      el.classList.add('turning');
      el.append(back);
      const delay=effect==='deal'?Number(el.parentElement.dataset.pile.slice(1))*32:0;
      const flip=el.animate([
        {transform:'perspective(720px) translate('+px(dx)+','+px(dy)+') rotateY(-180deg)'},
        {transform:'perspective(720px) translate('+px(dx*.4)+','+px(dy*.4-10)+') rotateY(-82deg) scale(1.06)'},
        {transform:'perspective(720px) translate(0,0) rotateY(0)'}
      ],{duration:310,delay,fill:'backwards',easing:'ease-in-out'});
      flip.onfinish=()=>{back.remove();el.classList.remove('turning');};
    } else if(intro || source && (Math.abs(dx)>1 || Math.abs(dy)>1)){
      const delay=intro?i*Math.min(16,420/all.length):effect==='deal'&&!prior?+el.parentElement.dataset.pile.slice(1)*32:0;
      el.animate([
        {transform:'translate('+px(dx)+','+px(dy)+') rotate(-7deg) scale(.95)',opacity:intro?0:.84},
        {transform:'translate('+px(dx*.33)+','+px(dy*.33-14)+') rotate(-2deg) scale(1.045)',opacity:1,offset:.53},
        {transform:'none',opacity:1}
      ],{duration:intro?320:235,delay,fill:'backwards',easing:'cubic-bezier(.22,.65,.3,1)'});
    }
  });
}
function clearChoice(){
  clearTimeout(hintTimer);
  selection=null;
  table.querySelectorAll('.chosen,.target,.drop,.suggest').forEach(el=>el.classList.remove('chosen','target','drop','suggest'));
}
function choose(from,count){
  clearChoice();
  const candidates=movable(from,count);
  if(!candidates.length) return false;
  selection={from,count};
  getPile(from).querySelectorAll('.face-up').forEach(el=>{
    if(+el.dataset.count<=count && (from!=='w'||el===getPile(from).lastElementChild))el.classList.add('chosen');
  });
  for(const a of candidates)getPile(a.to).classList.add('target');
  return true;
}
function draw(one=false){
  if(game.result!=='playing') return showPanel('end');
  const s=game.state;
  if(s.mode==='freecell')return;
  if(s.mode==='spider'){
    if(!s.stock.length)return message('All five rows have been dealt.');
    if(!perform({type:'deal'}))message('Fill every empty column before dealing another row.');
  } else if(s.stock.length) perform({type:'draw',count:one?1:3});
  else if(s.waste.length)perform({type:'recycle'});
  else message('The stock is empty.');
}
function bestMove(from,count){
  const options=movable(from,count);
  return options.find(a=>a.to[0]==='f') ||
    options.find(a=>a.to[0]==='t' && cardsIn(game.state,a.to).length) ||
    options.find(a=>a.to[0]==='c') || options[0];
}
function explainGroup(from,count){
  const s=game.state, run=cardsIn(s,from).slice(-count);
  if(!Solitaire.stackValid(run,s.mode)){
    return s.mode==='spider'?'In Spider, only a descending run of one suit moves together. Move the bottom card first.':
      'A group must descend one rank at a time and alternate red and black.';
  }
  if(s.mode==='freecell'){
    const limit=Solitaire.carryLimit(s);
    if(limit===1)return 'All four free cells are full. Open a cell or a column to move these cards together.';
    if(count>limit)return 'You can move up to '+limit+' cards together. Free another cell or column to carry '+count+'.';
    if(s.tableau.some(p=>!p.length)&&count>limit/2)return 'That empty column is the destination, so it can’t also hold cards in transit. Free more space first.';
  }
  return 'There’s no open destination for that run. Try moving a shorter group.';
}
function handleCard(el,event){
  if(game.result!=='playing')return showPanel('end');
  const pile=el.closest('.pile')?.dataset.pile;
  if(!pile)return clearChoice();
  if(pile==='stock')return draw(event.shiftKey);
  const count=+el.dataset.count;
  if(selection){
    const {from,count:n}=selection;
    const valid=movable(from,n).find(a=>a.to===pile);
    if(valid)return perform(valid);
    if(from===pile && count===n){
      const a=bestMove(from,n);
      clearChoice();
      if(a)return perform(a);
      return;
    }
  }
  clearChoice();
  if(!count || el.getAttribute('aria-disabled')==='true')return;
  if(!choose(pile,count))message(count>1?explainGroup(pile,count):'No available move for this card.',count>1?4600:1550);
}
function showHint(){
  if(game.result!=='playing')return showPanel('end');
  clearChoice();
  game.hintUsed();
  checkForLoop(true);
}
function checkForLoop(requested=false,resumed=false){
  if(busy || panel.open || atHome() || game.result!=='playing')return;
  const board=game.state, history=game.recentStates();
  const distance=Solitaire.repeatDistance(history);
  if(!requested && !distance && !(resumed && game.count>0))return;
  const revision=++checkRevision;
  const search=Solitaire.inspectLoop(board,history);
  function scan(){
    if(revision!==checkRevision || game.state!==board || game.result!=='playing' || panel.open || atHome() || pointer || selection)return;
    const until=performance.now()+7;
    let step;
    do{step=search.next();}while(!step.done && performance.now()<until);
    if(!step.done){setTimeout(scan,0);return;}
    const {status,action}=step.value;
    if(status==='blocked'){
      blockedState=board;
      showPanel('blocked');
    }else if(requested){
      if(action)displayHint(action);
      else message('No new move found. Try Undo to revisit an earlier choice.',4300);
    }else if(distance && status==='unknown'){
      message('This position has repeated. An exit may still exist. Try Undo or Hint.',4200);
    }else if(distance && status==='open' && distance<=2){
      message('Back at the same position. Hint can show a different route.',3400);
    }
  }
  scan();
}
function displayHint(a){
  if(a.type==='move'){
    const source=getPile(a.from);
    const c=cardsIn(game.state,a.from).at(-a.count);
    source.querySelector('[data-id="'+c.id+'"]').classList.add('suggest');
    getPile(a.to).lastElementChild.classList.add('suggest');
    const dest=cardsIn(game.state,a.to).at(-1);
    const text=a.to[0]==='f'?'its foundation':a.to[0]==='c'?'a free cell':dest?'the '+describe(dest):'an empty column';
    message('Move the '+describe(c)+' to '+text+'.',3600);
  }else{
    getPile('stock').firstElementChild.classList.add('suggest');
    message(a.type==='deal'?'Deal another row.':a.type==='recycle'?'Recycle the waste.':'Draw the next packet from the stock.');
  }
  hintTimer=setTimeout(clearChoice,3700);
}
function cancelGesture(){
  if(pointer?.hand)pointer.hand.remove();
  document.body.classList.remove('dragging');
  table.querySelectorAll('.drag-origin,.drop').forEach(el=>el.classList.remove('drag-origin','drop'));
  pointer=null;
}
function lift(p){
  if(!choose(p.from,p.count))return false;
  const hand=document.createElement('div');
  hand.id='in-hand';
  const rect=p.el.getBoundingClientRect();
  const lifted=cardsIn(game.state,p.from).slice(-p.count);
  hand.style.cssText='width:'+px(rect.width)+';--cw:'+px(rect.width)+';--ch:'+px(rect.height)+';--radius:'+px(rect.width*.065);
  p.offsetX=p.x-rect.left;
  p.offsetY=p.y-rect.top;
  for(const el of getPile(p.from).querySelectorAll('.chosen')){
    const clone=el.cloneNode(true);
    clone.className='card face-up';
    const card=lifted.find(c=>c.id===Number(el.dataset.id));
    if(card && !el.classList.contains('covered'))clone.innerHTML=faceSVG(card,settings.large||rect.width<74);
    clone.style.cssText=pos(0,el.getBoundingClientRect().top-rect.top);
    clone.setAttribute('aria-hidden','true');
    clone.tabIndex=-1;
    hand.append(clone);
    el.classList.add('drag-origin');
  }
  document.body.append(hand);
  document.body.classList.add('dragging');
  p.hand=hand;
  return true;
}
function destination(p,x,y){
  const candidates=movable(p.from,p.count);
  const element=document.elementFromPoint(x,y)?.closest('.pile');
  const direct=candidates.find(a=>a.to===element?.dataset.pile);
  if(direct)return direct;
  if(element && element.dataset.pile!==p.from)return null;
  const rect=p.hand.firstElementChild.getBoundingClientRect();
  let best=null, biggest=rect.width*rect.height*.24;
  for(const a of candidates){
    const dest=getPile(a.to).lastElementChild.getBoundingClientRect();
    const area=Math.max(0,Math.min(rect.right,dest.right)-Math.max(rect.left,dest.left))*
      Math.max(0,Math.min(rect.bottom,dest.bottom)-Math.max(rect.top,dest.top));
    if(area>biggest){biggest=area;best=a;}
  }
  return best;
}
table.addEventListener('pointerdown',e=>{
  ignoreClickUntil=0;
  if(!e.isPrimary || e.button!==0 || game.result!=='playing' || busy)return;
  const el=e.target.closest('.face-up');
  if(!el || el.getAttribute('aria-disabled')==='true')return;
  const from=el.closest('.pile').dataset.pile;
  if(!movable(from,+el.dataset.count).length){
    if(!selection && +el.dataset.count>1)message(explainGroup(from,+el.dataset.count),4600);
    return;
  }
  pointer={id:e.pointerId,x:e.clientX,y:e.clientY,el,from,count:+el.dataset.count};
  el.setPointerCapture(e.pointerId);
});
let ignoreClickUntil=0;
window.addEventListener('pointermove',e=>{
  const p=pointer;
  if(!p || e.pointerId!==p.id)return;
  if(!p.hand){
    if(Math.hypot(e.clientX-p.x,e.clientY-p.y)<6)return;
    if(!lift(p))return cancelGesture();
  }
  p.hand.style.left=px(e.clientX-p.offsetX);
  p.hand.style.top=px(e.clientY-p.offsetY);
  const to=destination(p,e.clientX,e.clientY)?.to;
  if(p.to!==to){
    table.querySelector('.drop')?.classList.remove('drop');
    if(to)getPile(to).classList.add('drop');
    p.to=to;
  }
});
window.addEventListener('pointerup',e=>{
  const p=pointer;
  if(!p || e.pointerId!==p.id)return;
  if(!p.hand){pointer=null;return;}
  ignoreClickUntil=performance.now()+200;
  const action=destination(p,e.clientX,e.clientY);
  const origin=new Map([...p.hand.children].map(el=>[el.dataset.id,el.getBoundingClientRect()]));
  cancelGesture();
  clearChoice();
  if(action)perform(action,origin);
});
window.addEventListener('pointercancel',()=>{cancelGesture();clearChoice();});
window.addEventListener('blur',cancelGesture);
playArea.addEventListener('click',e=>{
  if(busy || (e.detail && performance.now()<ignoreClickUntil))return;
  const control=e.target.closest('button');
  if(!control)return clearChoice();
  if(control.dataset.draw)return draw(control.dataset.draw==='1');
  if(control.closest('#table'))handleCard(control,e);
});
table.addEventListener('contextmenu',e=>{
  if(e.target.closest('.stock') && game.state.mode==='klondike'){
    e.preventDefault();
    draw(true);
  }
});
