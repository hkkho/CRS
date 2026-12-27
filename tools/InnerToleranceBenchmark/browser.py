"""Run a matched subset through the production WASM latency benchmark."""
import concurrent.futures
import json
import pathlib
import subprocess
import sys

root = pathlib.Path(__file__).resolve().parents[2]
client = root / "web/candu-playtest"
folder = pathlib.Path(sys.argv[1]).resolve()
folder.mkdir(exist_ok=True, parents=True)
url = sys.argv[2]
levels = ["1e-7", "3e-7", "1e-6", "3e-6"]


def run(level):
    profile = json.loads((root / "data/profiles/device-mesh.json").read_text())
    profile["parameters"]["solver"] = {"relative_residual_tolerance": float(level)}
    path = folder / (level + ".json")
    path.write_text(json.dumps(profile, indent=2) + "\n")
    with (folder / ("browser-" + level + ".json")).open("w") as out:
        subprocess.run(["node", "scripts/benchmark-demo-latency.mjs", url, "1", "--report-terminal",
                        "--profile=" + str(path)], stdout=out, cwd=client, check=True)


with concurrent.futures.ThreadPoolExecutor(max_workers=len(levels)) as pool:
    list(pool.map(run, levels))
