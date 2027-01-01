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
        public const string ModelId = "random-channel-age-eight-shift-blue-noise-cycle190-v6";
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

            // Seeded Fisher-Yates shuffle of exact per-region stratified ranks
            // (rank + 0.5) / N avoids any periodic lattice or stripe artifacts.
            // A regional blue-noise swap pass then reduces immediate local clumping
            // and balances opposing flow directions while keeping the layout organic.
            ulong random = seed;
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

                var shuffled = (int[])channels.Clone();
                for (int i = shuffled.Length - 1; i > 0; i--)
                {
                    int j = (int)(Next(ref random) % (ulong)(i + 1));
                    int swap = shuffled[i]; shuffled[i] = shuffled[j]; shuffled[j] = swap;
                }

                for (int rank = 0; rank < shuffled.Length; rank++)
                {
                    ages[shuffled[rank]] = (rank + 0.5) / shuffled.Length;
                }
            }

            // Build Chebyshev-distance <= 2 local assembly neighbor graph (all pairs in any 3x3 block)
            // and 3x3 local patch lists (Chebyshev-distance <= 1, including self) for low-frequency balance.
            var neighbors = new NeighborPenalty[channelCount][];
            var patches = new int[channelCount][];
            var scratch = new System.Collections.Generic.List<NeighborPenalty>(24);
            var patchScratch = new System.Collections.Generic.List<int>(9);
            for (int ch = 0; ch < channelCount; ch++)
            {
                scratch.Clear();
                patchScratch.Clear();
                var pos = layout.GetPosition((uint)ch);
                for (int dc = -2; dc <= 2; dc++)
                {
                    for (int dr = -2; dr <= 2; dr++)
                    {
                        if (!layout.TryGetChannelIndex(pos.Column + dc, pos.DisplayRow + dr, out uint nb)) continue;
                        if (Math.Abs(dc) <= 1 && Math.Abs(dr) <= 1) patchScratch.Add((int)nb);
                        if (dc == 0 && dr == 0) continue;
                        int d2 = dc * dc + dr * dr;
                        double target = d2 == 1 ? 0.22 : d2 == 2 ? 0.14 : 0.072;
                        double weight = d2 == 1 ? 20.0 : d2 == 2 ? 12.0 : 10.0;
                        scratch.Add(new NeighborPenalty((int)nb, target, weight));
                    }
                }
                neighbors[ch] = scratch.ToArray();
                patches[ch] = patchScratch.ToArray();
            }

            var patchSum = new double[channelCount];
            var patchInvCount = new double[channelCount];
            for (int ch = 0; ch < channelCount; ch++)
            {
                int[] p = patches[ch];
                double sum = 0.0;
                for (int k = 0; k < p.Length; k++) sum += ages[p[k]];
                patchSum[ch] = sum;
                patchInvCount[ch] = 1.0 / p.Length;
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

            const int MaxPolishPasses = 12;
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
                        int[] patchI = patches[ci];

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

                            // Incremental 3x3 local mean-age energy delta (channels in both patches cancel).
                            double diffA = aj - ai;
                            int[] patchJ = patches[cj];
                            for (int k = 0; k < patchI.Length; k++)
                            {
                                int c = patchI[k];
                                if (Contains(patchJ, c)) continue;
                                double inv = patchInvCount[c];
                                delta += PatchEnergy(patchSum[c] + diffA, inv) - PatchEnergy(patchSum[c], inv);
                            }
                            for (int k = 0; k < patchJ.Length; k++)
                            {
                                int c = patchJ[k];
                                if (Contains(patchI, c)) continue;
                                double inv = patchInvCount[c];
                                delta += PatchEnergy(patchSum[c] - diffA, inv) - PatchEnergy(patchSum[c], inv);
                            }

                            if (pi != pj)
                            {
                                double s0 = flowSum0[reg] + (pi == 0 ? diffA : -diffA);
                                double s1 = flowSum1[reg] + (pi == 0 ? -diffA : diffA);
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
                            double diffA = aj - ai;
                            ages[ci] = aj;
                            ages[bestJ] = ai;
                            for (int k = 0; k < patchI.Length; k++) patchSum[patchI[k]] += diffA;
                            int[] patchBestJ = patches[bestJ];
                            for (int k = 0; k < patchBestJ.Length; k++) patchSum[patchBestJ[k]] -= diffA;
                            if (pi != pj)
                            {
                                if (pi == 0) { flowSum0[reg] += diffA; flowSum1[reg] -= diffA; }
                                else { flowSum1[reg] += diffA; flowSum0[reg] -= diffA; }
                            }
                            improved = true;
                        }
                    }
                }
                if (!improved) break;
            }

            return ages;
        }

        private static bool Contains(int[] array, int value)
        {
            for (int i = 0; i < array.Length; i++)
                if (array[i] == value) return true;
            return false;
        }

        private static double PatchEnergy(double sum, double invCount)
        {
            double d = sum * invCount - 0.5;
            return 160.0 * d * d;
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
            if (diff <= 0.05) return 0.0;
            double gap = diff - 0.05;
            return 200.0 * gap * gap;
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
