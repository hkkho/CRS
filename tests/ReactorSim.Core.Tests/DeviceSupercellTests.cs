using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ReactorSim.Core;
using ReactorSim.TestInfrastructure;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class DeviceSupercellTests
{
    private static T Require<T>(ContractValidationResult<T> result)
    {
        Assert.True(result.IsValid, result.IsValid ? "" : result.FirstDiagnostic.ToString());
        return result.Value;
    }

    private static FullCoreDiffusionModel Model() =>
        Require(FullCoreDiffusionModel.TryCreateCandu6(Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(
            new Dictionary<string, double> { ["practice.bundle37_branch"] = 1 }))));

    // Manufactured differences for checking the mapping independently of DRAGON.
    private static JObject Fixture()
    {
        JObject State(double offset) => new JObject
        {
            ["diffusionFastM"] = 0.013 - offset * 0.01,
            ["diffusionThermalM"] = 0.008 + offset * 0.01,
            ["absorptionFastPerM"] = 0.16 + offset / 10,
            ["absorptionThermalPerM"] = 0.38 + offset,
            ["fissionFastPerM"] = 0.03 - offset / 100,
            ["fissionThermalPerM"] = 0.19 - offset / 20,
            ["nuFissionFastPerM"] = 0.09 - offset / 40,
            ["nuFissionThermalPerM"] = 0.47 - offset / 8,
            ["downscatterPerM"] = 0.87 + offset / 2,
            ["upscatterPerM"] = 0.007 - offset / 100
        };
        return new JObject
        {
            ["energyBoundsEv"] = new JArray(1e7, 0.625, 0.00001),
            ["supportM"] = new JArray(0.5715, 0.28575, 0.4953),
            ["states"] = new JObject
            {
                ["bare"] = State(0),
                ["zoneEmpty"] = State(0.001),
                ["zoneFull"] = State(0.008),
                ["adjusterBare"] = State(0.0005),
                ["adjusterInner"] = State(0.012),
                ["adjusterOuter"] = State(0.010),
                ["adjusterEmpty"] = State(0.002)
            }
        };
    }

    [Fact]
    public void RejectsIncompatibleGroupsVolumesAndIncompleteStates()
    {
        var json = Fixture();
        json["supportM"]![0] = 0.28575;
        Assert.Throws<InvalidDataException>(() => DeviceSupercell.Parse(json.ToString()));
        json = Fixture();
        json["energyBoundsEv"]![1] = 1.0;
        Assert.Throws<InvalidDataException>(() => DeviceSupercell.Parse(json.ToString()));
        json = Fixture();
        json["states"]!["adjusterInner"]!["upscatterPerM"] = null;
        Assert.Throws<InvalidDataException>(() => DeviceSupercell.Parse(json.ToString()));
    }

    [Fact]
    public void E6DeviceDataRequiresMatchingCutoffAndBurnup()
    {
        var json = Fixture();
        json["e6mlibSha256"] = "efe9d674bb051b07249fb60a07fb301ad0b64395da1c84db8d416246f7471a38";
        json["burnupMWdPerT"] = 3600;
        Assert.Throws<InvalidDataException>(() => DeviceSupercell.Parse(json.ToString()));
        json["energyBoundsEv"]![2] = .0002;
        DeviceSupercell.Parse(json.ToString());
        json.Remove("burnupMWdPerT");
        Assert.Throws<InvalidDataException>(() => DeviceSupercell.Parse(json.ToString()));
        json["burnupMWdPerT"] = -1;
        Assert.Throws<InvalidDataException>(() => DeviceSupercell.Parse(json.ToString()));
        json["burnupMWdPerT"] = 0;
        json["iaea69Sha256"] = "mixed";
        Assert.Throws<InvalidDataException>(() => DeviceSupercell.Parse(json.ToString()));
    }

    [Fact]
    public void BurnupSeriesInterpolatesAndAveragesMappedDeviceIncrements()
    {
        string Point(double burnup, double water)
        {
            var data = Fixture();
            data["energyBoundsEv"]![2] = .0002;
            data["e6mlibSha256"] = "efe9d674bb051b07249fb60a07fb301ad0b64395da1c84db8d416246f7471a38";
            data["burnupMWdPerT"] = burnup;
            data["powerMWPerT"] = 31.9713;
            data["revision"] = "d918abcd1d258e9841f1cb10d3d190d98325a762";
            data["tracking"] = "EVALUATE NbAngles Density := 8 10.000 ;";
            data["states"]!["zoneFull"]!["absorptionThermalPerM"] = water;
            return data.ToString();
        }
        const double knot = 3600 * 8.64e7;
        var points = new[] { Point(0, .388), Point(3600, .390), Point(7200, .398) };
        var stencil = Model().Stencil;
        var curve = DeviceSupercell.ParseBurnupSeries(points).Map(stencil, 1, true);
        var fixedMaps = points.Select(point => DeviceSupercell.Parse(point).Map(stencil, 1, true)).ToArray();
        var node = stencil.Nodes.First(n => fixedMaps[0].Apply(n.FlatIndex, default).A2 !=
            fixedMaps[2].Apply(n.FlatIndex, default).A2).FlatIndex;
        double a = fixedMaps[0].Apply(node, default).A2;
        double b = fixedMaps[1].Apply(node, default).A2;
        double c = fixedMaps[2].Apply(node, default).A2;
        Assert.Equal(a, curve.Apply(node, default).A2, 13);
        Assert.Equal(b, curve.Apply(node, default, knot).A2, 13);
        Assert.Equal(c, curve.Apply(node, default, 3 * knot).A2, 13);
        Assert.Equal((b + c) / 2, curve.Apply(node, default, 1.5 * knot).A2, 13);
        Assert.Equal((a + 2 * b + 3 * c) / 6, curve.Apply(node, default, 0, 3 * knot).A2, 13);
        Assert.Throws<InvalidDataException>(() => DeviceSupercell.ParseBurnupSeries(points[0], points[2], points[1]));
    }

    [Fact]
    public void TwoChannelSupportConservesIntegratedIncrementAndWaterVolume()
    {
        var model = Model();
        var data = DeviceSupercell.Parse(Fixture().ToString());
        double Sum(double fill, bool inserted)
        {
            var map = data.Map(model.Stencil, fill, inserted);
            return model.Stencil.Nodes.Sum(n => map.Apply(n.FlatIndex, default).A2);
        }
        // At the central plane the guide is split over two axial mesh cells.
        // Its matched bare state differs from the zone's bare state.
        var guide = model.Stencil.Nodes.First(n =>
        {
            var p = Candu6CoreTopologyFactory.GetPosition(n.Node.ChannelId.Value);
            return p.Column == 10 && p.DisplayRow == 3 && n.Node.Position.Value == 5;
        });
        Assert.Equal((0.002 - 0.0005) / 2, data.Map(model.Stencil, 0, true).Apply(guide.FlatIndex, default).A2, 12);
        Assert.Equal(21 * 2 * 6 * (0.012 + 0.010 - 2 * 0.002), Sum(0, true) - Sum(0, false), 10);
        double heights = PracticeLiquidZoneTubes.Compartments.Sum(t =>
            (t.VerticalMaximumM - t.VerticalMinimumM) / PracticeAdjusters.LatticePitchM);
        Assert.Equal(2 * heights * 0.007, Sum(1, true) - Sum(0, true), 10);
        Assert.Equal((Sum(0, true) + Sum(1, true)) / 2, Sum(0.5, true), 10);
    }

    [Fact]
    public void PreparedLiveSolveUsesIndividualFillsAndPreservesPoisonOverlay()
    {
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.bundle37_branch"] = 1,
            ["practice.device_supercells"] = 1
        }));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var solver = Require(EquilibriumCoreSolver.TryCreate(model, bundles, 1e9));
        var initial = solver.CurrentProjection.SpatialSolve;
        var node = model.Stencil.Nodes.First(n => PracticeLiquidZoneTubes.Binding(n.Node).Tube?.ZoneId == 0);
        var background = Require(StaticAbsorptionOverlay.TryCreate("test-poison", new[]
        {
            new StaticAbsorptionOverlayEntry(node.Node, .001, .002)
        }));
        var candidates = Require(solver.TryPrepareCandidates(bundles, background));
        var mapping = pack.CreatePracticeZoneMapping();
        var fills = new double[14];
        var dry = Require(mapping.TryBuildOverlay(fills));
        fills[0] = 1;
        var wet = Require(mapping.TryBuildOverlay(fills));
        Assert.NotEqual(dry.OverlayDigestHex, wet.OverlayDigestHex);
        Assert.Equal(0, dry.TransportZoneFills![0]);
        var before = Require(solver.TrySolveCandidate(candidates, initial, dry)).SpatialSolve;
        var after = Require(solver.TrySolveCandidate(candidates, initial, wet)).SpatialSolve;
        var dryField = DeviceSupercell.Embedded.Map(model.Stencil, 0, true);
        var wetField = DeviceSupercell.Embedded.Map(model.Stencil, pack.Layout, fills);
        for (int i = 0; i < after.Coefficients.NodeCount; i++)
        {
            var a = before.Coefficients.Nodes[i];
            var b = after.Coefficients.Nodes[i];
            var delta = wetField.Apply(i, default).Plus(dryField.Apply(i, default), -1);
            Assert.Equal(delta.A2, b.AbsorptionGroup2PerM - a.AbsorptionGroup2PerM, 13);
            Assert.Equal(delta.Down, b.DownscatterGroup1To2PerM - a.DownscatterGroup1To2PerM, 13);
            Assert.Equal(delta.N2, b.NuFissionGroup2PerM - a.NuFissionGroup2PerM, 13);
        }
        Assert.Equal(.002, before.Coefficients.Nodes[node.FlatIndex].AbsorptionGroup2PerM -
            initial.Coefficients.Nodes[node.FlatIndex].AbsorptionGroup2PerM, 13);
        var edge = new SpatialEdgeKey(node.Node, node.NeighborTerms[0].TargetNode);
        Assert.True(before.Coefficients.TryGetEdge(edge, out var beforeEdge));
        Assert.True(after.Coefficients.TryGetEdge(edge, out var afterEdge));
        Assert.NotEqual(beforeEdge.Group1, afterEdge.Group1);
        Assert.True(after.EffectiveK < before.EffectiveK);
    }

    [Fact]
    public void ExportedSupercellWithReflectorProducesIndependentDeviceWorths()
    {
        string path = TestDataLocator.RequireRepositoryFile("data/comparisons/device-supercell.json");
        var devices = DeviceSupercell.Parse(File.ReadAllText(path));
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.bundle37_branch"] = 1,
            ["practice.radial_reflector_m"] = 0.68
        }));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var cycle = PracticeBurnupCalibration.EmbeddedReference.Exposure;
        FullCoreDiffusionSolveResult Solve(double fill, bool inserted, FullCoreDiffusionSolveResult? frozen) =>
            Require(model.TrySolvePracticeTimeAverage(PracticeBurnupCalibration.NominalPowerWatts,
                cycle, fill, 64, devices, inserted, frozen));
        var half = Solve(0.5, true, null);
        var withdrawn = Solve(0.5, false, half);
        var empty = Solve(0, true, half);
        var full = Solve(1, true, half);
        Assert.True(withdrawn.Reactivity > half.Reactivity);
        Assert.True(empty.Reactivity > half.Reactivity);
        Assert.True(full.Reactivity < half.Reactivity);
        var balance = half.Coefficients.ReflectorBalance(half.Group1Flux, half.Group2Flux);
        Assert.True(balance.FastEscape > 0 && balance.ThermalEscape > 0);
    }

    [Fact]
    public void IdenticalStatesCancelAndRemoveBothLegacyDeviceFamilies()
    {
        var data = Fixture();
        var states = (JObject)data["states"]!;
        foreach (var field in states.Properties().ToArray()) field.Value = states["bare"]!.DeepClone();
        const double power = PracticeBurnupCalibration.NominalPowerWatts;
        var result = Require(Model().TrySolvePracticeTimeAverage(power, devices: DeviceSupercell.Parse(data.ToString()), maximumPasses: 64));
        var bare = Require(FullCoreDiffusionModel.TryCreateCandu6(Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(
            new Dictionary<string, double>
            {
                ["practice.bundle37_branch"] = 1,
                ["adjusters.inner_absorption_group1_per_m"] = 0,
                ["adjusters.inner_absorption_group2_per_m"] = 0
            }))));
        var control = Require(bare.TrySolvePracticeTimeAverage(power, zoneFill: 0, maximumPasses: 64));
        Assert.Equal(control.EffectiveK, result.EffectiveK, 12);
    }

    [Fact]
    public void FrozenDeviceSwapsRebuildReactionAndDiffusionFieldsWithoutLegacyAbsorbers()
    {
        const double power = PracticeBurnupCalibration.NominalPowerWatts;
        var model = Model();
        var data = DeviceSupercell.Parse(Fixture().ToString());
        var raw = Require(model.TrySolvePracticeTimeAverage(power, devices: data, maximumPasses: 64));
        var withdrawn = Require(model.TrySolvePracticeTimeAverage(power, devices: data, adjustersInserted: false, frozen: raw));
        Assert.True(withdrawn.EffectiveK > raw.EffectiveK);
        var empty = Require(model.TrySolvePracticeTimeAverage(power, devices: data, zoneFill: 0, frozen: raw));
        var full = Require(model.TrySolvePracticeTimeAverage(power, devices: data, zoneFill: 1, frozen: raw));
        Assert.True(empty.EffectiveK > full.EffectiveK);
        var field = data.Map(model.Stencil, 1, true);
        var dry = data.Map(model.Stencil, 0, true);
        bool changedConductance = false;
        foreach (var node in model.Stencil.Nodes)
        {
            int i = node.FlatIndex;
            var delta = field.Apply(i, default).Plus(dry.Apply(i, default), -1);
            var a = empty.Coefficients.Nodes[i];
            var b = full.Coefficients.Nodes[i];
            if (!changedConductance && delta.D1 != 0 && node.Node.Position.Value < 11)
            {
                var edge = new SpatialEdgeKey(node.Node, model.Stencil.Nodes[i + 1].Node);
                Assert.True(empty.Coefficients.TryGetEdge(edge, out var dryEdge));
                Assert.True(full.Coefficients.TryGetEdge(edge, out var wetEdge));
                Assert.True(wetEdge.Group1 < dryEdge.Group1);
                Assert.True(wetEdge.Group2 > dryEdge.Group2);
                changedConductance = true;
            }
            Assert.Equal(delta.A2, b.AbsorptionGroup2PerM - a.AbsorptionGroup2PerM, 12);
            Assert.Equal(delta.N2, b.NuFissionGroup2PerM - a.NuFissionGroup2PerM, 12);
            Assert.Equal(delta.Up, b.UpscatterGroup2To1PerM - a.UpscatterGroup2To1PerM, 12);
            Assert.Equal(delta.Down, b.DownscatterGroup1To2PerM - a.DownscatterGroup1To2PerM, 12);
        }
        Assert.True(changedConductance);
        Assert.False(model.TrySolvePracticeTimeAverage(power, devices: data, zoneFill: double.NaN).IsValid);
    }

    [Fact]
    public void EmbeddedSupercellMatchesDepletedE6MlibData()
    {
        var model = Model();
        var expected = DeviceSupercell.Parse(File.ReadAllText(
            TestDataLocator.RequireRepositoryFile("data/comparisons/device-depleted.json")));
        var embeddedMap = DeviceSupercell.Embedded.Map(model.Stencil, 0.5, true);
        var expectedMap = expected.Map(model.Stencil, 0.5, true);
        for (int i = 0; i < model.Stencil.NodeCount; i++)
        {
            var a = embeddedMap.Apply(i, default);
            var b = expectedMap.Apply(i, default);
            Assert.Equal(b.D1, a.D1, 14);
            Assert.Equal(b.D2, a.D2, 14);
            Assert.Equal(b.A2, a.A2, 14);
            Assert.Equal(b.N2, a.N2, 14);
        }
    }
}
