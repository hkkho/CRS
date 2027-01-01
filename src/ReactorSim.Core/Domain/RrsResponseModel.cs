using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace ReactorSim.Core
{
    /// <summary>
    /// Project-authored local response model for the practice RRS. Each
    /// column is the predicted change in the residual vector
    /// <c>[target_fraction - measured_fraction, rho]</c> for one unit of fill
    /// movement in the corresponding logical zone. The first fourteen rows
    /// conserve normalized shape by construction; the final row is the
    /// explicit common-mode reactivity response. This is a gameplay
    /// surrogate, not a transient or a replacement for the authoritative
    /// full-core solve.
    /// </summary>
    public sealed class PracticeLiquidZoneRrsResponseModel
    {
        private readonly ReadOnlyCollection<double> _baselineZonalPowerFractions;
        private readonly ReadOnlyCollection<uint> _variableOrder;
        private readonly ReadOnlyCollection<IReadOnlyList<double>> _jacobian;
        private readonly ReadOnlyCollection<double> _residualWeights;
        private readonly ReadOnlyCollection<double> _commonModeReactivitySensitivities;

        private PracticeLiquidZoneRrsResponseModel(
            IEnumerable<double> baselineZonalPowerFractions,
            IEnumerable<uint> variableOrder,
            IEnumerable<IEnumerable<double>> jacobian,
            IEnumerable<double> residualWeights,
            IEnumerable<double> commonModeReactivitySensitivities,
            double effectiveAbsorptionPerMPerFillFraction,
            string provenance)
        {
            _baselineZonalPowerFractions = new ReadOnlyCollection<double>(
                baselineZonalPowerFractions.ToArray());
            _variableOrder = new ReadOnlyCollection<uint>(variableOrder.ToArray());
            _jacobian = new ReadOnlyCollection<IReadOnlyList<double>>(
                jacobian
                    .Select(row => (IReadOnlyList<double>)new ReadOnlyCollection<double>(row.ToArray()))
                    .ToArray());
            _residualWeights = new ReadOnlyCollection<double>(residualWeights.ToArray());
            _commonModeReactivitySensitivities = new ReadOnlyCollection<double>(
                commonModeReactivitySensitivities.ToArray());
            EffectiveAbsorptionPerMPerFillFraction = effectiveAbsorptionPerMPerFillFraction;
            Identity = PracticeLiquidZoneRrsIdentity.ResponseModelIdentity;
            Provenance = provenance;
            Regularization = PracticeLiquidZoneRrsIdentity.ResponseRegularization;
            ShapeSensitivityScale = PracticeLiquidZoneRrsIdentity.ResponseShapeSensitivityScale;
            CommonModeReactivitySensitivityScale =
                PracticeLiquidZoneRrsIdentity.ResponseCommonModeSensitivityScale;
            ModelDigest = ComputeModelDigest();
        }

        public string Identity { get; }

        internal PracticeLiquidZoneRrsResponseModel WithBaselineFractions(
            IEnumerable<double> fractions)
        {
            return new PracticeLiquidZoneRrsResponseModel(
                fractions, VariableOrder, Jacobian, ResidualWeights,
                CommonModeReactivitySensitivities, EffectiveAbsorptionPerMPerFillFraction, Provenance);
        }

        /// <summary>
        /// Correct the response along a measured fill movement (Broyden secant).
        /// This uses the authoritative diffusion result, including spatial
        /// coupling, instead of repeating an inaccurate estimated command.
        /// </summary>
        internal PracticeLiquidZoneRrsResponseModel WithMeasuredResponse(
            double[] fillMovement,
            double[] initialShapeErrors,
            double initialReactivity,
            double[] measuredShapeErrors,
            double measuredReactivity)
        {
            double normSquared = fillMovement.Sum(value => value * value);
            if (normSquared <= 1.0e-8)
            {
                return this;
            }

            var rows = new double[OutputCount][];
            double shapeScale = 1.0;
            for (int output = 0; output < OutputCount; output++)
            {
                rows[output] = Jacobian[output].ToArray();
                double observedChange = output < VariableCount
                    ? measuredShapeErrors[output] - initialShapeErrors[output]
                    : measuredReactivity - initialReactivity;
                double predictedChange = 0.0;
                for (int variable = 0; variable < VariableCount; variable++)
                {
                    predictedChange += rows[output][variable] * fillMovement[variable];
                }

                double correction = (observedChange - predictedChange) / normSquared;
                for (int variable = 0; variable < VariableCount; variable++)
                {
                    double baseline = rows[output][variable];
                    double maxDelta = Math.Max(Math.Abs(baseline) * 2.0, 0.05);
                    double delta = correction * fillMovement[variable];
                    if (output < VariableCount)
                    {
                        // One scale for the entire shape update preserves zero-sum columns.
                        if (Math.Abs(delta) > maxDelta)
                        {
                            shapeScale = Math.Min(shapeScale, maxDelta / Math.Abs(delta));
                        }
                        rows[output][variable] = delta;
                        continue;
                    }

                    delta = Math.Max(-maxDelta, Math.Min(maxDelta, delta));
                    double sensitivity = baseline + delta;
                    // Increasing water absorption cannot increase reactivity, and a noisy
                    // secant update must not blind the reactivity row by clamping it to zero.
                    if (sensitivity >= 0.0)
                    {
                        sensitivity = baseline < 0.0 ? baseline * 0.1 : 0.0;
                    }

                    rows[output][variable] = sensitivity;
                }
            }

            for (int output = 0; output < VariableCount; output++)
            {
                for (int variable = 0; variable < VariableCount; variable++)
                {
                    rows[output][variable] = Jacobian[output][variable] + shapeScale * rows[output][variable];
                }
            }

            return new PracticeLiquidZoneRrsResponseModel(
                BaselineZonalPowerFractions,
                VariableOrder,
                rows,
                ResidualWeights,
                rows[VariableCount],
                EffectiveAbsorptionPerMPerFillFraction,
                Provenance);
        }

        public string ResponseModelIdentity
        {
            get { return Identity; }
        }

        public string Provenance { get; }

        public int VariableCount
        {
            get { return _variableOrder.Count; }
        }

        public int ResponseVariableCount
        {
            get { return VariableCount; }
        }

        public int OutputCount
        {
            get { return _jacobian.Count; }
        }

        public int ResponseOutputCount
        {
            get { return OutputCount; }
        }

        public IReadOnlyList<uint> VariableOrder
        {
            get { return _variableOrder; }
        }

        public IReadOnlyList<uint> LogicalZoneOrder
        {
            get { return VariableOrder; }
        }

        public IReadOnlyList<double> BaselineZonalPowerFractions
        {
            get { return _baselineZonalPowerFractions; }
        }

        public IReadOnlyList<IReadOnlyList<double>> Jacobian
        {
            get { return _jacobian; }
        }

        public IReadOnlyList<IReadOnlyList<double>> ResponseJacobian
        {
            get { return Jacobian; }
        }

        public IReadOnlyList<double> ResidualWeights
        {
            get { return _residualWeights; }
        }

        public IReadOnlyList<double> OutputWeights
        {
            get { return ResidualWeights; }
        }

        public IReadOnlyList<double> CommonModeReactivitySensitivities
        {
            get { return _commonModeReactivitySensitivities; }
        }

        public double EffectiveAbsorptionPerMPerFillFraction { get; }

        /// <summary>
        /// Positive project-authored magnitude for a unit common-mode fill
        /// change over a normalized full-core shape. Individual Jacobian
        /// entries are negative because increasing fill adds absorption.
        /// </summary>
        public double CommonModeReactivitySensitivity
        {
            get
            {
                return EffectiveAbsorptionPerMPerFillFraction *
                       CommonModeReactivitySensitivityScale;
            }
        }

        public double ShapeSensitivityScale { get; }

        public double CommonModeReactivitySensitivityScale { get; }

        public double ShapeResidualWeight
        {
            get { return _residualWeights[0]; }
        }

        public double CommonModeReactivityWeight
        {
            get { return _residualWeights[_residualWeights.Count - 1]; }
        }

        public double Regularization { get; }

        public Digest32 ModelDigest { get; }

        public Digest32 ResponseModelDigest
        {
            get { return ModelDigest; }
        }

        public static ContractValidationResult<PracticeLiquidZoneRrsResponseModel> TryCreate(
            IReadOnlyList<double> baselineZonalPowerFractions) =>
            TryCreate(baselineZonalPowerFractions, null, null);

        internal static ContractValidationResult<PracticeLiquidZoneRrsResponseModel> TryCreate(
            IReadOnlyList<double> baselineZonalPowerFractions,
            FullCoreDiffusionDataPack? dataPack,
            PracticeLiquidZoneRrsMapping? mapping)
        {
            if (baselineZonalPowerFractions == null)
            {
                return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Baseline.Missing",
                    "baseline_zonal_power_fractions",
                    "A practice RRS response model requires measured baseline zone fractions.");
            }

            if (baselineZonalPowerFractions.Count !=
                PracticeLiquidZoneRrsIdentity.ResponseVariableCount)
            {
                return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Baseline.CountMismatch",
                    "baseline_zonal_power_fractions",
                    "A practice RRS response model requires exactly fourteen baseline zone fractions.");
            }

            double totalFraction = 0.0;
            for (int zone = 0; zone < baselineZonalPowerFractions.Count; zone++)
            {
                double fraction = baselineZonalPowerFractions[zone];
                if (!IsCanonicalNonnegative(fraction))
                {
                    return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Baseline.Invalid",
                        "baseline_zonal_power_fractions[" +
                        zone.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every response-model baseline fraction must be finite and nonnegative.");
                }

                totalFraction += fraction;
            }

            if (!IsCanonicalPositive(totalFraction))
            {
                return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Baseline.Empty",
                    "baseline_zonal_power_fractions",
                    "A practice RRS response model requires a strictly positive baseline shape.");
            }

            var normalizedFractions = new double[
                PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            for (int zone = 0; zone < normalizedFractions.Length; zone++)
            {
                normalizedFractions[zone] = baselineZonalPowerFractions[zone] / totalFraction;
            }

            // Use the nominal pack's full-core response where the reference calibration applies.
            // Custom sessions carry their own measured columns on the immutable mapping.
            var measured = mapping?.CustomResponse;
            bool calibrated = PracticeLiquidZoneReferenceResponse.AppliesTo(dataPack, mapping);
            double effectiveAbsorption =
                0.0017640042499876617 *
                PracticeLiquidZoneRrsIdentity.ResponseGroup1AbsorptionWeight +
                0.0007056016999950648 *
                PracticeLiquidZoneRrsIdentity.ResponseGroup2AbsorptionWeight;
            if (!IsCanonicalPositive(effectiveAbsorption))
            {
                return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Absorption.Invalid",
                    "effective_absorption_m_inverse",
                    "The project-authored response absorption sensitivity must be finite and positive.");
            }

            var variableOrder = new uint[
                PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            for (int variable = 0; variable < variableOrder.Length; variable++)
            {
                variableOrder[variable] = checked((uint)variable);
            }

            var jacobian = new double[PracticeLiquidZoneRrsIdentity.ResponseOutputCount][];
            for (int output = 0; output < jacobian.Length; output++)
            {
                jacobian[output] = new double[
                    PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            }

            var commonModeSensitivities = new double[
                PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            for (int variable = 0; variable < variableOrder.Length; variable++)
            {
                double zoneFraction = normalizedFractions[variable];
                double localPowerLeverage =
                    effectiveAbsorption *
                    PracticeLiquidZoneRrsIdentity.ResponseShapeSensitivityScale *
                    zoneFraction;
                for (int output = 0;
                     output < PracticeLiquidZoneRrsIdentity.ResponseVariableCount;
                     output++)
                {
                    double conservationAwareContrast = output == variable
                        ? 1.0 - normalizedFractions[output]
                        : -normalizedFractions[output];
                    jacobian[output][variable] = measured != null ? measured[output, variable] : calibrated
                        ? PracticeLiquidZoneReferenceResponse.GetSensitivity(output, variable)
                        : localPowerLeverage * conservationAwareContrast;
                }

                double commonModeSensitivity = measured != null ? measured[variableOrder.Length, variable] : calibrated
                    ? PracticeLiquidZoneReferenceResponse.GetSensitivity(variableOrder.Length, variable)
                    : -effectiveAbsorption *
                    PracticeLiquidZoneRrsIdentity.ResponseCommonModeSensitivityScale *
                    zoneFraction;
                jacobian[PracticeLiquidZoneRrsIdentity.ResponseVariableCount][variable] =
                    commonModeSensitivity;
                commonModeSensitivities[variable] = commonModeSensitivity;
            }

            var residualWeights = new double[PracticeLiquidZoneRrsIdentity.ResponseOutputCount];
            for (int output = 0;
                 output < PracticeLiquidZoneRrsIdentity.ResponseVariableCount;
                 output++)
            {
                residualWeights[output] =
                    PracticeLiquidZoneRrsIdentity.ResponseShapeResidualWeight;
            }

            residualWeights[PracticeLiquidZoneRrsIdentity.ResponseVariableCount] =
                PracticeLiquidZoneRrsIdentity.ResponseCommonModeResidualWeight;

            return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Valid(
                new PracticeLiquidZoneRrsResponseModel(
                    normalizedFractions,
                    variableOrder,
                    jacobian,
                    residualWeights,
                    commonModeSensitivities,
                    effectiveAbsorption,
                    measured?.Provenance ?? (calibrated ? PracticeLiquidZoneReferenceResponse.Provenance :
                        PracticeLiquidZoneRrsIdentity.Provenance)));
        }

        private Digest32 ComputeModelDigest()
        {
            return new Digest32(CanonicalStateEncoding.HashBody(
                "CANDU-PRACTICE-LIQUID-ZONE-RRS-RESPONSE-MODEL-V1",
                writer =>
                {
                    CanonicalStateEncoding.WriteString(writer, Identity);
                    CanonicalStateEncoding.WriteString(writer, Provenance);
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)VariableCount));
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)OutputCount));
                    for (int index = 0; index < _variableOrder.Count; index++)
                    {
                        CanonicalStateEncoding.WriteUInt32(writer, _variableOrder[index]);
                    }

                    WriteDoubles(writer, _baselineZonalPowerFractions);
                    WriteDoubles(writer, _residualWeights);
                    CanonicalStateEncoding.WriteDouble(
                        writer,
                        EffectiveAbsorptionPerMPerFillFraction);
                    CanonicalStateEncoding.WriteDouble(writer, ShapeSensitivityScale);
                    CanonicalStateEncoding.WriteDouble(
                        writer,
                        CommonModeReactivitySensitivityScale);
                    CanonicalStateEncoding.WriteDouble(writer, Regularization);
                    for (int row = 0; row < _jacobian.Count; row++)
                    {
                        WriteDoubles(writer, _jacobian[row]);
                    }
                }));
        }

        private static void WriteDoubles(
            System.IO.BinaryWriter writer,
            IReadOnlyList<double> values)
        {
            CanonicalStateEncoding.WriteUInt32(writer, checked((uint)values.Count));
            for (int index = 0; index < values.Count; index++)
            {
                CanonicalStateEncoding.WriteDouble(writer, values[index]);
            }
        }

        private static bool IsCanonicalPositive(double value)
        {
            return IsCanonicalFinite(value) && value > 0.0;
        }

        private static bool IsCanonicalNonnegative(double value)
        {
            return IsCanonicalFinite(value) && value >= 0.0;
        }

        private static bool IsCanonicalFraction(double value)
        {
            return IsCanonicalFinite(value) && value >= 0.0 && value <= 1.0;
        }

        private static bool IsCanonicalFinite(double value)
        {
            return ContractValidation.IsFinite(value) &&
                   (value != 0.0 || BitConverter.DoubleToInt64Bits(value) >= 0);
        }
    }

}
