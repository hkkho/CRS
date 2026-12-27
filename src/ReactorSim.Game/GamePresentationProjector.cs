using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using ReactorSim.Core;

namespace ReactorSim.Game
{
    internal static class GamePresentationProjector
    {
        internal static GameCorePresentationSnapshot Build(
            SyntheticGameCoreState state,
            double powerAmplitude,
            EquilibriumCoreProjection projection,
            PracticeLiquidZoneRrs rrs, GameXenonPresentationSnapshot xenon,
            double targetFraction, ulong version, PracticeXenonState poison, Func<uint, string> ineligibility, string? cadenceIdentity = null)
        {
            var channelStates = new IReadOnlyList<BundleState>[
                (int)projection.DataPack.Layout.ChannelCount];
            for (uint channelIndex = 0;
                 channelIndex < projection.DataPack.Layout.ChannelCount;
                 channelIndex++)
            {
                IReadOnlyList<BundleState> bundles = state.GetChannel(channelIndex);
                channelStates[(int)channelIndex] = bundles;
            }

            double amplitude = Clamp(powerAmplitude, 0.0, 1.5);
            double physicalShapeScale = amplitude;
            double totalPowerWatts = projection.ShapePowerWatts * physicalShapeScale;
            double referencePowerWatts = PracticeGameSessionFactory.PracticeReferencePowerWatts *
                projection.DataPack.PracticeThermalPowerMultiplier;
            double actualPowerFraction = totalPowerWatts / referencePowerWatts;
            double meanChannelPowerWatts = totalPowerWatts /
                                           projection.DataPack.Layout.ChannelCount;
            double[] channelPowerWatts = ReadChannelPowerWatts(projection, physicalShapeScale);

            var channels = new List<GameChannelPresentationSnapshot>(
                (int)projection.DataPack.Layout.ChannelCount);
            int nodeIndex = 0;
            for (uint channelIndex = 0;
                 channelIndex < projection.DataPack.Layout.ChannelCount;
                 channelIndex++)
            {
                var grid = projection.DataPack.Layout.GetPosition(channelIndex);
                IReadOnlyList<BundleState> bundles = channelStates[(int)channelIndex];
                var bundleSnapshots = new List<GameBundlePresentationSnapshot>(
                    (int)GameCorePresentationConstants.BundlePositionCount);
                double burnupTotal = 0.0;
                double channelThermalFlux = 0.0;
                double axialThermalFluxMoment = 0.0;
                for (int bundleIndex = 0; bundleIndex < bundles.Count; bundleIndex++)
                {
                    BundleState bundle = bundles[bundleIndex];
                    double burnup = bundle.CurrentBurnupJPerKgHm /
                                    GameCorePresentationConstants.JoulesPerMegaWattDayPerKilogram;
                    double bundlePower =
                        projection.ShapeNodePowerWatts[nodeIndex] * physicalShapeScale;
                    double thermalFlux = projection.SpatialSolve.Group2Flux[nodeIndex++];
                    burnupTotal += burnup;
                    channelThermalFlux += thermalFlux;
                    axialThermalFluxMoment += thermalFlux *
                        (2.0 * bundle.Position.Value /
                         (GameCorePresentationConstants.BundlePositionCount - 1) - 1.0);
                    bundleSnapshots.Add(
                        new GameBundlePresentationSnapshot(
                            bundle.Position.Value,
                            bundle.BundleId.ToString(),
                            bundle.MaterialVariantId.Value,
                            burnup,
                            bundlePower,
                            bundle.InsertedAtSeconds,
                            bundle.StateVersion));
                }

                double channelPower = channelPowerWatts[(int)channelIndex];
                double localPower = meanChannelPowerWatts <= 0.0
                    ? 1.0
                    : channelPower / meanChannelPowerWatts;
                double localTilt = channelThermalFlux <= 0.0
                    ? 0.0
                    : axialThermalFluxMoment / channelThermalFlux;
                channels.Add(
                    new GameChannelPresentationSnapshot(
                        channelIndex,
                        grid.Column,
                        grid.DisplayRow,
                        burnupTotal / GameCorePresentationConstants.BundlePositionCount,
                        channelPower,
                        localPower,
                        localTilt,
                        Candu6CoreTopologyFactory.GetFlowDirection(grid),
                        bundleSnapshots,
                        xenon.GetChannel(channelIndex), ineligibility(channelIndex)));
            }

            FullCoreDiffusionSolveResult spatial = projection.SpatialSolve;
            double targetPowerAmplitude = Clamp(
                targetFraction,
                0.0,
                1.5);
            var physics = new GamePhysicsPresentationSnapshot(
                EquilibriumCoreSolverIdentity.ModelId,
                EquilibriumCoreSolverIdentity.FormulationId,
                EquilibriumCoreSolverIdentity.ShapeMethodId,
                EquilibriumCoreSolverIdentity.AmplitudeMethodId,
                EquilibriumCoreSolverIdentity.ReactivityMethodId,
                "converged",
                true,
                version,
                referencePowerWatts,
                amplitude,
                actualPowerFraction,
                referencePowerWatts * targetPowerAmplitude,
                totalPowerWatts,
                meanChannelPowerWatts,
                totalPowerWatts /
                    (projection.DataPack.Layout.ChannelCount *
                     GameCorePresentationConstants.BundlePositionCount),
                spatial.EffectiveK,
                spatial.Reactivity,
                projection.WeightedPerturbationReactivity,
                projection.ReactivityNumerator,
                projection.ReactivityDenominator,
                projection.ReactivityIdentity,
                projection.ReactivityBindingDigestHex,
                spatial.PowerBalanceRelativeError,
                projection.SolverIdentity,
                spatial.IterationCount,
                spatial.ResidualRelativeInfinity,
                rrs.CoreReactivity,
                rrs.CompensatedNetReactivity,
                rrs.AverageFillFraction,
                rrs.AverageFillFraction,
                0.0,
                1.0,
                rrs.LowExhaustion || rrs.HighExhaustion,
                0.0,
                cadenceIdentity ?? rrs.CadenceIdentity,
                "equilibrium-static-only-v1",
                projection.ReactivityBindingDigestHex,
                0,
                0.0);
            return new GameCorePresentationSnapshot(
                channels,
                physics,
                xenon,
                new GameRrsPresentationSnapshot(rrs, poison),
                ComputeSignedAxialTiltFraction(projection.SpatialSolve.Group2Flux),
                projection.SpatialSolve.DataPack.Adjusters != null && !projection.SpatialSolve.DataPack.Adjusters.IsZero
                    ? GameAdjusterPresentationSnapshot.For(projection.DataPack.Layout) : Array.Empty<GameAdjusterPresentationSnapshot>(),
                GameLiquidZoneTubePresentationSnapshot.For(rrs.Mapping));
        }

