# Build, release and reproduction

The [Pages workflow](../../.github/workflows/deploy-candu-playtest.yml) publishes the [game](https://hkkho.github.io/CRS/) at `/CRS/` and the [documentation](https://hkkho.github.io/CRS/docs/) beneath it. Release validation runs the shared .NET suites, frontend checks, AOT WASM build, gameplay and update smoke, direct reproduction matrix, and documentation build. The publication job smoke-tests the assembled artifact and checks its deployed revision. Use **Release validation** for branch protection.

## Build locally

From the repository root, run the Release checks and stage the same single-threaded WASM runtime used by Pages.

```powershell
./tools/Test-DotNet.ps1 -Configuration Release
./tools/Test-Browser.ps1 -Configuration Release
./tools/Build-BrowserWasm.ps1 -RunAOTCompilation -OmitPrecompressedAssets
cd web/candu-playtest
npm ci
npx playwright install chromium
npm run build:pages
```

For normal local development, `npm run dev` serves the browser package at the root path using the staged runtime.

## Build the documentation

From the repository root, install the pinned [docs dependencies](../../tools/docs/requirements.txt) in a Python environment, then run the following after the frontend build. Set `CRS_DOCS_REF` to the staged source revision when checking release identity.

```powershell
python -m pip install -r tools/docs/requirements.txt
python -m unittest discover -s tools/docs -p "test_*.py"
python -m mkdocs build --strict --site-dir web/candu-playtest/dist-pages/docs
python tools/docs/verify_site.py --site-dir web/candu-playtest/dist-pages/docs
```

Pages combines the two builds after assembling the offline game asset list. This keeps documentation out of the game cache. The documentation hook publishes `docs/build-info.json` separately from `wasm/build-info.json`.

## Verify the Pages path

From `web/candu-playtest`, start the production preview.

```powershell
npm run preview -- --configLoader runner --outDir dist-pages --base /CRS/ --host 127.0.0.1 --port 4175
```

Run the acceptance checks in a second terminal.

```powershell
npm run smoke -- http://127.0.0.1:4175/CRS/
npm run smoke:docs -- http://127.0.0.1:4175/CRS/
npm run smoke:upgrade
npm run benchmark -- http://127.0.0.1:4175/CRS/ --bridge=direct --label=pages-local --warm-samples=1
node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4175/CRS/ 1 --three-hour --verify-legacy
```

The upgrade smoke can take `--previous-build=PATH` to start from a prior production build and verify that its checkpoint restores on the candidate.

Custom physics is paused for a rewrite. Pages skips the sandbox upgrade smoke and the six browser bridge cases that build and replay custom profiles or outlines. The default local .NET commands still run those cases. The editor unit tests, shared physics, profile validation, standard and legacy checkpoint checks, and direct WASM matrix remain part of release validation. Restore the sandbox smoke and remove `-ExcludeCustomPhysicsSandbox` from the Pages workflow when the new editor ships.

## Maintain the physics inputs

Canonical and embedded packs must match byte for byte. Use [Sync-PhysicsPacks.ps1](../../tools/Sync-PhysicsPacks.ps1) and preserve hashes, units, group ordering and provenance. Use `AgedCoreBenchmark` for calibration, `ChannelReferenceBenchmark` for ripple references, `LongRunPlaytest` for campaigns and `BrowserWireFixtures` to regenerate the shared wire fixture. Follow the [calibration records](../physics/calibration-provenance.md) for reproduction commands. External analysis tools support development and run offline.

The public launcher stores time-based update checkpoints in the browser. Daily views and their compatibility tests use the account/save components and the checked-in [environment example](../../web/candu-playtest/.env.example).

## Three-hour gameplay checks

After staging a Release AOT build and starting the Pages preview, run these commands from `web/candu-playtest`. The gameplay check queues three moves, cancels the middle one and verifies the two deliveries are 10,800 seconds apart. The upgrade check verifies that a confirmed move and waiting order survive a reload in the default game.

```powershell
node scripts/three-hour-smoke.mjs http://127.0.0.1:4175/CRS/
node scripts/tutorial-smoke.mjs 'http://127.0.0.1:4175/CRS/'
node scripts/upgrade-smoke.mjs ../../tmp/three-hour-upgrade
node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4175/CRS/ 3 --three-hour --verify-legacy
```

The worker benchmark samples the actual production bridge on three seeds. It excludes an initial warmup per seed and compares compact and legacy wire results on the first seed. Report timing separately for empty and fuelled ticks. A miss holds the previous solved endpoint until the new one is ready.

The [local three-hour AOT sample](../../benchmarks/three-hour-wasm-v1.json) recorded 9 empty ticks (median 1.43 s) and 18 fuelled ticks (median 2.80 s). Five fuelled ticks exceeded 3 s. The slowest took 3.46 s. All 27 fit the 6 s and 12 s budgets. This desktop Chromium build includes local preview changes on top of the recorded base commit. Timing excludes worker startup and the first warmup tick on each seed. Mobile performance remains unmeasured.
