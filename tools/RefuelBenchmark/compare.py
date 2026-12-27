"""Compare JSONL traces made with the same RefuelBenchmark driver on two builds."""
import json
from pathlib import Path
from statistics import median
import sys


def read(folder, mode):
    return list(map(json.loads, (Path(folder) / (mode + ".jsonl")).read_text().splitlines()))


def compare(mode):
    old, new = (read(folder, mode) for folder in sys.argv[1:3])
    pairs = list(zip(old, new, strict=True))
    if not pairs:
        raise ValueError("Missing samples")
    for a, b in pairs:
        for row in (a, b):
            if len(row["end"]) != 380 or len(row["xe"]) != 4560 or len(row["iodine"]) != 4560:
                raise ValueError("Expected the 380-channel, 4,560-bundle CANDU-6 benchmark outline")
        for key in ["mode", "seed", "order", "IsGameOver", "GameOverReason"]:
            if a[key] != b[key]:
                raise ValueError(f"{mode} seed {a['seed']} order {a['order']} changed {key}")
        if mode == "stock" and any(a[k] != b[k] for k in a if k not in ("fuelMs", "ms")):
            raise ValueError("Default trace changed")
    moves = [(a, b) for a, b in pairs if a["order"]]

    def timing(key):
        before, after = [median(row[key] for row in samples) for samples in zip(*moves)]
        return dict(beforeMs=round(before, 2), afterMs=round(after, 2),
                    reductionPct=round(100 * (1 - after / before), 2))

    def error(key, scale=1):
        return max(abs(x - y) * scale for a, b in pairs if a[key] is not None
                   for x, y in zip(a[key], b[key], strict=True))

    def relative(key):
        return max(100 * max(abs(x-y) for x, y in zip(a[key], b[key], strict=True)) / max(a[key])
                   for a, b in pairs)

    return dict(channels=380, bundlePositions=4560, seeds=sorted(set(a["seed"] for a in old)), ticks=len(old), fuelledTicks=len(moves),
                terminalOutcomesMatch=True, terminalCount=sum(a["IsGameOver"] for a in old),
                medianRefuelPhase=timing("fuelMs"), medianFuelledTick=timing("ms"),
                maxImmediateChannelKw=error("AfterWatts", .001),
                maxImmediateChannelPeakBundleKw=error("AfterPeakBundleWatts", .001),
                maxImmediateZonePp=error("fillsAfter", 100), maxEndChannelKw=error("end", .001),
                maxEndZonePp=error("fills", 100), maxEndPeakBundleKw=max(abs(a["peak"]-b["peak"]) / 1000 for a,b in pairs),
                maxXeDifferencePctOfPeak=relative("xe"), maxIodineDifferencePctOfPeak=relative("iodine"),
                maxScoreDifference=max(abs(a["ScoreTotal"]-b["ScoreTotal"]) for a,b in pairs),
                maxLastMoveDifference=max(abs(a["fuelPoints"]-b["fuelPoints"]) for a,b in moves))


if len(sys.argv) != 3:
    raise SystemExit("Usage: compare.py BEFORE_DIRECTORY AFTER_DIRECTORY")
print(json.dumps({mode: compare(mode) for mode in ["stock", "coarse", "refined"]}, indent=2, allow_nan=False))
