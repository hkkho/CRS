using System;
using System.Collections.Generic;
using System.Linq;
using ReactorSim.Core;

namespace ReactorSim.Game
{
    public static class PracticeGameSessionFactory
    {
        public const string ScenarioId = "tutorial-equilibrium";
        public const string DifficultyId = "practice";
        public const string RealTimePlaybackModeId = "audit-real-time-1x";
        public const string PlayPlaybackModeId = "play-accelerated-10x";
        public const string DebugPlaybackModeId = "debug-accelerated-60x";
        public const uint WallControlTickMilliseconds = 100;
        // Browser 1x: 30 simulated minutes per real second (3 minutes per tick).
        public const double BrowserBaseSimulationSecondsPerWallSecond = 1_800.0;
        public const double BrowserScenarioHorizonSeconds = 30.0 * 24.0 * 60.0 * 60.0;
        public const string DiffusionDataPackVersion =
            "candu6-two-group-diffusion-v1-xenon-v11-bundle-mass-v12";
        // One full-power browser control step. Faster playback subdivides at
        // this same simulated interval so burnup, xenon and LZC remain aligned.
        public const double FullCoreDiffusionRecomputeIntervalSeconds =
            BrowserBaseSimulationSecondsPerWallSecond * WallControlTickMilliseconds / 1000.0;
        // Burnup integrates thermal fission energy. Electrical output is a
        // separate presentation estimate at the authored conversion ratio.
        public const double PracticeReferenceThermalPowerWatts = 2_064_000_000.0;
        public const double PracticeReferenceElectricalPowerWatts = 650_000_000.0;
        public const double PracticeReferencePowerWatts = PracticeReferenceThermalPowerWatts;
        private static readonly Lazy<PracticeChannelPowerReference> ChannelReference =
            new Lazy<PracticeChannelPowerReference>(() => PracticeChannelPowerReference.Create(
                Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6()), PracticeReferencePowerWatts));
        public static PracticeChannelPowerReference ReferenceChannelPower => ChannelReference.Value;

        public static GameSession Create(ulong seed = 1001)
        {
            return CreateSession(
                1.0,
                10.0,
                60.0,
                6.0,
                600.0,
                PlayPlaybackModeId, seed);
        }

        public static GameSession CreateBrowserPlaytest(ulong seed = 1001, bool challenge = false, bool dailyTurns = true)
        {
            var session = CreateBrowserSession(seed, challenge, !challenge);
            if (dailyTurns) session.UseDailyTurns();
            return session;
        }

        public static GameSession CreateBrowserPlaytest(ulong seed, string objectiveId, bool dailyTurns = true,
            bool demo = false, FullCoreDiffusionDataPack? customPack = null, bool referencePhysics = false)
        {
            var goal = ShiftObjective.ForId(objectiveId);
            if (customPack != null && (!demo || dailyTurns || goal.Id != ShiftProgress.PracticeId))
                throw new ArgumentException("Custom physics requires a time-based free practice run.", nameof(customPack));
            if (referencePhysics && (customPack != null || !demo || dailyTurns || goal.Id != ShiftProgress.PracticeId))
                throw new ArgumentException("The reference profile requires standard time-based free practice.", nameof(referencePhysics));
            var session = CreateSession(BrowserBaseSimulationSecondsPerWallSecond,
                BrowserBaseSimulationSecondsPerWallSecond * 10.0, BrowserBaseSimulationSecondsPerWallSecond * 60.0,
                BrowserBaseSimulationSecondsPerWallSecond * 60.0 * WallControlTickMilliseconds / 1000.0,
                goal.Days * 86_400.0, RealTimePlaybackModeId, seed, goal.IsChallenge, !goal.IsChallenge, goal.Id, customPack, referencePhysics);
            if (dailyTurns) session.UseDailyTurns();
            if (demo) session.UseDemo();
            return session;
        }

        public static GameSession CreateSingleOrderPlaytest(ulong seed, bool threeHour,
            FullCoreDiffusionDataPack? customPack = null, bool referencePhysics = false)
        {
            var session = CreateBrowserPlaytest(seed, ShiftProgress.PracticeId, dailyTurns: false,
                demo: customPack != null || referencePhysics, customPack: customPack, referencePhysics: referencePhysics);
            session.UseSingleOrder(threeHour);
            return session;
        }

        /// <summary>Retained bounded configuration for offline comparisons and scenario fixtures.</summary>
        public static GameSession CreateBoundedBrowserPlaytest(ulong seed = 1001, bool challenge = false)
        {
            return CreateBrowserSession(seed, challenge, false);
        }

