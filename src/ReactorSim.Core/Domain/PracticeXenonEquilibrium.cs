using System;
using System.Collections.Generic;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>Read-only equilibrium candidate with fixed liquid-zone fills.
    /// Includes the same burnup-reference replacement used by live Game trials.</summary>
    public sealed class PracticeXenonEquilibrium
    {
        private PracticeXenonEquilibrium(EquilibriumCoreProjection projection, PracticeXenonState poison)
        { Projection = projection; Poison = poison; }
        public EquilibriumCoreProjection Projection { get; }
        public PracticeXenonState Poison { get; }
        public static ContractValidationResult<PracticeXenonEquilibrium> TryCreate(
            EquilibriumCoreSolver solver, SyntheticGameCoreState core, IReadOnlyList<double> fills,
            double simulationTimeSeconds = 0)
        {
            var mapping = solver.CurrentProjection.DataPack.CreatePracticeZoneMapping();
            var zone = mapping.TryBuildOverlay(fills);
            if (!zone.IsValid) return Invalid(zone.FirstDiagnostic);
            var candidate = solver.TrySolveCandidate(core.EnumerateBundles(), zone.Value);
            if (!candidate.IsValid) return Invalid(candidate.FirstDiagnostic);
            bool hasFeedback = solver.DataPack.PracticePhysics.Local.HasFeedback;
            IReadOnlyList<double>? previousPower = null;
            for (int pass = 0; pass < 16; pass++)
            {
                var poison = PracticeXenonState.CreateEquilibrium(core, candidate.Value, simulationTimeSeconds);
                var combined = StaticAbsorptionOverlay.TryCreate("fixed-zone-equilibrium-xenon-replacement",
                    zone.Value.Entries.Select(e => new StaticAbsorptionOverlayEntry(e.Node,
                        e.DeltaAbsorptionGroup1PerM + poison.Overlay.GetDeltaAbsorptionGroup1PerM(e.Node),
                        e.DeltaAbsorptionGroup2PerM + poison.Overlay.GetDeltaAbsorptionGroup2PerM(e.Node))),
                    solver.DataPack.PracticePhysics.Local.RefineDevices || zone.Value.TransportZoneFills != null ? zone.Value : null);
                if (!combined.IsValid) return Invalid(combined.FirstDiagnostic);
                previousPower = candidate.Value.ShapeNodePowerWatts;
                candidate = solver.TrySolveCandidate(core.EnumerateBundles(), combined.Value, candidate.Value.SpatialSolve);
                if (!candidate.IsValid) return Invalid(candidate.FirstDiagnostic);
                var next = PracticeXenonState.CreateEquilibrium(core, candidate.Value, simulationTimeSeconds);
                double error = next.Xenon.Select((x, n) => Math.Abs(x - poison.Xenon[n]) / Math.Max(1, x)).Max();
                double tolerance = Math.Max(1e-7, 4 * candidate.Value.DataPack.ConvergencePolicy.SourceShapeTolerance);
                bool shapeSettled = !hasFeedback || (previousPower != null &&
                    candidate.Value.ShapeNodePowerWatts.Select((w, i) => Math.Abs(w - previousPower[i])).Max()
                        <= tolerance * candidate.Value.ShapePowerWatts);
                if (error <= tolerance && shapeSettled)
                    return ContractValidationResult<PracticeXenonEquilibrium>.Valid(
                        new PracticeXenonEquilibrium(candidate.Value, next));
            }
            return ContractValidationResult<PracticeXenonEquilibrium>.Invalid(
                "PracticeXenonEquilibrium.NotConverged", "xenon", "Fixed-zone poison equilibrium did not settle.");
        }
        private static ContractValidationResult<PracticeXenonEquilibrium> Invalid(ContractDiagnostic failure) =>
            ContractValidationResult<PracticeXenonEquilibrium>.Invalid(failure.Code, failure.Path, failure.Message);
    }
}
