const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');

test('audio waits for resume and honors mute while pending', async () => {
  const source = fs.readFileSync(require.resolve('./app.js'), 'utf8');
  const body = source.slice(source.indexOf('async function sound(type)'), source.indexOf('function timeText('));
  let finish, scheduled = 0;
  class AudioContext {
    constructor() { this.state = 'suspended'; this.currentTime = 1; this.sampleRate = 100; }
    resume() { return new Promise(resolve => { finish = () => { this.state = 'running'; resolve(); }; }); }
    createBuffer() { return {getChannelData: () => new Float32Array(10)}; }
    createBufferSource() { return {connect() { return this; }, start(t) { assert.ok(t >= 1.025); scheduled++; }}; }
    createBiquadFilter() { return {frequency: {}, connect() { return this; }}; }
    createGain() { return {gain: {setValueAtTime(){}, linearRampToValueAtTime(){}, exponentialRampToValueAtTime(){}}, connect() { return this; }}; }
  }
  const scope = {window:{AudioContext}, AudioContext, settings:{sound:true}, audioContext:null, Math};
  vm.runInNewContext(body, scope);
  let pending = scope.sound('move');
  assert.equal(scheduled, 0);
  scope.settings.sound = false;
  finish(); await pending;
  assert.equal(scheduled, 0);
  scope.settings.sound = true;
  await scope.sound('move');
  assert.equal(scheduled, 1);
  scope.settings.sound = false;
  await scope.sound('move');
  assert.equal(scheduled, 1);
});
