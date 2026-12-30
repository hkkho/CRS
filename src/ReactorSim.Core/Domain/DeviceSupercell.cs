using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Cell = ReactorSim.Core.BundleLibrary.Cell;

namespace ReactorSim.Core
{
    internal sealed class DeviceField
    {
        private readonly Cell[]? _increments;
        private readonly (double Burnup, DeviceField Field)[]? _series;
        internal bool ReplacesAdjusters { get; }

        internal DeviceField(Cell[] increments, bool replacesAdjusters)
        {
            _increments = increments;
            ReplacesAdjusters = replacesAdjusters;
        }

        internal DeviceField((double Burnup, DeviceField Field)[] series)
        {
            _series = series;
            ReplacesAdjusters = true;
        }

        internal Cell Apply(int index, in Cell lattice, double burnup = 0, double? endBurnup = null)
        {
            var series = _series;
            if (series == null) return lattice.Plus(_increments![index]);
            if (!endBurnup.HasValue || endBurnup.Value <= burnup) return lattice.Plus(At(burnup));
            double end = endBurnup.Value;

            // Integrate the piecewise-linear increment, splitting at every knot.
            double left = burnup;
            Cell leftValue = At(left), mean = default;
            foreach (var knot in series)
            {
                if (knot.Burnup <= left || knot.Burnup >= end) continue;
                Cell rightValue = knot.Field._increments![index];
                mean = mean.Plus(Cell.Mix(leftValue, rightValue, .5), (knot.Burnup - left) / (end - burnup));
                left = knot.Burnup;
                leftValue = rightValue;
            }
            return lattice.Plus(mean.Plus(Cell.Mix(leftValue, At(end), .5), (end - left) / (end - burnup)));

            Cell At(double at)
            {
                var first = series[0];
                if (at <= first.Burnup) return first.Field._increments![index];
                for (int i = 1; i < series.Length; i++)
                {
                    var next = series[i];
                    if (at <= next.Burnup)
                        return Cell.Mix(first.Field._increments![index], next.Field._increments![index],
                            (at - first.Burnup) / (next.Burnup - first.Burnup));
                    first = next;
                }
                return first.Field._increments![index];
            }
        }
    }

    // Each state is a whole-supercell homogenization.
    internal sealed class DeviceSupercell
    {
        private readonly Cell _inner, _outer, _withdrawn, _empty, _water;
        private readonly (double Burnup, DeviceSupercell Sample)[]? _series;
        internal string Identity { get; }
        internal bool UsesBurnupSeries => _series != null;
        private static readonly Lazy<DeviceSupercell> Shipped = new Lazy<DeviceSupercell>(() =>
            Parse(ReadEmbedded("ReactorSim.Core.DeviceSupercells")));
        private static readonly Lazy<DeviceSupercell> ShippedSeries = new Lazy<DeviceSupercell>(() =>
            ParseBurnupSeries(
                ReadEmbedded("ReactorSim.Core.DeviceSupercellsFresh"),
                ReadEmbedded("ReactorSim.Core.DeviceSupercells"),
                ReadEmbedded("ReactorSim.Core.DeviceSupercells7200"),
                ReadEmbedded("ReactorSim.Core.DeviceSupercells12000")));
        internal static DeviceSupercell Embedded => Shipped.Value;
        internal static DeviceSupercell EmbeddedSeries => ShippedSeries.Value;

        private static string ReadEmbedded(string resourceName)
        {
            using var stream = typeof(DeviceSupercell).Assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidDataException("Missing embedded device supercells: " + resourceName);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().Replace("\r\n", "\n");
        }

        private DeviceSupercell((double Burnup, DeviceSupercell Sample)[] series)
        {
            _series = series;
            Identity = "device-burnup-v1-" + BitConverter.ToString(FullCoreDiffusionDataPack.BundleDigest(
                string.Join("\n", series.Select(point => point.Sample.Identity)))).Replace("-", "");
        }

