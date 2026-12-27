"""Launch independent Release workers. Keep raw power arrays in the local output directory."""
import concurrent.futures
import pathlib
import subprocess
import sys

dll, folder = map(pathlib.Path, sys.argv[1:3])
folder.mkdir(exist_ok=True, parents=True)
coast = "--coast" in sys.argv
seeds = [a for a in sys.argv[3:] if a != "--coast"] or (["1002"] if coast else ["1001", "1002", "1003"])
levels = ["1e-8", "5e-8", "1e-7", "3e-7", "1e-6", "3e-6"] if coast else ["1e-7", "3e-7", "1e-6", "3e-6", "1e-5", "3e-5"]


def run(level):
    flags = ["--coast"] if coast else []
    with (folder / (level + ".jsonl")).open("w") as out:
        subprocess.run(["dotnet", str(dll), level, *seeds, *flags], stdout=out, check=True)
    print("Finished", level, flush=True)


with concurrent.futures.ThreadPoolExecutor(max_workers=len(levels)) as pool:
    list(pool.map(run, levels))
