using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using ReactorSim.Core;

namespace ReactorSim.Game
{
    internal sealed class PracticeCandidate
    {
        internal PracticeCandidate(
            SyntheticGameCoreState coreState,
            EquilibriumCoreProjection spatialCandidate,
            PracticeLiquidZoneRrs rrs,
            double lastFullCoreSolveSimulationTime,
            double syntheticScore,
            ulong powerProjectionVersion,
            PracticeXenonState xenon,
            PracticeXenonState? coupledXenon = null,
            double thermalEnergyJoules = 0.0, PracticeRunAdvance? clock = null,
            double operatingPowerAmplitude = 1.0)
        {
            CoreState = coreState;
            SpatialCandidate = spatialCandidate;
            Rrs = rrs;
            LastFullCoreSolveSimulationTime = lastFullCoreSolveSimulationTime;
            SyntheticScore = syntheticScore;
            PowerProjectionVersion = powerProjectionVersion;
            Xenon = xenon;
            CoupledXenon = coupledXenon ?? xenon;
            ThermalEnergyJoules = thermalEnergyJoules; Clock = clock;
            OperatingPowerAmplitude = operatingPowerAmplitude;
        }

        internal SyntheticGameCoreState CoreState { get; }
        internal PracticeXenonState Xenon { get; }
        internal PracticeXenonState CoupledXenon { get; }

        internal EquilibriumCoreProjection SpatialCandidate { get; }

        internal PracticeLiquidZoneRrs Rrs { get; }

        internal double LastFullCoreSolveSimulationTime { get; }

        internal double SyntheticScore { get; }
        internal double ThermalEnergyJoules { get; }

        internal ulong PowerProjectionVersion { get; }
        internal PracticeRunAdvance? Clock { get; }
        internal double OperatingPowerAmplitude { get; }
    }
    internal sealed class PracticeAdvanceBuilder
    {
        internal PracticeAdvanceBuilder(
            SyntheticGameCoreState coreState,
            EquilibriumCoreProjection spatialCandidate,
            PracticeLiquidZoneRrs rrs,
            double lastFullCoreSolveSimulationTime,
            double syntheticScore,
            ulong powerProjectionVersion,
            PracticeXenonState xenon,
            PracticeXenonState? coupledXenon = null,
            double thermalEnergyJoules = 0.0)
        {
            CoreState = coreState;
            SpatialCandidate = spatialCandidate;
            Rrs = rrs;
            LastFullCoreSolveSimulationTime = lastFullCoreSolveSimulationTime;
            SyntheticScore = syntheticScore;
            PowerProjectionVersion = powerProjectionVersion;
            Xenon = xenon;
            CoupledXenon = coupledXenon ?? xenon;
            ThermalEnergyJoules = thermalEnergyJoules;
        }

        internal SyntheticGameCoreState CoreState;
        internal PracticeXenonState Xenon;
        internal PracticeXenonState CoupledXenon;

        internal EquilibriumCoreProjection SpatialCandidate;

        internal PracticeLiquidZoneRrs Rrs;

        internal double LastFullCoreSolveSimulationTime;

        internal double SyntheticScore;
        internal double ThermalEnergyJoules;

        internal ulong PowerProjectionVersion;

        internal PracticeCandidate Freeze(PracticeRunAdvance clock, double? operatingPowerAmplitude = null) => new PracticeCandidate(
            CoreState, SpatialCandidate, Rrs, LastFullCoreSolveSimulationTime,
            SyntheticScore, PowerProjectionVersion, Xenon, CoupledXenon, ThermalEnergyJoules, clock,
            operatingPowerAmplitude ?? clock.Candidate.NormalizedPowerFraction);
    }
}