        internal static DeviceSupercell ParseBurnupSeries(params string[] inputs)
        {
            var series = new (double Burnup, DeviceSupercell Sample)[inputs.Length];
            if (series.Length < 2) throw new InvalidDataException("Expected at least two device exposures.");
            for (int i = 0; i < inputs.Length; i++)
            {
                var sample = Parse(inputs[i]);
                var data = JObject.Parse(inputs[i]);
                if (data["e6mlibSha256"] == null || data.Value<double>("powerMWPerT") != 31.9713 ||
                    data.Value<string>("revision") != "d918abcd1d258e9841f1cb10d3d190d98325a762" ||
                    data.Value<string>("tracking") != "EVALUATE NbAngles Density := 8 10.000 ;")
                    throw new InvalidDataException("Expected matched E6MLIB device exposures.");
                double burnup = data.Value<double>("burnupMWdPerT") * 8.64e7;
                if (i == 0 ? burnup != 0 : burnup <= series[i - 1].Burnup)
                    throw new InvalidDataException("Device exposures must start at zero and increase.");
                series[i] = (burnup, sample);
            }
            return new DeviceSupercell(series);
        }

        private DeviceSupercell(string identity, Cell bare, Cell adjusterBare, Cell inner, Cell outer, Cell withdrawn, Cell empty, Cell full)
        {
            Identity = identity;
            _inner = inner.Plus(adjusterBare, -1);
            _outer = outer.Plus(adjusterBare, -1);
            _withdrawn = withdrawn.Plus(adjusterBare, -1);
            _empty = empty.Plus(bare, -1);
            _water = full.Plus(empty, -1);
        }

        internal static DeviceSupercell Parse(string json)
        {
            var data = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            double Number(JToken? value)
            {
                if (value == null || (value.Type != JTokenType.Float && value.Type != JTokenType.Integer) ||
                    !ContractValidation.IsFinite(value.Value<double>()) || value.Value<double>() < 0)
                    throw new InvalidDataException("Expected finite, nonnegative device constants.");
                return value.Value<double>();
            }
            void RequireGrid(string key, params double[] values)
            {
                if (!(data[key] is JArray array) || !array.Select(Number).SequenceEqual(values))
                    throw new InvalidDataException("Unexpected device " + key);
            }
            if (data["e6mlibSha256"] != null)
            {
                const string e6Digest = "efe9d674bb051b07249fb60a07fb301ad0b64395da1c84db8d416246f7471a38";
                if ((string?)data["e6mlibSha256"] != e6Digest || data["iaea69Sha256"] != null ||
                    Number(data["burnupMWdPerT"]) > 30000)
                    throw new InvalidDataException("Unexpected E6MLIB device provenance or burnup.");
                RequireGrid("energyBoundsEv", 1e7, 0.625, 0.0002);
            }
            else
            {
                RequireGrid("energyBoundsEv", 1e7, 0.625, 0.00001);
            }
            RequireGrid("supportM", 2 * PracticeAdjusters.LatticePitchM, PracticeAdjusters.LatticePitchM,
                PracticeAdjusters.BundleLengthM);
            var states = data["states"] as JObject ?? throw new InvalidDataException("Missing device states.");
            Cell Read(string key)
            {
                var state = states[key] as JObject ?? throw new InvalidDataException("Missing device state " + key);
                double Get(string field) => Number(state[field]);
                var cell = new Cell(Get("diffusionFastM"), Get("diffusionThermalM"),
                    Get("absorptionFastPerM"), Get("absorptionThermalPerM"),
                    Get("fissionFastPerM"), Get("fissionThermalPerM"),
                    Get("nuFissionFastPerM"), Get("nuFissionThermalPerM"),
                    Get("downscatterPerM"), Get("upscatterPerM"));
                if (cell.D1 <= 0 || cell.D2 <= 0 || cell.F1 > cell.A1 || cell.F2 > cell.A2)
                    throw new InvalidDataException("Invalid device diffusion or absorption in " + key);
                return cell;
            }
            var bare = Read("bare");
            return new DeviceSupercell("device-xe-" + BitConverter.ToString(FullCoreDiffusionDataPack.BundleDigest(json)).Replace("-", ""),
                bare, Read("adjusterBare"), Read("adjusterInner"), Read("adjusterOuter"),
                Read("adjusterEmpty"), Read("zoneEmpty"), Read("zoneFull"));
        }

