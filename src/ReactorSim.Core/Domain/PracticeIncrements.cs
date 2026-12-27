using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ReactorSim.Core
{
    /// <summary>Fixed, additive macro cross sections on occupied lattice cells, in inverse metres.</summary>
    internal sealed class PracticeIncrements
    {
        internal readonly List<(NodeKey Node, double Fast, double Thermal, double Scatter, int Mask)> Entries =
            new List<(NodeKey, double, double, double, int)>();

        internal PracticeIncrements(CoreLayout layout, JObject layers)
        {
            foreach (var layer in layers.Properties())
            {
                var fields = (JObject)layer.Value;
                double Read(string name, double max)
                {
                    double v = fields.Value<double?>(name) ?? double.NaN;
                    if (!ContractValidation.IsFinite(v) || v < 0 || v > max || (v == 0 && BitConverter.DoubleToInt64Bits(v) < 0))
                        throw new ArgumentException("Invalid " + name + " in " + layer.Name + ".");
                    return v;
                }
                int Whole(string name, int min, int max)
                {
                    double v = Read(name, max);
                    if (v < min || v != Math.Truncate(v))
                        throw new ArgumentException("Expected a whole number for " + name + ".");
                    return (int)v;
                }

                int first = Whole("first", 1, 12), last = Whole("last", first, 12);
                double fast = Read("fast", 1), thermal = Read("thermal", 1), scatter = Read("scatter", 1);
                if (fast + thermal + scatter == 0) throw new ArgumentException("Enter a nonzero increment.");
                // Bit 0 spans adjacent columns, bit 1 spans adjacent rows.
                int placement = fields["placement"] == null ? 0 : Whole("placement", 1, 3);
                int width = 1 + (placement & 1), height = 1 + (placement >> 1);
                int share = width * height;
                int rows = 0;
                for (int y = 0; y < Candu6CoreTopologyFactory.GridHeight; y++)
                {
                    string row = "row" + y.ToString(CultureInfo.InvariantCulture);
                    if (fields[row] == null) continue;
                    int bits = Whole(row, 1, (1 << Candu6CoreTopologyFactory.GridWidth) - 1);
                    rows++;
                    for (int x = 0; x < Candu6CoreTopologyFactory.GridWidth; x++)
                    {
                        if ((bits & (1 << x)) == 0) continue;
                        for (int dy = 0; dy < height; dy++)
                        for (int dx = 0; dx < width; dx++)
                        {
                            if (x + dx >= Candu6CoreTopologyFactory.GridWidth || y + dy >= Candu6CoreTopologyFactory.GridHeight ||
                                !layout.TryGetChannelIndex(x + dx, y + dy, out uint channel))
                                throw new ArgumentException("All channels around a placement must be inside the outline.");
                            // Quadrants NW, NE, SW, SE. Only the halves facing the gap receive material.
                            int mask = (width == 1 ? 15 : dx == 0 ? 10 : 5) &
                                (height == 1 ? 15 : dy == 0 ? 12 : 3);
                            for (int z = first - 1; z < last; z++)
                                Entries.Add((new NodeKey(new ChannelId(channel), new BundlePosition((uint)z)),
                                    fast / share, thermal / share, scatter / share, mask));
                        }
                    }
                }
                if (rows == 0 || fields.Count != rows + (placement == 0 ? 5 : 6))
                    throw new ArgumentException("Select channels and supply only supported increment fields.");
            }
        }

        internal static JObject Collect(IReadOnlyDictionary<string, double> overrides)
        {
            var layers = new JObject();
            foreach (var pair in overrides.Where(e => e.Key.StartsWith("increments.", StringComparison.Ordinal))
                .OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                string[] parts = pair.Key.Split('.');
                if (parts.Length != 3 || !System.Text.RegularExpressions.Regex.IsMatch(parts[1], @"\A(device|structure)[1-4]\z"))
                    throw new ArgumentException("Use device1–4 or structure1–4 under increments.");
                if (layers[parts[1]] == null) layers[parts[1]] = new JObject();
                layers[parts[1]]![parts[2]] = pair.Value;
            }
            return layers;
        }
    }
}
