using System;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>
    /// Project-authored RFSP-inspired instantaneous eight-bundle-shift surrogate.
    /// Uses prescribed axial exposure, not a converged RFSP time-average history.
    /// </summary>
    public static class AgedCoreSnapshotGenerator
    {
        public const string ModelId = "patterned-channel-age-eight-shift-blue-noise-cycle190-v5";
        // Calibrated to this game's surrogate pack, not a natural-U plant target.
        public const double ChannelRefuellingIntervalFullPowerDays = 190.0;
        public const double MeanBundleResidenceFullPowerDays = 1.5 * ChannelRefuellingIntervalFullPowerDays;
        public const double TargetDischargeBurnupMwDayPerKg = 2_064.0 * ChannelRefuellingIntervalFullPowerDays /
            (SyntheticGameCoreState.ChannelCount * 8 * SyntheticGameCoreState.DefaultHeavyMetalMassKg);
        private static readonly double[] Increments = CreateIncrements();

        private readonly struct NeighborPenalty
        {
            public readonly int Channel;
            public readonly double TargetDistance;
            public readonly double Weight;

            public NeighborPenalty(int channel, double targetDistance, double weight)
            {
                Channel = channel;
                TargetDistance = targetDistance;
                Weight = weight;
            }
        }

        public static double BundleBurnupMwDayPerKg(int positionFromInlet, double age,
            double targetDischargeBurnupMwDayPerKg = TargetDischargeBurnupMwDayPerKg)
        {
            if (positionFromInlet < 0 || positionFromInlet >= 12)
                throw new ArgumentOutOfRangeException(nameof(positionFromInlet));
            if (double.IsNaN(age) || double.IsInfinity(age) || age < 0 || age > 1)
                throw new ArgumentOutOfRangeException(nameof(age));
            if (double.IsNaN(targetDischargeBurnupMwDayPerKg) || double.IsInfinity(targetDischargeBurnupMwDayPerKg) || targetDischargeBurnupMwDayPerKg <= 0)
                throw new ArgumentOutOfRangeException(nameof(targetDischargeBurnupMwDayPerKg));
            // Positions 9-12 retain the former positions 1-4 at their EOC exposure.
            double beginning = positionFromInlet < 8 ? 0 : Increments[positionFromInlet - 8];
            return (beginning + age * Increments[positionFromInlet]) *
                (targetDischargeBurnupMwDayPerKg / TargetDischargeBurnupMwDayPerKg);
        }

        public static double[] CreateChannelAges(ulong seed) => CreateChannelAges(seed, true);

        internal static double[] CreateChannelAges(ulong seed, bool distributeAcrossFlows, CoreLayout? layout = null)
        {
            _ = distributeAcrossFlows;
            layout ??= Candu6CoreTopologyFactory.Standard;
            int channelCount = checked((int)layout.ChannelCount);
            var ages = new double[channelCount];
            var mapping = PracticeLiquidZoneRrsMapping.TryCreateCandu6(layout: layout);
            if (!mapping.IsValid) throw new InvalidOperationException(mapping.FirstDiagnostic.ToString());

            // Seeded mod-13 initialization (4*col + 6*row + phase) has no zero vector
            // inside any 3x3 local assembly and uses an odd prime period so both
            // flow directions sample the full cycle. A regional blue-noise swap pass
            // then eliminates band-edge and region-seam collisions while keeping
            // exact per-region stratified ranks (rank + 0.5) / N.
            ulong random = seed;
            ulong orientationBits = Next(ref random);
            int phase = (int)(orientationBits % 13UL);
            int orient = (int)((orientationBits >> 8) & 7UL);
            int ca = (orient & 1) == 0 ? 4 : 6;
            int cb = (orient & 1) == 0 ? 6 : 4;
            if ((orient & 2) != 0) ca = 13 - ca;
            if ((orient & 4) != 0) cb = 13 - cb;

            var regionChannels = new int[7][];
            var flowParity = new int[channelCount];
            for (int c = 0; c < channelCount; c++)
            {
                var pos = layout.GetPosition((uint)c);
                flowParity[c] = (pos.Column + pos.DisplayRow) & 1;
            }

            for (uint region = 0; region < 7; region++)
            {
                int[] channels = mapping.Value.Nodes
                    .Where(node => node.Node.Position.Value == 0 && node.LogicalZoneId % 7 == region)
                    .Select(node => (int)node.Node.ChannelId.Value)
                    .OrderBy(channel => channel)
                    .ToArray();
                regionChannels[region] = channels;

                var groups = channels
                    .GroupBy(channel =>
                    {
                        var grid = layout.GetPosition((uint)channel);
                        return (ca * grid.Column + cb * grid.DisplayRow + phase) % 13;
                    })
                    .OrderBy(group => group.Key)
                    .Select(group => group.ToArray())
                    .ToArray();

                int rank = 0;
                foreach (int[] group in groups)
                {
                    for (int i = group.Length - 1; i > 0; i--)
                    {
                        int j = (int)(Next(ref random) % (ulong)(i + 1));
                        int swap = group[i]; group[i] = group[j]; group[j] = swap;
                    }
                    foreach (int channel in group) ages[channel] = (rank++ + 0.5) / channels.Length;
                }
            }

            // Build Chebyshev-distance <= 2 local assembly neighbor graph (all pairs in any 3x3 block).
            var neighbors = new NeighborPenalty[channelCount][];
            var scratch = new System.Collections.Generic.List<NeighborPenalty>(24);
            for (int ch = 0; ch < channelCount; ch++)
            {
                scratch.Clear();
                var pos = layout.GetPosition((uint)ch);
                for (int dc = -2; dc <= 2; dc++)
                {
                    for (int dr = -2; dr <= 2; dr++)
                    {
                        if (dc == 0 && dr == 0) continue;
                        if (!layout.TryGetChannelIndex(pos.Column + dc, pos.DisplayRow + dr, out uint nb)) continue;
                        int d2 = dc * dc + dr * dr;
                        double target = d2 == 1 ? 0.22 : d2 == 2 ? 0.14 : 0.072;
                        double weight = d2 == 1 ? 20.0 : d2 == 2 ? 12.0 : 10.0;
                        scratch.Add(new NeighborPenalty((int)nb, target, weight));
                    }
                }
                neighbors[ch] = scratch.ToArray();
            }

            var flowSum0 = new double[7];
            var flowSum1 = new double[7];
            var flowCount0 = new int[7];
            var flowCount1 = new int[7];
            for (int reg = 0; reg < 7; reg++)
            {
                foreach (int ch in regionChannels[reg])
                {
                    if (flowParity[ch] == 0) { flowSum0[reg] += ages[ch]; flowCount0[reg]++; }
                    else { flowSum1[reg] += ages[ch]; flowCount1[reg]++; }
                }
            }

            const int MaxPolishPasses = 10;
            for (int pass = 0; pass < MaxPolishPasses; pass++)
            {
                bool improved = false;
                for (int reg = 0; reg < 7; reg++)
                {
                    int[] channels = regionChannels[reg];
                    int n = channels.Length;
                    if (n < 2) continue;

                    var order = new int[n];
                    for (int i = 0; i < n; i++) order[i] = i;
                    for (int i = n - 1; i > 0; i--)
                    {
                        int j = (int)(Next(ref random) % (ulong)(i + 1));
                        int tmp = order[i]; order[i] = order[j]; order[j] = tmp;
                    }

                    for (int oi = 0; oi < n; oi++)
                    {
                        int idxI = order[oi];
                        int ci = channels[idxI];
                        double ai = ages[ci];
                        int pi = flowParity[ci];
                        double eiCur = NodeEnergy(neighbors[ci], ages, ai, -1);
                        double fpCur = FlowPenalty(flowSum0[reg], flowCount0[reg], flowSum1[reg], flowCount1[reg]);
                        if (eiCur == 0.0 && fpCur == 0.0) continue;

                        int bestJ = -1;
                        double bestDelta = -1e-12;
                        for (int idxJ = 0; idxJ < n; idxJ++)
                        {
                            if (idxJ == idxI) continue;
                            int cj = channels[idxJ];
                            double aj = ages[cj];
                            int pj = flowParity[cj];

                            double eiCurNoJ = eiCur;
                            NeighborPenalty[] nbsI = neighbors[ci];
                            for (int k = 0; k < nbsI.Length; k++)
                            {
                                if (nbsI[k].Channel == cj)
                                {
                                    eiCurNoJ -= PairEnergy(ai, aj, nbsI[k].TargetDistance, nbsI[k].Weight);
                                    break;
                                }
                            }

                            double ejCur = NodeEnergy(neighbors[cj], ages, aj, ci);
                            double eiNew = NodeEnergy(nbsI, ages, aj, cj);
                            double ejNew = NodeEnergy(neighbors[cj], ages, ai, ci);
                            double delta = (eiNew + ejNew) - (eiCurNoJ + ejCur);

                            if (pi != pj)
                            {
                                double s0 = flowSum0[reg] + (pi == 0 ? aj - ai : ai - aj);
                                double s1 = flowSum1[reg] + (pi == 0 ? ai - aj : aj - ai);
                                delta += FlowPenalty(s0, flowCount0[reg], s1, flowCount1[reg]) - fpCur;
                            }

                            if (delta < bestDelta)
                            {
                                bestDelta = delta;
                                bestJ = cj;
                            }
                        }

                        if (bestJ != -1)
                        {
                            double aj = ages[bestJ];
                            int pj = flowParity[bestJ];
                            ages[ci] = aj;
                            ages[bestJ] = ai;
                            if (pi != pj)
                            {
                                if (pi == 0) { flowSum0[reg] += aj - ai; flowSum1[reg] += ai - aj; }
                                else { flowSum1[reg] += aj - ai; flowSum0[reg] += ai - aj; }
                            }
                            improved = true;
                        }
                    }
                }
                if (!improved) break;
            }

            return ages;
        }

        private static double CyclicDistance(double a, double b)
        {
            double d = Math.Abs(a - b);
            return d > 0.5 ? 1.0 - d : d;
        }

        private static double PairEnergy(double a, double b, double targetDistance, double weight)
        {
            double d = CyclicDistance(a, b);
            if (d >= targetDistance) return 0.0;
            double u = 1.0 - d / targetDistance;
            double u2 = u * u;
            return weight * u2 * u2;
        }

        private static double NodeEnergy(NeighborPenalty[] neighbors, double[] ages, double age, int skipChannel)
        {
            double energy = 0.0;
            for (int i = 0; i < neighbors.Length; i++)
            {
                int nb = neighbors[i].Channel;
                if (nb != skipChannel)
                    energy += PairEnergy(age, ages[nb], neighbors[i].TargetDistance, neighbors[i].Weight);
            }
            return energy;
        }

        private static double FlowPenalty(double sum0, int count0, double sum1, int count1)
        {
            if (count0 == 0 || count1 == 0) return 0.0;
            double diff = Math.Abs(sum0 / count0 - sum1 / count1);
            if (diff <= 0.06) return 0.0;
            double gap = diff - 0.06;
            return 4.0 * gap * gap;
        }

        private static double[] CreateIncrements()
        {
            var weights = new double[12];
            for (int k = 0; k < 12; k++) weights[k] = 0.55 + 0.45 * Math.Sin(Math.PI * (k + 0.5) / 12.0);
            // Sum(delta B)/8 equals the mean burnup of the eight discharged
            // bundles at age=1, including retained fuel's previous dwell.
            double scale = 8 * TargetDischargeBurnupMwDayPerKg / weights.Sum();
            for (int k = 0; k < 12; k++) weights[k] *= scale;
            return weights;
        }

        private static ulong Next(ref ulong state)
        {
            // SplitMix64: specified integer arithmetic is stable across .NET/WASM.
            unchecked
            {
                state += 0x9e3779b97f4a7c15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL;
                z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL;
                return z ^ (z >> 31);
            }
        }
    }
}
