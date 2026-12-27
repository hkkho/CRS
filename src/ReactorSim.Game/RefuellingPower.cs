using System;
using System.Collections.Generic;
using System.Linq;
using ReactorSim.Core;

namespace ReactorSim.Game
{
    /// <summary>Power in watts in canonical channel order before and after a fuel move and at the step endpoint.</summary>
    public sealed class RefuellingPower
    {
        internal RefuellingPower(EquilibriumCoreProjection before, double beforeAmplitude,
            EquilibriumCoreProjection after, double afterAmplitude,
            IReadOnlyList<GameChannelPresentationSnapshot> end)
        {
            (BeforeWatts, BeforePeakBundleWatts) = Observe(before, beforeAmplitude);
            (AfterWatts, AfterPeakBundleWatts) = Observe(after, afterAmplitude);
            EndWatts = Array.AsReadOnly(end.Select(channel => channel.PowerWatts).ToArray());
            EndPeakBundleWatts = Array.AsReadOnly(end.Select(channel => channel.Bundles.Max(bundle => bundle.PowerWatts)).ToArray());
        }

        public IReadOnlyList<double> BeforeWatts { get; }
        public IReadOnlyList<double> AfterWatts { get; }
        public IReadOnlyList<double> EndWatts { get; }
        public IReadOnlyList<double> BeforePeakBundleWatts { get; }
        public IReadOnlyList<double> AfterPeakBundleWatts { get; }
        public IReadOnlyList<double> EndPeakBundleWatts { get; }

        private static (IReadOnlyList<double> ChannelWatts, IReadOnlyList<double> PeakBundleWatts) Observe(
            EquilibriumCoreProjection projection, double amplitude)
        {
            var peakBundleWatts = new double[(int)projection.DataPack.Layout.ChannelCount];
            double[] channelWatts = GamePresentationProjector.ReadChannelPowerWatts(projection, amplitude, peakBundleWatts);
            return (Array.AsReadOnly(channelWatts), Array.AsReadOnly(peakBundleWatts));
        }
    }
}
