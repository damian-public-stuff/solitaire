const test = require('node:test');
const assert = require('node:assert/strict');
const createSound = require('./sound');

test('audio waits for resume and honors mute while pending', async () => {
  let finish, times = [];
  class AudioContext {
    constructor() { this.state = 'suspended'; this.currentTime = 1; this.sampleRate = 100; }
    resume() { return new Promise(resolve => { finish = () => { this.state = 'running'; resolve(); }; }); }
    createBuffer() { return {getChannelData: () => new Float32Array(10)}; }
    createBufferSource() { return {connect() { return this; }, start(t) { times.push(t); }}; }
    createBiquadFilter() { return {frequency: {}, connect() { return this; }}; }
    createGain() { return {gain: {setValueAtTime(){}, linearRampToValueAtTime(){}, exponentialRampToValueAtTime(){}}, connect() { return this; }}; }
  }
  let enabled = true;
  const sound = createSound(AudioContext, () => enabled);
  let pending = sound('move');
  assert.equal(times.length, 0);
  enabled = false;
  finish(); await pending;
  assert.equal(times.length, 0);
  enabled = true;
  await sound('move');
  assert.deepEqual(times, [1.025]);
  enabled = false;
  await sound('move');
  assert.deepEqual(times, [1.025]);
  const cold = createSound(AudioContext, () => true);
  pending = cold('move');
  finish(); await pending;
  assert.deepEqual(times, [1.025, 1.025]);
});