        internal static double[] ReadChannelPowerWatts(EquilibriumCoreProjection projection,
            double amplitude, double[]? peakBundleWatts = null)
        {
            var channelPowerWatts = new double[(int)projection.DataPack.Layout.ChannelCount];
            var nodePowerWatts = projection.ShapeNodePowerWatts;
            for (int index = 0; index < nodePowerWatts.Count; index++)
            {
                int channelIndex = index / (int)GameCorePresentationConstants.BundlePositionCount;
                double bundleWatts = nodePowerWatts[index] * amplitude;
                channelPowerWatts[channelIndex] += bundleWatts;
                if (peakBundleWatts != null)
                    peakBundleWatts[channelIndex] = Math.Max(peakBundleWatts[channelIndex], bundleWatts);
            }

            return channelPowerWatts;
        }

        internal static GameXenonPresentationSnapshot Poison(
            int selectedChannelIndex,
            double simulationTimeSeconds, PracticeXenonState xenon, PracticeXenonState coupled,
            EquilibriumCoreSolver solver, IReadOnlyList<NodeKey> nonfuel)
        {
            var channelDiagnostics = new List<GameXenonChannelPresentationSnapshot>(
                (int)solver.CurrentProjection.DataPack.Layout.ChannelCount);

            for (uint channelIndex = 0;
                 channelIndex < solver.CurrentProjection.DataPack.Layout.ChannelCount;
                 channelIndex++)
            {
                double meanI = 0, maxI = 0, meanXe = 0, maxXe = 0;
                for (int position = 0; position < 12; position++)
                {
                    int node = (int)channelIndex * 12 + position;
                    meanI += xenon.Iodine[node] / 12;
                    meanXe += xenon.Xenon[node] / 12;
                    maxI = Math.Max(maxI, xenon.Iodine[node]);
                    maxXe = Math.Max(maxXe, xenon.Xenon[node]);
                }
                channelDiagnostics.Add(
                    new GameXenonChannelPresentationSnapshot(
                        channelIndex,
                        meanI, maxI, meanXe, maxXe,
                        meanXe * xenon.FastAbsorptionCrossSectionM2,
                        maxXe * xenon.FastAbsorptionCrossSectionM2,
                        meanXe * xenon.ThermalAbsorptionCrossSectionM2,
                        maxXe * xenon.ThermalAbsorptionCrossSectionM2));
            }

            return new GameXenonPresentationSnapshot(
                PracticeXenonData.Identity,
                DigestHex(xenon.StateDigest),
                xenon.StateVersion,
                simulationTimeSeconds,
                checked((int)(solver.CurrentProjection.DataPack.Layout.ChannelCount *
                    GameCorePresentationConstants.BundlePositionCount)),
                "practice-xenon-fixed-reference-spatial-coupling-v1",
                true,
                DigestHex(new Digest32(solver.DataPack.Descriptor.ContentDigest.ToArray())),
                DigestHex(coupled.BuildOverlay(nonfuel).OverlayDigest),
                DigestHex(solver.CurrentSpatialSolve.CoefficientBindingDigest),
                channelDiagnostics.Average(c => c.MeanI135NumberDensityM3),
                channelDiagnostics.Max(c => c.MaxI135NumberDensityM3),
                channelDiagnostics.Average(c => c.MeanXe135NumberDensityM3),
                channelDiagnostics.Max(c => c.MaxXe135NumberDensityM3),
                channelDiagnostics.Average(c => c.MeanDynamicAbsorptionGroup1PerM),
                channelDiagnostics.Max(c => c.MaxDynamicAbsorptionGroup1PerM),
                channelDiagnostics.Average(c => c.MeanDynamicAbsorptionGroup2PerM),
                channelDiagnostics.Max(c => c.MaxDynamicAbsorptionGroup2PerM),
                channelDiagnostics,
                selectedChannelIndex,
                coupled.SimulationTimeSeconds,
                DigestHex(coupled.StateDigest), xenon.Iodine, xenon.Xenon);
        }
        private static string DigestHex(Digest32 digest)
        {
            var builder = new StringBuilder(digest.Bytes.Count * 2 + 7);
            builder.Append("sha256:");
            foreach (byte value in digest.Bytes)
            {
                builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }
        internal static double ComputeSignedAxialTiltFraction(
            IReadOnlyList<double> nodeThermalFlux)
        {
            double totalFlux = 0.0;
            double axialMoment = 0.0;
            for (int index = 0; index < nodeThermalFlux.Count; index++)
            {
                double flux = nodeThermalFlux[index];
                int position = index % (int)GameCorePresentationConstants.BundlePositionCount;
                totalFlux += flux;
                axialMoment += flux *
                    (2.0 * position /
                     (GameCorePresentationConstants.BundlePositionCount - 1) - 1.0);
            }

            return totalFlux <= 0.0 ? 0.0 : axialMoment / totalFlux;
        }
        private static double Clamp(double value, double minimum, double maximum) => Math.Min(maximum, Math.Max(minimum, value));
    }
}
