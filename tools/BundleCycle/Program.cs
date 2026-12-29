using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ReactorSim.Core;
using ReactorSim.Game;

#if OFFLINE_DEPLETION
if (args.Length == 0)
    throw new InvalidOperationException("Offline study builds cannot replace the shipped cycle. Use --depletion output.csv.");
#endif
using var profile = JsonDocument.Parse(File.ReadAllText("data/profiles/bundle37.json"));
var edits = profile.RootElement.GetProperty("parameters").GetProperty("practice")
    .EnumerateObject().ToDictionary(p => "practice." + p.Name, p => p.Value.GetDouble());
if (args.Length != 0 && args[0] != "--audit")
{
    // These studies supply their own reflectors and device models per case.
    edits.Remove("practice.radial_reflector_m");
    edits.Remove("practice.device_supercells");
}
if (args.Length >= 3 && args[0] == "--depletion" && args[2] == "--fixed-lattice-state")
{
    edits = new() { ["practice.bundle37_branch"] = 1 };
    args = args.Take(2).Concat(args.Skip(3)).ToArray();
    Console.WriteLine("Fixed reference fuel temperature and moderator density. Equilibrium xenon remains active.");
}
string? deviceFile = null;
if (args.Length >= 4 && args[0] == "--depletion" && args[^2] == "--devices")
{
    deviceFile = args[^1];
    args = args[..^2];
}
#if IAEA69_STUDY
deviceFile ??= "data/comparisons/device-iaea-depleted.json";
using (var data = JsonDocument.Parse(File.ReadAllText(deviceFile)))
using (var stream = typeof(BundleLibrary).Assembly.GetManifestResourceStream("ReactorSim.Core.Bundle37")!)
using (var lattice = JsonDocument.Parse(stream))
{
    var fuel = lattice.RootElement;
    var device = data.RootElement;
    if (fuel.GetProperty("iaea69Sha256").GetString() != "9a14c852e4a565ab3f27d2bed8e2b2e38f0aef6fdd91cb1c31ca7021da5143b6" ||
        fuel.GetProperty("branches").EnumerateObject().Count() != 9 ||
        device.GetProperty("iaea69Sha256").GetString() != fuel.GetProperty("iaea69Sha256").GetString() ||
        device.GetProperty("powerMWPerT").GetDouble() != fuel.GetProperty("reference").GetProperty("powerMWPerT").GetDouble() ||
        device.GetProperty("revision").GetString() != fuel.GetProperty("revision").GetString() ||
        !device.GetProperty("energyBoundsEv").EnumerateArray().Select(x => x.GetDouble())
            .SequenceEqual(fuel.GetProperty("energyBoundsEv").EnumerateArray().Select(x => x.GetDouble())))
        throw new InvalidDataException("Incompatible IAEA69 study inputs.");
#if IAEA69_REFLECTOR
    Console.WriteLine("Matched IAEA69 reflector.");
#else
    Console.WriteLine("Sensitivity with E6MLIB reflector.");
#endif
    Console.WriteLine($"IAEA69 device exposure {device.GetProperty("burnupMWdPerT").GetDouble()} MWd/t, reflector D1 {RadialReflector.D1} m.");
}
#endif
if (args.Length is 2 or 4 or 5 && args[0] is "--circular" or "--depletion")
{
    double Depth(int index) => args.Length == 2 ? 0.22 :
        double.Parse(args[index], System.Globalization.CultureInfo.InvariantCulture);
    int subdivisions = args.Length == 5 ? int.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 4;
    PowerMapAudit.Run(edits, args[1], new AxialEndReflector(Depth(2), Depth(3)), subdivisions, args[0] == "--depletion", deviceFile);
    return;
}
if (args.Length == 1 && args[0] == "--geometry")
{
    GeometryAudit.Run(edits);
    return;
}
if (args.Length == 2 && args[0] == "--power-map")
{
    PowerMapAudit.Run(edits, args[1]);
    return;
}
if (args.Length >= 1 && args[0] == "--transport")
{
    try
    {
        TransportComparison.Run(edits, args.Skip(1).ToArray());
    }
    catch (Exception error) when (error is InvalidOperationException or ArgumentException or IOException or FormatException)
    {
        Console.Error.WriteLine(error.Message);
        Environment.ExitCode = 1;
    }
    return;
}
if (args.Length == 1 && args[0] == "--audit")
{
    CycleAudit.Run(edits);
    return;
}
if (args.Length is 4 or 5 or 6 && args[0] == "--benchmark")
{
    double Parse(string value) => double.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
    if (args.Length == 6 && args[4] != "--reflector") throw new ArgumentException("Expected --reflector metres.");
    DeviceBenchmark.Run(edits, Parse(args[1]), Parse(args[2]), Parse(args[3]),
        args.Length == 5 ? Parse(args[4]) : null, args.Length == 6 ? Parse(args[5]) : null);
    return;
}
if (args.Length != 0) throw new ArgumentException("Expected --circular or --depletion output.csv [--fixed-lattice-state] [endA endB [subdivisions]] [--devices file], --geometry, --power-map output.csv, --transport, --audit, --benchmark k biasDeltaK uncertaintyDeltaK [radialMetres] or no arguments.");
var loaded = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits);
if (!loaded.IsValid) throw new InvalidDataException(loaded.FirstDiagnostic.ToString());
var pack = loaded.Value;
var created = FullCoreDiffusionModel.TryCreateCandu6(pack);
if (!created.IsValid) throw new InvalidDataException(created.FirstDiagnostic.ToString());
var model = created.Value;
double power = PracticeGameSessionFactory.PracticeReferencePowerWatts * pack.PracticeThermalPowerMultiplier;
var target = PracticeChannelPowerReference.CreateDesignTarget(pack, power);
var cycle = PracticeBurnupCalibration.Fit(model, target);
Console.WriteLine(FormattableString.Invariant(
    $"Discharge {cycle.MeanDischarge:F6} MWd/kg, {cycle.BundlesPerDay:F5} bundles/day, reactivity {cycle.Reactivity:G6}, channel RMS {cycle.ChannelRmsFraction:P3}, thermal loss {cycle.LossPerM:G8} /m, peak {cycle.Reference.ChannelPowerWatts.Max() / 1e6:F3} MW / {cycle.Reference.NodePowerWatts.Max() / 1e3:F1} kW."));
