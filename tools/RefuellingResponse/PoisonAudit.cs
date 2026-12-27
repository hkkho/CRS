using ReactorSim.Core;

internal static class PoisonAudit
{
    internal static int[] CheckMove(Frame before, Frame after, uint channel)
    {
        var old = before.Inventory.EnumerateBundles().Select((b, n) => (b.BundleId, n)).ToDictionary(b => b.BundleId, b => b.n);
        List<int> fresh = [];
        int moved = 0, n = 0;
        foreach (var bundle in after.Inventory.EnumerateBundles())
        {
            if (old.TryGetValue(bundle.BundleId, out int index))
            {
                if (index != n) moved++;
                if (before.Poison.Iodine[index] != after.Poison.Iodine[n] || before.Poison.Xenon[index] != after.Poison.Xenon[n])
                    throw new InvalidOperationException($"Lost poison history at {n}");
            }
            else
            {
                if (n / 12 != channel || after.Poison.Iodine[n] != 0 || after.Poison.Xenon[n] != 0 ||
                    after.Poison.IncludedReferenceXenon[n] != 0)
                    throw new InvalidOperationException($"Unexpected fresh bundle at {n}");
                fresh.Add(n);
            }
            n++;
        }
        if (n != 4560 || fresh.Count != 8 || moved != 4) throw new InvalidOperationException("Bad inventory mapping.");
        return fresh.ToArray();
    }

    internal static double CheckStep(Frame from, Frame to)
    {
        if (!from.Inventory.EnumerateBundles().Select(b => b.BundleId).SequenceEqual(to.Inventory.EnumerateBundles().Select(b => b.BundleId)) ||
            !to.State.Xenon.HasCoupling || !to.Poison.Xenon.SequenceEqual(to.State.Xenon.NodeXe135NumberDensityM3) ||
            !to.Poison.Iodine.SequenceEqual(to.State.Xenon.NodeI135NumberDensityM3))
            throw new InvalidOperationException("Demo inventory or isotope presentation mismatch.");
        return Verify(from.Poison, to.Poison, from.Projection, from.State.Physics.PowerAmplitude, 43200);
    }

    internal static object PowerChange()
    {
        var frame = new Frame(Experiment.Start(1001, true));
        var state = frame.Poison;
        var steps = new List<object>();
        foreach (double fraction in new[] { 0.8, 1.0 })
        {
            var next = state.Advance(frame.Projection, fraction, 6 * 3600);
            steps.Add(new
            {
                fraction,
                meanIChangePct = Experiment.Change(next.Iodine.Average(), state.Iodine.Average()),
                meanXeChangePct = Experiment.Change(next.Xenon.Average(), state.Xenon.Average()),
                maxRelativeError = Verify(state, next, frame.Projection, fraction, 6 * 3600)
            });
            state = next;
        }
        return steps;
    }

    // Independent RK4 check against the default v12 pack. Use its declared kinetics,
    // not the fallback defaults or the closed form used by the live simulation.
    private static double Verify(PracticeXenonState before, PracticeXenonState after, EquilibriumCoreProjection projection,
        double fraction, int seconds)
    {
        double a = Math.Log(2) / (6.57 * 3600), decay = Math.Log(2) / (9.14 * 3600);
        const int dt = 60;
        double maxError = 0;
        for (int n = 0; n < before.Xenon.Count; n++)
        {
            var row = projection.SpatialSolve.Coefficients.Nodes[n];
            double rate = fraction * (row.FissionGroup1PerM * projection.ShapeGroup1[n] + row.FissionGroup2PerM * projection.ShapeGroup2[n]);
            double b = decay + 9.4e-23 * fraction * projection.ShapeGroup2[n];
            double i = before.Iodine[n], x = before.Xenon[n];
            (double I, double X) Delta(double iodine, double xenon) =>
                (dt * (0.064 * rate - a * iodine), dt * (0.006 * rate + a * iodine - b * xenon));
            for (int t = 0; t < seconds; t += dt)
            {
                var p = Delta(i, x);
                var q = Delta(i + p.I / 2, x + p.X / 2);
                var r = Delta(i + q.I / 2, x + q.X / 2);
                var s = Delta(i + r.I, x + r.X);
                i += (p.I + 2 * q.I + 2 * r.I + s.I) / 6;
                x += (p.X + 2 * q.X + 2 * r.X + s.X) / 6;
            }
            maxError = Math.Max(maxError, Math.Max(Math.Abs(after.Iodine[n] / i - 1), Math.Abs(after.Xenon[n] / x - 1)));
        }
        if (!double.IsFinite(maxError) || maxError > 1e-7) throw new InvalidOperationException($"Isotope mismatch: {maxError}");
        return maxError;
    }
}
