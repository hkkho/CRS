using System;
using System.Collections.Generic;
using System.Linq;

namespace ReactorSim.Core
{
    // Solver-only subdivision. Inventory, control and exposure retain one value per bundle.
    internal sealed class DeviceMesh
    {
        private readonly int[] _start;
        private readonly int[] _tubeMask;
        private readonly (double Fast, double Thermal, double Scatter)[] _delta;
        private readonly List<SpatialEdgeConductance> _edges = new List<SpatialEdgeConductance>();
        private readonly List<SpatialBoundaryConductance> _boundaries = new List<SpatialBoundaryConductance>();
        private SpatialCoefficientSet? _template;
        internal SpatialStencil Stencil { get; }
        internal int Start(int parent) => _start[parent];
        internal int Count(int parent) => _start[parent + 1] - _start[parent];

        internal DeviceMesh(SpatialStencil coarse, FullCoreDiffusionDataPack pack,
            IReadOnlyList<SpatialEdgeConductance> edges, IReadOnlyList<SpatialBoundaryConductance> boundaries)
        {
            int n = coarse.NodeCount;
            var split = new bool[n];
            _tubeMask = new int[n];
            var local = new List<(int Parent, int Mask, double Fast, double Thermal, double Scatter)>();
            int Index(NodeKey key) => coarse.Topology.GetFlatIndex(key);
            void Place(NodeKey key, int mask, double fast, double thermal, double scatter)
            {
                int i = Index(key);
                split[i] = true;
                local.Add((i, mask, fast, thermal, scatter));
            }
            double X(NodeKey key) => pack.Layout.GetPosition(key.ChannelId.Value).Column - 10.5;
            int Facing(NodeKey key, double center) => X(key) < center ? 10 : 5;
            foreach (var cell in PracticeAdjusters.BuildCells(pack.Layout))
            {
                if (pack.Adjusters == null || !pack.Adjusters.TryGetEntry(cell.Node, out var entry)) continue;
                var rod = PracticeAdjusters.Rods[cell.RodId - 1];
                Place(cell.Node, Facing(cell.Node, rod.HorizontalCentreM / PracticeAdjusters.LatticePitchM),
                    entry.DeltaAbsorptionGroup1PerM, entry.DeltaAbsorptionGroup2PerM, 0);
            }
            var rods = pack.PracticePhysics.Local.Rods;
            if (rods != null)
                foreach (var entry in rods.Entries)
                    Place(entry.Node, Facing(entry.Node, X(entry.Node) < 0 ? -3 : 3),
                        entry.DeltaAbsorptionGroup1PerM, entry.DeltaAbsorptionGroup2PerM, 0);
            var increments = pack.PracticePhysics.Increments;
            if (increments != null)
                foreach (var entry in increments.Entries)
                    Place(entry.Node, entry.Mask, entry.Fast, entry.Thermal, entry.Scatter);
            _start = new int[n + 1];
            foreach (var node in coarse.Nodes)
            {
                int i = node.FlatIndex;
                var tube = PracticeLiquidZoneTubes.Binding(node.Node, pack.Layout).Tube;
                if (tube != null)
                {
                    split[i] = true;
                    _tubeMask[i] = Facing(node.Node, tube.HorizontalCentreM / PracticeAdjusters.LatticePitchM);
                }
                _start[i + 1] = _start[i] + (split[i] ? 4 : 1);
            }
            _delta = new (double, double, double)[_start[n]];
            foreach (var edit in local)
                for (int q = 0; q < 4; q++)
                {
                    double correction = Correction(edit.Mask, q);
                    ref var d = ref _delta[_start[edit.Parent] + q];
                    d.Fast += correction * edit.Fast;
                    d.Thermal += correction * edit.Thermal;
                    d.Scatter += correction * edit.Scatter;
                }

            // Subcells are ordered NW, NE, SW, SE. Extra channel IDs are private solver keys.
            var keys = new NodeKey[_start[n]];
            var links = new List<SpatialNeighborTerm>[keys.Length];
            var faces = new List<SpatialBoundaryTerm>[keys.Length];
            foreach (var node in coarse.Nodes)
                for (int q = 0; q < Count(node.FlatIndex); q++)
                {
                    int j = _start[node.FlatIndex] + q;
                    keys[j] = new NodeKey(new ChannelId(node.Node.ChannelId.Value + (uint)q * coarse.ChannelCount), node.Node.Position);
                    links[j] = new List<SpatialNeighborTerm>();
                    faces[j] = new List<SpatialBoundaryTerm>();
                }

            void Link(int a, int b, NeighborDirection direction, double fast, double thermal)
            {
                int axis = (int)direction;
                var reverse = (NeighborDirection)(axis < 4 ? axis ^ 2 : axis ^ 1);
                links[a].Add(new SpatialNeighborTerm(direction, keys[b], b));
                links[b].Add(new SpatialNeighborTerm(reverse, keys[a], a));
                _edges.Add(new SpatialEdgeConductance(keys[a], keys[b], fast, thermal));
            }
            var conductances = edges.ToDictionary(e => new SpatialEdgeKey(e.EndpointA, e.EndpointB));
            var boundaryMap = boundaries.ToDictionary(b => new SpatialBoundaryKey(b.Node, b.Face));
            var transverse = pack.TransverseConductance;
            foreach (var node in coarse.Nodes)
            {
                int i = node.FlatIndex, a = _start[i];
                if (split[i])
                {
                    // Interior transverse area and centre distance both halve.
                    for (int k = 0; k < 2; k++)
                    {
                        Link(a + 2 * k, a + 2 * k + 1, NeighborDirection.East, transverse.Group1M2, transverse.Group2M2);
                        Link(a + k, a + k + 2, NeighborDirection.South, transverse.Group1M2, transverse.Group2M2);
                    }
                }
                foreach (var neighbor in node.NeighborTerms)
                {
                    int j = neighbor.TargetFlatIndex;
                    if (j <= i) continue;
                    var edge = conductances[new SpatialEdgeKey(node.Node, neighbor.TargetNode)];
                    int side = (int)neighbor.Direction;
                    int pieces = !split[i] && !split[j] ? 1 : side < 4 ? 2 : 4;
                    // Mixed transverse interface: half the face, 3/4 pitch centre distance.
                    double scale = pieces == 1 ? 1 : side >= 4 ? .25 : split[i] == split[j] ? 1 : 2.0 / 3;
                    for (int k = 0; k < pieces; k++)
                        Link(a + (split[i] ? Child(side, k) : 0),
                            _start[j] + (split[j] ? Child(side < 4 ? side ^ 2 : side, k) : 0),
                            neighbor.Direction, edge.Group1M2 * scale, edge.Group2M2 * scale);
                }
                foreach (var face in node.BoundaryTerms)
                {
                    var bound = boundaryMap[new SpatialBoundaryKey(node.Node, face.Face)];
                    int side = (int)face.Face;
                    int pieces = !split[i] ? 1 : side < 4 ? 2 : 4;
                    for (int k = 0; k < pieces; k++)
                    {
                        int quadrant = split[i] ? Child(side, k) : 0;
                        int child = a + quadrant;
                        faces[child].Add(face);
                        double fast = bound.Group1M2 / pieces;
                        double thermal = bound.Group2M2 / pieces;
                        if (pieces == 2 && face.Classification != BoundaryClassification.Reflective)
                        {
                            if (pack.RadialBoundary is { } circle)
                            {
                                var channel = coarse.Topology.GetChannel(node.Node.ChannelId);
                                double offsetX = (quadrant & 1) == 0 ? -.25 : .25;
                                double offsetY = quadrant < 2 ? .25 : -.25;
                                double distance = circle.DistanceM(channel, face.Face, offsetX, offsetY);
                                double scale = .5 * circle.PitchM / distance;
                                fast = transverse.Group1M2 * scale;
                                thermal = transverse.Group2M2 * scale;
                            }
                            else
                            {
                                // The parent conductance implies an extrapolation distance in pitches.
                                fast = RefinePlanarBoundary(bound.Group1M2, transverse.Group1M2);
                                thermal = RefinePlanarBoundary(bound.Group2M2, transverse.Group2M2);
                            }
                        }
                        _boundaries.Add(new SpatialBoundaryConductance(keys[child], face.Face,
                            fast, thermal));
                    }
                }
            }
            Stencil = new SpatialStencil(coarse.Topology, coarse.ChannelCount, coarse.BundlePositionCount,
                keys.Select((key, j) => new SpatialNodeStencil(key, j, links[j], faces[j])).ToArray());
        }

