using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace ReactorSim.Core
{
    public sealed partial class PracticeLiquidZoneRrs
    {
        internal static ContractValidationResult<double[]> TrySolveBoundedFillCommand(
            PracticeLiquidZoneRrsResponseModel responseModel,
            double[] shapeErrors,
            double reactivity,
            double[] currentFills,
            double[] eventOriginFills,
            double maxFillMovement, bool transport)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("rrs-command");
#endif
            if (responseModel == null)
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Missing",
                    "response_model",
                    "A bounded RRS command requires an explicit response model.");
            }

            int variableCount = responseModel.VariableCount;
            if (variableCount != PracticeLiquidZoneRrsIdentity.ResponseVariableCount ||
                responseModel.OutputCount != PracticeLiquidZoneRrsIdentity.ResponseOutputCount)
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.DimensionMismatch",
                    "response_model",
                    "The practice RRS response model must expose fourteen variables and fifteen outputs.");
            }

            if (shapeErrors == null || shapeErrors.Length != variableCount)
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Residual.DimensionMismatch",
                    "shape_errors",
                    "A bounded RRS command requires one shape residual per logical zone.");
            }

            if (currentFills == null || currentFills.Length != variableCount ||
                eventOriginFills == null || eventOriginFills.Length != variableCount)
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Fill.DimensionMismatch",
                    "fills",
                    "A bounded RRS command requires fourteen current and event-origin fills.");
            }

            if (!IsCanonicalFinite(reactivity))
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Reactivity.Invalid",
                    "reactivity",
                    "The common-mode RRS residual must be finite and canonical.");
            }

            var lowerBounds = new double[variableCount];
            var upperBounds = new double[variableCount];
            for (int variable = 0; variable < variableCount; variable++)
            {
                double currentFill = currentFills[variable];
                double eventOriginFill = eventOriginFills[variable];
                if (!IsCanonicalFraction(currentFill) ||
                    !IsCanonicalFraction(eventOriginFill))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Fill.Invalid",
                        "fills[" + variable.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every bounded RRS command fill must be finite and within [0,1].");
                }

                double eventLower = Clamp(
                    eventOriginFill - maxFillMovement,
                    0.0,
                    1.0);
                double eventUpper = Clamp(
                    eventOriginFill + maxFillMovement,
                    0.0,
                    1.0);
                lowerBounds[variable] = eventLower - currentFill;
                upperBounds[variable] = eventUpper - currentFill;
            }

            var residual = new double[responseModel.OutputCount];
            for (int output = 0; output < variableCount; output++)
            {
                residual[output] = shapeErrors[output];
                if (!IsCanonicalFinite(residual[output]))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Residual.Invalid",
                        "shape_errors[" + output.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every RRS shape residual must be finite and canonical.");
                }
            }

            residual[variableCount] = reactivity;
            var normalMatrix = new double[variableCount, variableCount];
            var gradient = new double[variableCount];
            for (int output = 0; output < responseModel.OutputCount; output++)
            {
                if (responseModel.Jacobian[output].Count != variableCount ||
                    !IsCanonicalFinite(responseModel.ResidualWeights[output]))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Matrix.Invalid",
                        "response_model.jacobian",
                        "The RRS response matrix and output weights must be finite and rectangular.");
                }

                double weight = responseModel.ResidualWeights[output];
                double weightedResidual = weight * residual[output];
                if (!IsCanonicalFinite(weightedResidual))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Residual.Overflow",
                        "response_model.residual_weights",
                        "Weighted RRS residuals must remain finite.");
                }

                for (int column = 0; column < variableCount; column++)
                {
                    double weightedResponse = weight * responseModel.Jacobian[output][column];
                    if (!IsCanonicalFinite(weightedResponse))
                    {
                        return ContractValidationResult<double[]>.Invalid(
                            "PracticeLiquidZoneRrs.Response.Matrix.NonFinite",
                            "response_model.jacobian",
                            "The project-authored RRS response matrix must remain finite.");
                    }

                    if (output == variableCount)
                    {
                        continue;
                    }

                    gradient[column] += weightedResponse * weightedResidual;
                    for (int other = 0; other < variableCount; other++)
                    {
                        normalMatrix[column, other] +=
                            weightedResponse *
                            weight *
                            responseModel.Jacobian[output][other];
                    }
                }
            }

            // Larger travel bounds allow a single linearized shape command to overshoot
            // between widely spaced measurements. Penalize differential motion without
            // restricting the common move required to reach the reactivity target.
            double travel = transport ? maxFillMovement / PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent : 1;
            for (int diagonal = 0; diagonal < variableCount; diagonal++)
            {
                normalMatrix[diagonal, diagonal] += responseModel.Regularization * travel * travel;
            }

            // Start at the closest feasible modeled reactivity, then minimize shape error
            // with moves that preserve it. Pair directions span the bounded nullspace
            // of the reactivity row, including when some compartments reach their limits.
            double[] solution = SolveClosestReactivityCommand(responseModel, reactivity, lowerBounds, upperBounds);
            var sensitivities = responseModel.CommonModeReactivitySensitivities;
            for (int row = 0; row < variableCount; row++)
            {
                for (int column = 0; column < variableCount; column++)
                {
                    gradient[row] += normalMatrix[row, column] * solution[column];
                }
            }

            const int maximumShapeSweeps = 32;
            for (int sweep = 0; sweep < maximumShapeSweeps; sweep++)
            {
                double maxStep = 0.0;
                for (int first = 0; first < variableCount; first++)
                {
                    if (sensitivities[first] == 0.0)
                    {
                        maxStep = Math.Max(maxStep, ImproveShape(first, first, 1.0, 0.0));
                        continue;
                    }

                    for (int second = first + 1; second < variableCount; second++)
                    {
                        if (sensitivities[second] == 0.0)
                        {
                            continue;
                        }

                        double scale = Math.Max(Math.Abs(sensitivities[first]), Math.Abs(sensitivities[second]));
                        maxStep = Math.Max(maxStep, ImproveShape(first, second,
                            -sensitivities[second] / scale, sensitivities[first] / scale));
                    }
                }

                if (maxStep <= PracticeLiquidZoneRrsIdentity.FillCommandTolerance)
                {
                    break;
                }
            }

            double ImproveShape(int first, int second, double firstDirection, double secondDirection)
            {
                double slope = gradient[first] * firstDirection + gradient[second] * secondDirection;
                double curvature =
                    normalMatrix[first, first] * firstDirection * firstDirection +
                    2.0 * normalMatrix[first, second] * firstDirection * secondDirection +
                    normalMatrix[second, second] * secondDirection * secondDirection;
                if (!IsCanonicalPositive(curvature))
                {
                    return 0.0;
                }

                double low = double.NegativeInfinity;
                double high = double.PositiveInfinity;
                IntersectBounds(first, firstDirection);
                IntersectBounds(second, secondDirection);
                if (low > high)
                {
                    return 0.0;
                }

                double step = Clamp(-slope / curvature, low, high);
                double firstChange = firstDirection * step;
                double secondChange = secondDirection * step;
                double firstBefore = solution[first];
                double secondBefore = solution[second];
                double firstAfter = Clamp(firstBefore + firstChange, lowerBounds[first], upperBounds[first]);
                double secondAfter = first == second ? firstAfter :
                    Clamp(secondBefore + secondChange, lowerBounds[second], upperBounds[second]);
                solution[first] = firstAfter;
                solution[second] = secondAfter;
                firstChange = firstAfter - firstBefore;
                secondChange = first == second ? 0.0 : secondAfter - secondBefore;
                for (int row = 0; row < variableCount; row++)
                {
                    gradient[row] += normalMatrix[row, first] * firstChange + normalMatrix[row, second] * secondChange;
                }

                return Math.Abs(step);

                void IntersectBounds(int zone, double direction)
                {
                    if (direction == 0.0)
                    {
                        return;
                    }

                    double firstStep = (lowerBounds[zone] - solution[zone]) / direction;
                    double secondStep = (upperBounds[zone] - solution[zone]) / direction;
                    low = Math.Max(low, Math.Min(firstStep, secondStep));
                    high = Math.Min(high, Math.Max(firstStep, secondStep));
                }
            }

            for (int variable = 0; variable < variableCount; variable++)
            {
                solution[variable] = CanonicalizeZero(solution[variable]);
                if (!IsCanonicalFinite(solution[variable]))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Solve.NonFinite",
                        "response_model.command",
                        "The bounded RRS command must remain finite.");
                }
            }

            double initialResidual = ComputeWeightedResidual(
                responseModel,
                shapeErrors,
                reactivity);
            double predictedResidual = ComputePredictedWeightedResidual(
                responseModel,
                residual,
                solution);
            double predictedReactivity = residual[variableCount];
            for (int variable = 0; variable < variableCount; variable++)
            {
                predictedReactivity += responseModel.Jacobian[variableCount][variable] * solution[variable];
            }

            bool improvesCriticality =
                Math.Abs(reactivity) > PracticeLiquidZoneRrsIdentity.CriticalityTolerance &&
                IsCanonicalFinite(predictedReactivity) &&
                Math.Abs(predictedReactivity) + PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance <
                Math.Abs(reactivity);
            if (!IsCanonicalFinite(predictedResidual) ||
                (!improvesCriticality &&
                predictedResidual > initialResidual +
                PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance))
            {
                return ContractValidationResult<double[]>.Valid(new double[variableCount]);
            }

            return ContractValidationResult<double[]>.Valid(solution);
        }

        private static double[] ApplyFillCommand(
            double[] currentFills,
            double[] eventOriginFills,
            double[] command,
            double maxFillMovement)
        {
            var fills = new double[PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            for (int variable = 0; variable < fills.Length; variable++)
            {
                double eventLower = Clamp(
                    eventOriginFills[variable] - maxFillMovement,
                    0.0,
                    1.0);
                double eventUpper = Clamp(
                    eventOriginFills[variable] + maxFillMovement,
                    0.0,
                    1.0);
                fills[variable] = CanonicalizeZero(Clamp(
                    currentFills[variable] + command[variable],
                    eventLower,
                    eventUpper));
            }

            return fills;
        }

        private static double[] Difference(
            double[] left,
            double[] right)
        {
            var difference = new double[left.Length];
            for (int index = 0; index < difference.Length; index++)
            {
                difference[index] = CanonicalizeZero(left[index] - right[index]);
            }

            return difference;
        }

        private static bool HasFillChange(
            double[] first,
            double[] second)
        {
            for (int index = 0; index < first.Length; index++)
            {
                if (Math.Abs(first[index] - second[index]) >
                    PracticeLiquidZoneRrsIdentity.FillCommandTolerance)
                {
                    return true;
                }
            }

            return false;
        }

        private static double ComputeWeightedResidual(
            PracticeLiquidZoneRrsResponseModel responseModel,
            double[] shapeErrors,
            double reactivity)
        {
            var residual = new double[responseModel.OutputCount];
            for (int output = 0; output < responseModel.VariableCount; output++)
            {
                residual[output] = shapeErrors[output];
            }

            residual[responseModel.VariableCount] = reactivity;
            return ComputePredictedWeightedResidual(
                responseModel,
                residual,
                new double[responseModel.VariableCount]);
        }

        private static double ComputePredictedWeightedResidual(
            PracticeLiquidZoneRrsResponseModel responseModel,
            double[] residual,
            double[] command)
        {
            double squared = 0.0;
            for (int output = 0; output < responseModel.OutputCount; output++)
            {
                double predicted = residual[output];
                for (int variable = 0; variable < responseModel.VariableCount; variable++)
                {
                    predicted += responseModel.Jacobian[output][variable] * command[variable];
                }

                double weighted = predicted * responseModel.ResidualWeights[output];
                squared += weighted * weighted;
            }

            if (!IsCanonicalFinite(squared) || squared < 0.0)
            {
                return double.NaN;
            }

            return Math.Sqrt(squared);
        }

        internal static bool IsControllerConverged(
            double[] shapeErrors,
            double reactivity)
        {
            return MaxAbsolute(shapeErrors) <= PracticeLiquidZoneRrsIdentity.ControllerTolerance &&
                   Math.Abs(reactivity) <= PracticeLiquidZoneRrsIdentity.CriticalityTolerance;
        }

        private static bool IsBetterCandidate(RrsCandidate candidate, RrsCandidate incumbent)
        {
            double before = Math.Abs(incumbent.Projection.ControllerReactivity);
            double after = Math.Abs(candidate.Projection.ControllerReactivity);
            if (before > PracticeLiquidZoneRrsIdentity.CriticalityTolerance)
                return after + PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance < before;
            if (after > PracticeLiquidZoneRrsIdentity.CriticalityTolerance) return false;
            return candidate.WeightedResidual + PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance <
                incumbent.WeightedResidual;
        }

        private static double[] SolveClosestReactivityCommand(
            PracticeLiquidZoneRrsResponseModel responseModel, double reactivity,
            double[] lowerBounds, double[] upperBounds)
        {
            // A common starting move finds the target reactivity, or the nearest
            // reachable value if the available movement cannot reach criticality.
            double low = lowerBounds.Min();
            double high = upperBounds.Max();
            var sensitivities = responseModel.CommonModeReactivitySensitivities;
            for (int iteration = 0; iteration < 56; iteration++)
            {
                double middle = (low + high) * 0.5;
                double predictedReactivity = reactivity;
                for (int zone = 0; zone < lowerBounds.Length; zone++)
                {
                    predictedReactivity += sensitivities[zone] * Clamp(middle, lowerBounds[zone], upperBounds[zone]);
                }

                if (predictedReactivity > 0.0) low = middle;
                else high = middle;
            }

            double request = (low + high) * 0.5;
            return lowerBounds.Select((lower, zone) => sensitivities[zone] == 0.0 ? 0.0 :
                CanonicalizeZero(Clamp(request, lower, upperBounds[zone]))).ToArray();
        }

        private static double CanonicalizeZero(double value)
        {
            return value == 0.0 ? 0.0 : value;
        }

    }
}
