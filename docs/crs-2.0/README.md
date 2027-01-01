# CRS 2.0 development workspace

[Tidal Atlas direction](tidal-atlas.md) · [Animated prototype](../design/crs-motion/index.html) · [Release plan](../WEB_ROADMAP.md) · [First playable change](mobile-loop.md) · [Playtest sheet](playtest.md) · [Current behavior](../IMPLEMENTATION_GUIDE.md)

Work on the existing Pages client. The 2.0 label identifies development work. The public build and package version follow the release process.

## Find the code

| Player action | Starting points under `web/candu-playtest/src/` |
| --- | --- |
| Start or resume | `main.ts`, `GameLoadingView.ts`, `GameUpdateView.ts`, `runSave.ts` |
| See the core and choose a layer | `DemoView.ts`, `ArcadeMap.ts`, `timeMapPresentation.ts`, `demo.css`, `station.css` |
| Style entry, guided play and dialogs | `main.ts`, `AtlasArtwork.ts`, `atlasShell.css`, `demoTutorial.css` |
| Keep map, menu and report names consistent | `AtlasLabels.ts`, `DemoView.test.ts`, `scripts/atlas-panels-smoke.mjs` |
| Move between Zen and detail panels | `AtlasStage.ts`, `AtlasMenu.ts`, `atlasStage.css`, `DemoView.ts` |
| Review orders, scores and the latest delivery | `AtlasReports.ts`, `AtlasPowerReview.ts`, `atlasReports.css`, `scripts/atlas-panels-smoke.mjs` |
| Inspect a channel and its axial power distribution | `AtlasInspection.ts`, `tidalAtlas.css`, `timeMapPresentation.ts` |
| Pin a comparison or sort live channels | `AtlasChannels.ts`, `AtlasComparison.ts`, `AtlasInspection.test.ts`, `tidalAtlas.css` |
| Select, queue, wait or pause | `DemoView.ts`, `DemoLoop.ts`, `bridge.ts`, `wasmWorker.ts` |
| Understand results | `FuelFeedback.ts`, `fuelFeedback.css`, `demoPresentation.ts`, `DemoTrends.ts`, `protocol.ts` |
| Learn or experiment | `DemoTutorialView.ts`, `CustomPhysicsView.ts`, `CoreDesigner.ts` |

Follow the imports from `main.ts` before changing similarly named views. Keep tests beside the code they exercise. Extract components as responsibilities separate. Keep the existing asset paths, host and deployment entry point.

## Run and verify

Open [CRS-2.0.code-workspace](../../CRS-2.0.code-workspace) in VS Code or use the [terminal setup](../../README.md#develop-and-verify). The workspace hides generated build folders and provides **Tasks → Run Task** shortcuts. Use PowerShell 7 and install client dependencies with `npm ci` in `web/candu-playtest` first.

- Use **Open Tidal Atlas reference** to review the animated design. Compare the local Pages preview using **Smoke Tidal Atlas** for reduced motion and **Smoke Tidal Atlas with motion** for delivery effects. Run one at a time because both write the same capture paths.
- Run **Stage WASM** on initial setup and after shared changes, then **Run game** for local development.
- Use **Test browser** for the bridge, Vitest and production build. **Test shared simulation** runs the shared suites.
- For a local Pages check, run **Build Pages client**, keep **Preview Pages client** running and run **Smoke gameplay** or **Smoke tutorial** separately. These tasks use port 4175 and the staged runtime. Follow [release verification](../maintenance/hosting.md) for AOT, updates, docs and reproduction.
- Store raw captures under ignored `artifacts/`. Summarize findings without personal data. Mark a roadmap milestone complete only when its exit checks have evidence.

See [agent instructions](../../AGENTS.md) for the project skills. Earlier work in `docs/design/` provides visual references. Check current behavior in the running client.
