'use strict';
const home = $('#home');
const atHome = () => document.body.classList.contains('at-home');
let recordDays=0, recordVariant='all', historyLimit=12;
const pctText = (w,l) => w+l ? Math.round(100*w/(w+l))+'%' : '—';
function showHome(){
  cancelGesture();
  clearChoice();
  message('');
  document.body.classList.add('at-home');
  game.pause();
  document.title='Solitaire · Choose a game';
  const artwork={
    klondike:[[13,3],[12,2],[11,0]],
    freecell:[[1,0],[1,1],[1,3],[1,2]],
    spider:[[9,3],[8,3],[7,3]]
  };
  const labels={klondike:'Draw three · One deck',freecell:'Four free cells · One deck',spider:'One, two, or four suits'};
  $('#games').innerHTML=Object.entries(modes).map(([mode,title])=>{
    const progress=game.progress(mode);
    const resume=progress?.started && progress.result==='playing';
    const stats=game.stats(mode);
    const faces=artwork[mode].map(([rank,suit],i,all)=>{
      const offset=i-(all.length-1)/2;
      return '<span style="--i:'+offset+';--rise:'+Math.abs(offset)+'">'+CardArt.face(rank,suit,settings.deck)+'</span>';
    }).join('');
    return '<div class="choice-box"><button class="choice" data-play="'+mode+'" aria-label="'+(resume?'Resume ':'Play ')+title+'">'+
      '<span class="fan">'+faces+'</span>'+
      '<span class="choice-title">'+title+'</span><span class="choice-sub">'+(resume?progress.count+' moves · '+timeText(progress.elapsed):labels[mode])+'</span>'+
      '<span class="start-choice">'+(resume?'Resume':'Play')+icon('arrow')+'</span>'+
      '<span class="choice-stats"><span><b>'+stats.wins+'</b>Wins</span><span><b>'+stats.losses+'</b>Losses</span><span><b>'+pctText(stats.wins,stats.losses)+'</b>Win rate</span></span></button>'+
      '<button class="game-guide" data-guide="'+mode+'" title="How to play '+title+'" aria-label="How to play '+title+'">'+icon('help')+'</button></div>';
  }).join('');
  home.scrollTop=0;
}
function playChoice(mode){
  if(atHome() && settings.fullScreen && !expanded())setExpanded(true);
  if(!game.switchMode(mode))return;
  sound('draw');
  if(game.result!=='playing')game.newDeal(game.state.suits);
  document.body.classList.remove('at-home');
  syncClock();
  renderTable('start');
  if(game.result!=='playing')showPanel('end');
}
function variantText(row){
  switch(row.mode){
    case 'spider':return row.suits+' suit'+(row.suits===1?'':'s');
    case 'klondike':return row.overrides===0?'Draw three':row.overrides+' single draw'+(row.overrides===1?'':'s');
    default:return 'FreeCell';
  }
}
function historyView(rows){
  if(!rows.length)return '<p class="note">Your game history will appear here after you finish or replace a game.</p>';
  const list=rows.slice(0,historyLimit).map(row=>{
    const date=new Date(row.endedAt).toLocaleString('en-US',{month:'short',day:'numeric',year:'numeric',hour:'numeric',minute:'2-digit'});
    const result={won:'Won',lost:'Lost',abandoned:'Abandoned'}[row.result];
    return '<details class="history-row"><summary><span class="outcome '+row.result+'">'+result+'</span><span>'+date+'</span><strong>'+timeText(row.ms)+'</strong>'+icon('arrow')+'</summary>'+
      '<p>'+variantText(row)+' · '+row.moves+' moves · '+row.hints+' hints · '+row.undos+' undos</p>'+
      '<small>CRC-32 '+row.crc+' · Deal number</small><div class="code">'+row.number+'</div>'+
      '<button class="link" data-replay="'+row.number+'" data-count-suits="'+row.suits+'">Use this number '+icon('arrow')+'</button></details>';
  }).join('');
  return list+(rows.length>historyLimit?'<button class="link" id="show-more">Show more games</button>':'');
}
function trendChart(days){
  const peak=Math.max(1,...days.map(d=>d.wins+d.losses));
  const label=day=>new Date(day.date+'T12:00:00').toLocaleDateString('en-US',{month:'short',day:'numeric'});
  const bars=days.map(d=>{
    const alt=label(d)+', '+d.wins+' wins and '+d.losses+' losses';
    return '<span role="img" aria-label="'+alt+'" title="'+alt+'"><i style="height:'+100*d.wins/peak+'%"></i><i style="height:'+100*d.losses/peak+'%"></i></span>';
  }).join('');
  return '<div class="chart-head"><span>Daily results</span><small>Wins</small><small>Losses</small></div><div class="daily">'+bars+'</div>'+
    '<div class="axis"><span>'+label(days[0])+'</span><span>Today</span></div>';
}
function showRecords(){
  const variant=recordMode==='klondike' && recordVariant==='all'?'standard':recordVariant;
  const all=recordDays===0&&(variant==='all'||variant==='standard');
  const info=Trends.summarize([...archiveEvents,...game.events],recordMode,variant,recordDays);
  const stats=all?game.stats(recordMode):info;
  const tabs=Object.entries(modes).map(([id,name])=>'<button data-record="'+id+'" aria-pressed="'+(id===recordMode)+'">'+name+'</button>').join('');
  const windows=[[0,'Lifetime'],[7,'7 days'],[30,'30 days']].map(([n,label])=>'<button data-days="'+n+'" aria-pressed="'+(recordDays===n)+'">'+label+'</button>').join('');
  const variants=recordMode==='klondike'?[['standard','Draw 3 only'],['override','Used Draw 1']]:
    recordMode==='spider'?[['all','All suits'],['1','1 suit'],['2','2 suits'],['4','4 suits']]:[];
  const filter=variants.length?'<select id="variant" aria-label="Rule variant">'+variants.map(([id,label])=>'<option value="'+id+'" '+(variant===id?'selected':'')+'>'+label+'</option>').join('')+'</select>':'';
  const streak=info.winStreak?info.winStreak+' won':info.lossStreak?info.lossStreak+' lost':'—';
  const metrics=[
    ['Avg. win time',info.avgWinMs===null?'—':timeText(Math.round(info.avgWinMs))],
    ['Avg. moves',info.avgMoves===null?'—':info.avgMoves.toFixed(1)],
    ['Current streak',streak],
    ['Best win streak',info.bestWinStreak],['Longest loss streak',info.bestLossStreak],['Abandoned',info.abandoned],
    ['Hints',info.hints],['Undos',info.undos],recordMode==='klondike'?['Draw 1 uses',info.overrides]:['Completed',stats.wins+stats.losses]
  ];
  const prior=all&&(stats.wins>info.wins||stats.losses>info.losses);
  return '<div class="choices">'+tabs+'</div><div class="records-filter"><div class="choices">'+windows+'</div>'+filter+'</div>'+
    '<div class="scores"><div><strong>'+stats.wins+'</strong>Wins</div><div><strong>'+stats.losses+'</strong>Losses</div><div><strong>'+pctText(stats.wins,stats.losses)+'</strong>Win rate</div></div>'+
    (recordMode==='freecell'?'<div class="data-row"><span>Win/loss ratio</span><strong>'+stats.wins+' : '+stats.losses+'</strong></div>':'')+
    '<div class="data-row"><span>'+icon('trophy')+'Fastest win</span>'+recordLine(stats.fastWin)+'</div>'+
    '<div class="data-row"><span>'+icon('clock')+'Fastest loss</span>'+recordLine(stats.fastLoss)+'</div>'+
    (prior?'<p class="note">Lifetime scores include earlier records. Dated history and streaks start with the first game logged in this version.</p>':'')+
    (recordDays?trendChart(info.daily):'')+
    '<div class="metrics">'+metrics.map(([label,value])=>'<div><b>'+value+'</b>'+label+'</div>').join('')+'</div>'+
    '<p class="note">'+(recordMode==='klondike'?'Draw 1 games are tracked separately, even after undo. ':'')+'A proven dead end can be recorded as a loss. Replacing a started game ends its streak without counting a loss.</p>'+
    '<h2>Game history</h2>'+historyView(info.rows)+
    '<p class="note">'+(game.persistent?(SolitaireStorage.desktop?'Saved in SQLite on this PC.':'Saved in this browser on this device.'):'Saving is unavailable.')+'</p>';
}
function resetRecords(){
  recordDays=0;recordVariant='all';historyLimit=12;
}
content.addEventListener('change',e=>{
  if(e.target.id!=='variant')return;
  recordVariant=e.target.value;historyLimit=12;
  showPanel('records',true);
  $('#variant').focus({preventScroll:true});
});
