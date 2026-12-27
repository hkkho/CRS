using System;
using System.Collections.Generic;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>Six device-centred homogenized assemblies, fourteen compartments.
    /// St-Aubin/Marleau 2018 Figs. 1-2: two axial planes, three transverse columns.
    /// Vertical endpoints rounded to lattice boundaries are authored approximations.</summary>
    public sealed class PracticeLiquidZoneTube
    {
        internal PracticeLiquidZoneTube(uint zone, double xPitch, double bottomPitch, double topPitch, double zBundles)
        {
            ZoneId = zone;
            HorizontalCentreM = xPitch * PracticeAdjusters.LatticePitchM;
            VerticalMinimumM = bottomPitch * PracticeAdjusters.LatticePitchM;
            VerticalMaximumM = topPitch * PracticeAdjusters.LatticePitchM;
            AxialCentreM = zBundles * PracticeAdjusters.BundleLengthM;
        }
        public uint ZoneId { get; }
        public double HorizontalCentreM { get; }
        public double VerticalMinimumM { get; }
        public double VerticalMaximumM { get; }
        public double AxialCentreM { get; }
    }

    /// <summary>Water surface within one homogenized tube compartment and fuel cell.</summary>
    public sealed class PracticeLiquidZoneWaterColumn
    {
        internal PracticeLiquidZoneWaterColumn(double bottom, double top, double cellBottom, double cellTop)
        { BottomM = bottom; TopM = top; CellBottomM = cellBottom; CellTopM = cellTop; }
        public double BottomM { get; }
        public double TopM { get; }
        public double CellBottomM { get; }
        public double CellTopM { get; }
        public double FilledOverlapFraction(double fill) => PracticeLiquidZoneTubes.Overlap(
            CellBottomM, CellTopM, BottomM, BottomM + fill * (TopM - BottomM)) /
            PracticeLiquidZoneTubes.Overlap(CellBottomM, CellTopM, BottomM, TopM);
    }

    public static class PracticeLiquidZoneTubes
    {
        public const string LayoutId = "candu6-six-tubes-fourteen-compartments-moving-water-v1";
        public static IReadOnlyList<PracticeLiquidZoneTube> Compartments { get; } = Array.AsReadOnly(
            new[] { 3.0, 9.0 }.SelectMany((z, half) => new[]
            {
                new PracticeLiquidZoneTube((uint)(7 * half), -6, -7, 1, z),
                new PracticeLiquidZoneTube((uint)(7 * half + 1), -6, 1, 9, z),
                new PracticeLiquidZoneTube((uint)(7 * half + 2), 0, -10, -4, z),
                new PracticeLiquidZoneTube((uint)(7 * half + 3), 0, -4, 4, z),
                new PracticeLiquidZoneTube((uint)(7 * half + 4), 0, 4, 11, z),
                new PracticeLiquidZoneTube((uint)(7 * half + 5), 6, -7, 1, z),
                new PracticeLiquidZoneTube((uint)(7 * half + 6), 6, 1, 9, z)
            }).ToArray());

        internal static double Overlap(double a0, double a1, double b0, double b1) =>
            Math.Max(0, Math.Min(a1, b1) - Math.Max(a0, b0));

        internal static (PracticeLiquidZoneTube? Tube, double Fraction, PracticeLiquidZoneWaterColumn? Water) Binding(NodeKey node, CoreLayout? layout = null)
        {
            double pitch = PracticeAdjusters.LatticePitchM, length = PracticeAdjusters.BundleLengthM;
            var p = (layout ?? Candu6CoreTopologyFactory.Standard).GetPosition(node.ChannelId.Value);
            double x = (p.Column - 10.5) * pitch, y = (10.5 - p.DisplayRow) * pitch;
            foreach (var tube in Compartments)
            {
                double transverse = Overlap(x - pitch / 2, x + pitch / 2,
                    tube.HorizontalCentreM - pitch / 2, tube.HorizontalCentreM + pitch / 2) / pitch;
                double vertical = Overlap(y - pitch / 2, y + pitch / 2, tube.VerticalMinimumM, tube.VerticalMaximumM) / pitch;
                double axial = Overlap(node.Position.Value * length, (node.Position.Value + 1) * length,
                    tube.AxialCentreM - length / 2, tube.AxialCentreM + length / 2) / length;
                double fraction = transverse * vertical * axial;
                if (fraction > 1e-12) return (tube, fraction,
                    new PracticeLiquidZoneWaterColumn(tube.VerticalMinimumM, tube.VerticalMaximumM, y - pitch / 2, y + pitch / 2));
            }
            return (null, 0, null);
        }
    }
}
