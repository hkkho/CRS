using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ReactorSim.Core;
using static CycleAudit;

internal static class GeometryAudit
{
    // Published inside diameter in IAEA-TECDOC-1444 table 2.1.
    private const double ShellRadius = 7.59 / 2;
    private const double StudySlab = 0.68;

    internal static void Run(Dictionary<string, double> edits)
    {
        using var json = JsonDocument.Parse(File.ReadAllText("data/packs/candu6-two-group-diffusion-pack-v1.json"));
        var axial = json.RootElement.GetProperty("geometry").GetProperty("axial_boundary");
        double length = axial.GetProperty("cell_length_m").GetDouble();
        double extension = axial.GetProperty("extrapolation_distance_m").GetDouble();
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits));
        var circle = pack.RadialBoundary!;
        double pitch = circle.PitchM;
        double active = length * Candu6CoreTopologyFactory.BundlePositionCount;
        var faces = new List<(double Normal, double Tangent)>();
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        foreach (var node in model.Stencil.Nodes.Where(n => n.Node.Position.Value == 0))
        {
            var pos = Candu6CoreTopologyFactory.GetPosition(node.Node.ChannelId.Value);
            double x = (pos.Column - 10.5) * pitch, y = (pos.CartesianY - 10.5) * pitch;
            foreach (var face in node.BoundaryTerms)
            {
                if (face.Face is TopologyFace.EndA or TopologyFace.EndB) continue;
                var (normal, tangent) = face.Face switch
                {
                    TopologyFace.East => (x, y),
                    TopologyFace.West => (-x, y),
                    TopologyFace.North => (y, x),
                    TopologyFace.South => (-y, x),
                    _ => throw new InvalidDataException("Unrecognized boundary face.")
                };
                faces.Add((normal + pitch / 2, tangent));
            }
        }
        double area = Candu6CoreTopologyFactory.ChannelCount * pitch * pitch;
        double radius = Math.Sqrt(area / Math.PI);
        double perimeter = faces.Count * pitch;
        double available = Math.PI * ShellRadius * ShellRadius - area;
        double[] Gaps(double r) => faces.Select(f => Math.Sqrt(r * r - f.Tangent * f.Tangent) - f.Normal).ToArray();
        var gaps = Gaps(ShellRadius);
        var ends = faces.Select(f => Math.Sqrt(Math.Pow(f.Normal + StudySlab, 2) + f.Tangent * f.Tangent)).ToArray();
        var legacy = Gaps(circle.ExtrapolatedRadiusM);
        void Print(FormattableString line) => Console.WriteLine(FormattableString.Invariant(line));
        Print($"Active length {active:F4} m, axial extension {extension:F4} m/end, centre to zero {length / 2 + extension:F5} m, total {active + 2 * extension:F4} m");
        Print($"Equal-area radius {radius:F5} m, legacy envelope {circle.CoreRadiusM:F3} m, zero radius {circle.ExtrapolatedRadiusM:F3} m, legacy face gaps {legacy.Min():F3}..{legacy.Max():F3} m");
        Print($"Shell radius {ShellRadius:F3} m, equal-area annulus depth {ShellRadius - radius:F5} m, {faces.Count} faces, perimeter {perimeter:F3} m, normal gaps {gaps.Min():F3}..{gaps.Max():F3} m");
        Print($"Slab end radii {ends.Min():F3}..{ends.Max():F3} m, {ends.Count(r => r > ShellRadius)} beyond shell, summed slab area {perimeter * StudySlab:F3} vs annulus {available:F3} m2");
        var devices = DeviceSupercell.Parse(File.ReadAllText("data/comparisons/device-supercell.json"));
        var cycle = PracticeBurnupCalibration.EmbeddedReference.Exposure;
        void Compare(double slab, double axis)
        {
            var settings = new Dictionary<string, double>(edits)
            {
                ["geometry.axial_boundary.extrapolation_distance_m"] = axis,
                ["practice.radial_reflector_m"] = slab
            };
            var m = Require(FullCoreDiffusionModel.TryCreateCandu6(Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(settings))));
            var result = Require(m.TrySolvePracticeTimeAverage(PracticeBurnupCalibration.NominalPowerWatts,
                cycle, maximumPasses: 64, devices: devices));
            var loss = Leakage(m, result);
            var power = new PracticeChannelPowerReference(result, false);
            Print($"Slab {slab:F5} m, axial {axis:F3} m, k={result.EffectiveK:F7}, axial escape {1000 * loss.Axial:F3}, radial net {1000 * loss.Radial:F3} per thousand, peak {power.ChannelPowerWatts.Max() / 1e6:F3} MW, {result.NodePowerWatts.Max() / 1000:F1} kW");
        }
        Compare(StudySlab, extension);
        Compare(ShellRadius - radius, extension);
        Compare(available / perimeter, extension);
        Compare(StudySlab, 0.12);
    }
}
