using System;
using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class CircularModeratorTests
{
    private readonly ITestOutputHelper _output;
    public CircularModeratorTests(ITestOutputHelper output) => _output = output;

    private const double Radius = 3.795;

    [Fact]
    public void ClippedCircleConservesAllIncidentChannelsAndBothGroups()
    {
        var model = new CircularModerator(Radius);
        int n = model.Channels.Length;
        _output.WriteLine($"Boundary channels {n}, area {model.Area}, perimeter {model.Perimeter}");
        Assert.Equal(60, n);
        Assert.Equal(model.Channels.OrderBy(x => x).Distinct(), model.Channels);
        Assert.Equal(Math.PI * Radius * Radius - 380 * Math.Pow(0.28575, 2), model.Area, 9);
        Assert.Equal(2 * Math.PI * Radius, model.Perimeter, 9);
        for (int input = 0; input < 2 * n; input++)
        {
            double sum = 0;
            for (int output = 0; output < 2 * n; output++)
            {
                double current = model.Response[output, input];
                if (input == output) Assert.True(current > 0);
                else Assert.True(current <= 0);
                sum += current;
            }
            Assert.True(model.Response[(input + n) % (2 * n), input] < 0);
            Assert.True(model.Response[(input + 1) % n, input] < 0);
            Assert.True(model.Response[n + (input + 1) % n, input] < 0);
            Assert.True(model.EscapeFast[input] > 0 && model.EscapeThermal[input] > 0);
            Assert.True(model.CaptureFast[input] > 0 && model.CaptureThermal[input] > 0);
            Assert.Equal(sum, model.EscapeFast[input] + model.EscapeThermal[input] +
                model.CaptureFast[input] + model.CaptureThermal[input], 12);
        }
    }

    [Fact]
    public void UniformFastAndThermalLossesConvergeOnRefinement()
    {
        var coarse = new CircularModerator(Radius, 1);
        var medium = new CircularModerator(Radius, 2);
        var fine = new CircularModerator(Radius, 4);
        Assert.Equal(coarse.Channels, medium.Channels);
        Assert.Equal(medium.Channels, fine.Channels);
        int n = fine.Channels.Length;
        for (int group = 0; group < 2; group++)
        {
            double Total(CircularModerator m) => Enumerable.Range(group * n, n).Sum(i =>
                m.EscapeFast[i] + m.EscapeThermal[i] + m.CaptureFast[i] + m.CaptureThermal[i]);
            double a = Total(coarse), b = Total(medium), c = Total(fine);
            _output.WriteLine($"Group {group + 1} totals {a}, {b}, {c}, medium/fine change {b / c - 1:P3}");
            Assert.True(Math.Abs(c - b) < Math.Abs(b - a), $"Group {group} totals {a}, {b}, {c}");
            Assert.True(Math.Abs(b / c - 1) < 0.02, $"Group {group} totals {a}, {b}, {c}");
        }
    }

    [Fact]
    public void RejectsClippingFuelAndInvalidRefinement()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CircularModerator(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CircularModerator(Radius, 0));
    }
}
