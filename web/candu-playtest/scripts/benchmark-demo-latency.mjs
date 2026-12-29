import { readFileSync } from "node:fs";
import { chromium } from "playwright";
import { build } from "esbuild";

const url = process.argv[2];
if (!url) throw new Error("Pass the URL of a production build or preview.");
const blocks = Number(process.argv[3] ?? 3);
if (!Number.isInteger(blocks) || blocks < 1 || blocks > 3) {
  throw new Error("Pass one to three sample blocks per seed.");
}

const fast = process.argv.includes("--fast");
const threeHour = fast || process.argv.includes("--three-hour");
const pacingMode = threeHour ? "demo-3h" : "demo";
// Exclude one empty warmup. On the three-hour clock each move occupies its own interval.
const batches = (threeHour ? [[], [], [210], [45], [], [105], [75], [], [180], [25]] : [[], [], [210], [45, 324], [], [105], [75, 270], [], [180], [25, 352]])
  .slice(0, 1 + 3 * blocks);
const seeds = [1001, 1002, 1003];
const reportTerminal = process.argv.includes("--report-terminal");
const measureReset = process.argv.includes("--measure-reset");
const verifyLegacy = process.argv.includes("--verify-legacy");
const profileName = process.argv.includes("--lattice-grid") ? "lattice-grid"
  : process.argv.includes("--local-response") ? "local-response" : undefined;
const profile = profileName
  ? JSON.parse(readFileSync(new URL(`../../../data/profiles/${profileName}.json`, import.meta.url), "utf8"))
  : undefined;
const profilePath = process.argv.find(arg => arg.startsWith("--profile="))?.slice("--profile=".length);
if (profilePath !== undefined && (!profilePath || profile)) {
  throw new Error("Supply one profile file or a named profile.");
}
const customPhysics = profilePath ? JSON.parse(readFileSync(profilePath, "utf8")) : profile && Object.fromEntries(
  Object.entries(profile.parameters.practice).map(([key, value]) => [`practice.${key}`, value]));
