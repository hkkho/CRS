namespace LatticeGenerator;

// Per unit axial length, fast to thermal. Scattering is only to the next group.
internal sealed record Group(double DiffusionM, double AbsorptionPerM, double FissionPerM,
    double NuFissionPerM, double DownscatterPerM);
internal sealed record Region(double OuterRadiusM, Group[] Groups);
internal sealed record Cell(double BurnupJPerKgHm, Region[] Regions);
internal sealed record ReactionRates(double Absorption, double Fission, double Production, double Downscatter);
internal sealed record Result(double K, int Iterations, double SourceError, double BalanceError,
    ReactionRates Fast, ReactionRates Thermal);

internal static class RadialCell
{
    // Reflective axis and outer boundary. Each matrix is symmetric tridiagonal
    // after multiplying the balance equation by the annular area.
    private sealed class Loss
    {
        private readonly double[] _inversePivot;
        private readonly double[] _face;

        internal Loss(double[] area, double[] radius, double[] width, Group[] material)
        {
            _face = new double[area.Length + 1];
            _inversePivot = new double[area.Length];
            for (int i = 1; i < area.Length; i++)
            {
                double resistance = width[i - 1] / (2 * material[i - 1].DiffusionM)
                    + width[i] / (2 * material[i].DiffusionM);
                _face[i] = 2 * Math.PI * radius[i] / resistance;
            }
            for (int i = 0; i < area.Length; i++)
            {
                double loss = material[i].AbsorptionPerM + material[i].DownscatterPerM;
                double pivot = area[i] * loss + _face[i] + _face[i + 1];
                if (i > 0) pivot -= _face[i] * _face[i] * _inversePivot[i - 1];
                if (!double.IsFinite(pivot) || pivot <= 0) throw new ArithmeticException("Invalid cell loss matrix.");
                _inversePivot[i] = 1 / pivot;
            }
        }

        internal void Solve(double[] rhs)
        {
            for (int i = 1; i < rhs.Length; i++)
                rhs[i] += _face[i] * _inversePivot[i - 1] * rhs[i - 1];
            rhs[^1] *= _inversePivot[^1];
            for (int i = rhs.Length - 2; i >= 0; i--)
                rhs[i] = (rhs[i] + _face[i + 1] * rhs[i + 1]) * _inversePivot[i];
        }
    }

    internal static Result Solve(Cell cell, int fastGroups, int ringsPerRegion, int maxIterations = 500)
    {
        if (cell.Regions is not { Length: > 0 and <= 64 } || ringsPerRegion is < 1 or > 256 ||
            !double.IsFinite(cell.BurnupJPerKgHm) || cell.BurnupJPerKgHm < 0)
            throw new ArgumentException("Invalid burnup or mesh.", nameof(cell));
        int groups = cell.Regions[0]?.Groups?.Length ?? 0;
        if (groups is < 2 or > 8 || fastGroups < 1 || fastGroups >= groups)
            throw new ArgumentException("Require 2–8 groups and a nonempty fast and thermal range.", nameof(fastGroups));

        int count = cell.Regions.Length * ringsPerRegion;
        var radius = new double[count + 1];
        var width = new double[count];
        var area = new double[count];
        var xs = Enumerable.Range(0, groups).Select(_ => new Group[count]).ToArray();
        int index = 0;
        foreach (var region in cell.Regions)
        {
            double start = radius[index];
            if (region?.Groups?.Length != groups || !double.IsFinite(region.OuterRadiusM) || region.OuterRadiusM <= start)
                throw new ArgumentException("Require increasing radii and matching group counts.", nameof(cell));
            for (int g = 0; g < groups; g++)
            {
                var m = region.Groups[g];
                if (m == null || !double.IsFinite(m.DiffusionM + m.AbsorptionPerM + m.FissionPerM +
                        m.NuFissionPerM + m.DownscatterPerM) || m.DiffusionM <= 0 ||
                    m.AbsorptionPerM < m.FissionPerM || m.FissionPerM < 0 || m.NuFissionPerM < 0 ||
                    (m.FissionPerM == 0) != (m.NuFissionPerM == 0) ||
                    m.DownscatterPerM < 0 || (g == groups - 1 && m.DownscatterPerM != 0))
                    throw new ArgumentException("Invalid material or terminal scattering.", nameof(cell));
                Array.Fill(xs[g], m, index, ringsPerRegion);
            }
            for (int j = 1; j <= ringsPerRegion; j++, index++)
            {
                radius[index + 1] = start + (region.OuterRadiusM - start) * j / ringsPerRegion;
                width[index] = radius[index + 1] - radius[index];
                area[index] = Math.PI * width[index] * (radius[index + 1] + radius[index]);
            }
        }

        var loss = xs.Select(m => new Loss(area, radius, width, m)).ToArray();
        var flux = xs.Select(_ => new double[count]).ToArray();
        var source = area.Select(a => a / (Math.PI * radius[^1] * radius[^1])).ToArray();
        var production = new double[count];
        for (int iteration = 1; iteration <= maxIterations; iteration++)
        {
            Array.Clear(production);
            for (int g = 0; g < groups; g++)
            {
                for (int i = 0; i < count; i++)
                    flux[g][i] = g == 0 ? source[i] : area[i] * xs[g - 1][i].DownscatterPerM * flux[g - 1][i];
                loss[g].Solve(flux[g]);
                for (int i = 0; i < count; i++)
                {
                    double weight = area[i] * flux[g][i];
                    if (!double.IsFinite(weight) || weight < 0) throw new ArithmeticException("Invalid flux.");
                    production[i] += weight * xs[g][i].NuFissionPerM;
                }
            }

            double k = production.Sum();
            if (!(k > 0) || !double.IsFinite(k)) throw new ArithmeticException("No finite fission source.");
            double error = 0;
            for (int i = 0; i < count; i++)
            {
                double next = production[i] / k;
                error += Math.Abs(next - source[i]);
                source[i] = next;
            }
            if (error > 1e-11) continue;

            var fast = Collapse(0, fastGroups);
            var thermal = Collapse(fastGroups, groups);
            // Independent two-group infinite-medium balance for a fast birth spectrum.
            double collapsedK = (fast.Production + fast.Downscatter * thermal.Production / thermal.Absorption)
                / (fast.Absorption + fast.Downscatter);
            double balance = Math.Abs(collapsedK / k - 1);
            if (!double.IsFinite(balance) || balance > 1e-8)
                throw new ArithmeticException("Collapsed cell fails neutron balance.");
            return new Result(k, iteration, error, balance, fast, thermal);
        }
        throw new ArithmeticException("Cell source did not converge.");

        ReactionRates Collapse(int first, int end)
        {
            double total = 0, absorption = 0, fission = 0, birth = 0, transfer = 0;
            for (int g = first; g < end; g++)
                for (int i = 0; i < count; i++)
                {
                    double w = area[i] * flux[g][i];
                    var m = xs[g][i];
                    total += w;
                    absorption += w * m.AbsorptionPerM;
                    fission += w * m.FissionPerM;
                    birth += w * m.NuFissionPerM;
                    if (g == end - 1) transfer += w * m.DownscatterPerM;
                }
            if (!(total > 0)) throw new ArithmeticException("Empty collapsed energy range.");
            return new ReactionRates(absorption / total, fission / total, birth / total, transfer / total);
        }
    }
}
