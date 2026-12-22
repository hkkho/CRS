using System;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class AxialEndReflectorTests
{
    private const double Length = PracticeAdjusters.BundleLengthM;
    private const double Fast = 0.014, Thermal = 0.008;

    [Fact]
    public void ZeroDepthRecoversMarshakVacuumThroughHalfBundle()
    {
        var slab = new AxialEndReflector(0, 0.22);
        var end = slab.Bind(TopologyFace.EndA, Length, Fast, Thermal);
        Assert.Equal(1 / (2 + Length / (2 * Fast)), end.Current.FF, 12);
        Assert.Equal(1 / (2 + Length / (2 * Thermal)), end.Current.TT, 12);
        Assert.Equal(0, end.Current.TF);
        Assert.Equal(0, end.Current.FT);
        Assert.Equal(0, end.Capture.FF + end.Capture.TT);
        Assert.Equal(end.Current.FF, end.Escape.FF);
        Assert.Equal(end.Current.TT, end.Escape.TT);
    }

    [Fact]
    public void EachPhysicalEndUsesItsOwnResponseAndConservesBothIncidentGroups()
    {
        var slab = new AxialEndReflector(0.11, 0.22);
        var swapped = new AxialEndReflector(0.22, 0.11);
        var a = slab.Bind(TopologyFace.EndA, Length, Fast, Thermal);
        var b = slab.Bind(TopologyFace.EndB, Length, Fast, Thermal);
        Assert.True(a.Escape.FF > b.Escape.FF);
        Assert.True(a.Escape.TT > b.Escape.TT);
        Assert.Equal(a, swapped.Bind(TopologyFace.EndB, Length, Fast, Thermal));
        Assert.Equal(b, swapped.Bind(TopologyFace.EndA, Length, Fast, Thermal));
        foreach (var end in new[] { a, b })
        {
            var total = end.Escape + end.Capture;
            Assert.True(end.Current.TF < 0 && end.Current.FT < 0);
            Assert.Equal(total.FF + total.TF, end.Current.FF + end.Current.TF, 12);
            Assert.Equal(total.FT + total.TT, end.Current.FT + end.Current.TT, 12);
        }
    }

    [Fact]
    public void RejectsInvalidThicknessesAndTransverseFaces()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AxialEndReflector(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AxialEndReflector(0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AxialEndReflector(double.PositiveInfinity, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AxialEndReflector(0, 1.01));
        var slab = new AxialEndReflector(0.22, 0.22);
        Assert.Throws<ArgumentOutOfRangeException>(() => slab.Bind(TopologyFace.West, Length, Fast, Thermal));
    }
}
