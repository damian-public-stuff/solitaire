'use strict';
const modes={klondike:'Klondike',freecell:'FreeCell',spider:'Spider'};
const felts={green:['Evergreen','#16755a'],blue:['Midnight','#24567f'],wine:['Burgundy','#832f43'],slate:['Graphite','#475566']};
const panel=$('#panel'), content=$('#content');
let storage=null, prefs={};
try{
  storage=window.localStorage;
  prefs=JSON.parse(storage.getItem('solitaire.appearance') || '{}') || {};
} catch {}
const settings={
  deck:CardArt.decks.find(d=>d.id===prefs.deck)?.id || CardArt.decks[0].id,
  felt:Object.hasOwn(felts,prefs.felt)?prefs.felt:'green',
  flat:prefs.flat===true,
  large:prefs.large===true,
  fullScreen:prefs.fullScreen===true,
  sound:prefs.sound!==false
};
// The first hand has a verified draw-three solution. All later random hands use crypto.
const firstHand='30049075799529427238824045727080010904484541431109879625878480152858';
let game, archiveEvents=[], replay;
let busy=false, audioContext, resizeFrame, activePanel='', recordMode, newSuits;

function setFelt(){
  const tile=document.createElement('canvas');
  tile.width=tile.height=256;
  const ctx=tile.getContext('2d'), pixels=ctx.createImageData(256,256);
  for(let i=0;i<pixels.data.length;i+=4){
    const x=(i/4)%256, y=Math.floor(i/1024);
    const v=125+(Math.random()+Math.random()-1)*97 + ((x+y)%4===0?13:0);
    pixels.data.set([v,v,v,255],i);
  }
  ctx.putImageData(pixels,0,0);
  document.body.style.setProperty('--texture','url('+tile.toDataURL()+')');
}
function applyAppearance(){
  document.body.dataset.felt=settings.felt;
  document.body.classList.toggle('flat',settings.flat);
  document.body.style.setProperty('--back','url("data:image/svg+xml,'+encodeURIComponent(CardArt.back(settings.deck))+'")');
  $('#sound').innerHTML=icon(settings.sound?'sound':'muted');
  $('#sound').title=settings.sound?'Mute sounds':'Enable sounds';
  $('#sound').setAttribute('aria-pressed',String(settings.sound));
  try{storage?.setItem('solitaire.appearance',JSON.stringify(settings));}catch{}
}
async function sound(type){
  if(!settings.sound || !window.AudioContext)return;
  try{
    const ctx=audioContext ||= new AudioContext();
    if(ctx.state==='suspended')await ctx.resume();
    if(!settings.sound || ctx.state!=='running')return;
    const t=ctx.currentTime+.025;
    if(type==='won'){
      [392,494,587,784].forEach((f,i)=>{
        const osc=ctx.createOscillator(), gain=ctx.createGain(), start=t+i*.12;
        osc.frequency.value=f;osc.connect(gain).connect(ctx.destination);
        gain.gain.setValueAtTime(.0001,start);
        gain.gain.exponentialRampToValueAtTime(.065,start+.025);
        gain.gain.exponentialRampToValueAtTime(.0001,start+.7);
        osc.start(start);osc.stop(start+.75);
      });
      return;
    }
    const buffer=ctx.createBuffer(1,Math.floor(ctx.sampleRate*.105),ctx.sampleRate);
    const samples=buffer.getChannelData(0);
    for(let i=0;i<samples.length;i++)samples[i]=Math.random()*2-1;
    for(let k=0;k<(type==='draw'?3:1);k++){
      const src=ctx.createBufferSource(), filter=ctx.createBiquadFilter(), gain=ctx.createGain();
      const start=t+.035*k;
      src.buffer=buffer;
      filter.type='bandpass';filter.frequency.value=1100+Math.random()*430;
      gain.gain.setValueAtTime(.0001,start);
      gain.gain.linearRampToValueAtTime(.09,start+.012);
      gain.gain.exponentialRampToValueAtTime(.0001,start+.095);
      src.connect(filter).connect(gain).connect(ctx.destination);
      src.start(start);
    }
  }catch{}
}
function timeText(ms,precise=false){
  const s=Math.floor(ms/1000),two=n=>String(n).padStart(2,'0');
  return (s>=3600?Math.floor(s/3600)+':':'')+two(Math.floor(s/60)%60)+':'+two(s%60)+(precise?'.'+String(ms%1000).padStart(3,'0'):'');
}
function updateTime(){
  const text=timeText(game.elapsed);
  if($('#time').textContent!==text)$('#time').textContent=text;
}
function findFinish(s){
  // Offer only a complete, replayable sequence of legal foundation transfers.
  if(s.mode==='spider'||s.stock.length||s.tableau.some(p=>p.some(c=>!c.up)))return [];
  const seq=[];
  while(s.foundations.some(p=>p.length<13)){
    const move=Solitaire.moves(s).find(a=>a.type==='move'&&a.to[0]==='f');
    if(!move)return [];
    seq.push(move);
    s=Solitaire.apply(s,move);
  }
  return seq;
}
function refreshHUD(){
  const s=game.state;
  document.title=modes[s.mode]+' · Solitaire';
  document.querySelectorAll('nav button').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.mode===s.mode)));
  updateTime();
  $('#moves').textContent=game.count;
  $('#undo').disabled=!game.canUndo || busy;
  $('#redo').disabled=!game.canRedo || busy;
  $('#hint').disabled=game.result!=='playing' || busy;
  finishSequence=busy?[]:findFinish(s);
  const special=$('#special');
  special.innerHTML='';
  if(game.result!=='playing'){
    special.innerHTML='<button class="small-action win-now" data-open="end">'+(game.result==='won'?'You won!':'No moves left')+' · See result</button>';
  } else if(finishSequence.length){
    special.innerHTML='<button class="small-action win-now" id="finish">'+icon('play')+'Finish game</button>';
  } else if(s.mode==='freecell'){
    const r=game.stats(s.mode);
    special.innerHTML='<button data-open="identity" class="small-action">CRC '+s.crc+' '+icon('info')+'</button><button class="small-action" data-open="records">W/L '+r.wins+' : '+r.losses+'</button>';
  } else if(s.mode==='spider'){
    special.innerHTML='<button class="small-action" data-open="deal">'+s.suits+' suit'+(s.suits===1?'':'s')+' · '+s.completed.length+' of 8 runs '+icon('info')+'</button>';
  } else if(game.assisted){
    special.innerHTML='<button data-open="records" class="small-action">Draw 1 used · Separate records '+icon('info')+'</button>';
  }
}
function perform(action,origin){
  const wasStandard=!game.assisted;
  if(busy || atHome() || panel.open || !game.play(action))return false;
  message(wasStandard&&game.assisted?'Draw 1 used. This deal is now separate from your Draw 3 records.':'',4300);
  sound(game.result==='won'?'won':action.type);
  renderTable(action.type,origin);
  if(game.result!=='playing')showPanel('end');
  return true;
}
async function finishGame(){
  if(busy || !finishSequence.length)return;
  const sequence=finishSequence;
  busy=true;
  try{
    for(const a of sequence){
      if(!game.play(a))break;
      renderTable('move');
      if(!reduceMotion.matches)await new Promise(resolve=>setTimeout(resolve,75));
    }
  } finally {busy=false;refreshHUD();}
  if(game.result!=='playing'){sound('won');showPanel('end');}
}
function recordLine(r){
  if(!r)return '<span class="none">—</span>';
  const sub=recordMode==='spider'?r.suits+' suit'+(r.suits>1?'s':''):recordMode==='klondike'?r.overrides+' single draws':'CRC '+r.crc;
  return '<div class="record-value"><strong>'+timeText(r.ms,true)+'</strong><small>'+r.moves+' moves · '+sub+'</small></div>';
}
function replayView(){
  const progress=game.progress(replay.mode);
  const replacing=progress?.started && progress.result==='playing';
  return '<p>'+modes[replay.mode]+(replay.mode==='spider'?' · '+replay.suits+' suits':'')+'</p><div class="code">'+replay.number+'</div>'+
    (replacing?'<p class="note">Your current '+modes[replay.mode]+' game will be marked abandoned.</p>':'')+
    '<div class="buttons"><button class="secondary" data-open="records">Back</button><button id="confirm-replay" class="primary">Deal again</button></div>';
}
function identityView(){
  const s=game.state;
  const how=s.mode==='spider'?'104 physical cards, with each copy numbered separately':'52 distinct cards';
  return '<div class="data-row"><span>'+modes[s.mode]+'</span><strong>CRC-32 · '+s.crc+'</strong></div>'+
    '<h2>Deal number</h2><div class="code" id="number">'+s.number+'</div>'+
    '<h2>Possible shuffles</h2><div class="code">'+Solitaire.total(s.mode,s.suits)+'</div>'+
    '<p class="note">The number is this shuffle’s position among all orders of '+how+', starting at 1. Use it to replay the deal here. The CRC is a short checksum and can repeat.</p>'+
    '<div class="buttons"><button class="secondary" data-open="deal">New deal</button><button id="copy" class="primary">'+icon('copy')+'Copy number</button></div>';
}
function decksView(){
  const decks=CardArt.decks.map(d=>'<button class="deck" data-deck="'+d.id+'" aria-pressed="'+(settings.deck===d.id)+'"><span class="sample">'+CardArt.back(d.id)+'</span>'+d.name+'</button>').join('');
  const colors=Object.entries(felts).map(([id,[name,value]])=>'<button data-felt="'+id+'" class="swatch" title="'+name+'" aria-label="'+name+'" style="background:'+value+'" aria-pressed="'+(settings.felt===id)+'">'+(settings.felt===id?icon('check'):'')+'</button>').join('');
  return '<div class="decks">'+decks+'</div><div class="data-row"><span>Table felt</span><div class="swatches">'+colors+'</div></div>'+
    '<div class="data-row"><span>Card faces</span><div class="choices narrow"><button data-print="classic" aria-pressed="'+(!settings.large)+'">Auto</button><button data-print="large" aria-pressed="'+settings.large+'">Large</button></div></div>'+
    '<div class="data-row"><span>Table angle</span><div class="choices narrow"><button data-angle="3d" aria-pressed="'+(!settings.flat)+'">3D</button><button data-angle="flat" aria-pressed="'+settings.flat+'">Flat</button></div></div>'+
    '<button class="primary wide" data-close>Done</button>';
}
function dealView(){
  const s=game.state;
  const suits=[1,2,4].map(n=>'<button data-suits="'+n+'" aria-pressed="'+(newSuits===n)+'">'+n+' suit'+(n===1?'':'s')+'</button>').join('');
  return '<p class="lead">'+modes[s.mode]+' · '+game.count+' moves · '+timeText(game.elapsed)+'</p>'+
    (s.mode==='spider'?'<h2>Difficulty</h2><div class="choices">'+suits+'</div>':'')+
    '<button class="primary wide" id="random">'+icon('shuffle')+'Shuffle and deal</button>'+
    '<button class="secondary wide" id="restart">'+icon('reset')+'Restart this deal</button>'+
    '<details><summary>Play a numbered deal</summary><form id="number-form"><label for="deal-input">Deal number from this game</label><textarea id="deal-input" rows="3" maxlength="180" spellcheck="false" inputmode="numeric" required></textarea><div id="input-error" role="alert"></div><button type="submit" class="secondary wide">Play this number</button></form></details>'+
    '<button class="link" data-open="identity">Current deal · CRC '+s.crc+' '+icon('arrow')+'</button>'+
    (game.result==='playing'&&game.count?'<p class="note">A new deal replaces this game without recording a loss.</p>':'');
}
let guideMode='klondike';
function boardAdvice(){
  const s=game.state;
  if(game.result!=='playing')return 'This deal has ended. Choose New deal to play again.';
  if(s.mode==='freecell'){
    const open=s.cells.filter(col=>!col.length).length;
    const empty=s.tableau.filter(col=>!col.length).length;
    return 'You have '+open+' free '+(open===1?'cell':'cells')+' and '+empty+' empty '+(empty===1?'column':'columns')+
      '. With that space, you can carry up to '+((open+1)*2**empty)+' cards onto a matching card'+
      (empty?', or '+((open+1)*2**(empty-1))+' into an empty column':'')+'.';
  }
  if(s.mode==='spider'){
    const empty=s.tableau.map((col,i)=>col.length?null:i+1).filter(Boolean);
    const lead=s.suits+' suit'+(s.suits===1?'':'s')+' · '+s.completed.length+' of 8 runs cleared. ';
    if(!s.stock.length)return lead+'No more rows to deal. Use empty columns to separate and rebuild your runs.';
    if(empty.length && Solitaire.canDealSpider(s))return lead+'Fewer than ten cards remain on the table. You can deal a row even with empty columns.';
    return lead+(empty.length?'Fill '+(empty.length===1?'column ':'columns ')+empty.join(', ')+' before dealing again.':'All columns are occupied. You can deal another row from the stock at the top left.');
  }
  return s.stock.length?s.stock.length+' cards remain in the stock. Draw 1 takes only the next card. The following click on the stock draws three again.':
    s.waste.length?'The stock is empty. Click the circular arrow to recycle the waste.':'The stock and waste are empty. Focus on exposing hidden cards and building foundations.';
}
function helpView(){
  const mode=guideMode;
  const lessons={
    freecell:{
      cards:[[8,3],[7,2],[6,0]],
      example:'A red 7 goes on a black 8. A black 6 can go on that 7. You can move the group if there’s room to move the cards one at a time.',
      steps:[
        ['1. Find the aces','Move exposed aces to the four suit spaces at the top right. Build each suit up to its king. Complete all four to win.'],
        ['2. Uncover the cards you need','Move the bottom card of a column onto a card one rank higher in the opposite color. Any card can start an empty column.'],
        ['3. Use the four free cells','Park one card in each top-left space to uncover cards below it. Return it to a column or send it to a foundation when you can.'],
        ['4. Keep some space open','With two open cells you can move a run of three. Each spare empty column doubles your capacity. The destination itself doesn’t count.']
      ]
    },
    spider:{
      cards:[[9,3],[8,3],[7,2]],
      example:'The 7 of hearts can sit on the 8 of spades. To move them together, both cards must be the same suit. Move the 7 away to free the spades.',
      steps:[
        ['1. Build down from king to ace','Place an exposed card on one rank higher, in any suit. A complete king-to-ace run of one suit leaves the table automatically. Clear eight runs to win.'],
        ['2. Move suited runs together','Drag from the highest card in a descending run of the same suit. You can move any single card or suited run to an empty column.'],
        ['3. Deal from the stock','Fill every column first, unless fewer than ten cards remain on the table. Click the stock or press Space to deal one card to each column.'],
        ['4. Pick your difficulty','Start with one suit. New deal also lets you choose two or four suits, where separating mixed runs takes more planning.']
      ]
    },
    klondike:{
      cards:[[10,2],[9,0],[8,1]],
      example:'Move the black 9 onto the red 10. The red 8 can follow it. Pick up the 9 to move both cards together.',
      steps:[
        ['1. Start with the aces','Build each top-right foundation up in one suit from ace to king. Complete all four to win.'],
        ['2. Turn over hidden cards','Stack cards in descending order, alternating colors. Move a card or a whole ordered run. Only a king or a run starting with a king fills an empty column.'],
        ['3. Draw from the stock','Click the stack or press Space to draw three. Only the top waste card can move. Recycle the waste when the stock is empty. A short final packet still counts as Draw 3.'],
        ['4. Keep a standard score','Draw 1, right-click, Shift-click and the 1 key take a single card. Using one of these overrides moves the entire deal into separate Draw 1 records, even if you undo it. Hints use Draw 3 only.']
      ]
    }
  };
  const lesson=lessons[mode];
  return '<div class="lesson"><div class="lesson-sample" aria-hidden="true">'+lesson.cards.map(([rank,suit],i)=>CardArt.face(rank,suit,settings.deck,i<2)).join('')+'</div><p>'+lesson.example+'</p></div>'+
    lesson.steps.map(([title,body])=>'<div class="lesson-step"><h2>'+title+'</h2><p>'+body+'</p></div>').join('')+
    (atHome()?'<button class="primary wide" data-guide-play="'+mode+'">'+(game.progress(mode)?.started&&game.progress(mode).result==='playing'?'Resume ':'Play ')+modes[mode]+'</button>':
      '<p class="board-advice"><b>On your table</b><br>'+boardAdvice()+'</p>'+
      (game.result==='playing'?'<button class="secondary wide" id="guided-hint">'+icon('hint')+'Show a move on my table</button>':'')+
      '<button class="link" id="choose-again">Choose a different game '+icon('arrow')+'</button>')+
    '<details><summary>Controls & shortcuts</summary><p>Drag a card or run, or tap it and then a highlighted destination. Tap the same card twice for an automatic move. Use Tab and Enter to select with the keyboard.</p>'+
    '<div class="keys"><span>Undo / redo</span><kbd>Ctrl Z / Ctrl Y</kbd><span>Hint</span><kbd>H</kbd><span>New deal</span><kbd>N</kbd><span>Help</span><kbd>?</kbd><span>Cancel selection</span><kbd>Esc</kbd></div><br></details>'+
    (atHome()?'':'<button data-open="identity" class="link">View this deal’s number and CRC '+icon('arrow')+'</button>');
}
function blockedView(){
  const standard=game.state.mode==='klondike';
  const rules=standard?' using Draw 3':'';
  const text='Every available route'+rules+' leads back to positions with no way to finish.';
  const next=game.assisted?'You can undo or keep playing with the override. This deal is outside your Draw 3 records.':
    'Undo to try an earlier choice, or record a loss to end this game. Nothing has been counted yet.';
  return '<p>'+text+'</p><p>'+next+'</p><div class="buttons">'+
    (game.canUndo?'<button id="loop-undo" class="secondary">'+icon('undo')+'Undo</button>':'')+
    (game.assisted?'<button class="primary" data-close>Keep playing</button>':'<button id="record-loss" class="primary">Record loss</button>')+'</div>';
}
function resultView(){
  const win=game.result==='won';
  const stats=game.stats(game.state.mode);
  const best=win?stats.fastWin:stats.fastLoss;
  const text=win?'Every card is home.':'No way forward remains under these rules.';
  return '<div class="result">'+icon(win?'trophy':'decks')+'<p>'+text+'</p><strong>'+timeText(game.elapsed,true)+'</strong><p>'+game.count+' moves · '+modes[game.state.mode]+'</p>'+
    (game.assisted?'<span class="best">Recorded separately under Draw 1</span>':best?.ms===game.elapsed?'<span class="best">Personal best · Fastest '+(win?'win':'loss')+'</span>':'')+'</div>'+
    '<button class="primary wide" id="random">'+icon('shuffle')+'Play another</button>'+
    '<div class="buttons"><button class="secondary" id="restart">Replay</button><button class="secondary" data-open="records">Records</button></div>';
}
function showPanel(name,keep=false){
  if(busy)return;
  if(!keep){recordMode=game.state.mode;newSuits=game.state.suits;resetRecords();}
  if(name==='records'&&!keep && game.assisted)recordVariant='override';
  message('');
  clearChoice();
  cancelGesture();
  game.pause();
  activePanel=name;
  const titles={records:'Records',decks:'Decks & table',identity:'Deal details',deal:'New deal',help:'How to play '+modes[game.state.mode],end:game.result==='won'?'You won!':'No moves left'};
  titles.repeat='Replay this deal?';
  titles.blocked=game.state.mode==='klondike'?'Draw 3 dead end':'Dead end';
  if(name==='help'){
    if(!atHome())guideMode=game.state.mode;
    titles.help='How to play '+modes[guideMode];
  }
  const views={records:showRecords,decks:decksView,identity:identityView,deal:dealView,help:helpView,end:resultView,repeat:replayView,blocked:blockedView};
  $('#dialog-title').textContent=titles[name];
  content.innerHTML=views[name]();
  panel.dataset.panel=name;
  if(!panel.open)panel.showModal();
  panel.scrollTop=0;
}
function syncClock(){
  if(!game)return;
  if(document.hidden || panel.open || atHome())game.pause();
  else game.resume();
}
function startHand(){
  document.body.classList.remove('at-home');
  panel.close();
  sound('draw');
  renderTable('start');
  if(game.result!=='playing')showPanel('end');
}
function navigateHistory(redo){
  if(busy || panel.open)return;
  if(redo?game.redo():game.undo()){
    sound('move');
    message('');
    renderTable(redo?'redo':'history');
  }
}
async function copyDeal(b){
  try{
    await navigator.clipboard.writeText(game.state.number);
    b.textContent='Copied';
  }catch{
    const range=document.createRange();
    range.selectNodeContents($('#number'));
    const sel=window.getSelection();
    sel.removeAllRanges();sel.addRange(range);
    b.textContent=document.execCommand('copy')?'Copied':'Press Ctrl+C';
  }
}
panel.addEventListener('close',syncClock);
panel.addEventListener('click',e=>{
  if(e.target!==panel)return;
  const t=panel.getBoundingClientRect();
  if(e.clientX<t.left||e.clientX>t.right||e.clientY<t.top||e.clientY>t.bottom)panel.close();
});
panel.addEventListener('submit',e=>{
  e.preventDefault();
  const value=$('#deal-input').value.trim();
  if(game.newDeal(newSuits,value))startHand();
  else $('#input-error').textContent='Enter a whole number from 1 to '+Solitaire.total(game.state.mode,newSuits)+'.';
});
document.addEventListener('click',async e=>{
  const b=e.target.closest('button');
  if(!b || busy || !game)return;
  const data=b.dataset;
  if(b.id==='loop-undo'){
    panel.close();
    return navigateHistory(false);
  }
  if(b.id==='record-loss'){
    if(game.state===blockedState && game.recordDeadEnd()){
      renderTable();
      showPanel('end');
    }else{
      panel.close();
      message('The position changed. No loss was recorded.');
    }
    return;
  }
  if(data.guide){guideMode=data.guide;return showPanel('help');}
  if(data.guidePlay){panel.close();return playChoice(data.guidePlay);}
  if(b.id==='guided-hint'){panel.close();return showHint();}
  if(b.id==='choose-again'){panel.close();return showHome();}
  if(data.play)return playChoice(data.play);
  if(b.id==='brand')return showHome();
  if(data.replay){
    replay={mode:recordMode,number:data.replay,suits:Number(data.countSuits)};
    return showPanel('repeat',true);
  }
  if(b.id==='confirm-replay'){
    game.switchMode(replay.mode);
    if(game.newDeal(replay.suits,replay.number))startHand();
    return;
  }
  if(data.days!==undefined){
    recordDays=Number(data.days);historyLimit=12;
    return showPanel('records',true);
  }
  if(b.id==='show-more'){
    historyLimit+=12;
    const offset=panel.scrollTop;
    showPanel('records',true);panel.scrollTop=offset;return;
  }
  if(data.mode && data.mode!==game.state.mode){
    message('');
    game.switchMode(data.mode);
    renderTable('start');
    if(game.result!=='playing')showPanel('end');
    return;
  }
  if(data.open)return showPanel(data.open);
  if(data.close!==undefined || b.id==='close')return panel.close();
  if(data.record){
    recordMode=data.record;
    recordVariant='all';historyLimit=12;
    showPanel('records',true);
    return content.querySelector('[data-record="'+recordMode+'"]').focus();
  }
  if(data.suits){
    newSuits=Number(data.suits);
    content.querySelectorAll('[data-suits]').forEach(el=>el.setAttribute('aria-pressed',String(el===b)));
    return;
  }
  if(data.deck||data.felt||data.angle||data.print){
    if(data.deck)settings.deck=data.deck;
    if(data.felt)settings.felt=data.felt;
    if(data.angle)settings.flat=data.angle==='flat';
    if(data.print)settings.large=data.print==='large';
    applyAppearance();
    if(atHome())showHome();else renderTable();
    const attr=data.deck?'deck':data.felt?'felt':data.print?'print':'angle';
    showPanel('decks',true);
    content.querySelector('[data-'+attr+'="'+data[attr]+'"]').focus({preventScroll:true});
    return;
  }
  switch(b.id){
    case 'random': if(game.newDeal(newSuits))startHand();break;
    case 'restart': if(game.restart())startHand();break;
    case 'copy': await copyDeal(b);break;
    case 'sound': settings.sound=!settings.sound;applyAppearance();sound('move');break;
    case 'expand':
      if(!SolitaireStorage.desktop && !document.fullscreenElement && fullScreenDisplay.matches){
        message('Chrome is in browser full screen. Press F11 or hold Esc to restore the window.',4800);
      }else await setExpanded(!expanded());
      break;
    case 'undo': navigateHistory(false);break;
    case 'redo': navigateHistory(true);break;
    case 'hint': showHint();break;
    case 'finish': await finishGame();break;
  }
});
document.addEventListener('keydown',e=>{
  if(!game || atHome() || panel.open || busy || e.altKey || e.repeat)return;
  const k=e.key.toLowerCase();
  if(e.ctrlKey || e.metaKey){
    if(k==='z'||k==='y'){e.preventDefault();navigateHistory(k==='y'||e.shiftKey);}
    return;
  }
  switch(k){
    case 'escape':
      if(expanded()&&!pointer&&!selection)setExpanded(false);
      cancelGesture();clearChoice();message('');break;
    case 'f11':
      if(SolitaireStorage.desktop){e.preventDefault();setExpanded(!expanded());}
      break;
    case 'h':showHint();break;
    case 'n':showPanel('deal');break;
    case '?':showPanel('help');break;
    case '1':if(game.state.mode==='klondike')draw(true);break;
    case ' ':
      if(e.target.closest('button:focus-visible'))return;
      e.preventDefault();draw(e.shiftKey);break;
  }
});
const fullScreenDisplay=matchMedia('(display-mode: fullscreen)');
let desktopFullScreen=false, pageFullScreen=false, verifyScreenTimer;
function expanded(){
  return SolitaireStorage.desktop ? desktopFullScreen : fullScreenDisplay.matches;
}
function reflectExpansion(){
  const enabled=expanded();
  const browserControlled=enabled && !SolitaireStorage.desktop && !document.fullscreenElement;
  const b=$('#expand');
  b.innerHTML=icon(enabled?'shrink':'expand');
  b.title=browserControlled?'Exit browser full screen (F11)':enabled?'Exit full screen':'Full screen';
  b.setAttribute('aria-label',b.title);
  b.setAttribute('aria-pressed',String(enabled));
}
function preferExpansion(enabled){
  settings.fullScreen=enabled;
  try{storage?.setItem('solitaire.appearance',JSON.stringify(settings));}catch{}
}
function screenUnavailable(){
  preferExpansion(false);
  reflectExpansion();
  message('Chrome kept the window at its current size. Press F11 for browser full screen.',5200);
}
function syncFullScreen(){
  clearTimeout(verifyScreenTimer);
  reflectExpansion();
  if(SolitaireStorage.desktop)return;
  if(!document.fullscreenElement){
    if(pageFullScreen && !document.hidden)preferExpansion(false);
    pageFullScreen=false;
    return;
  }
  if(fullScreenDisplay.matches){
    pageFullScreen=true;
    preferExpansion(true);
    return;
  }
  // Chrome may grant fullscreen only within a captured tab. Give the window
  // transition time to finish, then unwind that partial state if necessary.
  verifyScreenTimer=setTimeout(async()=>{
    if(!document.fullscreenElement || fullScreenDisplay.matches)return;
    await document.exitFullscreen().catch(()=>{});
    screenUnavailable();
  },650);
}
async function setExpanded(enabled){
  if(SolitaireStorage.desktop){
    window.chrome.webview.postMessage(enabled?'enter-fullscreen':'leave-fullscreen');
    return;
  }
  if(!enabled){
    preferExpansion(false);
    message('');
    if(document.fullscreenElement)await document.exitFullscreen().catch(()=>message('Press Esc to exit full screen.'));
    reflectExpansion();
    return;
  }
  // Keep the native request inside the click handler, before any async work.
  try{
    await document.documentElement.requestFullscreen({navigationUI:'hide'});
    syncFullScreen();
  }catch{
    screenUnavailable();
  }
}
document.addEventListener('fullscreenchange',syncFullScreen);
fullScreenDisplay.addEventListener('change',syncFullScreen);
reflectExpansion();
if(SolitaireStorage.desktop){
  window.chrome.webview.addEventListener('message',e=>{
    if(e.data!=='fullscreen-on'&&e.data!=='fullscreen-off')return;
    desktopFullScreen=e.data==='fullscreen-on';
    preferExpansion(desktopFullScreen);
    reflectExpansion();
  });
}
document.addEventListener('visibilitychange',syncClock);
window.addEventListener('pagehide',()=>game?.pause());
window.addEventListener('pageshow',syncClock);
window.addEventListener('resize',()=>{
  cancelAnimationFrame(resizeFrame);
  resizeFrame=requestAnimationFrame(()=>{if(game&&!atHome())renderTable();});
});
setFelt();
applyAppearance();
function storageIssue(text){
  const alert=$('#save-status');
  alert.hidden=false;
  alert.textContent=text;
}
async function openGame(){
  let saveStore;
  try{
    saveStore=await SolitaireStorage.open(storageIssue);
    archiveEvents=saveStore.events;
  }catch(e){
    console.error('Could not load Solitaire history.',e);
  }
  game=new GameSession(saveStore,firstHand,true);
  document.body.classList.remove('loading');
  showHome();
  if(settings.fullScreen && SolitaireStorage.desktop)setExpanded(true);
  function checkSave(){
    if(!game.persistent)storageIssue('Unable to save. Close other copies and reopen the game. Changes here are temporary.');
  }
  checkSave();
  setInterval(()=>{checkSave();if(!atHome())updateTime();},500);
  setInterval(()=>{if(!atHome() && !document.hidden && game.count && game.result==='playing')game.save();},15000);
}
void openGame();
