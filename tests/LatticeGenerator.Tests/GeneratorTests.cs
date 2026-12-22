using ReactorSim.Core;
using Xunit;

namespace LatticeGenerator.Tests;

public sealed class GeneratorTests
{
    [Fact]
    public void MaterialFieldsCannotSilentlyDefaultToZero()
    {
        const string missingScatter = """
            {"diffusionM":0.01,"absorptionPerM":0.2,"fissionPerM":0,"nuFissionPerM":0}
            """;
        Assert.Throws<System.Text.Json.JsonException>(() =>
            System.Text.Json.JsonSerializer.Deserialize<Group>(missingScatter, Generator.Json));
    }

    [Fact]
    public void UnequalRingsUseBothHalfWidthsAndDiffusivities()
    {
        var thermal = new Group(0.1, 0.2, 0, 0, 0);
        var cell = new Cell(0, [
            new Region(1, [new Group(0.25, 0.3, 0.1, 0.25, 0.2), thermal]),
            new Region(3, [new Group(0.5, 0.4, 0, 0, 0.1), thermal])]);
        // Face conductance is pi/2. Outer loss is 8*pi*0.5 with no births,
        // so outer flux is 1/9 of inner flux and its volume is eight times larger.
        var result = RadialCell.Solve(cell, 1, 1);
        Assert.Equal(0.25 / (0.5 + 0.5 * 8 / 9), result.K, 12);
        Assert.Equal(0.1 * 9 / 17, result.Fast.Fission, 12);
    }

    private static readonly FullCoreDiffusionDataPack Pack = FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6().Value;

    [Fact]
    public void UniformReflectiveCellHasAnalyticalEigenvalue()
    {
        var cell = new Cell(0, [new Region(0.15, [
            new Group(0.015, 0.3, 0.04, 0.1, 0.2),
            new Group(0.007, 0.16, 0.12, 0.3, 0)])]);
        var result = RadialCell.Solve(cell, 1, 12);
        Assert.Equal((0.1 + 0.2 * 0.3 / 0.16) / (0.3 + 0.2), result.K, 10);
        Assert.Equal(0.2, result.Fast.Downscatter, 12);
        Assert.Equal(0, result.Thermal.Downscatter);
    }

    [Fact]
    public void HomogeneousFourBandSplitRecoversAllGameRows()
    {
        var input = Generator.Demonstration(Pack, 0);
        var rows = Pack.CoefficientTables.Single().Rows;
        var results = Generator.Run(input, 12, 1);
        for (int i = 0; i < rows.Count; i++)
        {
            var c = rows[i].Coefficients;
            var r = results[i];
            Assert.Equal(c.AbsorptionGroup1PerM, r.Fast.Absorption, 10);
            Assert.Equal(c.AbsorptionGroup2PerM, r.Thermal.Absorption, 10);
            Assert.Equal(c.FissionGroup1PerM, r.Fast.Fission, 10);
            Assert.Equal(c.FissionGroup2PerM, r.Thermal.Fission, 10);
            Assert.Equal(c.NuFissionGroup1PerM, r.Fast.Production, 10);
            Assert.Equal(c.NuFissionGroup2PerM, r.Thermal.Production, 10);
            Assert.Equal(c.DownscatterGroup1To2PerM, r.Fast.Downscatter, 10);
        }
    }

    [Fact]
    public void HeterogeneousResultsConvergeAndLoadInCore()
    {
        var input = Generator.Demonstration(Pack);
        Generator.Validate(Pack, input);
        var results = Generator.Run(input, 24, 1);
        Assert.Equal(results, Generator.Run(input, 24, 4));
        var coarse = Generator.Run(input, 12, 1);
        var refined = Generator.Run(input, 48, 1);
        for (int i = 0; i < results.Length; i++)
        {
            Assert.InRange(results[i].BalanceError, 0, 1e-9);
            Assert.True(Math.Abs(results[i].K - refined[i].K) < Math.Abs(coarse[i].K - results[i].K));
        }
        var loaded = FullCoreDiffusionDataPack.TryLoadPracticeProfile(Generator.Profile(Pack, results));
        Assert.True(loaded.IsValid);
        Assert.NotEqual(Pack.Descriptor.DataPackVersion, loaded.Value.Descriptor.DataPackVersion);
        var model = FullCoreDiffusionModel.TryCreateCandu6(loaded.Value).Value;
        var solve = model.TrySolve(SyntheticGameCoreState.CreatePractice().EnumerateBundles(), 1e9);
        Assert.True(solve.IsValid);
        Assert.InRange(solve.Value.SpatialSolve.Diagnostics.NeutronBalanceRelative!.Value, 0, 1e-7);
    }

    [Fact]
    public void RejectsStaleInputsInvalidBandsAndNonconvergence()
    {
        var input = Generator.Demonstration(Pack);
        Assert.Throws<InvalidDataException>(() => Generator.Validate(Pack, input with { BasePack = "other" }));
        Assert.Throws<InvalidDataException>(() => Generator.Validate(Pack, input with { Cells = input.Cells.Reverse().ToArray() }));
        var cell = input.Cells[0];
        Assert.Throws<ArithmeticException>(() => RadialCell.Solve(cell, 2, 24, 1));
        Assert.Throws<ArgumentException>(() => RadialCell.Solve(cell, 4, 24));
        var bands = cell.Regions[0].Groups;
        bands[^1] = bands[^1] with { DownscatterPerM = 0.1 };
        Assert.Throws<ArgumentException>(() => RadialCell.Solve(cell, 2, 24));
        bands[^1] = bands[^1] with { DownscatterPerM = 0, DiffusionM = double.NaN };
        Assert.Throws<ArgumentException>(() => RadialCell.Solve(cell, 2, 24));
    }
}