        private static double RefinePlanarBoundary(double boundary, double interior) =>
            .5 * boundary / (1 - .25 * boundary / interior);

        private static int Child(int side, int k) => side switch
        {
            0 => k,
            1 => 2 * k + 1,
            2 => k + 2,
            3 => 2 * k,
            _ => k
        };

        // The parent already includes the average. Redistribute it with zero net change.
        private static double Correction(int mask, int q) =>
            (mask & (1 << q)) == 0 ? -1 : mask == 15 ? 0 : (mask & (mask - 1)) == 0 ? 3 : 1;

        internal ContractValidationResult<SpatialCoefficientSet> Bind(SpatialCoefficientSet parent,
            StaticAbsorptionOverlay? overlay)
        {
            // Parent coefficients contain the combined absorption. Redistribute only tube water.
            overlay = overlay?.WaterComponent ?? overlay;
            var nodes = new SpatialNodeCoefficients[Stencil.NodeCount];
            for (int i = 0; i < parent.NodeCount; i++)
            {
                var p = parent.Nodes[i];
                int a = _start[i];
                if (Count(i) == 1) { nodes[a] = p; continue; }
                double fast = 0, thermal = 0;
                if (_tubeMask[i] != 0 && overlay?.SourceIdentity == PracticeLiquidZoneRrsIdentity.OverlayIdentity &&
                    overlay.TryGetEntry(p.Node, out var water))
                {
                    fast = water.DeltaAbsorptionGroup1PerM;
                    thermal = water.DeltaAbsorptionGroup2PerM;
                }
                for (int q = 0; q < 4; q++)
                {
                    var d = _delta[a + q];
                    double factor = Correction(_tubeMask[i], q);
                    nodes[a + q] = new SpatialNodeCoefficients(Stencil.Nodes[a + q].Node, p.VolumeM3 / 4,
                        p.AbsorptionGroup1PerM + d.Fast + factor * fast,
                        p.AbsorptionGroup2PerM + d.Thermal + factor * thermal,
                        p.DownscatterGroup1To2PerM + d.Scatter, p.FissionGroup1PerM, p.FissionGroup2PerM,
                        p.NuFissionGroup1PerM, p.NuFissionGroup2PerM, p.ChiGroup1, p.ChiGroup2,
                        p.EnergyPerFissionJ, null, p.HasFissionCrossSections, p.UpscatterGroup2To1PerM);
                }
            }
            var template = System.Threading.Volatile.Read(ref _template);
            if (template != null) return template.TryRebindCanonicalNodeCoefficients(nodes);
            var result = SpatialCoefficientSet.TryCreateWithXenonBasis(Stencil, nodes, _edges, _boundaries,
                parent.XenonBasis, parent.ReferenceXeNumberDensityM3);
            if (result.IsValid) System.Threading.Interlocked.CompareExchange(ref _template, result.Value, null);
            return result;
        }

        internal double[] Expand(double[] values)
        {
            var result = new double[Stencil.NodeCount];
            for (int i = 0; i < values.Length; i++)
                for (int j = _start[i]; j < _start[i + 1]; j++) result[j] = values[i];
            return result;
        }

        internal double[] Average(IReadOnlyList<double> values)
        {
            var result = new double[_start.Length - 1];
            for (int i = 0; i < result.Length; i++)
                for (int j = _start[i]; j < _start[i + 1]; j++) result[i] += values[j] / Count(i);
            return result;
        }
    }
}
