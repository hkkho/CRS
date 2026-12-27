"""Run game-only diagnostics against an isolated copy. Never patch the playable projects."""
from pathlib import Path
import concurrent.futures
import shutil
import subprocess
import sys
import tempfile

from cases import modes

root = Path(__file__).resolve().parents[2]
out = root / "tmp/feedback-v2"
out.mkdir(exist_ok=True, parents=True)
seed = str(int(sys.argv[1])) if len(sys.argv) > 1 else "1002"
selected = sys.argv[2:] or modes
if not set(selected) <= set(modes) or len(set(selected)) != len(selected):
    raise ValueError(f"Choose distinct modes from {modes}")
temporary = tempfile.TemporaryDirectory(dir=out)
stage = Path(temporary.name)
for name in ["ReactorSim.Core", "ReactorSim.Game"]:
    shutil.copytree(root / "src" / name, stage / "src" / name, ignore=shutil.ignore_patterns("bin", "obj"))
for file in ["profiles/bundle37-cycle.json", "comparisons/bundle37.json", "packs/candu6-two-group-diffusion-pack-v1.json"]:
    (stage / "data" / file).parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(root / "data" / file, stage / "data" / file)
app = stage / "tools/FeedbackBenchmark"
app.mkdir(parents=True)
(app / "FeedbackBenchmark.csproj").write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../../src/ReactorSim.Game/ReactorSim.Game.csproj" />
  </ItemGroup>
</Project>
""")
shutil.copyfile(root / "tools/FeedbackBenchmark/Program.cs", app / "Program.cs")
core = stage / "src/ReactorSim.Core/Domain"
(core / "Experiment.cs").write_text("""namespace ReactorSim.Core
{
    public static class Experiment
    {
        public static bool HoldZones, SkipBalanced, ForceFallback;
        public static double Penalty = 1;
        public static StaticAbsorptionOverlay? FixedXe;
    }
}
""")


def replace(path, source, replacement):
    text = path.read_text(encoding="utf-8")
    if text.count(source) != 1:
        raise ValueError(source)
    path.write_text(text.replace(source, replacement), encoding="utf-8")


replace(core / "PracticeLiquidZoneRrsContracts.cs",
        "if (!baselineConverged || settleReferenceShape)",
        "if (!Experiment.HoldZones && (!baselineConverged || (settleReferenceShape && !Experiment.SkipBalanced)))")
replace(core / "PracticeLiquidZoneRrsContracts.cs",
        "normalMatrix[diagonal, diagonal] += responseModel.Regularization;",
        "normalMatrix[diagonal, diagonal] += Experiment.Penalty * responseModel.Regularization;")


replace(core / "PracticeLiquidZoneRrsContracts.cs",
        "bool calibrated = PracticeLiquidZoneReferenceResponse.AppliesTo(dataPack, mapping);",
        "bool calibrated = !Experiment.ForceFallback && PracticeLiquidZoneReferenceResponse.AppliesTo(dataPack, mapping);")


game = stage / "src/ReactorSim.Game/GameSession.cs"
replace(game, "internal void UseSingleOrder(", "public void UseSingleOrder(")
replace(game, "(xenon ?? _xenon).BuildOverlay(_nonfuelNodes), settleReferenceShape: true, predictRefuel: predictRefuel",
        "Experiment.FixedXe ?? (xenon ?? _xenon).BuildOverlay(_nonfuelNodes), settleReferenceShape: true, predictRefuel: predictRefuel")
subprocess.run(["dotnet", "build", str(app), "-c", "Release", "-p:RunAnalyzers=false"], check=True)
dll = app / "bin/Release/net10.0/FeedbackBenchmark.dll"


def run(mode):
    with (out / f"{seed}-{mode}.jsonl").open("w") as handle:
        subprocess.run(["dotnet", str(dll), mode, seed], stdout=handle, check=True)
    print("Finished", seed, mode, flush=True)


with concurrent.futures.ThreadPoolExecutor(max_workers=7) as pool:
    list(pool.map(run, selected))
