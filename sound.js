'use strict';
function createSound(Audio, enabled) {
  let audioContext;
async function sound(type){
  if(!enabled() || !Audio)return;
  try{
    const ctx=audioContext ||= new Audio();
    if(ctx.state==='suspended')await ctx.resume();
    if(!enabled() || ctx.state!=='running')return;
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

  return sound;
}
if (typeof module !== 'undefined' && module.exports) module.exports = createSound;
