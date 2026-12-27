# Refined mesh inner tolerance experiment

Run from the repository root using Python 3.10+ and the .NET SDK. The native benchmark uses the shared game session with the custom 12-hour clock. It writes one JSON line per state, including all channel and bundle powers in watts. The Release build enables profiling in a separate artifact directory.

```powershell
dotnet build tools/InnerToleranceBenchmark -c Release -p:EnableRuntimeProfiling=true -p:ArtifactsPath="$pwd/tmp/inner-build"
$dll = "tmp/inner-build/bin/InnerToleranceBenchmark/release/InnerToleranceBenchmark.dll"
python tools/InnerToleranceBenchmark/run.py $dll tmp/inner-sweep
python tools/InnerToleranceBenchmark/run.py $dll tmp/inner-coast --coast
```

Use a production browser preview with Release AOT WASM for the browser comparison. Replace the URL below if needed. Summarize only after the workers finish. Use clean, separate output directories for each experiment.

```powershell
python tools/InnerToleranceBenchmark/browser.py tmp/inner-sweep http://127.0.0.1:4193/CRS/
python tools/InnerToleranceBenchmark/summarize.py tmp/inner-sweep benchmarks/inner-tolerance-v1.json
python tools/InnerToleranceBenchmark/summarize.py tmp/inner-coast benchmarks/inner-tolerance-coast-v1.json
```

Each tolerance has its own process. The sweep covers startup and six steps on seeds 1001–1003. The orders by zero-based channel index are empty, empty, 210, 45 and 324 together, empty, then 105. The extended run repeats seed 1002 with fourteen more empty steps and includes tighter 1e-8 and 5e-8 controls. The recorded extension initially ran 1e-7, 1e-6 and 3e-6 together, then the remaining controls separately. Use this extension for numerical comparisons only. The browser benchmark uses fresh workers, an empty warmup and three measured steps per seed. Each browser arm runs concurrently, so elapsed times reflect machine load.

The baseline is the existing 1e-7 relative tolerance. Only the inner relative threshold changes. The summary pairs matching seed and time and records failed arms separately and rejects terminal or incomplete runs. Power deltas are absolute watts, fill deltas are fractions. Maxima include initialization. Tick timings exclude initialization. Linear calls count group solves across candidates, not individual Jacobi sweeps. Endpoint residuals, shape errors and power errors describe the accepted solve. Check the raw logs for failure diagnostics if a run stops early.


## Three-day result

All six inner relative thresholds passed all 18 measured native steps per setting. The default and the first three alternatives also completed the browser schedule. The 3e-6 case reduced aggregate measured browser step time by 32% relative to 1e-7, but a single channel differed by up to 5.78 kW in the three-day native runs. At 3e-5 the controller and solver needed 38,406 group solves over the same native steps, up from 19,588 at baseline. A looser inner solve can increase outer work.

The outer residual limit is 2e-5. It uses a different calculation from the group residual and remains enforced. A successful endpoint does not establish that two simulations follow the same trajectory. Compare the [three-day sweep](../../benchmarks/inner-tolerance-v1.json) and [day-10 extension](../../benchmarks/inner-tolerance-coast-v1.json) before selecting a tolerance.