if (Math.Abs(power - PracticeBurnupCalibration.NominalPowerWatts) > 0.001 ||
    Math.Abs(cycle.Reference.ThermalPowerWatts - power) > 0.001 ||
    (pack.UsesTransportCycle ? cycle.LossPerM != 0 :
        Math.Abs(cycle.BundlesPerDay - PracticeBurnupCalibration.NominalBundlesPerDay) > 0.0001 ||
        Math.Abs(cycle.MeanDischarge / 7.5 - 1) > 0.05) ||
    Math.Abs(cycle.Reactivity) > 1e-5 || cycle.ChannelRmsFraction > 0.005 ||
    cycle.Reference.NodePowerWatts.Max() > 820_000 || cycle.Reference.ChannelPowerWatts.Max() > 6_600_000)
    throw new InvalidOperationException("Time-average targets missed. Keeping the previous cycle.");

const string output = "data/profiles/bundle37-cycle.json";
var zoneMapping = pack.UsesTransportCycle ? pack.CreatePracticeZoneMapping().Calibrate(cycle.Bind(model), power, cycle) : null;
string content = cycle.Export(zoneMapping, power) + "\n";
if (!File.Exists(output) || File.ReadAllText(output).TrimEnd() != content.TrimEnd())
{
    string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        File.WriteAllText(temporary, content);
        File.Move(temporary, output, overwrite: true);
    }
    finally
    {
        File.Delete(temporary);
    }
}
