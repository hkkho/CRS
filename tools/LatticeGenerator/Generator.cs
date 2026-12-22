using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReactorSim.Core;

namespace LatticeGenerator;

internal sealed record LibraryInput(string BasePack, string Source, int FastGroups, Cell[] Cells);

internal static class Generator
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static LibraryInput Demonstration(FullCoreDiffusionDataPack pack, double contrast = 0.15)
    {
        // Manufactured problem. Split each game group in two with equal flux
        // in the homogeneous limit. A pair's arithmetic mean then recovers
        // the original reaction coefficients. No physical pin data are implied.
        double radius = PracticeAdjusters.LatticePitchM / Math.Sqrt(Math.PI);
        var cells = pack.CoefficientTables.Single().Rows.Select(row =>
        {
            var c = row.Coefficients;
            Region Layer(double outer, double offset)
            {
                var bands = new Group[4];
                for (int g = 0; g < 4; g++)
                {
                    bool fast = g < 2;
                    double scale = (1 + offset) * (g % 2 == 0 ? 0.9 : 1.1);
                    bands[g] = new Group(fast ? 0.015 : 0.0075,
                        scale * (fast ? c.AbsorptionGroup1PerM : c.AbsorptionGroup2PerM),
                        scale * (fast ? c.FissionGroup1PerM : c.FissionGroup2PerM),
                        scale * (fast ? c.NuFissionGroup1PerM : c.NuFissionGroup2PerM), 0);
                }
                double transfer = 2 * (1 - offset) * c.DownscatterGroup1To2PerM;
                bands[0] = bands[0] with { DownscatterPerM = bands[1].AbsorptionPerM + transfer };
                bands[1] = bands[1] with { DownscatterPerM = transfer };
                bands[2] = bands[2] with { DownscatterPerM = bands[3].AbsorptionPerM };
                return new Region(outer, bands);
            }
            return new Cell(row.BurnupJPerKgHm, [Layer(radius / Math.Sqrt(2), contrast), Layer(radius, -contrast)]);
        }).ToArray();
        return new LibraryInput(pack.Descriptor.DataPackVersion,
            FormattableString.Invariant($"Synthetic four-band split of game rows, equal areas, contrast {contrast:R}."), 2, cells);
    }

    internal static void Validate(FullCoreDiffusionDataPack pack, LibraryInput input)
    {
        var rows = pack.CoefficientTables.Single().Rows;
        if (input.BasePack != pack.Descriptor.DataPackVersion || string.IsNullOrWhiteSpace(input.Source) ||
            input.Cells?.Length != rows.Count)
            throw new InvalidDataException("Expected named source, matching base pack and one cell per fuel knot.");
        var groups = input.Cells[0]?.Regions?.FirstOrDefault()?.Groups?.Length;
        for (int n = 0; n < rows.Count; n++)
        {
            var cell = input.Cells[n];
            if (cell?.BurnupJPerKgHm != rows[n].BurnupJPerKgHm || cell.Regions is not { Length: > 0 } ||
                cell.Regions[^1] == null || cell.Regions[0]?.Groups?.Length != groups ||
                Math.Abs(Math.PI * Math.Pow(cell.Regions[^1].OuterRadiusM, 2) /
                    Math.Pow(PracticeAdjusters.LatticePitchM, 2) - 1) > 1e-9 ||
                rows[n].Coefficients.ChiGroup1 != 1)
                throw new InvalidDataException($"Incompatible burnup, cell area, group count or spectrum at row {n}.");
        }
    }

    internal static Result[] Run(LibraryInput input, int rings, int workers)
    {
        Result[] results = new Result[input.Cells.Length];
        void Calculate(int n) => results[n] = RadialCell.Solve(input.Cells[n], input.FastGroups, rings);
        if (workers == 1)
            for (int n = 0; n < results.Length; n++) Calculate(n);
        else
            Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, Calculate);
        return results;
    }

    internal static string Profile(FullCoreDiffusionDataPack pack, Result[] results)
    {
        var fuel = results.Select((r, i) => (i, r)).ToDictionary(x => x.i.ToString(CultureInfo.InvariantCulture), x => new
        {
            absorption_group1_per_m = x.r.Fast.Absorption,
            absorption_group2_per_m = x.r.Thermal.Absorption,
            fission_group1_per_m = x.r.Fast.Fission,
            fission_group2_per_m = x.r.Thermal.Fission,
            nu_fission_group1_per_m = x.r.Fast.Production,
            nu_fission_group2_per_m = x.r.Thermal.Production,
            downscatter_group1_to_2_per_m = x.r.Fast.Downscatter
        });
        return JsonSerializer.Serialize(new
        {
            format = FullCoreDiffusionDataPack.PracticeProfileFormat,
            version = 1,
            model = pack.ModelId,
            basePack = pack.Descriptor.DataPackVersion,
            units = FullCoreDiffusionDataPack.SupportedUnitsProfileId,
            parameters = new { fuel_rows = fuel }
        }, Json);
    }
}
