"""Compare matched game states and retain compact metrics without the raw power vectors."""
import json
import math
import pathlib
import statistics
import sys

folder = pathlib.Path(sys.argv[1])
baseline = "1e-7"
raw = {}
for path in sorted(folder.glob("*.jsonl"), key=lambda p: float(p.stem)):
    raw[path.stem] = [json.loads(line) for line in path.read_text().splitlines()]
reference = raw[baseline]
orders = [[], [], [210], [45, 324], [], [105]]
seeds = list(dict.fromkeys(r["seed"] for r in reference))
steps = max(r["step"] for r in reference)
if steps not in (6, 20):
    raise ValueError("Baseline did not complete")
orders.extend([[] for _ in range(steps - len(orders))])
report = dict(seeds=seeds, orders=orders, stepHours=12, mesh="local half pitch", baseline=baseline,
              absoluteTolerance=1e-11, innerLimit=128, outerResidualLimit=2e-5, levels={})


def compare(a, b):
    result = {key: value for key, value in a.items() if key not in ("channels", "bundles", "fills")}
    for key, size in (("channels", 380), ("bundles", 4560), ("fills", 14)):
        x, y = a[key], b[key]
        if len(x) != size or len(y) != size or not all(map(math.isfinite, x + y)):
            raise ValueError("Unexpected field: " + key)
        result[key + "MaxAbsDelta"] = max(abs(i - j) for i, j in zip(x, y))
        if key != "fills":
            result[key + "PeakAbsDelta"] = abs(max(x) - max(y))
    result["kAbsDelta"] = abs(a["k"] - b["k"])
    result["scoreAbsDelta"] = abs(a["score"] - b["score"])
    return result


for level, records in raw.items():
    expected = [(seed, step) for seed in seeds for step in range(steps + 1)]
    failures = [r for r in records if r.get("failure") or r.get("ended")]
    if failures and all("failure" in r for r in failures):
        report["levels"][level] = {"failures": failures}
        continue
    if failures or [(r["seed"], r["step"]) for r in records] != expected:
        raise ValueError(f"{level} incomplete: {failures[:1]}")
    for r in records:
        if r["relative"] != float(level) or r["seconds"] != r["step"] * 43200:
            raise ValueError("Unmatched settings or time")
        if not (0 <= r["residual"] <= 2e-5 and 0 <= r["shape"] <= 1e-5 and 0 <= r["powerError"] <= 1e-12):
            raise ValueError("Outer check failed")
    samples = [compare(a, b) for a, b in zip(records, reference)]
    for i, r in enumerate(records):
        if r["step"]:
            samples[i]["maxZoneMove"] = max(abs(x - y) for x, y in zip(r["fills"], records[i-1]["fills"]))
    ticks = [r for r in samples if r["step"]]
    maxima = {k: max(r[k] for r in samples) for k in samples[0]
              if k.endswith("Delta") or k in ("residual", "powerError", "shape")}
    report["levels"][level] = dict(maxima=maxima, samples=samples,
        tickMs=sum(r["ms"] for r in ticks), linearCalls=sum(r["linearCalls"] for r in ticks),
        linearMs=sum(r["linearMs"] for r in ticks))

browser = {}
for path in sorted(folder.glob("browser-*.json")):
    if path.stat().st_size == 0:
        continue
    data = json.loads(path.read_text())
    if data["targets"]["completed"] != data["targets"]["expected"]:
        raise ValueError("Browser arm did not finish")
    level = path.stem[8:]
    settings = data["customPhysics"]["parameters"]
    if settings["practice"]["refine_devices"] != 1 or settings["solver"]["relative_residual_tolerance"] != float(level):
        raise ValueError("Mismatched browser profile")
    native = {(r["seed"], r["step"]): r for r in raw[level]}
    for run in data["runs"]:
        for step, sample in enumerate(run["samples"], 1):
            if sample["channels"] != orders[step - 1] or sample["simulationTimeSeconds"] != step * 43200:
                raise ValueError("Unmatched browser step")
            if abs(sample["endpointK"] - native[run["seed"], step]["k"]) > 1e-12:
                raise ValueError("Browser eigenvalue does not match native endpoint")
    values = [r for run in data["runs"] for r in run["samples"] if not r["warmup"]]
    timings = {str(n): statistics.median(r["elapsedMs"] for r in values if len(r["channels"]) == n)
               for n in (0, 1, 2)}
    browser[level] = dict(medianMsByOrderCount=timings, raw=data)
if browser:
    report["browser"] = browser
pathlib.Path(sys.argv[2]).write_text(json.dumps(report, indent=2, allow_nan=False) + "\n", newline="\n")