const referencePhysics = process.argv.includes("--reference");
if (referencePhysics && (!threeHour || customPhysics)) throw new Error("Use --reference with --three-hour or --fast and no custom profile.");
const browser = await chromium.launch({ headless: true });
try {
  const page = await browser.newPage();
  const errors = [];
  page.on("pageerror", error => errors.push(error.message));
  page.on("console", message => {
    if (message.type() === "error") errors.push(message.text());
  });
  await page.goto(url, { waitUntil: "domcontentloaded" });
  const buildInfoUrl = new URL("wasm/build-info.json", page.url());
  const buildInfo = await (await page.request.get(buildInfoUrl.href)).json();
  if (verifyLegacy) {
    const parser = await build({
      stdin: { contents: "export { canonicalJson, parseProtocolResponse } from './src/protocol';", resolveDir: process.cwd() },
      bundle: true, write: false, format: "iife", globalName: "demoWireProtocol",
    });
    await page.addScriptTag({ content: parser.outputFiles[0].text });
  }
  const runs = await page.evaluate(async ({ seeds, batches, verifyLegacy, measureReset, customPhysics, referencePhysics, reportTerminal, pacingMode, fast }) => {
    const entry = document.querySelector('script[type="module"][src]').src;
    const source = await (await fetch(entry)).text();
    const workerAsset = source.match(/wasmWorker-[A-Za-z0-9_-]+\.js/)?.[0];
    if (!workerAsset) throw new Error("Production worker asset was not found.");

    const runs = [];
    for (const seed of seeds) {
      const checkThisSeed = verifyLegacy && seed === seeds[0];
      const compact = await run(seed, true, checkThisSeed);
      if (checkThisSeed) {
        const legacy = await run(seed, false, true);
        if (compact.samples.length !== legacy.samples.length ||
            JSON.stringify(compact.terminal) !== JSON.stringify(legacy.terminal))
          throw new Error(`Terminal wire parity failed for seed ${seed}.`);
        for (const [index, sample] of compact.samples.entries()) {
          const original = legacy.samples[index];
          if (sample.snapshotHash !== original.snapshotHash || sample.stateDigest !== original.stateDigest ||
              sample.replayDigest !== original.replayDigest) throw new Error(`Wire parity failed for seed ${seed}, step ${index + 1}.`);
          sample.legacyBytes = original.bytes;
        }
      }
      runs.push(compact);
    }
    return runs;

    async function run(seed, demoReadings, materialize) {
      const worker = new Worker(new URL(workerAsset, entry), { type: "module" });
      let id = 0;
      function exchange(request) {
        return new Promise((resolve, reject) => {
          const timer = setTimeout(() => reject(new Error("Worker timed out.")), 120_000);
          const finish = (value, error) => {
            clearTimeout(timer);
            worker.onmessage = null;
            worker.onerror = null;
            if (error) reject(error);
            else resolve(value);
          };
          worker.onerror = error => finish(null, new Error(error.message));
          worker.onmessage = ({ data }) => {
            if (data.type === "load-error" || data.type === "error") {
              finish(null, new Error(data.error));
            } else if (request ? data.type === "result" && data.id === id : data.type === "ready") {
              finish(data);
            }
          };
          if (request) worker.postMessage({ ...request, id: ++id });
        });
      }
      try {
        await exchange();
        const initializationStart = performance.now();
        const initial = await exchange({ type: "initialize", mode: "play", seed, pacingMode, customPhysics,
          ...(referencePhysics ? { referencePhysics } : {}) });
        const initialResult = JSON.parse(initial.resultJson);
        if (!initialResult.accepted || initialResult.snapshot.pacingMode !== pacingMode ||
            initialResult.snapshot.core.channelCount !== 380 ||
            initialResult.snapshot.core.bundlePositionCount !== 12) {
          throw new Error(`Seed ${seed} did not initialize the expected core. ${initialResult.message ?? ""}`);
        }
        const { physics, rrs } = initialResult.snapshot;
        const startup = {
          elapsedMs: performance.now() - initializationStart,
          maximumRipple: initialResult.snapshot.ripple.maximumRipple,
          effectiveK: physics.effectiveK,
          thermalPowerWatts: physics.totalPowerWatts,
          minimumFill: rrs.minimumFillFraction,
          maximumFill: rrs.maximumFillFraction,
          controllerReactivity: rrs.compensatedNetReactivity,
        };
        let materialized = materialize ? demoWireProtocol.parseProtocolResponse(initial.resultJson).snapshot : undefined;
        let { sequence } = initialResult;
        let { completedDays, simulationTimeSeconds } = initialResult.snapshot;
        let fuelConsumed = initialResult.snapshot.shift.fuelConsumed;
        const samples = [];
        for (const [index, channels] of batches.entries()) {
          const start = performance.now();
          const response = await exchange({
            type: "dispatch",
            commandJson: JSON.stringify({
              protocol: "candu-playtest-v2",
              type: "command",
              responseMode: "compact",
              ...(demoReadings ? { demoReadings: true } : {}),
              baseSequence: sequence,
              payload: { type: "commit-day", expectedCompletedDays: completedDays, channelIndices: channels, ...(fast ? { stepHours: 6 } : {}) },
            }),
          });
          const result = JSON.parse(response.resultJson);
          const elapsedMs = performance.now() - start;
          if (demoReadings && (!result.demoReadings || result.coreReplacement))
            throw new Error(`Seed ${seed}, step ${index + 1} did not use the demo readings encoding.`);
          let snapshotHash;
          if (materialized) {
            materialized = demoWireProtocol.parseProtocolResponse(response.resultJson, materialized).snapshot;
            const bytes = new TextEncoder().encode(demoWireProtocol.canonicalJson(materialized));
            snapshotHash = Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", bytes)), byte => byte.toString(16).padStart(2, "0")).join("");
          }
          const endpoint = result.snapshotPatch;
          // A fuel move can end a full-power run before the interval solve.
          // Report that separately so it never counts as a completed timing sample.
          if (reportTerminal && result.accepted && endpoint?.runStatus === "ended" &&
              result.sequence === sequence + 1 && endpoint.runEndReason) {
            return { seed, dataPackId: initialResult.snapshot.dataPackId, startup, samples,
              terminal: { channels, reason: endpoint.runEndReason, simulationTimeSeconds: endpoint.simulationTimeSeconds,
                stateDigest: result.stateDigest, replayDigest: result.replayDigest, snapshotHash } };
          }
          if (!result.accepted || !["paused", "running"].includes(endpoint?.runStatus) ||
              result.sequence !== sequence + 1 ||
              endpoint.simulationTimeSeconds !== simulationTimeSeconds + (fast ? 21_600 : pacingMode === "demo-3h" ? 10_800 : 43_200) ||
              endpoint.shift.fuelConsumed !== fuelConsumed + 8 * channels.length ||
              !result.stateDigest?.startsWith("sha256:") ||
              !Number.isFinite(endpoint.physics.solverResidualRelativeInfinity)) {
            throw new Error(`Seed ${seed}, command ${index + 1}, status ${endpoint?.runStatus}: ${endpoint?.runEndReason || result.message}`);
          }
          ({ completedDays, simulationTimeSeconds } = endpoint);
          sequence = result.sequence;
          fuelConsumed = endpoint.shift.fuelConsumed;
          samples.push({
            channels, warmup: index === 0, elapsedMs, workerMs: response.wasmCallDurationMs,
            bytes: response.returnedUtf8PayloadBytes, simulationTimeSeconds, stateDigest: result.stateDigest,
            replayDigest: result.replayDigest, snapshotHash,
            endpointK: endpoint.physics.effectiveK,
            endpointOuterIterations: endpoint.physics.solverIterationCount,
            endpointResidual: endpoint.physics.solverResidualRelativeInfinity,
            endpointCandidateSolves: endpoint.rrs.candidateSolveCount,
          });
        }
        if (measureReset) {
          const start = performance.now();
          const reset = await exchange({ type: "dispatch", commandJson: JSON.stringify({
            protocol: "candu-playtest-v2", type: "command", baseSequence: sequence,
            payload: { type: "reset", seed, shiftId: "free-practice", pacingMode },
          }) });
          const result = JSON.parse(reset.resultJson);
          startup.resetMs = performance.now() - start;
          if (!result.accepted || !result.snapshot) throw new Error(result.message ?? "Reset failed");
          for (const key of ["core", "physics", "rrs", "ripple"]) {
            if (JSON.stringify(result.snapshot[key]) !== JSON.stringify(initialResult.snapshot[key]))
              throw new Error("Reset differs from cold startup for " + key + " on seed " + seed);
          }
        }
        return { seed, dataPackId: initialResult.snapshot.dataPackId, startup, samples };
      } finally {
        worker.terminate();
      }
    }
  }, { seeds, batches, verifyLegacy, measureReset, customPhysics, referencePhysics, reportTerminal, pacingMode, fast });
  if (errors.length) throw new Error(errors.join(" | "));
  const measured = runs.flatMap(run => run.samples.filter(sample => !sample.warmup));
  const expected = seeds.length * (batches.length - 1);
  const targets = {
    completed: measured.length,
    expected,
    ...(threeHour ? { withinBudget: (fast ? [8000] : [8000, 16000]).map(ms => ({
      ms, count: measured.filter(sample => sample.elapsedMs <= ms).length,
    })) } : {}),
    allCommandsUnderFiveSeconds: measured.length === expected && measured.every(sample => sample.elapsedMs < 5000),
    startupRippleBelowGoal: runs.every(run => run.startup.maximumRipple < 1.08),
  };
  console.log(JSON.stringify({ url, pacingMode, stepHours: fast ? 6 : threeHour ? 3 : 12, chromium: browser.version(), buildInfo,
    customPhysics, ...(referencePhysics ? { referencePhysics } : {}), verifiedLegacyParity: verifyLegacy, targets, runs }, null, 2));
} finally {
  await browser.close();
}
