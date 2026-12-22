using System;
using System.Collections.Generic;
using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class FullCoreTopologyAndNonfuelTests
{
    [Fact]
    public void ReflectiveInteriorOverrideRemovesSharedEdgeAndMirrorsBothFaces()
    {
        CoreTopology baseline = Require(Candu6CoreTopologyFactory.TryCreate());
        NeighborRecord relation = baseline.Channels
            .SelectMany(channel => channel.Neighbors)
            .First(neighbor => IsCardinal(neighbor.Direction));
        NodeKey source = new NodeKey(relation.SourceChannelId, relation.SourcePosition);
        NodeKey target = new NodeKey(relation.TargetChannelId, relation.TargetPosition);
        TopologyFace sourceFace = (TopologyFace)(byte)relation.Direction;
        TopologyFace targetFace = Inverse(sourceFace);

        CoreTopology reflected = Require(
            Candu6CoreTopologyFactory.TryCreate(
                new[] { new ReflectiveFaceOverride(source, sourceFace) }));

        ChannelTopology reflectedSource = reflected.GetChannel(source.ChannelId);
        ChannelTopology reflectedTarget = reflected.GetChannel(target.ChannelId);
        Assert.DoesNotContain(
            reflectedSource.Neighbors,
            candidate => candidate.SourcePosition == source.Position &&
                         candidate.Direction == (NeighborDirection)(byte)sourceFace);
        Assert.DoesNotContain(
            reflectedTarget.Neighbors,
            candidate => candidate.SourcePosition == target.Position &&
                         candidate.Direction == (NeighborDirection)(byte)targetFace);
        Assert.Contains(
            reflectedSource.BoundaryFaces,
            boundary => boundary.Position == source.Position &&
                        boundary.Face == sourceFace &&
                        boundary.Classification == BoundaryClassification.Reflective);
        Assert.Contains(
            reflectedTarget.BoundaryFaces,
            boundary => boundary.Position == target.Position &&
                        boundary.Face == targetFace &&
                        boundary.Classification == BoundaryClassification.Reflective);

        SpatialStencil reflectedStencil = Require(SpatialStencil.TryCreate(reflected));
        Assert.DoesNotContain(
            reflectedStencil.Nodes[reflected.GetFlatIndex(source)].NeighborTerms,
            neighbor => neighbor.TargetNode == target);
        Assert.DoesNotContain(
            reflectedStencil.Nodes[reflected.GetFlatIndex(target)].NeighborTerms,
            neighbor => neighbor.TargetNode == source);
    }

    [Fact]
    public void ReflectiveOuterOverrideChangesVacuumConductanceAndInputOrderIsStable()
    {
        CoreTopology baseline = Require(Candu6CoreTopologyFactory.TryCreate());
        BoundaryFaceRecord vacuum = baseline.Channels
            .SelectMany(channel => channel.BoundaryFaces)
            .First(boundary => boundary.Classification == BoundaryClassification.Vacuum);
        NodeKey node = new NodeKey(vacuum.ChannelId, vacuum.Position);
        var outerOverride = new ReflectiveFaceOverride(node, vacuum.Face);

        CoreTopology reflected = Require(
            Candu6CoreTopologyFactory.TryCreate(new[] { outerOverride }));
        BoundaryFaceRecord changed = reflected.GetChannel(vacuum.ChannelId).BoundaryFaces
            .Single(boundary => boundary.Position == vacuum.Position &&
                                boundary.Face == vacuum.Face);
        Assert.Equal(BoundaryClassification.Reflective, changed.Classification);

        FullCoreDiffusionDataPack pack = Require(
            FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        SyntheticGameCoreState state = SyntheticGameCoreState.CreatePractice();
        FullCoreDiffusionModel baselineModel = Require(
            FullCoreDiffusionModel.TryCreateCandu6(pack));
        FullCoreDiffusionModel reflectedModel = Require(
            FullCoreDiffusionModel.TryCreate(
                pack,
                reflected,
                Require(SpatialStencil.TryCreate(reflected))));
        FullCoreDiffusionPreparedSolve baselinePrepared = Require(
            baselineModel.TryPrepareSolve(state.EnumerateBundles()));
        FullCoreDiffusionPreparedSolve reflectedPrepared = Require(
            reflectedModel.TryPrepareSolve(state.EnumerateBundles()));
        SpatialBoundaryKey boundaryKey = new SpatialBoundaryKey(node, vacuum.Face);
        Assert.True(baselinePrepared.BaseCoefficients.TryGetBoundary(
            boundaryKey,
            out SpatialConductancePair baselineConductance));
        Assert.True(reflectedPrepared.BaseCoefficients.TryGetBoundary(
            boundaryKey,
            out SpatialConductancePair reflectedConductance));
        Assert.True(baselineConductance.Group1 > 0.0);
        Assert.True(baselineConductance.Group2 > 0.0);
        Assert.Equal(0.0, reflectedConductance.Group1, 14);
        Assert.Equal(0.0, reflectedConductance.Group2, 14);
    }

    [Fact]
    public void FullCoreNonfuelNodeRetainsBundleAndHasZeroLocalPower()
    {
        FullCoreDiffusionDataPack pack = Require(
            FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        SyntheticGameCoreState state = SyntheticGameCoreState.CreatePractice();
        NodeKey nonfuel = new NodeKey(new ChannelId(0), new BundlePosition(0));
        FullCoreDiffusionModel model = Require(
            FullCoreDiffusionModel.TryCreateCandu6(pack, new[] { nonfuel }));

        Assert.Single(model.NonfuelNodes);
        Assert.Equal(nonfuel, Assert.Single(model.NonfuelNodes));
        Assert.True(model.IsNonfuel(nonfuel));
        Assert.False(model.IsNonfuel(new NodeKey(new ChannelId(0), new BundlePosition(1))));

        FullCoreDiffusionPreparedSolve prepared = Require(
            model.TryPrepareSolve(state.EnumerateBundles()));
        int flatIndex = model.Topology.GetFlatIndex(nonfuel);
        SpatialNodeCoefficients moderator = prepared.BaseCoefficients.Nodes[flatIndex];
        Assert.Equal(0.025, moderator.AbsorptionGroup1PerM, 14);
        Assert.Equal(0.012, moderator.AbsorptionGroup2PerM, 14);
        Assert.Equal(0.080, moderator.DownscatterGroup1To2PerM, 14);
        Assert.Equal(0.0, moderator.FissionGroup1PerM, 14);
        Assert.Equal(0.0, moderator.FissionGroup2PerM, 14);
        Assert.Equal(0.0, moderator.NuFissionGroup1PerM, 14);
        Assert.Equal(0.0, moderator.NuFissionGroup2PerM, 14);
        Assert.Equal(state.GetBundle(0, 0).BundleId, state.EnumerateBundles().ElementAt(flatIndex).BundleId);

        FullCoreDiffusionSolveResult solved = Require(
            model.TrySolve(state.EnumerateBundles(), 1_000_000_000.0));
        Assert.Equal(0.0, solved.NodePowerWatts[flatIndex], 14);
        Assert.Equal(1_000_000_000.0, solved.TotalPowerWatts, 3);
    }

    [Fact]
    public void ReflectiveOverrideAndNonfuelInputsRejectInvalidNodesFacesAndDuplicates()
    {
        AssertInvalid(
            Candu6CoreTopologyFactory.TryCreate(
                (IEnumerable<ReflectiveFaceOverride>)null!),
            "Topology.ReflectiveOverride.Missing");
        AssertInvalid(
            Candu6CoreTopologyFactory.TryCreate(
                new[] { (ReflectiveFaceOverride)null! }),
            "Topology.ReflectiveOverride.Null");
        AssertInvalid(
            Candu6CoreTopologyFactory.TryCreate(
                new[]
                {
                    new ReflectiveFaceOverride(
                        new NodeKey(
                            new ChannelId(Candu6CoreTopologyFactory.ChannelCount),
                            new BundlePosition(0)),
                        TopologyFace.North)
                }),
            "Topology.ReflectiveOverride.Node.OutOfRange");
        AssertInvalid(
            Candu6CoreTopologyFactory.TryCreate(
                new[]
                {
                    new ReflectiveFaceOverride(
                        new NodeKey(new ChannelId(0), new BundlePosition(0)),
                        (TopologyFace)99)
                }),
            "Topology.ReflectiveOverride.Face.Invalid");

        ReflectiveFaceOverride duplicate = new ReflectiveFaceOverride(
            new NodeKey(new ChannelId(0), new BundlePosition(0)),
            TopologyFace.EndA);
        AssertInvalid(
            Candu6CoreTopologyFactory.TryCreate(new[] { duplicate, duplicate }),
            "Topology.ReflectiveOverride.Duplicate");

        FullCoreDiffusionDataPack pack = Require(
            FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        AssertInvalid(
            FullCoreDiffusionModel.TryCreateCandu6(
                pack,
                (IEnumerable<NodeKey>)null!),
            "FullCoreDiffusionModel.NonfuelNodes.Missing");
        NodeKey invalidNode = new NodeKey(
            new ChannelId(Candu6CoreTopologyFactory.ChannelCount),
            new BundlePosition(0));
        AssertInvalid(
            FullCoreDiffusionModel.TryCreateCandu6(pack, new[] { invalidNode }),
            "FullCoreDiffusionModel.NonfuelNodes.OutOfRange");
        NodeKey duplicateNode = new NodeKey(new ChannelId(0), new BundlePosition(0));
        AssertInvalid(
            FullCoreDiffusionModel.TryCreateCandu6(
                pack,
                new[] { duplicateNode, duplicateNode }),
            "FullCoreDiffusionModel.NonfuelNodes.Duplicate");
    }

    [Fact]
    public void DefaultFactoriesKeepCanonicalFuelOnlySemantics()
    {
        CoreTopology defaultTopology = Require(Candu6CoreTopologyFactory.TryCreate());
        CoreTopology explicitDefaultTopology = Require(
            Candu6CoreTopologyFactory.TryCreate(
                Array.Empty<ReflectiveFaceOverride>()));
        Assert.Equal(TopologySignature(defaultTopology), TopologySignature(explicitDefaultTopology));

        FullCoreDiffusionDataPack pack = Require(
            FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        FullCoreDiffusionModel defaultModel = Require(
            FullCoreDiffusionModel.TryCreateCandu6(pack));
        Assert.Empty(defaultModel.NonfuelNodes);
        Assert.False(defaultModel.IsNonfuel(new NodeKey(new ChannelId(0), new BundlePosition(0))));
    }

    private static string TopologySignature(CoreTopology topology)
    {
        return string.Join(
            "|",
            topology.Channels.SelectMany(channel =>
                channel.Neighbors.Select(neighbor =>
                    "n:" + neighbor.SourceChannelId.Value + ":" +
                    neighbor.SourcePosition.Value + ":" +
                    (byte)neighbor.Direction + ":" +
                    neighbor.TargetChannelId.Value + ":" +
                    neighbor.TargetPosition.Value)
                .Concat(channel.BoundaryFaces.Select(boundary =>
                    "b:" + boundary.ChannelId.Value + ":" +
                    boundary.Position.Value + ":" +
                    (byte)boundary.Face + ":" +
                    (byte)boundary.Classification))));
    }

    private static bool IsCardinal(NeighborDirection direction)
    {
        return direction == NeighborDirection.North ||
               direction == NeighborDirection.East ||
               direction == NeighborDirection.South ||
               direction == NeighborDirection.West;
    }

    private static TopologyFace Inverse(TopologyFace face)
    {
        switch (face)
        {
            case TopologyFace.North:
                return TopologyFace.South;
            case TopologyFace.East:
                return TopologyFace.West;
            case TopologyFace.South:
                return TopologyFace.North;
            case TopologyFace.West:
                return TopologyFace.East;
            case TopologyFace.EndA:
                return TopologyFace.EndB;
            case TopologyFace.EndB:
                return TopologyFace.EndA;
            default:
                throw new ArgumentOutOfRangeException(nameof(face));
        }
    }

    private static T Require<T>(ContractValidationResult<T> result)
    {
        Assert.True(result.IsValid, result.IsValid ? string.Empty : result.FirstDiagnostic.ToString());
        return result.Value;
    }

    private static void AssertInvalid<T>(ContractValidationResult<T> result, string expectedCode)
    {
        Assert.False(result.IsValid);
        Assert.Equal(expectedCode, result.FirstDiagnostic.Code);
    }
}
