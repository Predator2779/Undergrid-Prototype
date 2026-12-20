const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const test = require("node:test");
const vm = require("node:vm");

const source = fs.readFileSync(path.join(__dirname, "capture.js"), "utf8");
const bridge = fs.readFileSync(path.join(__dirname, "../../Assets/Plugins/WebGL/UndergridPerformance.jslib"), "utf8");

function setup() {
  let now = 0;
  let focused = false;
  let callback;
  const canvas = { width: 1280, height: 720, getBoundingClientRect: () => ({ width: 1280, height: 720 }) };
  const document = {
    visibilityState: "visible", hasFocus: () => focused,
    querySelector: () => canvas, addEventListener() {}
  };
  const window = { devicePixelRatio: 1, addEventListener() {} };
  const LibraryManager = { library: {} };
  const context = vm.createContext({
    window, document, navigator: { userAgent: "stand test" },
    performance: { now: () => now }, requestAnimationFrame: next => { callback = next; },
    LibraryManager, mergeInto: Object.assign, HEAPU8: { length: 65536 }
  });
  vm.runInContext(source, context);
  vm.runInContext(bridge, context);
  return {
    capture: window.undergridPerformance,
    phase: (...values) => LibraryManager.library.UndergridPerformancePhases(...values),
    focus: value => { focused = value; },
    raf: timestamp => {
      now = timestamp;
      callback(timestamp);
    },
    sample: (frame, gameSeconds, x) =>
      LibraryManager.library.UndergridPerformanceFrame(frame, gameSeconds, x, 0, 3, 20, 97, 10, 2, 1, 0, 0, 640)
  };
}

test("captures long display frames and measures the shortest distance across a sector seam", () => {
  const run = setup();
  run.capture.start({ scenario: "S04", preset: "dense", revision: "test", warmupSeconds: 0.05, measureSeconds: 0.15 });
  run.raf(0);
  run.focus(true);
  run.raf(50);
  run.raf(100);
  run.sample(11, 1, 639);
  run.raf(116);
  run.sample(12, 1.016, -639);
  run.raf(232);
  run.raf(250);

  const result = run.capture.report();
  assert.deepEqual(Array.from(result.frameMs), [16, 116, 18]);
  assert.equal(result.displayFrames.p50Ms, 18);
  assert.equal(result.displayFrames.p99Ms, 116);
  assert.equal(result.displayFrames.over100Ms, 1);
  assert.equal(result.game.distance, 2);
  assert.equal(result.game.peakWasmReservedBytes, 65536);
  assert.equal(result.issues.length, 0);
});

test("flags display-only captures and focus loss", () => {
  const run = setup();
  run.focus(true);
  run.capture.start({ scenario: "S01", preset: "standard", revision: "test", warmupSeconds: 0, measureSeconds: 0.1 });
  run.raf(10);
  run.focus(false);
  run.raf(25);
  run.focus(true);
  run.raf(120);

  const result = run.capture.report();
  assert.equal(result.game, null);
  assert.equal(result.issues.length, 2);
});

test("optionally records measured phases with the original game frame number", () => {
  const run = setup();
  run.focus(true);
  run.capture.start({ scenario: "S03", preset: "dense", revision: "test", warmupSeconds: 0,
    measureSeconds: 0.1, phaseTimings: true });
  run.raf(10);
  run.sample(41, 2, 0);
  run.phase(40, 5, 10, 0, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7);
  run.raf(110);

  const result = run.capture.report();
  assert.equal(result.phaseColumns.length, 16);
  assert.equal(result.phaseColumns[2], "regions");
  assert.equal(result.phases[0], 40);
  assert.equal(result.phases[2], 10);
  assert.equal(result.phases[15], 7);
  assert.equal(result.phases.length, 16);
});
