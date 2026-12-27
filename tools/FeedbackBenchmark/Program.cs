using System.Text.Json;
using ReactorSim.Core;
using ReactorSim.Game;

string mode = args[0];
uint seed = uint.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
bool three = mode.Contains("3h", StringComparison.Ordinal);
var options = new Dictionary<string, double>();
if (!mode.Contains("coarse", StringComparison.Ordinal)) options["practice.refine_devices"] = 1;
if (mode.Contains("loose", StringComparison.Ordinal)) options["solver.relative_residual_tolerance"] = 1e-6;
var pack = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(options).Value;
Experiment.ForceFallback = mode == "fallback-3h";
bool stock = Experiment.ForceFallback || mode.StartsWith("stock", StringComparison.Ordinal);
var game = stock ? PracticeGameSessionFactory.CreateSingleOrderPlaytest(seed, threeHour: true)
    : PracticeGameSessionFactory.CreateBrowserPlaytest(seed, ShiftProgress.PracticeId,
    dailyTurns: false, demo: true, customPack: pack);
uint[][] orders = [[], [], [210], [45, 324], [], [105]];
if (stock)
{
    orders = Enumerable.Range(0, 24).Select(t => t switch
    {
        8 => new uint[] { 210 }, 12 => [45], 13 => [324], 20 => [105], _ => []
    }).ToArray();
}
void Record()
{
    var r = game.CurrentLiquidZoneRrs;
    var p = game.CurrentSpatialCandidate;
    var x = game.CurrentXenonState;
    var zone = Enumerable.Range(0, 14).Select(_ => new List<int>()).ToArray();
    for (int i = 0; i < x.Xenon.Count; i++)
        zone[r.Mapping.GetLogicalZoneId(new NodeKey(new ChannelId((uint)(i / 12)), new BundlePosition((uint)(i % 12))))].Add(i);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        mode, seed, hours = x.SimulationTimeSeconds / 3600, r.DecisionCode, r.ControllerConverged,
        r.ZoneFills, r.ZonalShapeErrors, r.AppliedFillCommand, r.CompensatedNetReactivity,
        r.ControlledBaselineWeightedResidual, r.CombinedWeightedResidual,
        k = p.SpatialSolve.EffectiveK, residual = p.SpatialSolve.ResidualRelativeInfinity,
        power = p.ChannelPowerWatts, peakBundle = p.NodePowerWatts.Max(),
        xe = zone.Select(z => z.Average(i => x.Xenon[i])),
        iodine = zone.Select(z => z.Average(i => x.Iodine[i])),
        mixed = p.SpatialSolve.StaticAbsorptionOverlay?.SourceIdentity,
        ended = game.Snapshot.IsGameOver, reason = game.Snapshot.GameOverReason
    }));
}
void Step(uint[] plan)
{
    var step = game.CommitDay(game.Snapshot.CompletedDays, plan);
    if (!step.Accepted) throw new InvalidOperationException(step.DiagnosticMessage);
    Record();
}
Record();
foreach (var order in orders) Step(order);
Experiment.HoldZones = mode.Contains("fixed-zones", StringComparison.Ordinal) || mode == "both";
if (mode.Contains("fixed-xe", StringComparison.Ordinal) || mode == "both")
    Experiment.FixedXe = game.CurrentXenonState.Overlay;
Experiment.SkipBalanced = mode == "skip-balanced";
if (mode.Contains("penalty", StringComparison.Ordinal)) Experiment.Penalty = 10;
if (three && !stock) game.UseSingleOrder(true);
for (int i = 0; !game.Snapshot.IsGameOver && i < (three ? 56 : 14); i++) Step([]);
