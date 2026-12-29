using System;
using System.Linq;

namespace ReactorSim.Core
{
    public sealed partial class PracticeLiquidZoneRrsMapping
    {
        // Keep only the most recent successful design. The mapping owns immutable
        // node bindings and response values, never a solver or a live inventory.
        private static readonly object ResponseLock = new object();
        private static (string Key, double Watts, PracticeLiquidZoneRrsMapping Mapping)? _lastResponse;
        internal sealed class MeasuredResponse
        {
            private readonly double[,] _values;
            internal MeasuredResponse(double[,] values, string provenance)
            {
                _values = (double[,])values.Clone();
                Provenance = provenance;
            }
            internal double this[int output, int zone] => _values[output, zone];
            internal string Provenance { get; }
            internal double[][] Rows() => Enumerable.Range(0, _values.GetLength(0))
                .Select(i => Enumerable.Range(0, _values.GetLength(1)).Select(j => _values[i, j]).ToArray()).ToArray();
        }

        internal MeasuredResponse? CustomResponse { get; private set; }

        public PracticeLiquidZoneRrsMapping Calibrate(FullCoreDiffusionModel model, double watts,
            PracticeBurnupCalibration? cycle = null)
        {
            var pack = model.DataPack;
            var key = pack.PracticeContentKey;
            if (pack.CreatePracticeZoneMapping().MappingDigestHex != MappingDigestHex ||
                pack.UsesReferenceLattice != (cycle != null) ||
                (cycle != null && (cycle.Reference.DataPackVersion != pack.Descriptor.DataPackVersion ||
                    cycle.LossPerM != model.CycleLossPerM)) || model.NonfuelNodes.Count != 0)
                throw new ArgumentException("Calibration requires the matching liquid-zone mapping and fuel cycle.");
            lock (ResponseLock)
            {
                if (key != null && _lastResponse is { } hit && hit.Key == key && hit.Watts == watts &&
                    hit.Mapping.MappingDigestHex == MappingDigestHex) return hit.Mapping;
                if (cycle?.MeasuredZoneResponse(MappingDigestHex, watts) is { } shipped)
                    return WithResponse(shipped);

                var inventory = cycle?.Snapshot(1001) ?? SyntheticGameCoreState.CreateAgedPractice(1001, layout: pack.Layout);
                var solver = Require(EquilibriumCoreSolver.TryCreate(model, inventory.EnumerateBundles(), watts));
                int count = NodeIndicesByZone.Count;
                var fills = Enumerable.Repeat(0.5, count).ToArray();
                var equilibrium = Require(PracticeXenonEquilibrium.TryCreate(solver, inventory, fills));
                Require(solver.TryCommitCandidate(equilibrium.Projection));
                var prepared = Require(solver.TryPrepareCandidates(inventory.EnumerateBundles(), equilibrium.Poison.Overlay));
                var response = new double[count + 1, count];
                // Use the full event excursion to resolve small changes at gameplay tolerances.
                const double step = PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent;
                for (int column = 0; column < count; column++)
                {
                    EquilibriumCoreProjection Measure(double fill)
                    {
                        fills[column] = fill;
                        return Require(solver.TrySolveCandidate(prepared, equilibrium.Projection.SpatialSolve,
                            Require(TryBuildOverlay(fills))));
                    }

                    var lower = Measure(0.5 - step);
                    var upper = Measure(0.5 + step);
                    fills[column] = 0.5;
                    double lo = lower.ShapeNodePowerWatts.Sum(), hi = upper.ShapeNodePowerWatts.Sum();
                    for (int zone = 0; zone < count; zone++)
                    {
                        var indices = NodeIndicesByZone[zone];
                        // The shape error is target minus measured share.
                        response[zone, column] = (indices.Sum(i => lower.ShapeNodePowerWatts[i]) / lo -
                            indices.Sum(i => upper.ShapeNodePowerWatts[i]) / hi) / (2 * step);
                    }
                    response[count, column] = (upper.ControllerReactivity - lower.ControllerReactivity) / (2 * step);
                }
                var result = WithResponse(new MeasuredResponse(response, FormattableString.Invariant(
                    $"custom-zone-v1; {pack.Descriptor.DataPackVersion}; seed 1001; {watts:R} W; frozen equilibrium xenon; centered 0.5 +/- {step:R}")));
                if (key != null) _lastResponse = (key, watts, result);
                return result;
            }
        }

        private PracticeLiquidZoneRrsMapping WithResponse(MeasuredResponse response) =>
            new PracticeLiquidZoneRrsMapping(_nodes, _nodeIndicesByZone, MappingDigest, MappingIdentity, _transport)
            {
                CustomResponse = response
            };

        private static T Require<T>(ContractValidationResult<T> result)
        {
            if (!result.IsValid) throw new InvalidOperationException(result.FirstDiagnostic.ToString());
            return result.Value;
        }
    }
}
