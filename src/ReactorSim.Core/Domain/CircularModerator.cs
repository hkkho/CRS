using System;
using System.Collections.Generic;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>
    /// Shared transverse moderator outside the 380 fuel squares. Each column maps
    /// unit edge-channel flux to net outward currents per metre of axial length.
    /// Indices are channel order within fast and then thermal blocks.
    /// </summary>
    internal sealed class CircularModerator
    {
        internal int[] Channels { get; }
        internal double[,] Response { get; }
        internal double[] EscapeFast { get; }
        internal double[] EscapeThermal { get; }
        internal double[] CaptureFast { get; }
        internal double[] CaptureThermal { get; }
        internal double Area { get; }
        internal double Perimeter { get; }
        private const double Pitch = PracticeAdjusters.LatticePitchM;
        private const double D1 = RadialReflector.D1, D2 = RadialReflector.D2;
        private const double A1 = RadialReflector.A1, A2 = RadialReflector.A2;
        private const double Down = RadialReflector.S12, Up = RadialReflector.S21;

        internal CircularModerator(double radius, int subdivisions = 2)
            : this(radius, subdivisions, BundleLibrary.FreshReferenceFuel) { }

        private CircularModerator(double radius, int subdivisions, BundleLibrary.Cell fuel)
            : this(radius, subdivisions, fuel.D1, fuel.D2) { }

        internal CircularModerator(double radius, int subdivisions, double fuelD1, double fuelD2)
        {
            if (!(radius > 0 && radius <= 6)) throw new ArgumentOutOfRangeException(nameof(radius));
            if (subdivisions < 1 || subdivisions > 8) throw new ArgumentOutOfRangeException(nameof(subdivisions));
            if (!ContractValidation.IsFinite(fuelD1) || fuelD1 <= 0) throw new ArgumentOutOfRangeException(nameof(fuelD1));
            if (!ContractValidation.IsFinite(fuelD2) || fuelD2 <= 0) throw new ArgumentOutOfRangeException(nameof(fuelD2));
            double h = Pitch / subdivisions;
            int mid = (int)Math.Ceiling(radius / h) + 1;
            int width = 2 * mid;
            // Positive labels identify moderator volumes, negative labels identify fuel.
            var labels = new int[width, width];
            for (uint c = 0; c < Candu6CoreTopologyFactory.ChannelCount; c++)
            {
                var point = Candu6CoreTopologyFactory.GetPosition(c);
                int x = (point.Column - 11) * subdivisions;
                int y = (point.DisplayRow - 11) * subdivisions;
                double farX = Math.Max(Math.Abs(x), Math.Abs(x + subdivisions)) * h;
                double farY = Math.Max(Math.Abs(y), Math.Abs(y + subdivisions)) * h;
                if (farX * farX + farY * farY >= radius * radius)
                    throw new ArgumentOutOfRangeException(nameof(radius), "The moderator must enclose every fuel cell.");
                for (int i = 0; i < subdivisions; i++)
                    for (int j = 0; j < subdivisions; j++)
                        labels[x + i + mid, y + j + mid] = -(int)c - 1;
            }

            var cells = new List<Cell>();
            for (int y = 1; y < width - 1; y++)
                for (int x = 1; x < width - 1; x++)
                {
                    if (labels[x, y] != 0) continue;
                    var cell = new Cell(x - mid, y - mid, h, radius);
                    if (cell.Area <= 0) continue;
                    Area += cell.Area;
                    Perimeter += cell.Arc;
                    cells.Add(cell);
                    labels[x, y] = cells.Count;
                }

            // Scale thermal flux by sqrt(Up/Down). This symmetrizes the two
            // transfer terms, allowing a single band Cholesky factorization.
            double thermalScale = Math.Sqrt(Up / Down);
            var matrix = new Band(2 * cells.Count, 2 * width);
            var links = new List<(int Channel, int Cell, double Fast, double Thermal)>();
            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                matrix.Add(2 * i, 2 * i, (A1 + Down) * cell.Area + cell.FastEscape);
                matrix.Add(2 * i + 1, 2 * i + 1, (A2 + Up) * cell.Area + cell.ThermalEscape);
                matrix.Add(2 * i + 1, 2 * i, -Math.Sqrt(Down * Up) * cell.Area);
                Face(-1, 0, cell.Left);
                Face(1, 0, cell.Right);
                Face(0, -1, cell.Bottom);
                Face(0, 1, cell.Top);

                void Face(int dx, int dy, double length)
                {
                    if (length <= 0) return;
                    int label = labels[cell.X + mid + dx, cell.Y + mid + dy];
                    if (label == 0) return;
                    if (label < 0)
                    {
                        // Nominal fuel diffusion coefficients and a half pitch of fuel
                        // keep the response linear and independent of exposure.
                        double fast = length / (Pitch / (2 * fuelD1) + h / (2 * D1));
                        double thermal = length / (Pitch / (2 * fuelD2) + h / (2 * D2));
                        links.Add((-label - 1, i, fast, thermal));
                        matrix.Add(2 * i, 2 * i, fast);
                        matrix.Add(2 * i + 1, 2 * i + 1, thermal);
                        return;
                    }
                    int j = label - 1;
                    if (j >= i) return;
                    double distance = dx * (cells[j].Cx - cell.Cx) + dy * (cells[j].Cy - cell.Cy);
                    matrix.Connect(2 * i, 2 * j, D1 * length / distance);
                    matrix.Connect(2 * i + 1, 2 * j + 1, D2 * length / distance);
                }
            }
            matrix.Factor();
            Channels = links.Select(link => link.Channel).Distinct().OrderBy(c => c).ToArray();
            int n = Channels.Length;
            var positions = new int[Candu6CoreTopologyFactory.ChannelCount];
            for (int i = 0; i < n; i++) positions[Channels[i]] = i;
            Response = new double[2 * n, 2 * n];
            EscapeFast = new double[2 * n];
            EscapeThermal = new double[2 * n];
            CaptureFast = new double[2 * n];
            CaptureThermal = new double[2 * n];
            var flux = new double[2 * cells.Count];
            for (int input = 0; input < 2 * n; input++)
            {
                Array.Clear(flux, 0, flux.Length);
                foreach (var link in links)
                {
                    if (positions[link.Channel] != input % n) continue;
                    if (input < n) flux[2 * link.Cell] += link.Fast;
                    else flux[2 * link.Cell + 1] += link.Thermal * thermalScale;
                    Response[input, input] += input < n ? link.Fast : link.Thermal;
                }
                matrix.Solve(flux);
                for (int i = 0; i < cells.Count; i++)
                {
                    double f = flux[2 * i];
                    double t = flux[2 * i + 1] /= thermalScale;
                    EscapeFast[input] += f * cells[i].FastEscape;
                    EscapeThermal[input] += t * cells[i].ThermalEscape;
                    CaptureFast[input] += f * cells[i].Area * A1;
                    CaptureThermal[input] += t * cells[i].Area * A2;
                }
                foreach (var link in links)
                {
                    int output = positions[link.Channel];
                    Response[output, input] -= link.Fast * flux[2 * link.Cell];
                    Response[n + output, input] -= link.Thermal * flux[2 * link.Cell + 1];
                }
            }
        }

        // Reflect each square into the first quadrant. Integrate area and first
        // moments from the clipped straight sides and the exact circular arc.
        private sealed class Cell
        {
            internal readonly int X, Y;
            internal readonly double Left, Right, Bottom, Top, Area, Arc, Cx, Cy, FastEscape, ThermalEscape;

            internal Cell(int x, int y, double h, double r)
            {
                X = x;
                Y = y;
                double a = (x < 0 ? -x - 1 : x) * h, b = a + h;
                double c = (y < 0 ? -y - 1 : y) * h, d = c + h;
                if (a * a + c * c >= r * r) return;
                double Limit(double coordinate) => Math.Sqrt(Math.Max(0, r * r - coordinate * coordinate));
                double left = Math.Min(h, Limit(a) - c);
                double right = Math.Max(0, Math.Min(h, Limit(b) - c));
                double bottom = Math.Min(h, Limit(c) - a);
                double top = Math.Max(0, Math.Min(h, Limit(d) - a));
                Left = x < 0 ? right : left;
                Right = x < 0 ? left : right;
                Bottom = y < 0 ? top : bottom;
                Top = y < 0 ? bottom : top;
                if (b * b + d * d <= r * r)
                {
                    Area = h * h;
                    Cx = (x + 0.5) * h;
                    Cy = (y + 0.5) * h;
                    return;
                }
                double lo = Math.Max(Math.Asin(c / r), Math.Acos(Math.Min(1, b / r)));
                double hi = Math.Min(Math.Acos(a / r), Math.Asin(Math.Min(1, d / r)));
                Arc = r * (hi - lo);
                Area = 0.5 * (b * right - a * left + d * top - c * bottom + r * Arc);
                double Primitive(double u) => r * r * r * (u - u * u * u / 3);
                Cx = (b * b * right - a * a * left + Primitive(Math.Sin(hi)) - Primitive(Math.Sin(lo)))
                    / (2 * Area) * (x < 0 ? -1 : 1);
                Cy = (d * d * top - c * c * bottom + Primitive(Math.Cos(lo)) - Primitive(Math.Cos(hi)))
                    / (2 * Area) * (y < 0 ? -1 : 1);
                double distance = Math.Max(0, r - Math.Sqrt(Cx * Cx + Cy * Cy));
                FastEscape = Arc / (2 + distance / D1);
                ThermalEscape = Arc / (2 + distance / D2);
            }
        }

        private sealed class Band
        {
            private readonly double[][] _rows;
            private readonly int _width;

            internal Band(int size, int width)
            {
                _width = width;
                _rows = new double[size][];
                for (int i = 0; i < size; i++) _rows[i] = new double[width + 1];
            }

            internal void Add(int i, int j, double value) => _rows[i][i - j] += value;

            internal void Connect(int i, int j, double value)
            {
                Add(i, i, value);
                Add(j, j, value);
                Add(i, j, -value);
            }

            internal void Factor()
            {
                for (int i = 0; i < _rows.Length; i++)
                {
                    var row = _rows[i];
                    int last = Math.Min(i, _width);
                    for (int k = last; k >= 0; k--)
                    {
                        var previous = _rows[i - k];
                        double sum = row[k];
                        for (int j = k + 1; j <= last; j++) sum -= row[j] * previous[j - k];
                        if (k == 0 && !(sum > 0)) throw new InvalidOperationException("Invalid moderator matrix.");
                        row[k] = k == 0 ? 1 / Math.Sqrt(sum) : sum * previous[0];
                    }
                }
            }

            internal void Solve(double[] x)
            {
                for (int i = 0; i < x.Length; i++)
                {
                    var row = _rows[i];
                    double sum = x[i];
                    for (int k = Math.Min(i, _width); k > 0; k--) sum -= row[k] * x[i - k];
                    x[i] = sum * row[0];
                }
                for (int i = x.Length - 1; i >= 0; i--)
                {
                    var row = _rows[i];
                    double value = x[i] *= row[0];
                    for (int k = Math.Min(i, _width); k > 0; k--) x[i - k] -= row[k] * value;
                }
            }
        }
    }
}
