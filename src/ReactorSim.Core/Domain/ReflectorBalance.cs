using System.Collections.Generic;

namespace ReactorSim.Core
{
    public sealed partial class SpatialCoefficientSet
    {
        internal CircularBoundary? Circular { get; }
        private readonly ReflectorFace[]? _reflectorFaces;

        private readonly struct ReflectorFace
        {
            internal readonly int Index;
            internal readonly double Area;
            internal readonly RadialReflector.Response Response;
            internal ReflectorFace(int index, double area, RadialReflector.Response response)
            {
                Index = index;
                Area = area;
                Response = response;
            }
        }

        // Unnormalized rates by final energy group. Select the end slabs explicitly to exclude radial faces.
        internal (double FastEscape, double ThermalEscape, double FastCapture, double ThermalCapture)
            ReflectorBalance(IReadOnlyList<double> fastFlux, IReadOnlyList<double> thermalFlux, bool axial = false)
        {
            if (!axial && Circular != null) return Circular.Balance(fastFlux, thermalFlux);
            if (axial && Circular?.Ends == null) return default;
            if (_reflectorFaces == null) return default;
            double ef = 0, et = 0, cf = 0, ct = 0;
            foreach (var face in _reflectorFaces)
            {
                double f = fastFlux[face.Index] * face.Area;
                double t = thermalFlux[face.Index] * face.Area;
                var e = face.Response.Escape;
                var c = face.Response.Capture;
                ef += e.FF * f + e.FT * t;
                et += e.TF * f + e.TT * t;
                cf += c.FF * f + c.FT * t;
                ct += c.TF * f + c.TT * t;
            }
            return (ef, et, cf, ct);
        }
    }
}
