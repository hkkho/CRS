using Newtonsoft.Json.Linq;
using ReactorSim.Core;
using ReactorSim.TestInfrastructure;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class CircularRadialBoundaryTests
{
    private static JObject Source() => JObject.Parse(File.ReadAllText(TestDataLocator.RequireRepositoryFile(
        "data/calibration/radial-circle-v9/source-pack.json")));

    private static JObject Declaration(double distance = .65) => new()
    {
        ["condition_id"] = CircularRadialBoundary.ConditionId,
        ["pitch_m"] = .28575,
        ["core_radius_m"] = 3.35,
        ["extrapolation_distance_m"] = distance
    };

    [Fact]
    public void FaceRaysIntersectOneCircleAndAxialConductanceIsUnchanged()
    {
        var json = Source();
        var old = Require(FullCoreDiffusionDataPack.TryLoadJson(json.ToString()));
        json["geometry"]!["radial_boundary"] = Declaration();
        var pack = Require(FullCoreDiffusionDataPack.TryLoadJson(json.ToString()));
        Assert.Equal(old.AxialVacuumBoundaryConductance.Group1M2, pack.AxialVacuumBoundaryConductance.Group1M2);
        Assert.Equal(old.AxialVacuumBoundaryConductance.Group2M2, pack.AxialVacuumBoundaryConductance.Group2M2);
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var coefficients = Require(model.TryPrepareSolve(SyntheticGameCoreState.CreateAgedPractice(1001).EnumerateBundles())).BaseCoefficients;
        var circle = pack.RadialBoundary!;
        var distances = new List<double>();
        foreach (var node in model.Stencil.Nodes)
            foreach (var term in node.BoundaryTerms)
            {
                Assert.True(coefficients.TryGetBoundary(new SpatialBoundaryKey(node.Node, term.Face), out var c));
                if (term.Face is TopologyFace.EndA or TopologyFace.EndB)
                {
                    Assert.Equal(pack.AxialVacuumBoundaryConductance.Group1M2, c.Group1);
                    continue;
                }
                var channel = model.Stencil.Topology.GetChannel(node.Node.ChannelId);
                double x = (channel.CoordinateX - 10.5) * circle.PitchM;
                double y = (channel.CoordinateY - 10.5) * circle.PitchM;
                double distance = pack.TransverseConductance.Group1M2 * circle.PitchM / c.Group1;
                distances.Add(distance);
                if (term.Face == TopologyFace.East) x += distance;
                if (term.Face == TopologyFace.West) x -= distance;
                if (term.Face == TopologyFace.North) y += distance;
                if (term.Face == TopologyFace.South) y -= distance;
                Assert.Equal(circle.ExtrapolatedRadiusM, Math.Sqrt(x * x + y * y), 12);
                Assert.Equal(pack.TransverseConductance.Group2M2 * circle.PitchM / distance, c.Group2, 14);
            }
        Assert.True(distances.Max() - distances.Min() > .1);
        Assert.Null(old.RadialBoundary);
    }

    [Theory]
    [InlineData("extrapolation_distance_m", 0)]
    [InlineData("extrapolation_distance_m", -1)]
    [InlineData("core_radius_m", 3)]
    [InlineData("pitch_m", 0)]
    [InlineData("core_radius_m", 1e308)]
    public void InvalidCircularGeometryFailsClosed(string field, double value)
    {
        var json = Source();
        var radial = Declaration();
        radial[field] = value;
        json["geometry"]!["radial_boundary"] = radial;
        var result = FullCoreDiffusionDataPack.TryLoadJson(json.ToString());
        Assert.False(result.IsValid);
        Assert.Equal("FullCoreDiffusionDataPack.RadialBoundary.Invalid", result.FirstDiagnostic.Code);
    }

    [Fact]
    public void RadialReflectiveOverrideStillHasExactlyZeroLeakage()
    {
        var json = Source();
        json["geometry"]!["radial_boundary"] = Declaration();
        var pack = Require(FullCoreDiffusionDataPack.TryLoadJson(json.ToString()));
        var topology = Candu6CoreTopologyFactory.Create();
        var boundary = topology.Channels.SelectMany(c => c.BoundaryFaces)
            .First(b => b.Face is not TopologyFace.EndA and not TopologyFace.EndB);
        var node = new NodeKey(boundary.ChannelId, boundary.Position);
        var reflected = Require(Candu6CoreTopologyFactory.TryCreate(new[] { new ReflectiveFaceOverride(node, boundary.Face) }));
        var model = Require(FullCoreDiffusionModel.TryCreate(pack, reflected, Require(SpatialStencil.TryCreate(reflected))));
        var coefficients = Require(model.TryPrepareSolve(SyntheticGameCoreState.CreateAgedPractice().EnumerateBundles())).BaseCoefficients;
        Assert.True(coefficients.TryGetBoundary(new SpatialBoundaryKey(node, boundary.Face), out var c));
        Assert.Equal(0, c.Group1);
        Assert.Equal(0, c.Group2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReflectorBindingPreservesReflectiveFaces(bool axial)
    {
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.bundle37_branch"] = 1
        }));
        var topology = Candu6CoreTopologyFactory.Create();
        var face = topology.Channels.SelectMany(c => c.BoundaryFaces)
            .GroupBy(b => new NodeKey(b.ChannelId, b.Position)).Where(g => g.Count() == 1)
            .Select(g => g.Single()).First(b => axial ? b.Face == TopologyFace.EndA :
                b.Face is not TopologyFace.EndA and not TopologyFace.EndB);
        var node = new NodeKey(face.ChannelId, face.Position);
        var reflected = Require(Candu6CoreTopologyFactory.TryCreate(new[] { new ReflectiveFaceOverride(node, face.Face) }));
        var model = Require(FullCoreDiffusionModel.TryCreate(pack, reflected, Require(SpatialStencil.TryCreate(reflected))));
        var original = Require(model.TryPrepareSolve(SyntheticGameCoreState.CreatePractice().EnumerateBundles())).BaseCoefficients;
        var factors = Enumerable.Repeat((1.0, 1.0), original.NodeCount).ToArray();
        var circular = new CircularBoundary(new CircularModerator(3.795), new AxialEndReflector(.22, .22));
        var bound = Require(axial ? original.WithDiffusionFactors(factors, circular: circular) :
            original.WithDiffusionFactors(factors, new RadialReflector(.68), PracticeAdjusters.LatticePitchM));
        Assert.True(bound.TryGetBoundary(new SpatialBoundaryKey(node, face.Face), out var conductance));
        Assert.Equal(0, conductance.Group1);
        Assert.Equal(0, conductance.Group2);
        int index = reflected.GetFlatIndex(node);
        Assert.Equal(original.Nodes[index].DownscatterGroup1To2PerM, bound.Nodes[index].DownscatterGroup1To2PerM);
        Assert.Equal(original.Nodes[index].UpscatterGroup2To1PerM, bound.Nodes[index].UpscatterGroup2To1PerM);

        if (!axial)
        {
            var incompatible = original.WithDiffusionFactors(factors, circular: circular);
            Assert.False(incompatible.IsValid);
            Assert.Equal("SpatialCoefficients.Circular.ReflectiveRadialFace", incompatible.FirstDiagnostic.Code);
        }
    }

    [Fact]
    public void DistanceMClampsBoundaryOutsideExtrapolatedRadius()
    {
        var boundary = new CircularRadialBoundary(pitchM: 0.28575, coreRadiusM: 1.0, extrapolationDistanceM: 0.2);
        var topology = Candu6CoreTopologyFactory.Create();
        var outer = topology.Channels.OrderByDescending(c => Math.Abs(c.CoordinateX - 10.5) + Math.Abs(c.CoordinateY - 10.5)).First();
        foreach (var face in new[] { TopologyFace.East, TopologyFace.West, TopologyFace.North, TopologyFace.South })
        {
            double distance = boundary.DistanceM(outer, face);
            Assert.True(double.IsFinite(distance));
            Assert.True(distance >= 1.0e-6);
        }
    }

    private static T Require<T>(ContractValidationResult<T> result) => result.IsValid ? result.Value : throw new InvalidOperationException(result.FirstDiagnostic.ToString());
}
