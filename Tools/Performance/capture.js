(() => {
  "use strict";

  const columns = [
    "wallMs", "frame", "gameSeconds", "x", "y", "speed", "cameraHalfHeight", "fuel",
    "allBodies", "activeBodies", "fixedSteps", "boost", "parked", "sectorRadius", "wasmReservedBytes",
    "previousStreamMs", "previousMaxStepMs", "previousImmediateMs", "previousQueueSize", "previousOldestFrames",
    "searches", "indexedMs", "scanMs", "misses", "examined", "candidates",
    "live", "visible", "ccd", "contacts", "poolHits", "managed", "collections", "physicsNs", "allocBytes", "reduced", "shapes"
  ];
  const phaseColumns = [
    "frame", "interest", "regions", "selectDeposit", "planRegion", "generate", "pack",
    "unpack", "preload", "immediateSections", "pendingSections", "gravity", "split", "save", "restore", "gcCollections"
  ];
  const capacity = 131072;
  const millisecondsPerSecond = 1000;
  const routeKeys = new Set([
    "KeyW", "KeyA", "KeyS", "KeyD", "KeyQ", "KeyE", "KeyC", "KeyT", "KeyG", "KeyF",
    "Space", "ShiftLeft", "ControlLeft", "ControlRight", "Escape"
  ]);
  let capture;

  function visibleAndFocused() {
    return document.visibilityState === "visible" && document.hasFocus();
  }

  function describeCanvas() {
    const canvas = document.querySelector("#unity-canvas") || document.querySelector("canvas");
    if (!canvas) return null;

    const css = canvas.getBoundingClientRect();
    return {
      cssWidth: css.width, cssHeight: css.height,
      bufferWidth: canvas.width, bufferHeight: canvas.height,
      dpr: window.devicePixelRatio
    };
  }

  function observeFrame(now) {
    const run = capture;
    if (!run || run.finished !== undefined) return;

    if (run.armedAt === undefined && visibleAndFocused()) run.armedAt = now;
    if (run.armedAt === undefined) {
      requestAnimationFrame(observeFrame);
      return;
    }

    const start = run.armedAt + run.warmupMs;
    if (!visibleAndFocused()) run.focusLost = true;

    if (now >= start && run.startedAt === undefined) {
      run.startedAt = now;
      run.canvas = describeCanvas();
    }

    if (run.startedAt !== undefined && run.previousFrame !== undefined) {
      if (run.frameCount === capacity) {
        run.overflow = true;
        finish(run, now);
        return;
      }
      run.frames[run.frameCount++] = now - run.previousFrame;
    }

    if (run.startedAt !== undefined) {
      run.previousFrame = now;
      if (now - run.startedAt >= run.measureMs) {
        finish(run, now);
        return;
      }
    }
    requestAnimationFrame(observeFrame);
  }

  // Сигнал пришёл из LateUpdate Expedition. RAF сам по себе не подтверждает работу игры.
  window.undergridPerformanceFrame = function (frame, gameSeconds, x, y, speed, zoom, fuel,
    allBodies, activeBodies, fixedSteps, boost, parked, sectorRadius, wasmReservedBytes, streamMs, stepMs, immediateMs, queueSize, ageFrames, searches, indexedMs, scanMs, misses, examined, candidates, live, visible, ccd, contacts, poolHits, managed, collections, physicsNs, allocBytes, reduced, shapes) {
    const run = capture;
    if (!run || run.startedAt === undefined || run.finished !== undefined) return;
    if (run.sampleCount === capacity) {
      run.overflow = true;
      finish(run, performance.now());
      return;
    }
    const offset = run.sampleCount++ * columns.length;
    const samples = run.samples;
    samples[offset] = performance.now() - run.startedAt;
    samples[offset + 1] = frame;
    samples[offset + 2] = gameSeconds;
    samples[offset + 3] = x;
    samples[offset + 4] = y;
    samples[offset + 5] = speed;
    samples[offset + 6] = zoom;
    samples[offset + 7] = fuel;
    samples[offset + 8] = allBodies;
    samples[offset + 9] = activeBodies;
    samples[offset + 10] = fixedSteps;
    samples[offset + 11] = boost;
    samples[offset + 12] = parked;
    samples[offset + 13] = sectorRadius;
    samples[offset + 14] = wasmReservedBytes;
    samples[offset + 15] = streamMs ?? 0;
    samples[offset + 16] = stepMs ?? 0;
    samples[offset + 17] = immediateMs ?? 0;
    samples[offset + 18] = queueSize ?? 0;
    samples[offset + 19] = ageFrames ?? 0;
    samples[offset + 20] = searches ?? 0;
    samples[offset + 21] = indexedMs ?? 0;
    samples[offset + 22] = scanMs ?? 0;
    samples[offset + 23] = misses ?? 0;
    samples[offset + 24] = examined ?? 0;
    samples[offset + 25] = candidates ?? 0;
    samples[offset + 26] = live ?? -1;
    samples[offset + 27] = visible ?? -1;
    samples[offset + 28] = ccd ?? -1;
    samples[offset + 29] = contacts ?? -1;
    samples[offset + 30] = poolHits ?? -1;
    samples[offset + 31] = managed ?? -1;
    samples[offset + 32] = collections ?? -1;
    samples[offset + 33] = physicsNs ?? -1;
    samples[offset + 34] = allocBytes ?? -1;
    samples[offset + 35] = reduced ?? -1;
    samples[offset + 36] = shapes ?? -1;
  };

  window.undergridPerformancePhases = function (frame) {
    const run = capture;
    if (!run?.phases || run.startedAt === undefined || run.finished !== undefined) return;
    if (run.phaseCount === capacity) {
      run.overflow = true;
      finish(run, performance.now());
      return;
    }
    const offset = run.phaseCount++ * phaseColumns.length;
    for (let column = 0; column < phaseColumns.length; column++)
      run.phases[offset + column] = arguments[column];
  };

  function finish(run, now) {
    run.finished = now;
    run.finalCanvas = describeCanvas();
  }

  function recordEvent(type, value) {
    const run = capture;
    if (!run || run.startedAt === undefined || run.finished !== undefined) return;
    if (run.events.length === 4096) {
      run.eventOverflow = true;
      return;
    }
    run.events.push({ wallMs: performance.now() - run.startedAt, type, value });
  }

  for (const type of ["keydown", "keyup"]) {
    document.addEventListener(type, event => {
      if (routeKeys.has(event.code) && !event.repeat) recordEvent(type, event.code);
    }, { capture: true });
  }
  window.addEventListener("blur", () => {
    if (capture?.armedAt !== undefined && capture.finished === undefined) capture.focusLost = true;
  });
  document.addEventListener("visibilitychange", () => {
    if (capture?.armedAt !== undefined && capture.finished === undefined &&
        document.visibilityState !== "visible") capture.focusLost = true;
  });

  function start({ scenario, preset, revision, warmupSeconds = 15, measureSeconds = 60, environment = {}, phaseTimings = false }) {
    if (!/^S(0[1-9]|10)$/.test(scenario)) throw new Error("Specify an S01–S10 scenario.");
    if (!preset || !revision) throw new Error("Specify the preset and build revision.");
    if (!Number.isFinite(warmupSeconds) || warmupSeconds < 0 ||
        !Number.isFinite(measureSeconds) || measureSeconds <= 0)
      throw new Error("Invalid warmup or measurement duration.");
    if (capture && capture.finished === undefined) throw new Error("A capture is already running.");

    capture = {
      scenario, preset, revision, environment, timestamp: new Date().toISOString(),
      warmupMs: warmupSeconds * millisecondsPerSecond,
      measureMs: measureSeconds * millisecondsPerSecond,
      frames: new Float64Array(capacity), samples: new Float64Array(capacity * columns.length),
      phases: phaseTimings ? new Float64Array(capacity * phaseColumns.length) : null,
      frameCount: 0, sampleCount: 0, phaseCount: 0, events: []
    };
    requestAnimationFrame(observeFrame);
    return "Waiting for the game tab to have focus.";
  }

  function summarizeGame(run) {
    if (run.sampleCount === 0) return null;
    const data = run.samples;
    const last = (run.sampleCount - 1) * columns.length;
    let peakBodies = 0, peakActive = 0, peakFixedSteps = 0, peakWasmReservedBytes = 0;
    let distance = 0, peakSpeed = 0;
    for (let offset = 0; offset <= last; offset += columns.length) {
      peakBodies = Math.max(peakBodies, data[offset + 8]);
      peakActive = Math.max(peakActive, data[offset + 9]);
      peakFixedSteps = Math.max(peakFixedSteps, data[offset + 10]);
      peakWasmReservedBytes = Math.max(peakWasmReservedBytes, data[offset + 14]);
      peakSpeed = Math.max(peakSpeed, data[offset + 5]);
      if (offset > 0) {
        const previous = offset - columns.length;
        const width = 2 * data[offset + 13];
        const dx = data[offset + 3] - data[previous + 3];
        const dy = data[offset + 4] - data[previous + 4];
        distance += Math.hypot(dx - width * Math.round(dx / width), dy - width * Math.round(dy / width));
      }
    }
    return {
      frames: run.sampleCount, gameSeconds: data[last + 2] - data[2], distance, peakSpeed,
      fuelStart: data[7], fuelEnd: data[last + 7], peakBodies, peakActive, peakFixedSteps, peakWasmReservedBytes
    };
  }

  function report() {
    const run = capture;
    if (run?.finished === undefined) throw new Error("The capture hasn't finished.");
    const frameMs = run.frames.slice(0, run.frameCount);
    const sorted = frameMs.slice().sort();
    const percentile = fraction => sorted.length ? sorted[Math.ceil(fraction * sorted.length) - 1] : null;
    const game = summarizeGame(run);
    const issues = [];
    if (!game || game.gameSeconds <= 0) issues.push("Expedition did not report advancing game time.");
    if (run.focusLost) issues.push("The tab lost focus or visibility.");
    if (run.overflow || run.eventOverflow) issues.push("A capture buffer reached capacity.");
    if (JSON.stringify(run.canvas) !== JSON.stringify(run.finalCanvas)) issues.push("Canvas geometry changed.");
    if (!run.canvas) issues.push("The game canvas was absent.");
    if (run.frameCount === 0) issues.push("No frame intervals were captured.");
    const gameSamples = [];
    for (let sample = 0; sample < run.sampleCount; sample++) {
      const offset = sample * columns.length;
      gameSamples.push(Array.from(run.samples.subarray(offset, offset + columns.length)));
    }
    return {
      format: 1, revision: run.revision, scenario: run.scenario, preset: run.preset,
      ...(run.phases ? { phaseColumns, phases: Array.from(run.phases.subarray(0, run.phaseCount * phaseColumns.length)) } : {}),
      timestamp: run.timestamp, warmupMs: run.warmupMs, requestedMs: run.measureMs,
      durationMs: run.finished - run.startedAt, canvas: run.canvas, finalCanvas: run.finalCanvas,
      browser: navigator.userAgent, environment: run.environment, issues,
      displayFrames: { count: run.frameCount, p50Ms: percentile(0.5), p95Ms: percentile(0.95),
        p99Ms: percentile(0.99), maxMs: percentile(1),
        over33Ms: frameMs.reduce((count, ms) => count + (ms > 33), 0),
        over100Ms: frameMs.reduce((count, ms) => count + (ms > 100), 0) },
      game, frameMs: Array.from(frameMs), gameColumns: columns, gameSamples, events: run.events
    };
  }

  function download() {
    const result = report();
    const file = URL.createObjectURL(new Blob([JSON.stringify(result)], { type: "application/json" }));
    const link = document.createElement("a");
    link.href = file;
    link.download = "undergrid-" + result.scenario + "-" + result.timestamp.replace(/[:.]/g, "-") + ".json";
    link.click();
    setTimeout(() => URL.revokeObjectURL(file), 1000);
    return { displayFrames: result.displayFrames, game: result.game, issues: result.issues };
  }

  window.undergridPerformance = { start, report, download, mark: label => recordEvent("mark", String(label)) };
})();
