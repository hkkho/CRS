using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ReactorSim.Core
{
    // Custom practice parameters. Preserve illustrative power curves for existing replays.
    internal sealed class PracticeLocalResponse
    {
        internal static readonly (string Key, double Default, double Max)[] Fields =
        {
            ("refine_devices", 0, 1), ("bundle37_branch", 0, 29), ("radial_reflector_m", 0, 2),
            ("device_supercells", 0, 2), ("bundle37_coolant_feedback", 0, 1),
            ("bundle37_fuel_zero_k", 960.15, 2073.15), ("bundle37_fuel_double_k", 960.15, 2073.15),
            ("bundle37_density_zero", 1082.88, 1191.168), ("bundle37_density_double", 1082.88, 1191.168),
            ("left_rod_fraction", 0, 1), ("right_rod_fraction", 0, 1),
            ("rod_fast_per_m", 0.003, 1), ("rod_thermal_per_m", 0.03, 1),
            ("fuel_temperature_feedback", 0, 1), ("moderator_density_feedback", 0, 1),
            ("moderator_poison_per_m", 0, 0.01),
            ("grid_fuel_zero_k", PracticeLatticeGrid.ReferenceK, PracticeLatticeGrid.UpperK),
            ("grid_fuel_double_k", PracticeLatticeGrid.ReferenceK, PracticeLatticeGrid.UpperK),
            ("grid_density_zero", 1, PracticeLatticeGrid.MaxDensity),
            ("grid_density_double", 1, PracticeLatticeGrid.MaxDensity)
        };

        private readonly double _fuel, _density;
        internal double PoisonPerM { get; }
        private readonly double _t0, _t2, _d0, _d2;
        internal bool UseGrid => _t0 != PracticeLatticeGrid.ReferenceK || _t2 != PracticeLatticeGrid.ReferenceK ||
            _d0 != 1 || _d2 != 1;
        internal RadialReflector? Reflector { get; }
        internal BundleLibrary? Library { get; }
        internal DeviceSupercell? DeviceSupercells { get; }
        internal bool HasFeedback => Library?.HasFeedback == true || _fuel != 0 || _density != 0 || _t0 != _t2 || _d0 != _d2;

        internal (double Kelvin, double RelativeDensity) State(double relativePower)
        {
            double w = Math.Min(1, Math.Max(0, relativePower / 2));
            return (_t0 + w * (_t2 - _t0), _d0 + w * (_d2 - _d0));
        }
        internal bool RefineDevices { get; }
        internal StaticAbsorptionOverlay? Rods { get; }

        internal PracticeLocalResponse(JObject values, CoreLayout layout)
        {
            double Read(string key) => values.Value<double?>(key) ??
                Array.Find(Fields, field => field.Key == key).Default;
            if (Read("bundle37_branch") > 0) Library = new BundleLibrary(values);
            double deviceMode = Read("device_supercells");
            if (deviceMode == 1) DeviceSupercells = DeviceSupercell.Embedded;
            else if (deviceMode == 2) DeviceSupercells = DeviceSupercell.EmbeddedSeries;
            RefineDevices = Read("refine_devices") == 1;
            double thickness = Read("radial_reflector_m");
            if (thickness > 0) Reflector = new RadialReflector(thickness);
            _t0 = Read("grid_fuel_zero_k");
            _t2 = Read("grid_fuel_double_k");
            _d0 = Read("grid_density_zero");
            _d2 = Read("grid_density_double");
            _fuel = Read("fuel_temperature_feedback");
            _density = Read("moderator_density_feedback");
            PoisonPerM = Read("moderator_poison_per_m");
            double left = Read("left_rod_fraction"), right = Read("right_rod_fraction");
            if (left == 0 && right == 0) return;
            double fast = Read("rod_fast_per_m"), thermal = Read("rod_thermal_per_m");
            var entries = new List<StaticAbsorptionOverlayEntry>();
            // One pitch wide, one bundle long, centred on interstitial lines
            // +/-3 pitches and the axial midplane. Split over the four adjacent
            // cells. The tip moves continuously from +8 to -8 pitches.
            for (uint channel = 0; channel < layout.ChannelCount; channel++)
            {
                var p = layout.GetPosition(channel);
                double x = p.Column - 10.5;
                if (Math.Abs(Math.Abs(x) - 3) != 0.5) continue;
                double bottom = 10.0 - p.DisplayRow;
                double tip = 8 - 16 * (x < 0 ? left : right);
                double weight = 0.25 * Math.Max(0, Math.Min(bottom + 1, 8) - Math.Max(bottom, tip));
                if (weight == 0) continue;
                for (uint z = 5; z <= 6; z++)
                    entries.Add(new StaticAbsorptionOverlayEntry(
                        new NodeKey(new ChannelId(channel), new BundlePosition(z)), fast * weight, thermal * weight));
            }
            if (entries.Count > 0)
                Rods = StaticAbsorptionOverlay.TryCreate("practice-static-absorbers-v1", entries).Value;
        }

        // Uniform half-power knots. Saturate outside the authored domain.
        private static readonly double[] FuelKelvin = { 550, 725, 900, 1090, 1300, 1530, 1780 };
        private static readonly double[] RelativeDensity = { 1.004, 1.002, 1, 0.997, 0.993, 0.988, 0.982 };

        internal (double FastAbsorption, double Downscatter) Factors(double relativePower)
        {
            double u = Math.Min(6, Math.Max(0, relativePower * 2));
            int i = Math.Min(5, (int)u);
            double t = u - i;
            double temperature = FuelKelvin[i] + t * (FuelKelvin[i + 1] - FuelKelvin[i]);
            double density = RelativeDensity[i] + t * (RelativeDensity[i + 1] - RelativeDensity[i]);
            return (1 + _fuel * 0.01 * (Math.Sqrt(temperature / 900) - 1),
                1 + _density * (density - 1));
        }
    }
}
