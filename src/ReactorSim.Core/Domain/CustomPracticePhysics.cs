using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ReactorSim.Core
{
    /// <summary>Per-pack tuning for the practice physics outside the diffusion tables.</summary>
    internal sealed class CustomPracticePhysics
    {
        public static readonly CustomPracticePhysics Default = new CustomPracticePhysics(new JObject());

        public CustomPracticePhysics(JObject values, double iodineYield = PracticeXenonData.GammaI,
            double xenonYield = PracticeXenonData.GammaXe, double thermalCaptureM2 = PracticeXenonData.SigmaGroup2M2,
            double thermalWorthScale = 1, CoreLayout? layout = null, PracticeIncrements? increments = null,
            double fastCaptureM2 = PracticeXenonData.SigmaGroup1M2)
        {
            double Scale(string name) => values.Value<double?>(name) ?? 1;
            Increments = increments;
            Layout = layout ?? Candu6CoreTopologyFactory.Standard;
            Local = new PracticeLocalResponse(values, Layout);
            ThermalPowerMultiplier = Scale("thermal_power_multiplier");
            ZoneFastAbsorption = PracticeLiquidZoneRrsIdentity.Group1AbsorptionPerMPerFillFraction * Scale("lzc_fast_absorption_multiplier");
            ZoneThermalAbsorption = PracticeLiquidZoneRrsIdentity.Group2AbsorptionPerMPerFillFraction * Scale("lzc_thermal_absorption_multiplier");
            GammaI = iodineYield * Scale("iodine_yield_multiplier");
            GammaXe = xenonYield * Scale("xenon_yield_multiplier");
            LambdaI = PracticeXenonData.LambdaI / Scale("iodine_half_life_multiplier");
            LambdaXe = PracticeXenonData.LambdaXe / Scale("xenon_half_life_multiplier");
            SigmaFast = values.Value<double?>("xenon_fast_absorption_m2") ?? fastCaptureM2;
            SigmaThermalCapture = thermalCaptureM2 * Scale("xenon_thermal_absorption_multiplier");
            // Legacy synthetic packs can fit the compact group's worth separately.
            SigmaThermal = SigmaThermalCapture * thermalWorthScale;
            if (Local.Library != null)
            {
                BurnupTable = PracticeXenonBurnupTable.Embedded.Scale(
                    Scale("iodine_yield_multiplier"),
                    Scale("xenon_yield_multiplier"),
                    LambdaI,
                    LambdaXe,
                    values.Value<double?>("xenon_fast_absorption_m2"),
                    Scale("xenon_thermal_absorption_multiplier"),
                    thermalWorthScale);
            }
        }

        internal PracticeIncrements? Increments { get; }
        internal CoreLayout Layout { get; }
        internal PracticeLocalResponse Local { get; }
        internal PracticeXenonBurnupTable? BurnupTable { get; }
        public double ThermalPowerMultiplier { get; }
        public double ZoneFastAbsorption { get; }
        public double ZoneThermalAbsorption { get; }
        public double GammaI { get; }
        public double GammaXe { get; }
        public double LambdaI { get; }
        public double LambdaXe { get; }
        public double SigmaFast { get; }
        public double SigmaThermal { get; }
        public double SigmaThermalCapture { get; }

        internal XenonKineticsPoint KineticsAt(double burnupJPerKgHm) =>
            BurnupTable != null
                ? BurnupTable.At(burnupJPerKgHm)
                : new XenonKineticsPoint(GammaI, GammaXe, LambdaI, LambdaXe, SigmaFast, SigmaThermalCapture, SigmaThermal);
    }

    public sealed partial class FullCoreDiffusionDataPack
    {
        // Only generated practice packs have a content-derived version. Arbitrary JSON packs
        // can supply their own version string, so they must never share a reference by that string.
        internal string? PracticeContentKey { get; private set; }
        public const string CustomPracticeVersionPrefix = "custom-practice-v1-";
        internal CustomPracticePhysics PracticePhysics { get; }
        internal static byte[] BundleDigest(string text) => Sha256(text);
        public CoreLayout Layout => PracticePhysics.Layout;
        public bool UsesReferenceLattice => PracticePhysics.Local.Library?.IsReference == true;
        public bool UsesBundleLibrary => PracticePhysics.Local.Library != null;
        internal bool UsesDeviceSupercells => PracticePhysics.Local.DeviceSupercells != null;
        public bool UsesTransportCycle => UsesReferenceLattice && UsesDeviceSupercells && PracticePhysics.Local.Reflector != null;
        public double PracticeThermalPowerMultiplier => PracticePhysics.ThermalPowerMultiplier;

        public PracticeLiquidZoneRrsMapping CreatePracticeZoneMapping()
        {
            var result = UsesDeviceSupercells
                ? PracticeLiquidZoneRrsMapping.TryCreateCandu6(0, 0, Layout, transport: true)
                : PracticeLiquidZoneRrsMapping.TryCreateCandu6(
                    PracticePhysics.ZoneFastAbsorption, PracticePhysics.ZoneThermalAbsorption, Layout);
            if (!result.IsValid) throw new InvalidOperationException(result.FirstDiagnostic.ToString());
            return result.Value;
        }

        // Numeric overrides can only address existing active fields. Matching Xe
        // burnup knots are derived from the fuel knots, as required by the loader.
        public static ContractValidationResult<FullCoreDiffusionDataPack> TryLoadPracticeOverrides(
            IReadOnlyDictionary<string, double> overrides) => TryLoadPracticeOverrides(overrides, null);

        private static ContractValidationResult<FullCoreDiffusionDataPack> TryLoadPracticeOverrides(
            IReadOnlyDictionary<string, double> overrides, string? requiredBasePack)
        {
            using var stream = typeof(FullCoreDiffusionDataPack).Assembly.GetManifestResourceStream(EmbeddedResourceName);
            if (stream == null) return TryLoadEmbeddedCandu6();
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            var root = JObject.Parse(reader.ReadToEnd());
            string? activeBasePack = (string?)root["data_pack_version"];
            if (requiredBasePack != null && requiredBasePack != activeBasePack)
                return Invalid("CustomPhysics.Profile.BasePack", "basePack",
                    "This profile requires " + requiredBasePack + ", but the active base pack is " + activeBasePack + ".");
            var layout = Candu6CoreTopologyFactory.Standard;
            if (overrides.Keys.Any(k => k.StartsWith("layout.", StringComparison.Ordinal)))
            {
                var rows = new int[Candu6CoreTopologyFactory.GridHeight];
                var remaining = overrides.ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);
                for (int i = 0; i < rows.Length; i++)
                {
                    string key = "layout.row" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    if (!remaining.TryGetValue(key, out double bits) || bits < 0 || bits >= (1 << Candu6CoreTopologyFactory.GridWidth) || bits != Math.Truncate(bits))
                        return Invalid("CustomPhysics.Layout.Invalid", key, "Supply all 22 rows as unsigned 22-bit integers.");
                    rows[i] = (int)bits;
                    remaining.Remove(key);
                }
                overrides = remaining;
                try { layout = CoreLayout.FromRows(rows); }
                catch (ArgumentException ex) { return Invalid("CustomPhysics.Layout.Invalid", "layout", ex.Message); }
                if (layout != Candu6CoreTopologyFactory.Standard)
                {
                    root["channel_count"] = layout.ChannelCount;
                    root["topology_schema_id"] = layout.SchemaId;
                    root["layout_rows"] = new JArray(rows);
                    var zones = PracticeLiquidZoneRrsMapping.TryCreateCandu6(layout: layout);
                    if (!zones.IsValid) return Invalid("CustomPhysics.Layout.Zones", "layout", zones.FirstDiagnostic.ToString());
                }
            }
            PracticeIncrements? increments = null;
            try
            {
                var layers = PracticeIncrements.Collect(overrides);
                if (layers.Count > 0)
                {
                    increments = new PracticeIncrements(layout, layers);
                    root["increments"] = layers;
                }
            }
            catch (ArgumentException ex)
            {
                return Invalid("CustomPhysics.Increments.Invalid", "increments", ex.Message);
            }
            var practice = new JObject
            {
                ["thermal_power_multiplier"] = 1.0,
                ["lzc_fast_absorption_multiplier"] = 1.0,
                ["lzc_thermal_absorption_multiplier"] = 1.0,
                ["iodine_yield_multiplier"] = 1.0,
                ["xenon_yield_multiplier"] = 1.0,
                ["iodine_half_life_multiplier"] = 1.0,
                ["xenon_half_life_multiplier"] = 1.0,
                ["xenon_fast_absorption_m2"] = 0.0,
                ["xenon_thermal_absorption_multiplier"] = 1.0
            };
            // Keep existing custom pack hashes stable. Serialize extensions in
            // canonical order only when their values differ from the defaults.
            foreach (var field in PracticeLocalResponse.Fields)
            {
                string path = "practice." + field.Key;
                if (!overrides.TryGetValue(path, out double value)) continue;
                double min = field.Key.StartsWith("bundle37_fuel_", StringComparison.Ordinal) ? 303.15 :
                    field.Key.StartsWith("bundle37_density_", StringComparison.Ordinal) ? 758.016 :
                    field.Key.StartsWith("grid_fuel_", StringComparison.Ordinal) ? PracticeLatticeGrid.ReferenceK :
                    field.Key.StartsWith("grid_density_", StringComparison.Ordinal) ? PracticeLatticeGrid.MinDensity : 0;
                if (!ContractValidation.IsFinite(value) || value < min || value > field.Max ||
                    (value == 0 && BitConverter.DoubleToInt64Bits(value) < 0))
                    return Invalid("CustomPhysics.PracticeRange.Invalid", path, "Outside the local response range.");
                if (value != field.Default) practice[field.Key] = value;
            }
            root["practice"] = practice;
            var fuelRows = (JArray)root["coefficient_tables"]![0]!["rows"]!;
            var xenonRows = (JArray)root["xenon_reference"]!["rows"]!;
            var fields = new[] { root["geometry"]!, root["solver"]!, root["adjusters"]!, fuelRows, xenonRows, practice }
                .SelectMany(section => ((JContainer)section).Descendants().OfType<JValue>())
                .Where(value => (value.Type == JTokenType.Float || value.Type == JTokenType.Integer) &&
                    !value.Path.StartsWith("geometry.vacuum_boundary_conductance_m2.", StringComparison.Ordinal) &&
                    !value.Path.Equals("coefficient_tables[0].rows[0].burnup_j_per_kg_hm", StringComparison.Ordinal) &&
                    (!value.Path.StartsWith("xenon_reference.rows", StringComparison.Ordinal) ||
                        (value.Path.EndsWith(".xe135_number_density_m3", StringComparison.Ordinal) &&
                         !value.Path.StartsWith("xenon_reference.rows[0]", StringComparison.Ordinal))))
                .ToDictionary(value => value.Path, StringComparer.Ordinal);

            foreach (var edit in overrides)
            {
                string path = edit.Key;
                double value = edit.Value;
                if (path.StartsWith("increments.", StringComparison.Ordinal)) continue;
                if (PracticeLocalResponse.Fields.Any(f => path == "practice." + f.Key)) continue;
                if (!fields.TryGetValue(path, out JValue field) || !ContractValidation.IsFinite(value) ||
                    value < 0 || (value == 0 && BitConverter.DoubleToInt64Bits(value) < 0))
                    return Invalid("CustomPhysics.Parameter.Invalid", path, "Use a supported physics parameter and a finite nonnegative value.");
                if (value == field.Value<double>()) continue;

                if (path == "solver.maximum_iterations" || path == "solver.maximum_inner_iterations")
                {
                    // Keep browser work bounded even with an uncooperative model.
                    if (value < 1 || value > field.Value<double>() || value != Math.Truncate(value))
                        return Invalid("CustomPhysics.Iterations.Invalid", path, "Use a whole number between 1 and the default iteration limit.");
                    field.Replace(new JValue((int)value));
                    continue;
                }

                if (path.StartsWith("practice.", StringComparison.Ordinal))
                {
                    double minimum = path == "practice.thermal_power_multiplier" || path.Contains("_half_life_") ? 0.01 : 0;
                    double maximum = path == "practice.xenon_fast_absorption_m2" ? 1e-23 : 10;
                    if (value < minimum || value > maximum)
                        return Invalid("CustomPhysics.PracticeRange.Invalid", path, "The value is outside the supported practice range.");
                }
                field.Value = value;
            }

            if (practice.Properties().Any(p => p.Name.StartsWith("grid_", StringComparison.Ordinal)) &&
                (practice["fuel_temperature_feedback"] != null || practice["moderator_density_feedback"] != null))
                return Invalid("CustomPhysics.Grid.Conflict", "practice",
                    "Set both illustrative feedback strengths to zero before using the lattice grid.");

            for (int n = 0; n < xenonRows.Count; n++)
                xenonRows[n]["burnup_j_per_kg_hm"] = fuelRows[n]["burnup_j_per_kg_hm"]!.DeepClone();

            double branch = practice.Value<double?>("bundle37_branch") ?? 0;
            if (practice["refine_devices"] != null &&
                (practice.Value<double>("refine_devices") != 1 || branch != 0))
                return Invalid("CustomPhysics.Mesh.Unsupported", "practice.refine_devices",
                    "Choose 0 or 1 for device refinement. Half-pitch requires built-in game fuel.");
            if (layout != Candu6CoreTopologyFactory.Standard && branch == 1)
                return Invalid("CustomPhysics.Layout.Reference", "practice.bundle37_branch",
                    "The calibrated DRAGON reference cycle requires the standard outline. Choose built-in game fuel or a fixed branch.");
            if (branch != Math.Truncate(branch) || (branch != 1 && practice.Properties().Any(p =>
                p.Name.StartsWith("bundle37_", StringComparison.Ordinal) && p.Name != "bundle37_branch")))
                return Invalid("CustomPhysics.Bundle.Branch", "practice.bundle37_branch",
                    "Choose a whole branch number. Local temperature and density require the reference branch.");
            if (practice["radial_reflector_m"] != null && branch == 0)
                return Invalid("CustomPhysics.Reflector.Lattice", "practice.radial_reflector_m",
                    "The explicit reflector requires bundle diffusion coefficients.");
            if (practice["device_supercells"] != null)
            {
                double deviceMode = practice.Value<double>("device_supercells");
                if ((deviceMode != 1 && deviceMode != 2) || branch == 0)
                    return Invalid("CustomPhysics.Devices.Lattice", "practice.device_supercells",
                        "Transport device supercells require a DRAGON bundle branch and a setting of 1 or 2.");
                if (practice.Value<double>("lzc_fast_absorption_multiplier") != 1 ||
                    practice.Value<double>("lzc_thermal_absorption_multiplier") != 1 ||
                    overrides.Keys.Any(k => k.StartsWith("adjusters.", StringComparison.Ordinal)))
                    return Invalid("CustomPhysics.Devices.Conflict", "practice.device_supercells",
                        "Reset synthetic adjuster and liquid-zone absorption settings to use transport device supercells.");
                root["device_supercell_identity"] = deviceMode == 2
                    ? DeviceSupercell.EmbeddedSeries.Identity
                    : DeviceSupercell.Embedded.Identity;
            }
            if (branch > 0)
            {
                if (practice.Properties().Any(p => p.Name.StartsWith("grid_", StringComparison.Ordinal)) ||
                    practice["fuel_temperature_feedback"] != null || practice["moderator_density_feedback"] != null ||
                    practice["moderator_poison_per_m"] != null || overrides.Keys.Any(k =>
                        k.StartsWith("coefficient_tables", StringComparison.Ordinal) ||
                        k.StartsWith("xenon_reference", StringComparison.Ordinal)))
                    return Invalid("CustomPhysics.Bundle.Conflict", "practice",
                        "Reset fuel and xenon rows, illustrative feedback, uniform poison and the sensitivity grid before selecting DRAGON.");
                new BundleLibrary(practice).Bind(root);
                if (root["xenon_kinetics"]?["fast_capture_m2"] != null &&
                    !overrides.ContainsKey("practice.xenon_fast_absorption_m2"))
                    practice.Remove("xenon_fast_absorption_m2");
                if (practice["radial_reflector_m"] != null)
                {
                    // Bind the condensed material and mesh to the opt-in pack identity.
                    root["reflector_material"] = new JArray(RadialReflector.Layers, RadialReflector.D1,
                        RadialReflector.D2, RadialReflector.A1, RadialReflector.A2,
                        RadialReflector.S12, RadialReflector.S21);
                }
            }
            // Refined transverse conductances use each subcell's boundary distance.
            if (practice["refine_devices"] != null) root["mesh_solver_revision"] = 4;
            string version = CustomPracticeVersionPrefix + BitConverter.ToString(Sha256(root.ToString(Formatting.None)))
                .Replace("-", string.Empty).ToLowerInvariant();
            var table = root["coefficient_tables"]![0]!;
            table["data_version"] = version;
            table["source_provenance"] = branch > 0 ? root["source_provenance"]!.DeepClone() : "Player-configured practice fuel table based on the embedded CANDU-6 pack.";
            table["checksum"] = BitConverter.ToString(Sha256(fuelRows.ToString(Formatting.None))).Replace("-", string.Empty);
            root["data_pack_version"] = version;
            root["evidence_class"] = "custom-practice";
            if (branch == 0) root["source_provenance"] = "Player-configured practice physics based on the embedded CANDU-6 pack.";
            var result = TryLoadJson(root.ToString(Formatting.None), practice, layout, increments);
            if (result.IsValid) result.Value.PracticeContentKey = version;
            return result;
        }
    }
}
