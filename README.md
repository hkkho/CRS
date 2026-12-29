# Candu Refuelling Simulator (CRS)

A Stylized Simulator demo made by ChatGPT and Gemini.

[Play CRS](https://hkkho.github.io/CRS/), a CANDU on-power refuelling game. Keep a seeded reactor within its operating limits while replacing fuel and building score.

- Choose **Start game** and confirm when the core is ready. Normal advances 3 simulated hours in 8 seconds. **0.5×** takes 16 seconds for 3 hours. **2×** advances 6 hours in 8 seconds, allowing four orders per simulated day. These timings assume the next result is ready. Changing speed leaves submitted intervals intact. Press the selected speed again to return to normal.
- Choose **Tutorial** for a guided tour of the readings and limits, then compare two fuel channels on seed 1001.
- Open **Panels** to see six readings for the selected channel. Choose **Burnup** or **Ripple**, then tap other channels to scan the core. **Channels** sorts by the chosen reading. **More** opens reports and controls. The moon button switches to **Night mode**. After a delivery, drag the **Before & after** divider to compare readings or use **Power change** to see where power rose and fell.
- Practice opens in **Zen**. Choose **Balance** for peaks, zones and trends. The **CRS** menu opens run controls, including speed and the main screen on phones.
- Tap a tile or choose **Inspect** to open the channel drawer. Choose **Compare** to pin it, then tap another tile or pick one from **Channels**. The difference column shows selected minus pinned. **Swap** exchanges the pair. Browsing keeps the queue unchanged. Check the channel named on the queue button before placing an order. **×** or **Escape** dismisses inspection.
- Double-click a channel, select it and press **Enter** or **R**, or use **Queue** followed by the channel ID. Queue up to eight orders. Each tick processes the oldest waiting order, moving eight bundles. Leave the queue empty to wait. Repeat the action or choose **Remove** followed by the channel ID to cancel a waiting order, including while paused.
- Compare **Peak bundle** across channels, or open **Delivery log** for recorded moves with in-game times and net points per move. Fuel orders show their estimated wait in simulated hours; results appear at the step endpoint.
- Use **Inlet zones** and the liquid-zone trends to decide where to refuel. **Pause** freezes playback. **Retry seed** recreates the starting core and **New core** draws another seed.
- Choose **Custom physics** to build a sandbox with edited power, absorption, poison, geometry, fuel coefficients or solver settings. Open **Core layout** to edit and run a connected channel outline, or import [Extended 384](data/designs/extended-384.crs.json) using **Import file**. **My designs** saves the layout, seed and settings together. You can also load and save JSON physics profiles. The settings follow the run through retries and local update checkpoints.

See the [player manual](docs/code-library/manual/index.md) for controls, scoring, maps and recovery. Report bugs and request features in [GitHub Issues](https://github.com/hkkho/CRS/issues).

## Develop and verify

For CRS 2.0, start with the [development workspace](docs/crs-2.0/README.md), [phased plan](docs/WEB_ROADMAP.md) and [first mobile change](docs/crs-2.0/mobile-loop.md).

The browser presents observations from one authoritative C# simulation running in a Web Worker. The [implementation guide](docs/IMPLEMENTATION_GUIDE.md) explains ownership, transaction rules and model compatibility. The [code library](docs/code-library/index.md) traces the current execution path, and the [roadmap](docs/WEB_ROADMAP.md) records remaining work.

From the repository root, stage the browser-WASM runtime and start Vite.

```powershell
./tools/Build-BrowserWasm.ps1
cd web/candu-playtest
npm ci
npm run dev
```

Run `./tools/Test-DotNet.ps1 -Configuration Release` and `./tools/Test-Browser.ps1 -Configuration Release` from the root. See [release and reproduction](docs/maintenance/hosting.md) for the Pages build, docs preview and smoke checks.

The [xenon calibration](docs/physics/xenon-calibration.md) and [geometry fit](data/calibration/diffusion-v10/README.md) record the active model. The physics are authored gameplay approximations. Shutdown, scram, accidents, operator training and full plant operations are outside the game’s scope.

The neutron diffusion paper derives the discrete solver, explains its verification, and measures the original half-day command latency against the five-second playback interval. [Read on GitHub](docs/physics/neutron-diffusion-paper.md) · [LaTeX source](docs/physics/neutron-diffusion-paper.tex)

The [offline lattice generator](docs/physics/lattice-generator.md) turns radial few-group material data into a two-group **Custom physics** profile. Its worked example uses synthetic game data.

New **Start game** runs use the [37-element DRAGON reference profile](data/profiles/bundle37.json). Load the same profile in **Custom physics** to edit it. The [library guide](docs/physics/bundle-library.md) covers local feedback, branch selection, validation and limitations.
