using System;

namespace ReactorSim.Core
{
    // Independent face-normal D2O-equivalent slabs at the two physical channel ends.
    // No shield materials are inferred from the geometric thickness of the end shield.
    internal sealed class AxialEndReflector
    {
        private readonly RadialReflector _endA;
        private readonly RadialReflector _endB;

        internal AxialEndReflector(double endAMetres, double endBMetres)
        {
            if (!ContractValidation.IsFinite(endAMetres) || endAMetres < 0 || endAMetres > 1)
                throw new ArgumentOutOfRangeException(nameof(endAMetres));
            if (!ContractValidation.IsFinite(endBMetres) || endBMetres < 0 || endBMetres > 1)
                throw new ArgumentOutOfRangeException(nameof(endBMetres));
            _endA = new RadialReflector(endAMetres);
            _endB = endAMetres == endBMetres ? _endA : new RadialReflector(endBMetres);
        }

        internal RadialReflector.Response Bind(TopologyFace face, double length, double fastD, double thermalD)
        {
            if (face != TopologyFace.EndA && face != TopologyFace.EndB)
                throw new ArgumentOutOfRangeException(nameof(face));
            // The axial interface uses half a bundle length on the fuel side.
            return (face == TopologyFace.EndA ? _endA : _endB).Bind(length, fastD, thermalD);
        }
    }
}
