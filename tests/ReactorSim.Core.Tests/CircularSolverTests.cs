using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using ReactorSim.Core;
using ReactorSim.TestInfrastructure;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class CircularSolverTests
{
    private static T Require<T>(ContractValidationResult<T> result)
    {
        Assert.True(result.IsValid, result.IsValid ? "" : result.FirstDiagnostic.ToString());
        return result.Value;
    }

    [Fact]
    public void SharedResponseMatchesDenseMatrixForEveryPlane()
    {
        var m = new CircularModerator(3.795);
        var boundary = new CircularBoundary(m, null);
        var f = Enumerable.Range(0, 4560).Select(i => (1 + i % 43) / 44.0).ToArray();
        var t = Enumerable.Range(0, 4560).Select(i => (1 + i % 31) / 32.0).ToArray();
        var n = m.Channels.Length;
        for (int g = 0; g < 2; g++)
        {
            var source = new double[4560];
            boundary.AddReturns(g == 1, f, t, source, boundary.Scratch(), 1);
            for (int i = 0; i < n; i++)
            {
                int row = g * n + i;
                for (int k = 0; k < 12; k++)
                {
                    double expected = 0;
                    for (int j = 0; j < 2 * n; j++)
                        if (j != row)
                            expected -= m.Response[row, j] * (j < n ? f : t)[12 * m.Channels[j % n] + k];
                    Assert.Equal(expected, source[12 * m.Channels[i] + k] * Math.Pow(PracticeAdjusters.LatticePitchM, 2), 12);
                }
            }
            boundary.AddReturns(g == 1, f, t, source, boundary.Scratch(), -1);
            Assert.All(source, x => Assert.Equal(0, x));
        }
    }

    [Fact]
    public void FixedRateMeasuresExcessWithoutFittingAnAbsorber()
    {
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.bundle37_branch"] = 1
        }));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var devices = DeviceSupercell.Parse(File.ReadAllText(TestDataLocator.RequireRepositoryFile(
            "data/comparisons/device-supercell.json")));
        var boundary = new CircularBoundary(new CircularModerator(3.795, 2), new AxialEndReflector(.22, .22));
        var design = PracticeChannelPowerReference.CreateDesignTarget(pack, PracticeBurnupCalibration.NominalPowerWatts);
        var powers = File.ReadLines(TestDataLocator.RequireRepositoryFile("data/comparisons/circular-time-average.csv"))
            .Skip(1).Select(line => double.Parse(line.Split(',')[6], System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(380, powers.Length);
        var target = new PracticeChannelPowerReference(design.NodePowerWatts.Select((p, i) =>
            p / design.ChannelPowerWatts[i / 12] * powers[i / 12] * 1e6).ToArray(),
            design.DataPackVersion, design.CoefficientBindingDigest);
        var fit = PracticeBurnupCalibration.FitAtNominalRate(model, target,
            PracticeBurnupCalibration.EmbeddedReference, devices, boundary);
        Assert.Equal(0, fit.LossPerM);
        Assert.InRange(fit.BundlesPerDay, 14.99998, 15.00002);
        Assert.InRange(fit.ChannelRmsFraction, 0, .005);
        Assert.InRange(fit.Reactivity, .001, .004);
        var replay = Require(model.TrySolvePracticeTimeAverage(target.ThermalPowerWatts, fit.Exposure,
            maximumPasses: 64, devices: devices, circular: boundary));
        Assert.Equal(fit.Reactivity, replay.Reactivity);
    }

    [Fact]
    public void SharedModeratorAndAsymmetricEndsCloseWholeCoreBalance()
    {
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.bundle37_branch"] = 1
        }));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var devices = DeviceSupercell.Parse(File.ReadAllText(TestDataLocator.RequireRepositoryFile(
            "data/comparisons/device-supercell.json")));
        var moderator = new CircularModerator(3.795);
        var boundary = new CircularBoundary(moderator, new AxialEndReflector(0.20, 0.24));
        var cycle = PracticeBurnupCalibration.EmbeddedReference.Exposure;
        var raw = Require(model.TrySolvePracticeTimeAverage(PracticeBurnupCalibration.NominalPowerWatts,
            cycle, maximumPasses: 64, devices: devices, circular: boundary));
        Assert.Same(boundary, raw.Coefficients.Circular);
        double absorption = 0, production = 0;
        foreach (var node in model.Stencil.Nodes)
        {
            int i = node.FlatIndex;
            var c = raw.Coefficients.Nodes[i];
            double f = raw.Group1Flux[i], t = raw.Group2Flux[i];
            absorption += c.VolumeM3 * (f * c.AbsorptionGroup1PerM + t * c.AbsorptionGroup2PerM);
            production += c.VolumeM3 * (f * c.NuFissionGroup1PerM + t * c.NuFissionGroup2PerM);
        }
        foreach (bool axial in new[] { false, true })
        {
            var b = raw.Coefficients.ReflectorBalance(raw.Group1Flux, raw.Group2Flux, axial);
            Assert.True(b.FastCapture > 0 && b.ThermalCapture > 0 && b.FastEscape > 0 && b.ThermalEscape > 0);
            absorption += b.FastCapture + b.ThermalCapture + b.FastEscape + b.ThermalEscape;
        }
        Assert.InRange(Math.Abs(production / absorption - raw.EffectiveK), 0, 1e-5);
        var op = Require(SpatialOperator.TryCreate(model.Stencil, raw.Coefficients));
        Assert.Equal(1.0, op.ComputeNeutronLossRate(raw.Group1Flux.ToArray(), raw.Group2Flux.ToArray()) / absorption, 11);
        var balance = raw.SpatialSolve.Diagnostics.NeutronBalanceRelative!.Value;
        Assert.Equal(Math.Abs(1 - absorption / (production / raw.EffectiveK)), balance, 11);
        Assert.InRange(balance, 0, 1e-5);
        Assert.False(model.TrySolvePracticeTimeAverage(PracticeBurnupCalibration.NominalPowerWatts,
            cycle, devices: devices, frozen: raw).IsValid);
    }
}
