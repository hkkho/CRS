using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ReactorSim.Core;

namespace ReactorSim.Game
{
    public sealed class GameLiquidZoneTubePresentationSnapshot
    {
        private GameLiquidZoneTubePresentationSnapshot(PracticeLiquidZoneTube tube, PracticeLiquidZoneRrsMapping mapping)
        {
            ZoneId = tube.ZoneId;
            GridColumn = 10.5 + tube.HorizontalCentreM / PracticeAdjusters.LatticePitchM;
            GridRowStart = 10.5 - tube.VerticalMaximumM / PracticeAdjusters.LatticePitchM;
            GridRowEnd = 10.5 - tube.VerticalMinimumM / PracticeAdjusters.LatticePitchM;
            AxialPosition = tube.AxialCentreM / PracticeAdjusters.BundleLengthM - .5;
            var cells = mapping.Nodes.Where(n => n.WaterColumn != null && n.AbsorberZoneId == ZoneId).ToArray();
            AffectedChannels = Array.AsReadOnly(cells.Select(n => n.Node.ChannelId.Value).Distinct().OrderBy(c => c).ToArray());
            BundlePositions = Array.AsReadOnly(cells.Select(n => n.Node.Position.Value).Distinct().OrderBy(p => p).ToArray());
        }
        public uint ZoneId { get; }
        public double GridColumn { get; }
        public double GridRowStart { get; }
        public double GridRowEnd { get; }
        public double AxialPosition { get; }
        public IReadOnlyList<uint> AffectedChannels { get; }
        public IReadOnlyList<uint> BundlePositions { get; }
        private static readonly ConditionalWeakTable<PracticeLiquidZoneRrsMapping, Layout> Layouts =
            new ConditionalWeakTable<PracticeLiquidZoneRrsMapping, Layout>();
        internal static IReadOnlyList<GameLiquidZoneTubePresentationSnapshot> For(PracticeLiquidZoneRrsMapping mapping) =>
            Layouts.GetValue(mapping, m => new Layout(m)).Tubes;
        private sealed class Layout
        {
            internal Layout(PracticeLiquidZoneRrsMapping mapping)
            {
                Tubes = Array.AsReadOnly(PracticeLiquidZoneTubes.Compartments
                    .Select(t => new GameLiquidZoneTubePresentationSnapshot(t, mapping))
                    .Where(t => t.AffectedChannels.Count > 0).ToArray());
            }
            internal IReadOnlyList<GameLiquidZoneTubePresentationSnapshot> Tubes { get; }
        }
    }
}
