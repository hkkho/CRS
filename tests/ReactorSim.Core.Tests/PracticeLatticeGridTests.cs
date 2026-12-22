using System;
using System.Collections.Generic;
using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class PracticeLatticeGridTests
{
    private static T Require<T>(ContractValidationResult<T> result)
    {
        Assert.True(result.IsValid, result.IsValid ? "" : result.FirstDiagnostic.ToString());
        return result.Value;
    }

    [Fact]
    public void AllBurnupKnotsPreserveNominalAndReproduceFiveKelvinBranch()
    {
        var table = Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6()).CoefficientTables.Single();
        var grid = new PracticeLatticeGrid(table);
        foreach (var row in table.Rows)
        {
            var lookup = Require(table.TryLookup(row.BurnupJPerKgHm));
            Assert.Equal(default(PracticeLatticeGrid.Delta), grid.Lookup(lookup, 960.2, 1));
            var hot = grid.Lookup(lookup, 965.2, 1);
            var c = row.Coefficients;
            Assert.Equal(-0.0000105, hot.F1 / c.FissionGroup1PerM, 12);
            Assert.Equal(-0.0002125, hot.F2 / c.FissionGroup2PerM, 12);
            Assert.Equal(-0.0000105, hot.NuF1 / c.NuFissionGroup1PerM, 12);
            Assert.Equal(-0.0002125, hot.NuF2 / c.NuFissionGroup2PerM, 12);
            Assert.Equal(-0.000364, (hot.A1 - hot.F1) / (c.AbsorptionGroup1PerM - c.FissionGroup1PerM), 12);
            Assert.Equal(-0.0001898, (hot.A2 - hot.F2) / (c.AbsorptionGroup2PerM - c.FissionGroup2PerM), 12);
            Assert.Equal(0.0000043, hot.Scatter / c.DownscatterGroup1To2PerM, 12);
        }
    }

    [Fact]
    public void InteriorPointInterpolatesThreeAxesAndAgreesWithAveragedRow()
    {
        var table = Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6()).CoefficientTables.Single();
        var grid = new PracticeLatticeGrid(table);
        var end = table.Rows[1].BurnupJPerKgHm;
        var middle = Require(table.TryLookup(end / 2));
        var delta = grid.Lookup(middle, 962.7, 1.005);
        var c = middle.Coefficients;
        Assert.Equal(-0.00010625 * (table.Rows[0].Coefficients.FissionGroup2PerM +
            table.Rows[1].Coefficients.FissionGroup2PerM) / 2, delta.F2, 13);
        Assert.Equal((0.005 + 0.00000215) * c.DownscatterGroup1To2PerM, delta.Scatter, 13);
        var avg = grid.Lookup(middle, 962.7, 1.005, PracticeChannelPowerReference.AverageCoefficients(table, 0, end));
        Assert.Equal(delta.A2, avg.A2, 13);
        Assert.Equal(delta.NuF2, avg.NuF2, 13);
        var density = grid.Lookup(middle, 960.2, 0.99);
        Assert.True(density.A1 < 0 && density.A2 < 0 && density.Scatter < 0);
        Assert.Equal(0, density.F2);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.Lookup(middle, 965.21, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.Lookup(middle, 962, double.NaN));
    }

    [Fact]
    public void GridRejectsStackedModelsAndOutOfRangeInputs()
    {
        foreach (var pair in new[] { ("grid_density_zero", 0.98), ("grid_fuel_zero_k", 959.0),
            ("moderator_density_feedback", 1.0), ("fuel_temperature_feedback", 1.0) })
        {
            var edits = new Dictionary<string, double>
            {
                ["practice.grid_fuel_double_k"] = 965.2,
                ["practice." + pair.Item1] = pair.Item2
            };
            Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits).IsValid);
        }
    }

    [Fact]
    public void UniformGridStateChangesProductionAndHeatingWithoutChangingSpectrum()
    {
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.grid_fuel_zero_k"] = 965.2,
            ["practice.grid_fuel_double_k"] = 965.2
        }));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var state = SyntheticGameCoreState.CreatePractice();
        var result = Require(model.TrySolve(state.EnumerateBundles(), 1e9));
        var c = result.Coefficients.Nodes[0];
        var row = Require(pack.CoefficientTables.Single().TryLookup(state.GetBundle(0, 0).CurrentBurnupJPerKgHm)).Coefficients;
        Assert.Equal(row.FissionGroup2PerM * (1 - 0.0002125), c.FissionGroup2PerM, 12);
        Assert.Equal(row.NuFissionGroup2PerM * (1 - 0.0002125), c.NuFissionGroup2PerM, 12);
        Assert.Equal(row.ChiGroup1, c.ChiGroup1);
        Assert.InRange(result.SpatialSolve.Diagnostics.NeutronBalanceRelative!.Value, 0, 1e-7);
    }
}
