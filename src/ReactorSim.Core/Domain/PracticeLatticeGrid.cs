using System;

namespace ReactorSim.Core
{
    // A reconstructed sensitivity grid, not a transport-generated library.
    // SNU thesis 10371/140599 (2018), sec. 3.1, Tables 3.1, 3.2 and 3.8.
    // See docs/physics/active-two-group-solver.md for the transfer assumptions.
    internal sealed class PracticeLatticeGrid
    {
        internal const double ReferenceK = 960.2;
        internal const double UpperK = 965.2;
        internal const double MinDensity = 0.99;
        internal const double MaxDensity = 1.01;
        private readonly Slice[] _slices;

        internal PracticeLatticeGrid(BurnupCoefficientTable table)
        {
            _slices = new Slice[table.Rows.Count];
            for (int i = 0; i < _slices.Length; i++)
                _slices[i] = new Slice(table.Rows[i].Coefficients);
        }

        // Store increments, preserving the exact nominal pack interpolation.
        internal readonly struct Delta
        {
            internal readonly double A1, A2, F1, F2, NuF1, NuF2, Scatter;

            private Delta(double a1, double a2, double f1, double f2, double nuF1, double nuF2, double scatter)
            {
                A1 = a1; A2 = a2; F1 = f1; F2 = f2;
                NuF1 = nuF1; NuF2 = nuF2; Scatter = scatter;
            }

            internal static Delta Corner(BurnupCoefficientValues c, double t, double densityOffset)
            {
                // N in atoms/(barn cm), microscopic capture in barns.
                // Transfer dimensionless moderator shares, never absolute cm^-1 values.
                const double n = 0.09792;
                const double m1 = n * 2.337e-4, m2 = n * 4.941e-4;
                const double share1 = m1 / (0.001663 - 0.000331 + m1);
                const double share2 = m2 / (0.003439 - 0.001766 + m2);
                // Table 3.8 reports percentage differences over +5 K.
                double df1 = t * (-0.00105 / 100), df2 = t * (-0.02125 / 100);
                double f1 = c.FissionGroup1PerM * df1, f2 = c.FissionGroup2PerM * df2;
                double capture1 = c.AbsorptionGroup1PerM - c.FissionGroup1PerM;
                double capture2 = c.AbsorptionGroup2PerM - c.FissionGroup2PerM;
                return new Delta(
                    f1 + capture1 * (t * (-0.03640 / 100) + densityOffset * share1),
                    f2 + capture2 * (t * (-0.01898 / 100) + densityOffset * share2),
                    f1, f2, c.NuFissionGroup1PerM * df1, c.NuFissionGroup2PerM * df2,
                    c.DownscatterGroup1To2PerM * (t * (0.00043 / 100) + densityOffset));
            }

            internal static Delta Mix(in Delta a, in Delta b, double w) => new Delta(
                a.A1 + w * (b.A1 - a.A1), a.A2 + w * (b.A2 - a.A2),
                a.F1 + w * (b.F1 - a.F1), a.F2 + w * (b.F2 - a.F2),
                a.NuF1 + w * (b.NuF1 - a.NuF1), a.NuF2 + w * (b.NuF2 - a.NuF2),
                a.Scatter + w * (b.Scatter - a.Scatter));
        }

        private readonly struct Slice
        {
            private readonly Delta _coldLow, _coldHigh, _hotLow, _hotHigh;

            internal Slice(BurnupCoefficientValues row)
            {
                _coldLow = Delta.Corner(row, 0, MinDensity - 1);
                _coldHigh = Delta.Corner(row, 0, MaxDensity - 1);
                _hotLow = Delta.Corner(row, 1, MinDensity - 1);
                _hotHigh = Delta.Corner(row, 1, MaxDensity - 1);
            }

            internal Delta Evaluate(double t, double d) =>
                Delta.Mix(Delta.Mix(_coldLow, _coldHigh, d), Delta.Mix(_hotLow, _hotHigh, d), t);
        }

        internal Delta Lookup(BurnupCoefficientLookupResult burnup, double kelvin, double relativeDensity,
            BurnupCoefficientValues? average = null)
        {
            if (!(kelvin >= ReferenceK && kelvin <= UpperK))
                throw new ArgumentOutOfRangeException(nameof(kelvin));
            if (!(relativeDensity >= MinDensity && relativeDensity <= MaxDensity))
                throw new ArgumentOutOfRangeException(nameof(relativeDensity));
            if (kelvin == ReferenceK && relativeDensity == 1) return default;
            double t = (kelvin - ReferenceK) / (UpperK - ReferenceK);
            double d = (relativeDensity - MinDensity) / (MaxDensity - MinDensity);
            // The branch increments are linear in the base row, so they commute
            // with the exact interval average used by the channel reference.
            if (average != null) return new Slice(average).Evaluate(t, d);
            return Delta.Mix(_slices[burnup.BracketLowerIndex].Evaluate(t, d),
                _slices[burnup.BracketUpperIndex].Evaluate(t, d), burnup.InterpolationFraction);
        }
    }
}