        private static GameSession CreateBrowserSession(ulong seed, bool challenge, bool endless)
        {
            return CreateSession(
                BrowserBaseSimulationSecondsPerWallSecond,
                BrowserBaseSimulationSecondsPerWallSecond * 10.0,
                BrowserBaseSimulationSecondsPerWallSecond * 60.0,
                BrowserBaseSimulationSecondsPerWallSecond * 60.0 * WallControlTickMilliseconds / 1000.0,
                endless ? 0 : challenge ? 24.0 * 60.0 * 60.0 : BrowserScenarioHorizonSeconds,
                RealTimePlaybackModeId, seed, challenge, endless);
        }

        private static GameSession CreateSession(
            double realTimeAccelerationFactor,
            double playAccelerationFactor,
            double debugAccelerationFactor,
            double maximumPresentationAdvancePerWallTickSeconds,
            double scenarioHorizonSeconds,
            string initialPlaybackModeId,
            ulong seed,
            bool challenge = false,
            bool unlimitedFreshFuel = false,
            string? objectiveId = null,
            FullCoreDiffusionDataPack? customPack = null, bool referencePhysics = false)
        {
            PlaybackTimingPolicy timeModel = Require(
                PlaybackTimingPolicy.TryCreate(
                    WallControlTickMilliseconds,
                    maximumPresentationAdvancePerWallTickSeconds,
                    playAccelerationFactor,
                    debugAccelerationFactor,
                    true));
            PracticePlaybackMode realTime = Require(
                PracticePlaybackMode.TryCreate(RealTimePlaybackModeId, realTimeAccelerationFactor, timeModel));
            PracticePlaybackMode play = Require(
                PracticePlaybackMode.TryCreate(PlayPlaybackModeId, playAccelerationFactor, timeModel));
            PracticePlaybackMode debug = Require(
                PracticePlaybackMode.TryCreate(DebugPlaybackModeId, debugAccelerationFactor, timeModel));
            var playbackModes = new Dictionary<string, PracticePlaybackMode>(StringComparer.Ordinal)
            {
                [realTime.ModeId] = realTime,
                [play.ModeId] = play,
                [debug.ModeId] = debug
            };

            var runtime = new PracticeRunClock(
                objectiveId == null || objectiveId == ShiftProgress.PracticeId ? challenge ? ShiftProgress.ChallengeId : ScenarioId : objectiveId, seed,
                scenarioHorizonSeconds, timeModel, playbackModes[initialPlaybackModeId]);
            FullCoreDiffusionDataPack dataPack = customPack ?? Require(referencePhysics
                ? FullCoreDiffusionDataPack.TryLoadReferencePractice()
                : FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
            double referencePowerWatts = PracticeReferencePowerWatts * dataPack.PracticeThermalPowerMultiplier;
            FullCoreDiffusionModel fullCoreModel = Require(
                FullCoreDiffusionModel.TryCreateCandu6(dataPack));
            PracticeLiquidZoneRrsMapping rrsMapping = dataPack.CreatePracticeZoneMapping();
            var calibration = dataPack.UsesReferenceLattice
                ? PracticeBurnupCalibration.ForProfile(fullCoreModel, referencePowerWatts) : null;
            var customReference = calibration?.Reference ??
                (customPack == null ? null : PracticeChannelPowerReference.ForModel(fullCoreModel, referencePowerWatts));
            if (customReference != null && customReference.ChannelPowerWatts.Any(watts =>
                watts <= 0 || double.IsNaN(watts) || double.IsInfinity(watts)))
                throw new InvalidOperationException("The custom ripple reference requires positive finite power in every channel.");
            SyntheticGameCoreState coreState = calibration?.Snapshot(seed) ?? SyntheticGameCoreState.CreateAgedPractice(seed, layout: dataPack.Layout);
            if (calibration != null) fullCoreModel = calibration.Bind(fullCoreModel);
            if (customPack != null || referencePhysics)
                rrsMapping = rrsMapping.Calibrate(fullCoreModel, referencePowerWatts, calibration);
            if (unlimitedFreshFuel) coreState = coreState.WithUnlimitedFreshFuel();
            EquilibriumCoreSolver equilibriumSolver = Require(
                EquilibriumCoreSolver.TryCreate(
                    fullCoreModel,
                    coreState.EnumerateBundles(),
                    referencePowerWatts));
            if (calibration == null) equilibriumSolver = equilibriumSolver.WithBundleReference(coreState);
            var initialPoison = dataPack.UsesBundleLibrary ? PracticeXenonState.CreateEquilibrium(
                coreState, equilibriumSolver.CurrentProjection, runtime.SimulationTimeSeconds).Overlay : null;
            PracticeLiquidZoneRrs initialRrs = Require(
                PracticeLiquidZoneRrs.TryCreate(
                    rrsMapping,
                    equilibriumSolver.CurrentProjection,
                    runtime.SimulationTimeSeconds,
                    referenceNodePowerWatts: (customReference ?? ReferenceChannelPower).NodePowerWatts));
            PracticeLiquidZoneRrsEquilibriumResult acceptedRrs = Require(
                PracticeLiquidZoneRrs.TryRunEquilibrium(
                    equilibriumSolver,
                    coreState.EnumerateBundles(),
                    initialRrs,
                    runtime.SimulationTimeSeconds, backgroundOverlay: initialPoison, settleReferenceShape: true));
            Require(equilibriumSolver.TryCommitCandidate(acceptedRrs.Projection));
            // Settle the assumed pre-run core without consuming run time/fuel.
            // Each controller pass retains its normal bounded movement contract.
            // With the transport profile, allow four total shape moves before settling xenon.
            int additionalPasses = initialPoison == null ? 7 : 3;
            for (int pass = 0; pass < additionalPasses; pass++)
            {
                if (initialPoison == null && Math.Abs(acceptedRrs.State.CompensatedNetReactivity) <=
                    PracticeLiquidZoneRrsIdentity.CriticalityTolerance) break;
                acceptedRrs = Require(PracticeLiquidZoneRrs.TryRunEquilibrium(
                    equilibriumSolver, coreState.EnumerateBundles(), acceptedRrs.State, runtime.SimulationTimeSeconds,
                    backgroundOverlay: initialPoison, settleReferenceShape: true));
                Require(equilibriumSolver.TryCommitCandidate(acceptedRrs.Projection));
            }
            PracticeXenonState? settledXenon = null;
            if (dataPack.XenonReference != null)
            {
                bool settled = false;
                double lastPoisonError = double.PositiveInfinity;
                double poisonTolerance = Math.Max(1e-7, 4 * dataPack.ConvergencePolicy.SourceShapeTolerance);
                bool referenceShapeSettled = acceptedRrs.State.ZoneFills.Max() - acceptedRrs.State.ZoneFills.Min() >
                    PracticeLiquidZoneRrsIdentity.FillCommandTolerance;
                // Circular radial leakage changes the coupling between the
                // reference shape and poison equilibrium; retain the same
                // strict tolerance but allow additional bounded passes.
                for (int pass = 0; pass < 32; pass++)
                {
                    settledXenon = PracticeXenonState.CreateEquilibrium(coreState,
                        equilibriumSolver.CurrentProjection, runtime.SimulationTimeSeconds);
                    acceptedRrs = Require(PracticeLiquidZoneRrs.TryRunEquilibrium(
                        equilibriumSolver, coreState.EnumerateBundles(), acceptedRrs.State,
                        runtime.SimulationTimeSeconds, backgroundOverlay: settledXenon.Overlay,
                        settleReferenceShape: !referenceShapeSettled));
                    Require(equilibriumSolver.TryCommitCandidate(acceptedRrs.Projection));
                    referenceShapeSettled |= acceptedRrs.State.ZoneFills.Max() - acceptedRrs.State.ZoneFills.Min() >
                        PracticeLiquidZoneRrsIdentity.FillCommandTolerance;
                    var next = PracticeXenonState.CreateEquilibrium(coreState,
                        acceptedRrs.Projection, runtime.SimulationTimeSeconds);
                    double error = next.Xenon.Select((x, n) => Math.Abs(x - settledXenon.Xenon[n]) /
                        Math.Max(1, next.Xenon[n])).Max();
                    lastPoisonError = error;
                    if (error <= poisonTolerance && Math.Abs(acceptedRrs.State.CompensatedNetReactivity) <=
                        PracticeLiquidZoneRrsIdentity.CriticalityTolerance)
                    { settledXenon = next; settled = true; break; }
                }
                if (!settled) throw new InvalidOperationException("Startup xenon/RRS equilibrium did not settle: relative Xe error=" +
                    lastPoisonError + ", net reactivity=" + acceptedRrs.State.CompensatedNetReactivity + ".");
            }
            var session = new GameSession(
                runtime,
                playbackModes,
                WallControlTickMilliseconds,
                coreState,
                equilibriumSolver,
                acceptedRrs.State, challenge, settledXenon, objectiveId, customReference, isCustomPhysics: customPack != null);
            // Let the player read the objective and inspect fuel before the challenge clock starts.
            if (challenge) session.Pause();
            return session;
        }

        private static T Require<T>(ContractValidationResult<T> result)
        {
            if (!result.IsValid)
            {
                throw new InvalidOperationException(result.FirstDiagnostic.ToString());
            }

            return result.Value;
        }
    }
}
