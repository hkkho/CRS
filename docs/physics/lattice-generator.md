# From a radial cell to a playable profile

For microscopic data and explicit fuel elements, see the [DRAGON bundle library](bundle-library.md). Its transport results are separate from the radial demonstration below.

Run the [generator](../../tools/LatticeGenerator) offline. It computes seven two-group fuel coefficients at each burnup knot. Only the exported profile enters the game. The usual Core loader validates it and the existing diffusion solver uses it on every platform. The default pack stays unchanged.

## Try it

From the repository root with .NET 10, run

```powershell
dotnet run -c Release --project tools/LatticeGenerator -- tmp/cell-demo
./tools/Test-DotNet.ps1 -Suite Lattice -Configuration Release
```

Open **Custom physics → Load profile** and choose `tmp/cell-demo/profile.json`. Keep the other two files alongside the profile for reproducibility.

* `materials.json` contains a complete example and doubles as the input template. Copy it before editing and update `source` to describe the material data.
* `report.json` records the SHA-256 hashes of the serialized materials and profile, row results, convergence, timings and a 1 GW practice-core comparison. A reflective cell's multiplication factor and the finite core's effective multiplication factor describe different problems.

To regenerate from a file, give the output directory first and keep it separate from the input.

```powershell
dotnet run -c Release --project tools/LatticeGenerator -- tmp/cell-replay tmp/cell-demo/materials.json
```

## What the calculation can establish

[CANDU Fuel Management](https://canteach.candu.org/Content%20Library/20043403.pdf#page=17) describes the split between lattice calculations and full-core simulation. [Few-group constant generation for CANDU 6](https://onlinelibrary.wiley.com/doi/10.1155/2015/284642) also distinguishes ordinary cells from device calculations. Here the first stage is a simplified diffusion problem with prescribed macroscopic inputs. It has no pin-resolved transport, resonance treatment, inventory evolution or device geometry.

**The example is a numerical test.** It splits each existing game group into two bands with reaction multipliers of 0.9 and 1.1 and imposes opposite 15% contrasts in two equal-area regions. Internal transfers give equal paired fluxes in the uniform limit. Removing the contrast must reproduce all seven original coefficients at all 21 knots. Many material sets could reproduce the same two-group data. Agreement cannot establish CANDU accuracy.

### Input contract

| Field | Meaning |
| --- | --- |
| `basePack`, `source` | Exact embedded pack identifier and nonempty provenance description |
| `fastGroups` | Number of leading bands assigned to the fast group. Both ranges must be nonempty |
| `cells[].burnupJPerKgHm` | One entry per existing knot, in order, in J/kg heavy metal |
| `regions[].outerRadiusM` | Increasing radii from the axis in metres. The last circle spans one square lattice pitch in area |
| `groups[]` | Same 2–8 bands everywhere, highest energy first |
| `diffusionM` | Positive material diffusion coefficient in metres for the radial calculation |
| `absorptionPerM`, `fissionPerM`, `nuFissionPerM` | Macroscopic absorption including fission, fission and neutron production, all in inverse metres |
| `downscatterPerM` | Transfer to the next band in inverse metres, zero in the final band |

Supply the game's energy split and reference xenon convention and exclude device corrections. The tool checks dimensions, values and pack compatibility. It cannot infer the energy boundaries or verify the physical provenance of a library. Record those details in `source`.

### Numerical method

The [cell solver](../../tools/LatticeGenerator/RadialCell.cs) uses 24 equal-width annuli per material, zero current at the axis and outer face, and interface conductance from the two half-cell diffusion resistances. It factors each tridiagonal loss matrix once. Each source iteration sweeps from high to low energy with all births in the first band and no upscatter. The normalized integrated source must change by at most 10⁻¹¹ in L1 within 500 iterations.

For each output range, sum each reaction rate over annuli and energy bands and divide by the summed area-weighted flux. This follows the [flux weighting used for multigroup constants](https://docs.openmc.org/en/v0.8.0/pythonapi/examples/mgxs-part-i.html). Only scattering across the fast/thermal boundary contributes to exported transfer. A two-group infinite-medium balance must recover the cell eigenvalue to within 10⁻⁸ relative error.

This preserves reaction rates for the solved spectrum. A reflective cell provides no net leakage measurement to calibrate core diffusion coefficients. The profile leaves core diffusion, boundary parameters, birth spectrum, energy per fission, xenon reference and device increments intact.

## Performance and validation

On a Windows desktop with .NET 10 Release, 21 four-band cells took 0.97 ms with one worker, 0.52 ms with two and 0.30 ms with four. These are medians of nine warm batches after three warmups per setting. They exclude startup, file I/O, refinement and core checks. Independent rows ran in parallel and produced identical results. Replaying the saved inputs produced a byte-identical profile.

The largest relative balance discrepancy was 1.54 × 10⁻¹³ or less. Doubling to 48 annuli per region changed cell k by at most 4.18 × 10⁻⁷. The practice-core effective k moved from 0.949696 to 0.949357 and peak-to-mean power from 1.521135 to 1.521171. These are sensitivity checks against the game. Tests also cover a uniform analytical solution, unequal ring conductance, mesh convergence, invalid inputs and failure to converge.

With the production preview running, compare the same seeds and commands from `web/candu-playtest` using its preview URL.

```powershell
node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4175/CRS/ 1 --verify-legacy
node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4175/CRS/ 1 --profile=../../tmp/cell-demo/profile.json --verify-legacy
```

Desktop Chromium 151 ran the Release AOT build with seeds 1001–1003. Each seed had an excluded warmup followed by empty, one-channel and two-channel commands. The first pass checked legacy response parity for the first seed on both packs. A second pass reversed the pack order with parity checks off.

| Profile | Pass one median | Pass two median | Slowest of 18 commands | Median endpoint outer iterations |
| --- | ---: | ---: | ---: | ---: |
| Default | 3.061 s | 3.075 s | 3.523 s | 39 |
| Generated | 3.546 s | 3.551 s | 4.038 s | 80 |

The generated profile met the five-second playback budget in this sample but increased pooled median latency by 15.7%. No lattice code ran in the browser. The changed coefficients increased endpoint iterations, and two of nine commands per pass used four candidate solves instead of three. Benchmark each new library in the full game before promoting it.

## Mobile and future integration

The production build uses a single-threaded WASM worker. [Browser CPU counts](https://developer.mozilla.org/en-US/docs/Web/API/Navigator/hardwareConcurrency) may be reduced. Shared-memory WASM threads require [cross-origin isolation](https://developer.mozilla.org/en-US/docs/Web/API/Window/crossOriginIsolated), and the inspected Pages response lacked the COOP and COEP headers. Independent workers could exchange batches without shared memory, at the cost of extra runtimes. [WebGPU](https://developer.mozilla.org/en-US/docs/Web/API/GPU) requires a secure context and device support. No phone or GPU timings were collected.

For mobile playback, precompute once and distribute the small profile. For an interactive editor, first measure a single background worker on target phones, including cold start, memory and sustained load. Consider batching many independent state points on a GPU only if those measurements justify it. Include transfer time and compare numerical results with the CPU reference.

The radial demonstration exports one state per burnup knot. For multidimensional feedback, use the separate [DRAGON 37-element bundle library](bundle-library.md). Its guide documents the state axes, held-out interpolation checks and controls that prevent double counting.
