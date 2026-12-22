using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LatticeGenerator;
using ReactorSim.Core;

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: LatticeGenerator OUTPUT_DIRECTORY [MATERIALS.json]");
    return 2;
}

const int rings = 24;
var pack = Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
var source = args.Length == 1 ? Generator.Demonstration(pack) :
    JsonSerializer.Deserialize<LibraryInput>(File.ReadAllText(args[1]), Generator.Json)
        ?? throw new InvalidDataException("Missing material library.");
Generator.Validate(pack, source);
var reference = Generator.Run(source, rings, 1);
var refined = Generator.Run(source, rings * 2, 1);
var timings = new List<object>();
foreach (int workers in new[] { 1, 2, 4 })
{
    var times = new List<double>();
    for (int i = 0; i < 12; i++)
    {
        long start = Stopwatch.GetTimestamp();
        var trial = Generator.Run(source, rings, workers);
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (!trial.SequenceEqual(reference)) throw new InvalidDataException("Worker results differ.");
        if (i >= 3) times.Add(ms);
    }
    timings.Add(new { workers, medianMs = times.Order().ElementAt(4), samplesMs = times });
}

var profile = Generator.Profile(pack, reference);
var generated = Require(FullCoreDiffusionDataPack.TryLoadPracticeProfile(profile));
var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
object Check(FullCoreDiffusionDataPack data)
{
    var model = Require(FullCoreDiffusionModel.TryCreateCandu6(data));
    var field = Require(model.TrySolve(bundles, 1e9));
    return new
    {
        field.EffectiveK,
        field.TotalPowerWatts,
        peakToMean = field.NodePowerWatts.Max() / field.NodePowerWatts.Average(),
        field.SpatialSolve.Diagnostics.NeutronBalanceRelative
    };
}
var materials = JsonSerializer.Serialize(source, Generator.Json);
var report = new
{
    runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
    processorCount = Environment.ProcessorCount,
    source.Source,
    source.BasePack,
    source.FastGroups,
    materialsSha256 = Hash(materials),
    profileSha256 = Hash(profile),
    generatedPack = generated.Descriptor.DataPackVersion,
    ringsPerRegion = rings,
    cells = reference.Length,
    maxBalanceError = reference.Max(r => r.BalanceError),
    maxRefinementDeltaK = reference.Zip(refined, (a, b) => Math.Abs(a.K - b.K)).Max(),
    timings,
    original = Check(pack),
    generated = Check(generated),
    rows = reference
};
string output = Path.GetFullPath(args[0]);
var artifacts = new Dictionary<string, string>
{
    ["materials.json"] = materials,
    ["profile.json"] = profile,
    ["report.json"] = JsonSerializer.Serialize(report, Generator.Json)
};
if (args.Length == 2 && artifacts.Keys.Any(name =>
    string.Equals(Path.GetFullPath(args[1]), Path.Combine(output, name), StringComparison.OrdinalIgnoreCase)))
    throw new IOException("Choose an output directory separate from the material input.");
var existing = Path.Combine(output, "materials.json");
if (File.Exists(existing) && File.ReadAllText(existing) != materials)
    throw new IOException("Output contains different material data. Choose another directory.");
Directory.CreateDirectory(output);
foreach (var (name, contents) in artifacts)
    File.WriteAllText(Path.Combine(output, name), contents);
Console.WriteLine($"Generated {reference.Length} fuel rows in {output}");
return 0;

static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
static T Require<T>(ContractValidationResult<T> result) =>
    result.IsValid ? result.Value : throw new InvalidDataException(result.FirstDiagnostic.ToString());
