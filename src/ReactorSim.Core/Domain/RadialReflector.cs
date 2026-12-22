namespace ReactorSim.Core
{
    // Unit-area, nonmultiplying, face-normal finite volumes. Eliminate the reflector
    // unknowns once per pack, preserving both group currents at the fuel interface.
    internal sealed class RadialReflector
    {
        // DRAGON CFC-CELL REFLECTR (fresh moderator spectrum). D in m, macroscopic cross sections in /m.
#if IAEA69_REFLECTOR
        // Independent 32-point IAEA69 CFC-CELL run, tools/BundleLibrary/reflector.py --iaea69.
        internal const double D1 = 0.0132668614, D2 = 0.00890212178;
        internal const double A1 = 0.0003732403, A2 = 0.00358771249, S12 = 1.08768595, S21 = 0.00586163806;
#else
        internal const double D1 = 0.0131115723, D2 = 0.00878749132;
        internal const double A1 = 0.000504059926, A2 = 0.00367211724, S12 = 1.10745104, S21 = 0.00592440665;

#endif
        internal const int Layers = 256;

        internal readonly struct Matrix
        {
            internal readonly double FF, FT, TF, TT;
            internal Matrix(double ff, double ft, double tf, double tt)
            {
                FF = ff;
                FT = ft;
                TF = tf;
                TT = tt;
            }

            public static Matrix operator +(Matrix a, Matrix b) =>
                new Matrix(a.FF + b.FF, a.FT + b.FT, a.TF + b.TF, a.TT + b.TT);

            public static Matrix operator *(Matrix a, Matrix b) =>
                new Matrix(a.FF * b.FF + a.FT * b.TF, a.FF * b.FT + a.FT * b.TT,
                    a.TF * b.FF + a.TT * b.TF, a.TF * b.FT + a.TT * b.TT);

            internal Matrix Inverse()
            {
                double det = FF * TT - FT * TF;
                return new Matrix(TT / det, -FT / det, -TF / det, FF / det);
            }
        }

        internal readonly struct Response
        {
            internal readonly Matrix Current, Escape, Capture;
            internal Response(Matrix current, Matrix escape, Matrix capture)
            {
                Current = current;
                Escape = escape;
                Capture = capture;
            }

            // Incident flux = local flux + resistance * net current.
            internal Response Through(double fastResistance, double thermalResistance)
            {
                var resistance = new Matrix(fastResistance, 0, 0, thermalResistance);
                var transfer = (new Matrix(1, 0, 0, 1) + resistance * Current).Inverse();
                return new Response(Current * transfer, Escape * transfer, Capture * transfer);
            }
        }

        private readonly Response _surface;
        internal RadialReflector(double thickness, int cells = Layers)
        {
            double h = thickness / cells;
            var capture = new Matrix(h * A1, 0, 0, h * A2);
            var removal = capture + new Matrix(h * S12, -h * S21, -h * S12, h * S21);
            // Marshak vacuum at the outer face. Traverse each volume toward fuel.
            var vacuum = new Matrix(0.5, 0, 0, 0.5);
            var tail = new Response(vacuum, vacuum, default);
            for (int i = 0; i < cells; i++)
            {
                var center = tail.Through(h / (2 * D1), h / (2 * D2));
                tail = new Response(center.Current + removal, center.Escape, center.Capture + capture)
                    .Through(h / (2 * D1), h / (2 * D2));
            }
            _surface = tail;
        }

        internal Response Bind(double pitch, double fastD, double thermalD) =>
            _surface.Through(pitch / (2 * fastD), pitch / (2 * thermalD));
    }
}