        internal DeviceField Map(SpatialStencil stencil, double fill, bool inserted) =>
            Map(stencil, Candu6CoreTopologyFactory.Standard, Enumerable.Repeat(fill, 14).ToArray(), inserted);

        internal DeviceField Map(SpatialStencil stencil, CoreLayout layout, IReadOnlyList<double>? zoneFills, bool inserted = true)
        {
            if (_series != null)
                return new DeviceField(_series.Select(point =>
                    (point.Burnup, point.Sample.Map(stencil, layout, zoneFills, inserted))).ToArray());
            const double pitch = PracticeAdjusters.LatticePitchM, length = PracticeAdjusters.BundleLengthM;
            var field = new Cell[stencil.NodeCount];
            foreach (var node in stencil.Nodes)
            {
                var pos = layout.GetPosition(node.Node.ChannelId.Value);
                double x = (pos.Column - 10.5) * pitch, y = (10.5 - pos.DisplayRow) * pitch;
                double z = (node.Node.Position.Value + 0.5) * length;
                double Vertical(double bottom, double top) =>
                    PracticeLiquidZoneTubes.Overlap(y - pitch / 2, y + pitch / 2, bottom, top) / pitch;
                // A supercell already spans two channels. Do not divide its increments by two again.
                double Area(double centre, double axial) =>
                    PracticeLiquidZoneTubes.Overlap(x - pitch / 2, x + pitch / 2, centre - pitch, centre + pitch) / pitch *
                    Math.Max(0, 1 - Math.Abs(z - axial) / length);
                Cell delta = default;
                double total = Vertical(PracticeAdjusters.VerticalMinimumM, PracticeAdjusters.VerticalMaximumM);
                double inner = Vertical(-3 * pitch, 3 * pitch);
                foreach (var rod in PracticeAdjusters.Rods)
                {
                    double area = Area(rod.HorizontalCentreM, rod.AxialCentreM);
                    if (area < 1e-12) continue;
                    // The guide tube continues beyond both steel ends through the fuel mesh.
                    delta = delta.Plus(_withdrawn, area * (1 - total));
                    delta = inserted ? delta.Plus(_inner, area * inner).Plus(_outer, area * (total - inner))
                        : delta.Plus(_withdrawn, area * total);
                }
                foreach (var tube in PracticeLiquidZoneTubes.Compartments)
                {
                    double area = Area(tube.HorizontalCentreM, tube.AxialCentreM);
                    double bottom = tube.VerticalMinimumM, top = tube.VerticalMaximumM;
                    if (area < 1e-12 || Vertical(bottom, top) < 1e-12) continue;
                    double fill = zoneFills?[(int)tube.ZoneId] ?? 0;
                    delta = delta.Plus(_empty, area * Vertical(bottom, top))
                        .Plus(_water, area * Vertical(bottom, bottom + fill * (top - bottom)));
                }
                field[node.FlatIndex] = delta;
            }
            return new DeviceField(field, true);
        }

        internal Cell GetWaterIncrement(double burnup)
        {
            var series = _series;
            if (series == null) return _water;
            var first = series[0];
            if (burnup <= first.Burnup) return first.Sample._water;
            for (int i = 1; i < series.Length; i++)
            {
                var next = series[i];
                if (burnup <= next.Burnup)
                    return Cell.Mix(first.Sample._water, next.Sample._water,
                        (burnup - first.Burnup) / (next.Burnup - first.Burnup));
                first = next;
            }
            return first.Sample._water;
        }
    }
}
