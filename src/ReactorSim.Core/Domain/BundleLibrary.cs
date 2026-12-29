using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace ReactorSim.Core
{
    // Fixed branch IDs are persisted in practice profiles. Never infer them from JSON order.
    internal sealed class BundleLibrary
    {
        internal static readonly string[] Branches = {
            "reference", "hotFuel", "coldFuel", "hotCoolant", "coldCoolant", "hotModerator",
            "coldModerator", "denseCoolant", "diluteCoolant", "denseModerator", "diluteModerator",
            "moderatorBoron", "moderatorPurity", "withoutXe135", "withoutSm149", "withoutNp239",
            "hotFuelDiluteCoolant", "hotDiluteCoolant", "highPower", "intermediatePower", "lowPower",
            "coldFuelDiluteModerator", "coldFuelDenseModerator", "hotFuelDiluteModerator",
            "hotFuelDenseModerator", "coolantPurity", "moderatorGadolinium", "moderateCreep", "highCreep"
        };

        private static readonly Lazy<JObject> Data = new Lazy<JObject>(() =>
        {
            using var stream = typeof(BundleLibrary).Assembly.GetManifestResourceStream("ReactorSim.Core.Bundle37");
            using var reader = new StreamReader(stream!, Encoding.UTF8);
            string text = reader.ReadToEnd().Replace("\r\n", "\n");
            var json = JObject.Parse(text);
            json["digest"] = BitConverter.ToString(FullCoreDiffusionDataPack.BundleDigest(text));
            return json;
        });

        internal readonly struct Cell
        {
            internal readonly double D1, D2, A1, A2, F1, F2, N1, N2, Down, Up;
            internal Cell(double[] r)
            {
                D1 = r[3]; D2 = r[4]; A1 = r[5]; A2 = r[6]; F1 = r[7]; F2 = r[8];
                N1 = r[9]; N2 = r[10]; Down = r[11]; Up = r[12];
            }

            private Cell(in Cell a, in Cell b, double t)
            {
                D1 = a.D1 + t * (b.D1 - a.D1); D2 = a.D2 + t * (b.D2 - a.D2);
                A1 = a.A1 + t * (b.A1 - a.A1); A2 = a.A2 + t * (b.A2 - a.A2);
                F1 = a.F1 + t * (b.F1 - a.F1); F2 = a.F2 + t * (b.F2 - a.F2);
                N1 = a.N1 + t * (b.N1 - a.N1); N2 = a.N2 + t * (b.N2 - a.N2);
                Down = a.Down + t * (b.Down - a.Down); Up = a.Up + t * (b.Up - a.Up);
            }
            internal Cell Plus(in Cell delta, double weight = 1) => new Cell(
                D1 + weight * delta.D1, D2 + weight * delta.D2, A1 + weight * delta.A1, A2 + weight * delta.A2,
                F1 + weight * delta.F1, F2 + weight * delta.F2, N1 + weight * delta.N1, N2 + weight * delta.N2,
                Down + weight * delta.Down, Up + weight * delta.Up);

            internal Cell(double d1, double d2, double a1, double a2, double f1, double f2, double n1, double n2,
                double down, double up)
            {
                D1 = d1; D2 = d2; A1 = a1; A2 = a2; F1 = f1; F2 = f2; N1 = n1; N2 = n2; Down = down; Up = up;
            }

            internal static Cell Mix(in Cell a, in Cell b, double t) => t == 0 ? a : t == 1 ? b : new Cell(a, b, t);
        }

        private static readonly int[] GridIds = { 22, 3, 23, 11, 1, 10, 24, 2, 25 };
        private readonly double _t0, _t2, _d0, _d2;
        private readonly Cell[][] _grid;
        private readonly double[][] _rows;
        private readonly int _branch;
        internal static Cell FreshReferenceFuel => new Cell(Data.Value["branches"]!["reference"]!["rows"]![0]!.ToObject<double[]>()!);
        internal bool IsReference => _branch == 1;
        internal bool HasFeedback => _t0 != _t2 || _d0 != _d2;
        internal double Buckling(int rowIndex) => _rows[rowIndex][2];

        internal BundleLibrary(JObject values)
        {
            _branch = values.Value<int>("bundle37_branch");
            _t0 = values.Value<double?>("bundle37_fuel_zero_k") ?? 960.15;
            _t2 = values.Value<double?>("bundle37_fuel_double_k") ?? 960.15;
            _d0 = values.Value<double?>("bundle37_density_zero") ?? 1082.88;
            _d2 = values.Value<double?>("bundle37_density_double") ?? 1082.88;
            double[][] Rows(int id) => Data.Value["branches"]![Branches[id - 1]]!["rows"]!.ToObject<double[][]>()!;
            _rows = Rows(_branch);
            // A reference-only transport export can serve a uniform-state
            // comparison. Never synthesize missing feedback branches.
            bool uniformReference = !HasFeedback && _t0 == 960.15 && _d0 == 1082.88;
            if (_branch == 1 && !uniformReference && Data.Value["branches"]!["hotFuel"] == null)
                throw new InvalidDataException("Reference-only lattice data requires --fixed-lattice-state.");
            _grid = _branch == 1 && !uniformReference
                ? GridIds.Select(id => Rows(id).Select(r => new Cell(r)).ToArray()).ToArray()
                : new[] { _rows.Select(r => new Cell(r)).ToArray() };
        }

        // Prescribed cycle exposures are averaged over every intersecting segment.
        internal Cell[][] Average(double start, double end)
        {
            var result = new Cell[_grid.Length][];
            for (int g = 0; g < _grid.Length; g++)
            {
                Cell mean = default;
                for (int i = 1; i < _rows.Length; i++)
                {
                    double x = _rows[i-1][0] * 8.64e7, y = _rows[i][0] * 8.64e7;
                    double lo = Math.Max(x, start), hi = Math.Min(y, end);
                    if (hi <= lo) continue;
                    var midpoint = Cell.Mix(_grid[g][i-1], _grid[g][i], ((lo + hi) * .5 - x) / (y - x));
                    mean = Cell.Mix(mean, midpoint, (hi - lo) / (hi - start));
                }
                result[g] = new[] { mean };
            }
            return result;
        }

        internal Cell Lookup(int lo, int hi, double w, double power, Cell[][]? average = null)
        {
            var grid = average ?? _grid;
            if (average != null) { lo = hi = 0; w = 0; }
            Cell At(int i) => Cell.Mix(grid[i][lo], grid[i][hi], w);
            if (grid.Length == 1) return At(0);
            double p = Math.Min(1, Math.Max(0, power * .5));
            double t = _t0 + p * (_t2 - _t0), d = _d0 + p * (_d2 - _d0);
            int i = (t < 960.15 ? 0 : 3) + (d < 1082.88 ? 0 : 1);
            double u = t < 960.15 ? (t - 303.15) / 657 : (t - 960.15) / 1113;
            double v = d < 1082.88 ? (d - 758.016) / 324.864 : (d - 1082.88) / 108.288;
            return Cell.Mix(Cell.Mix(At(i), At(i+1), v), Cell.Mix(At(i+3), At(i+4), v), u);
        }

        internal void Bind(JObject root)
        {
            var fuel = new JArray();
            var xe = new JArray();
            var table = root["coefficient_tables"]![0]!;
            double energy = (double)table["rows"]![0]!["energy_per_fission_j"]!;
            for (int i = 0; i < _rows.Length; i++)
            {
                var r = _rows[i];
                double exposure = r[0] * 8.64e7;
                var c = Lookup(i, i, 0, 1);
                fuel.Add(new JObject {
                    ["burnup_j_per_kg_hm"] = exposure, ["absorption_group1_per_m"] = c.A1,
                    ["absorption_group2_per_m"] = c.A2, ["fission_group1_per_m"] = c.F1,
                    ["fission_group2_per_m"] = c.F2, ["nu_fission_group1_per_m"] = c.N1,
                    ["nu_fission_group2_per_m"] = c.N2, ["downscatter_group1_to_2_per_m"] = c.Down,
                    ["chi_group1"] = r[13], ["energy_per_fission_j"] = energy });
                xe.Add(new JObject { ["burnup_j_per_kg_hm"] = exposure,
                    ["xe135_number_density_m3"] = i == 0 || _branch == 14 ? 0 : r[15] });
            }
            table["rows"] = fuel;
            var reference = root["xenon_reference"]!;
            reference["rows"] = xe;
            reference["source_provenance"] = "DRAGON homogenized Xe-135 inventory, " + Branches[_branch - 1];
            reference["reference_specific_power_w_per_kg_hm"] = 1000 *
                (Data.Value["branches"]![Branches[_branch - 1]]!["changes"]!.Value<double?>("powerMWPerT") ?? 31.9713);

            // Derive the cell-homogenized thermal capture cross section from the
            // reference lattice's own equilibrium balance nearest 3 MWd/kg so live
            // Bateman xenon matches DRAGON's tabulated N_Xe with zero bias at
            // reference power.  Fast capture comes from the paired withoutXe135
            // branch when present.  Both capture and diffusion use worth scale 1.0.
            var branches = Data.Value["branches"]!;
            var withXe = (JArray)branches["reference"]!["rows"]!;
            int refIdx = Enumerable.Range(1, withXe.Count - 1)
                .OrderBy(k => Math.Abs((double)withXe[k][0]! - 3000)).First();
            double refXeDensity = (double)withXe[refIdx][15]!;
            double fastCapture = 0;
            if (branches["withoutXe135"]?["rows"] is JArray withoutXe)
            {
                double deltaDensity = refXeDensity - (double)withoutXe[refIdx][15]!;
                if (deltaDensity > 0)
                    fastCapture = Math.Max(0, ((double)withXe[refIdx][5]! - (double)withoutXe[refIdx][5]!) / deltaDensity);
            }
            double nodeVolume = (double)root["geometry"]!["node_volume_m3"]!;
            double refPowerWPerKg = 1000 *
                (Data.Value["reference"]!.Value<double?>("powerMWPerT") ?? 31.9713);
            double fissionRateRef = refPowerWPerKg * SyntheticGameCoreState.DefaultHeavyMetalMassKg /
                (nodeVolume * energy);
            double b2Ref = (double)withXe[refIdx][2]!;
            double d2Ref = (double)withXe[refIdx][4]!;
            double a2Ref = (double)withXe[refIdx][6]!;
            double f1Ref = (double)withXe[refIdx][7]!;
            double f2Ref = (double)withXe[refIdx][8]!;
            double s12Ref = (double)withXe[refIdx][11]!;
            double s21Ref = (double)withXe[refIdx][12]!;
            double fluxRatio = s12Ref / (a2Ref + s21Ref + d2Ref * b2Ref);
            double phi1Ref = fissionRateRef / (f1Ref + f2Ref * fluxRatio);
            double phi2Ref = phi1Ref * fluxRatio;
            double gammaI = (double)root["xenon_kinetics"]!["iodine_yield"]!;
            double gammaXe = (double)root["xenon_kinetics"]!["xenon_yield"]!;
            double thermalCapture = ((gammaI + gammaXe) * fissionRateRef / refXeDensity
                - PracticeXenonData.LambdaXe - fastCapture * phi1Ref) / phi2Ref;
            root["xenon_kinetics"] = new JObject
            {
                ["iodine_yield"] = gammaI,
                ["xenon_yield"] = gammaXe,
                ["fast_capture_m2"] = fastCapture,
                ["thermal_capture_m2"] = thermalCapture,
                ["thermal_worth_scale"] = 1.0
            };

            string library = Data.Value["iaea69Sha256"] == null ? "E6MLIB" : "IAEA69";
            root["source_provenance"] = "DRAGON CFC-CELL " + library + " " + Branches[_branch - 1] + " SHA256 " + Data.Value["digest"];
        }
    }
}
