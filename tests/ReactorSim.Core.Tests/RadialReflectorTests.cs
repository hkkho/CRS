using System;
using System.Collections.Generic;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class RadialReflectorTests
{
    private static T Require<T>(ContractValidationResult<T> result)
    {
        Assert.True(result.IsValid, result.IsValid ? "" : result.FirstDiagnostic.ToString());
        return result.Value;
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.65)]
    [InlineData(1.2)]
    public void BothIncidentGroupsBalanceSeparately(double thickness)
    {
        var slab = new RadialReflector(thickness).Bind(0.28575, 0.014, 0.008);
        var j = slab.Current;
        var loss = slab.Escape + slab.Capture;
        Assert.True(j.TF < 0 && j.FT <= 0);
        Assert.True(loss.FF > 0 && loss.TT > 0 && loss.TF > 0 && loss.FT >= 0);
        Assert.Equal(j.FF + j.TF, loss.FF + loss.TF, 12);
        Assert.Equal(j.TT + j.FT, loss.TT + loss.FT, 12);
    }

    [Fact]
    public void InterfaceResponseConvergesUnderLayerRefinement()
    {
        var actual = new RadialReflector(0.65).Bind(0.28575, 0.014, 0.009).Current;
        var fine = new RadialReflector(0.65, 1024).Bind(0.28575, 0.014, 0.009).Current;
        Assert.InRange(Math.Abs(actual.FF / fine.FF - 1), 0, 0.00005);
        Assert.InRange(Math.Abs(actual.TF / fine.TF - 1), 0, 0.00005);
        Assert.InRange(Math.Abs(actual.FT / fine.FT - 1), 0, 0.00005);
        Assert.InRange(Math.Abs(actual.TT / fine.TT - 1), 0, 0.00005);
    }

    [Fact]
    public void SingleVolumeMatchesIndependentInterfaceBalance()
    {
        const double h = 0.3, pitch = 0.28575;
        const double f = 0.014, t = 0.009;
        double fi = 2 / (pitch / f + h / RadialReflector.D1);
        double ti = 2 / (pitch / t + h / RadialReflector.D2);
        double fo = 1 / (2 + h / (2 * RadialReflector.D1));
        double to = 1 / (2 + h / (2 * RadialReflector.D2));
        double a = fi + fo + h * (RadialReflector.A1 + RadialReflector.S12);
        double d = ti + to + h * (RadialReflector.A2 + RadialReflector.S21);
        double det = a * d - h * h * RadialReflector.S12 * RadialReflector.S21;
        var j = new RadialReflector(h, 1).Bind(pitch, f, t).Current;
        Assert.Equal(fi * (1 - fi * d / det), j.FF, 12);
        Assert.Equal(-ti * h * RadialReflector.S12 * fi / det, j.TF, 12);
        Assert.Equal(-fi * h * RadialReflector.S21 * ti / det, j.FT, 12);
        Assert.Equal(ti * (1 - ti * a / det), j.TT, 12);
    }

    [Fact]
    public void ReflectedCorePreservesBalanceAfterPoisonAndZoneOverlays()
    {
        var edits = new Dictionary<string, double> { ["practice.radial_reflector_m"] = 0.65 };
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits).IsValid);
        edits["practice.bundle37_branch"] = 1;
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var result = Require(model.TrySolvePracticeTimeAverage(2.064e9, maximumPasses: 64));
        var coefficients = result.Coefficients;
        var balance = coefficients.ReflectorBalance(result.Group1Flux, result.Group2Flux);
        Assert.True(balance.FastEscape > 0 && balance.ThermalEscape > 0);
        double radial = balance.FastEscape + balance.ThermalEscape + balance.FastCapture + balance.ThermalCapture;
        double current = 0, axial = 0, absorption = 0, production = 0;
        foreach (var stencil in model.Stencil.Nodes)
        {
            int i = stencil.FlatIndex;
            double f = result.Group1Flux[i], t = result.Group2Flux[i];
            var node = coefficients.Nodes[i];
            absorption += node.VolumeM3 * (node.AbsorptionGroup1PerM * f + node.AbsorptionGroup2PerM * t);
            production += node.VolumeM3 * (node.NuFissionGroup1PerM * f + node.NuFissionGroup2PerM * t);
            foreach (var face in stencil.BoundaryTerms)
            {
                Assert.True(coefficients.TryGetBoundary(new SpatialBoundaryKey(stencil.Node, face.Face), out var pair));
                double loss = f * pair.Group1 + t * pair.Group2;
                if (face.Face == TopologyFace.EndA || face.Face == TopologyFace.EndB) axial += loss;
                else current += loss;
            }
        }
        Assert.InRange(Math.Abs(radial / current - 1), 0, 1e-10);
        Assert.InRange(Math.Abs(production / (absorption + axial + radial) - result.EffectiveK), 0, 1e-5);
    }
}
