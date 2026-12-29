using System;
using System.Collections.Generic;
using System.Linq;

namespace ReactorSim.Core
{
    // Offline forward solves only. The radial response is per unit axial length.
    // Physical flux arrays are channel-major with twelve contiguous axial slots.
    internal sealed class CircularBoundary
    {
        internal readonly CircularModerator Moderator;
        internal readonly AxialEndReflector? Ends;
        private readonly int[] _indices;
        private readonly double[][] _returns;
        private readonly double[] _returnRatePerUnitFlux;
        private readonly int[] _edgeIndex = Enumerable.Repeat(-1, 380).ToArray();
        private readonly int[] _faces = new int[380];
        private const int Slots = 12;

        internal CircularBoundary(CircularModerator moderator, AxialEndReflector? ends)
        {
            Moderator = moderator;
            Ends = ends;
            int n = moderator.Channels.Length;
            _indices = new int[2 * n];
            _returns = new double[2 * n][];
            _returnRatePerUnitFlux = new double[2 * n];
            double area = PracticeAdjusters.LatticePitchM * PracticeAdjusters.LatticePitchM;
            var occupied = new HashSet<(int, int)>();
            for (uint c = 0; c < 380; c++)
            {
                var p = Candu6CoreTopologyFactory.GetPosition(c);
                occupied.Add((p.Column, p.DisplayRow));
            }
            for (int i = 0; i < 2 * n; i++)
            {
                int channel = moderator.Channels[i % n];
                _indices[i] = channel * Slots;
                _edgeIndex[channel] = i % n;
                var p = Candu6CoreTopologyFactory.GetPosition((uint)channel);
                int x = p.Column, y = p.DisplayRow;
                _faces[channel] = new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) }.Count(q => !occupied.Contains(q));
                if (_faces[channel] == 0) throw new ArgumentException("Expected an exposed fuel channel.");
                var row = _returns[i] = new double[2 * n];
                for (int j = 0; j < row.Length; j++)
                {
                    if (i == j) continue;
                    double response = -moderator.Response[i, j];
                    row[j] = response / area;
                    _returnRatePerUnitFlux[j] += response * PracticeAdjusters.BundleLengthM;
                }
            }
        }

        // Only the diagonal is local. Equal splitting across exposed faces is
        // bookkeeping for the existing stencil, never a face-resolved tally.
        internal (double Fast, double Thermal) Diagonal(int nodeIndex)
        {
            int c = nodeIndex / Slots;
            int i = _edgeIndex[c], j = i + Moderator.Channels.Length;
            double scale = PracticeAdjusters.BundleLengthM / _faces[c];
            return (scale * Moderator.Response[i, i], scale * Moderator.Response[j, j]);
        }

        internal double[] Scratch() => new double[_indices.Length * Slots];

        internal double TotalReturnRate(IReadOnlyList<double> fast, IReadOnlyList<double> thermal)
        {
            double rate = 0;
            for (int i = 0; i < _indices.Length; i++)
            {
                var flux = i < Moderator.Channels.Length ? fast : thermal;
                double sum = 0;
                for (int k = 0; k < Slots; k++) sum += flux[_indices[i] + k];
                rate += _returnRatePerUnitFlux[i] * sum;
            }
            return rate;
        }

        // Off-diagonal currents become positive sources. The iteration lags
        // them, while the residual always evaluates both groups at one state.
        internal void AddReturns(bool thermal, IReadOnlyList<double> f, IReadOnlyList<double> t,
            double[] destination, double[] scratch, double sign)
        {
            int n = Moderator.Channels.Length;
            for (int j = 0; j < 2 * n; j++)
            {
                var flux = j < n ? f : t;
                int first = _indices[j];
                for (int k = 0; k < Slots; k++) scratch[j * Slots + k] = flux[first + k];
            }
            int start = thermal ? n : 0;
            for (int i = start; i < start + n; i++)
            {
                int offset = _indices[i];
                var row = _returns[i];
                for (int k = 0; k < Slots; k += 4)
                {
                    double a = 0, b = 0, c = 0, d = 0;
                    for (int j = 0, p = k; j < row.Length; j++, p += Slots)
                    {
                        double r = row[j];
                        a += r * scratch[p];
                        b += r * scratch[p + 1];
                        c += r * scratch[p + 2];
                        d += r * scratch[p + 3];
                    }
                    destination[offset + k] += sign * a;
                    destination[offset + k + 1] += sign * b;
                    destination[offset + k + 2] += sign * c;
                    destination[offset + k + 3] += sign * d;
                }
            }
        }

        internal (double FastEscape, double ThermalEscape, double FastCapture, double ThermalCapture)
            Balance(IReadOnlyList<double> f, IReadOnlyList<double> t)
        {
            double ef = 0, et = 0, cf = 0, ct = 0;
            for (int i = 0; i < _indices.Length; i++)
            {
                var flux = i < Moderator.Channels.Length ? f : t;
                double sum = 0;
                for (int k = 0; k < Slots; k++) sum += flux[_indices[i] + k];
                sum *= PracticeAdjusters.BundleLengthM;
                ef += sum * Moderator.EscapeFast[i];
                et += sum * Moderator.EscapeThermal[i];
                cf += sum * Moderator.CaptureFast[i];
                ct += sum * Moderator.CaptureThermal[i];
            }
            return (ef, et, cf, ct);
        }
    }
}
