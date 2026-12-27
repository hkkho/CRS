"""Summarize the no-order window, checking comparable histories first."""
from pathlib import Path
import hashlib
import json
import statistics
import sys

from cases import modes

root = Path(__file__).resolve().parents[2]
seed = int(sys.argv[1]) if len(sys.argv) > 1 else 1002
out = root / "tmp/feedback-v2"


def load(mode, seed):
    rows = list(map(json.loads, (out / f"{seed}-{mode}.jsonl").read_text().splitlines()))
    assert all(row["mode"] == mode and row["seed"] == seed for row in rows)
    assert rows[-1]["hours"] == 240 or rows[-1]["ended"], mode
    assert not any(row["ended"] for row in rows[:-1])
    interval = 3 if "3h" in mode else 12
    assert [row["hours"] for row in rows] == list(range(0, 73, 3 if mode.startswith(("stock", "fallback")) else 12)) + list(range(72 + interval, rows[-1]["hours"] + 1, interval))
    return rows


def differences(a, b):
    return [y - x for x, y in zip(a, b, strict=True)]


def largest(values):
    return max(map(abs, values))


def peak(pairs, field):
    return max(largest(differences(a[field], b[field])) for a, b in pairs)


def summarize(rows):
    steps = rows[1:]
    pairs = list(zip(rows, steps))
    changes = [differences(a["ZoneFills"], b["ZoneFills"]) for a, b in pairs]
    matched = [x for x in rows if x["hours"] % 12 == 0]
    return dict(
        endHours=rows[-1]["hours"], gameOver=rows[-1]["ended"],
        events=len(steps), controllerPasses=sum(r["ControllerConverged"] for r in steps),
        capEvents=sum(largest(d) >= .08 - 1e-10 for d in changes),
        fullReversals=sum(x * y < 0 and min(abs(x), abs(y)) >= .08 - 1e-10
                          for a, b in zip(changes, changes[1:]) for x, y in zip(a, b)),
        meanZoneTravelPp=100 * sum(sum(map(abs, d)) for d in changes) / 14,
        finalAverageFillPct=100 * statistics.mean(rows[-1]["ZoneFills"]),
        finalEmptyZones=rows[-1]["ZoneFills"].count(0),
        maxChannelStepKw=peak(pairs, "power") / 1000,
        maxChannel12hKw=peak(zip(matched, matched[1:]), "power") / 1000,
        maxRegionalErrorPp=100 * max(largest(x["ZonalShapeErrors"]) for x in steps),
        maxAbsReactivityMk=1000 * max(abs(x["CompensatedNetReactivity"]) for x in steps),
        maxZoneMeanXeStepPct=100 * max(abs(y / x - 1) for a, b in pairs for x, y in zip(a["xe"], b["xe"])),
        maxSpatialResidual=max(x["residual"] for x in steps))


stock_modes = [m for m in modes if m.startswith("stock")]
data = {m: load(m, seed) for m in modes if m not in stock_modes and m != "fallback-3h"}
for mode, rows in data.items():
    if mode.startswith("coarse"):
        reference = "coarse"
    else:
        reference = "loose" if "loose" in mode else "base"
    for a, b in zip(rows[:7], data[reference][:7], strict=True):
        assert all(a[k] == b[k] for k in ("power", "ZoneFills", "xe", "iodine")), mode

report = dict(seed=seed, startHours=72, orders=[[], [], [210], [45, 324], [], [105]],
              cases={m: summarize(rows[6:]) for m, rows in data.items()}, toleranceSensitivity={})
for baseline, loose in [("base", "loose"), ("3h", "3h-loose"), ("penalty", "penalty-loose"),
                        ("penalty-3h", "penalty-3h-loose")]:
    pairs = list(zip(data[baseline][6:], data[loose][6:]))
    report["toleranceSensitivity"][baseline] = dict(throughHours=pairs[-1][0]["hours"],
        maxChannelDifferenceKw=peak(pairs, "power") / 1000, maxFillDifferencePp=100 * peak(pairs, "ZoneFills"))
report["stockOrdersByStartHour"] = {24: 210, 36: 45, 39: 324, 60: 105}
fallback = load("fallback-3h", seed)
report["stockFallbackFromStartup"] = summarize(fallback[24:])
report["stock"] = {}
report["stockReplayChecks"] = {}
baseline_digests = json.loads(Path(__file__).with_name("stock-v1.json").read_text())
for stock_seed in [seed] + list(map(int, sys.argv[2:])):
    stock = {m: load(m, stock_seed) for m in stock_modes}
    for a, b in zip(stock["stock-3h"][:25], stock["stock-penalty-3h"][:25], strict=True):
        assert all(a[k] == b[k] for k in ("power", "ZoneFills", "xe", "iodine")), stock_seed
    if str(stock_seed) in baseline_digests:
        rows = stock["stock-3h"]
        encoded = json.dumps(rows, sort_keys=True, separators=(",", ":")).encode()
        digest = hashlib.sha256(encoded).hexdigest()
        if digest != baseline_digests[str(stock_seed)]:
            raise ValueError(f"Stock trace differs from pre-calibration results for seed {stock_seed}")
        report["stockReplayChecks"][stock_seed] = dict(records=len(rows), sha256=digest)
    report["stock"][stock_seed] = {m: summarize(rows[24:]) for m, rows in stock.items()}

text = json.dumps(report, indent=2, allow_nan=False) + "\n"
(out / f"{seed}-summary.json").write_text(text, encoding="utf-8")
print(text, end="")
