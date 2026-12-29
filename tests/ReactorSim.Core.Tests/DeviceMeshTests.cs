using System;
using System.Collections.Generic;
using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class DeviceMeshTests
{
    private static FullCoreDiffusionModel Model(Dictionary<string, double> settings)
    {
        var pack = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(settings).Value;
        return FullCoreDiffusionModel.TryCreateCandu6(pack).Value;
    }

    [Fact]
    public void OptInRefinesOnlyDeviceFootprintsAndPreservesPower()
    {
        var model = Model(new() { ["practice.refine_devices"] = 1 });
        var mesh = model.Mesh!;
        Assert.Equal(7848, mesh.Stencil.NodeCount);
        Assert.Equal(1096, Enumerable.Range(0, 4560).Count(i => mesh.Count(i) == 4));
        var fuel = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var solve = model.TrySolve(fuel, 1e9).Value;
        var raw = solve.SpatialSolve.FinalState!;
        Assert.Equal(7848, raw.Group1Flux.Count);
        Assert.Equal(4560, solve.NodePowerWatts.Count);
        Assert.Equal(mesh.Average(raw.Group1Flux), solve.Group1Flux);
        Assert.Equal(mesh.Average(raw.Group2Flux), solve.Group2Flux);
        Assert.InRange(Math.Abs(solve.NodePowerWatts.Sum() / 1e9 - 1), 0, 1e-12);
        Assert.Equal(solve.Group1Flux, mesh.Average(mesh.Expand(solve.Group1Flux.ToArray())));
        var coarse = Model(new());
        Assert.Null(coarse.Mesh);
        Assert.NotEqual(coarse.DataPack.Descriptor.DataPackVersion, model.DataPack.Descriptor.DataPackVersion);
        Assert.NotEqual(coarse.TrySolve(fuel, 1e9).Value.EffectiveK, solve.EffectiveK);
        Assert.False(model.TrySolve(fuel, 1e9, 1, new double[4], new double[4]).IsValid);
    }

    [Fact]
    public void SplitVacuumFacesUseSubcellAreaAndDistance()
    {
        var model = Model(new()
        {
            ["practice.refine_devices"] = 1,
            ["increments.device1.first"] = 1,
            ["increments.device1.last"] = 1,
            ["increments.device1.row0"] = 256,
            ["increments.device1.fast"] = 0,
            ["increments.device1.thermal"] = .001,
            ["increments.device1.scatter"] = 0
        });
        var mesh = model.Mesh!;
        var parent = model.TryPrepareSolve(SyntheticGameCoreState.CreatePractice().EnumerateBundles()).Value.BaseCoefficients;
        var fine = mesh.Bind(parent, null).Value;
        var circle = model.DataPack.RadialBoundary!;
        var coarse = model.Stencil.Nodes[0].Node;
        Assert.Equal(4, mesh.Count(0));
        Assert.True(parent.TryGetBoundary(new SpatialBoundaryKey(coarse, TopologyFace.EndA), out var axial));
        for (int q = 0; q < 4; q++)
        {
            var child = fine.Nodes[mesh.Start(0) + q].Node;
            Assert.True(fine.TryGetBoundary(new SpatialBoundaryKey(child, TopologyFace.EndA), out var childAxial));
            Assert.Equal(axial.Group1 / 4, childAxial.Group1);
            Assert.Equal(axial.Group2 / 4, childAxial.Group2);
            if (q >= 2) continue;

            Assert.True(fine.TryGetBoundary(new SpatialBoundaryKey(child, TopologyFace.North), out var radial));
            var channel = model.Topology.GetChannel(coarse.ChannelId);
            double x = (channel.CoordinateX - 10.5 + (q == 0 ? -.25 : .25)) * circle.PitchM;
            double y = (channel.CoordinateY - 10.5 + .25) * circle.PitchM;
            double radius = circle.ExtrapolatedRadiusM;
            double distance = Math.Sqrt(radius * radius - x * x) - y;
            var interior = model.DataPack.TransverseConductance;
            Assert.Equal(interior.Group1M2 * circle.PitchM / (2 * distance), radial.Group1, 14);
            Assert.Equal(interior.Group2M2 * circle.PitchM / (2 * distance), radial.Group2, 14);
        }
    }

    [Fact]
    public void RetainedFineFluxConvergesFasterAndDoesNotDependOnOtherTrials()
    {
        var model = Model(new() { ["practice.refine_devices"] = 1 });
        var fuel = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var previous = model.TrySolve(fuel, 1e9).Value;
        var prepared = model.TryPrepareSolve(fuel).Value;
        var retained = model.TrySolveFrom(fuel, 1e9, previous).Value;
        var expanded = model.TrySolvePrepared(prepared, 1e9, previous.EffectiveK,
            previous.Group1Flux, previous.Group2Flux).Value;
        Assert.True(retained.IterationCount < expanded.IterationCount,
            $"Retained {retained.IterationCount} vs expanded {expanded.IterationCount} iterations.");
        Assert.InRange(Math.Abs(retained.EffectiveK - expanded.EffectiveK), 0, 1e-4);
        var replay = model.TrySolvePrepared(prepared, 1e9, previous.EffectiveK,
            previous.Group1Flux, previous.Group2Flux, previous: previous).Value;
        Assert.Equal(retained.EffectiveK, replay.EffectiveK);
        Assert.Equal(retained.NodePowerWatts, replay.NodePowerWatts);
        Assert.Equal(retained.SpatialSolve.FinalState!.Group2Flux, replay.SpatialSolve.FinalState!.Group2Flux);
        var foreign = Model(new() { ["practice.refine_devices"] = 1, ["practice.left_rod_fraction"] = .25 });
        Assert.False(foreign.TrySolveFrom(fuel, 1e9, previous).IsValid);
    }

    [Fact]
    public void GapFacesConserveMaterialAndUseReciprocalSubfaces()
    {
        var model = Model(new()
        {
            ["practice.refine_devices"] = 1,
            ["increments.device1.first"] = 1,
            ["increments.device1.last"] = 1,
            ["increments.device1.placement"] = 3,
            ["increments.device1.row0"] = 256,
            ["increments.device1.fast"] = .001,
            ["increments.device1.thermal"] = .002,
            ["increments.device1.scatter"] = .003,
        });
        var mesh = model.Mesh!;
        Assert.Equal(7848 + 12, mesh.Stencil.NodeCount);
        var fuel = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var parent = model.TrySolve(fuel, 1e9).Value.Coefficients;
        var fine = mesh.Bind(parent, null).Value;
        // A09, A10, B09 and B10 share one gap. Their facing quadrants are SE, SW, NE and NW.
        foreach (var (channel, corner) in new[] { (0, 3), (1, 2), (9, 1), (10, 0) })
        {
            int i = channel * 12;
            var children = fine.Nodes.Skip(mesh.Start(i)).Take(4).ToArray();
            Assert.Equal(parent.Nodes[i].VolumeM3, children.Sum(c => c.VolumeM3), 12);
            Assert.Equal(parent.Nodes[i].AbsorptionGroup2PerM, children.Average(c => c.AbsorptionGroup2PerM), 12);
            Assert.Equal(.002, children[corner].AbsorptionGroup2PerM - children[3 - corner].AbsorptionGroup2PerM, 12);
            Assert.Equal(.003, children[corner].DownscatterGroup1To2PerM - children[3 - corner].DownscatterGroup1To2PerM, 12);
        }
        var nodes = mesh.Stencil.Nodes;
        var a11 = nodes[mesh.Start(24)];
        var west = a11.NeighborTerms.Where(t => t.Direction == NeighborDirection.West).ToArray();
        Assert.Equal(2, west.Length);
        foreach (var term in west)
        {
            Assert.True(fine.TryGetEdge(new SpatialEdgeKey(a11.Node, term.TargetNode), out var edge));
            Assert.Equal(model.DataPack.TransverseConductance.Group1M2 * 2 / 3, edge.Group1, 14);
            Assert.Contains(nodes[term.TargetFlatIndex].NeighborTerms, t =>
                t.Direction == NeighborDirection.East && t.TargetFlatIndex == a11.FlatIndex);
        }
        Assert.Equal(4, nodes[mesh.Start(1)].NeighborTerms.Count(t => t.Direction == NeighborDirection.TowardEndA));
    }

    [Fact]
    public void TubeAbsorptionMovesToFacingHalvesWithoutChangingBundleAverage()
    {
        var model = Model(new() { ["practice.refine_devices"] = 1 });
        var mesh = model.Mesh!;
        var water = PracticeLiquidZoneRrsMapping.TryCreateCandu6().Value
            .TryBuildOverlay(Enumerable.Repeat(1.0, 14).ToArray()).Value;
        var fuel = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var parent = model.TrySolve(fuel, water, 1e9).Value.Coefficients;
        var fine = mesh.Bind(parent, water).Value;
        int wet = 0;
        foreach (var entry in water.Entries.Where(e => e.DeltaAbsorptionGroup2PerM > 0))
        {
            int i = model.Topology.GetFlatIndex(entry.Node);
            var values = fine.Nodes.Skip(mesh.Start(i)).Take(4).Select(c => c.AbsorptionGroup2PerM).ToArray();
            Assert.Equal(parent.Nodes[i].AbsorptionGroup2PerM, values.Average(), 12);
            Assert.Equal(2 * entry.DeltaAbsorptionGroup2PerM, values.Max() - values.Min(), 12);
            wet++;
        }
        Assert.Equal(424, wet);
    }

    [Fact]
    public void CombinedOverlayConcentratesOnlyWaterAndConservesBothGroupMeans()
    {
        var model = Model(new() { ["practice.refine_devices"] = 1 });
        var mesh = model.Mesh!;
        var water = model.DataPack.CreatePracticeZoneMapping()
            .TryBuildOverlay(Enumerable.Repeat(0.5, 14).ToArray()).Value;
        var fuel = SyntheticGameCoreState.CreateAgedPractice(1001).EnumerateBundles().ToArray();
        var solver = EquilibriumCoreSolver.TryCreate(model, fuel, 2.064e9).Value;
        var background = StaticAbsorptionOverlay.TryCreate("test-xenon", water.Entries.Select(e =>
            new StaticAbsorptionOverlayEntry(e.Node, 0.00001, 0.00002))).Value;
        var prepared = solver.TryPrepareCandidates(fuel, background).Value;
        var result = solver.TrySolveCandidate(prepared, solver.CurrentProjection.SpatialSolve, water).Value.SpatialSolve;
        var combined = result.StaticAbsorptionOverlay!;
        Assert.Same(water, combined.WaterComponent);
        var fine = mesh.Bind(result.Coefficients, combined).Value;
        var wet = water.Entries.Where(e => e.DeltaAbsorptionGroup2PerM > 0).ToArray();
        Assert.NotEmpty(wet);
        foreach (var entry in wet)
        {
            int i = model.Topology.GetFlatIndex(entry.Node);
            var parent = result.Coefficients.Nodes[i];
            var children = fine.Nodes.Skip(mesh.Start(i)).Take(4).ToArray();
            var fast = children.Select(c => c.AbsorptionGroup1PerM).ToArray();
            var thermal = children.Select(c => c.AbsorptionGroup2PerM).ToArray();
            Assert.Equal(parent.AbsorptionGroup1PerM, fast.Average(), 12);
            Assert.Equal(parent.AbsorptionGroup2PerM, thermal.Average(), 12);
            Assert.Equal(2 * entry.DeltaAbsorptionGroup1PerM, fast.Max() - fast.Min(), 12);
            Assert.Equal(2 * entry.DeltaAbsorptionGroup2PerM, thermal.Max() - thermal.Min(), 12);
        }
    }

    [Fact]
    public void ExtendedOutlineBindsPaintedStructureByCoordinate()
    {
        var settings = Enumerable.Range(0, 22).ToDictionary(i => "layout.row" + i, _ => 0.0);
        for (uint i = 0; i < 380; i++)
        {
            var p = Candu6CoreTopologyFactory.GetPosition(i);
            settings["layout.row" + p.DisplayRow] += 1 << p.Column;
        }
        settings["layout.row0"] += (1 << 7) + (1 << 14);
        settings["layout.row21"] += (1 << 7) + (1 << 14);
        settings["practice.refine_devices"] = 1;
        settings["increments.structure1.first"] = 12;
        settings["increments.structure1.last"] = 12;
        settings["increments.structure1.row21"] = 1 << 14;
        settings["increments.structure1.fast"] = 0;
        settings["increments.structure1.thermal"] = .0001;
        settings["increments.structure1.scatter"] = 0;
        var model = Model(settings);
        var mesh = model.Mesh!;
        Assert.Equal(384 * 12, model.NodeCount);
        Assert.Equal(384 * 12 + 1097 * 3, mesh.Stencil.NodeCount);
        Assert.Equal(1, mesh.Count(model.NodeCount - 2));
        Assert.Equal(4, mesh.Count(model.NodeCount - 1));
    }

    [Theory]
    [InlineData(.5, 0)]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    public void RejectsUnsupportedModes(double mode, double branch)
    {
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.refine_devices"] = mode,
            ["practice.bundle37_branch"] = branch
        }).IsValid);
    }
}
