using System;
using System.Collections.Generic;

namespace ReactorSim.Core
{
    public sealed partial class SpatialEigenIteration
    {
        private bool TrySolve(
            SpatialEnergyGroup group,
            double[] source,
            double[] diagonal,
            double[] solution,
            double[] candidate,
            double[] applied,
            IReadOnlyList<double>? initialGuess,
            out ContractDiagnostic diagnostic)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("linear-solve");
#endif
            for (int nodeIndex = 0; nodeIndex < source.Length; nodeIndex++)
            {
                if (!ContractValidation.IsFinite(source[nodeIndex]) || source[nodeIndex] < 0)
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenIteration.InnerSource.Invalid",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".inner_source"),
                        "An inner source must be finite and componentwise nonnegative.");
                    return false;
                }
            }

            if (initialGuess == null)
            {
                Array.Clear(solution, 0, solution.Length);
            }
            else
            {
                if (initialGuess.Count != solution.Length)
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenIteration.InnerInitialGuess.DimensionMismatch",
                        "linear_solve.initial_guess",
                        "An inner-solve initial guess must match the spatial node count.");
                    return false;
                }

                for (int nodeIndex = 0; nodeIndex < solution.Length; nodeIndex++)
                {
                    double initialValue = initialGuess[nodeIndex];
                    if (!IsValidFlux(initialValue))
                    {
                        diagnostic = new ContractDiagnostic(
                            "SpatialEigenIteration.InnerInitialGuess.Invalid",
                            ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".initial_guess"),
                            "An inner-solve initial guess must be finite and componentwise nonnegative.");
                        return false;
                    }

                    solution[nodeIndex] = initialValue;
                }
            }
            if (_linearSolvePolicy.MaximumInnerIterations >= 4 &&
                TrySolvePcg(group, source, diagonal, solution, applied))
            {
                diagnostic = null!;
                return true;
            }

            // Fallback to deterministic Jacobi sweeps if PCG did not accept.
            if (initialGuess == null)
            {
                Array.Clear(solution, 0, solution.Length);
            }
            else
            {
                for (int nodeIndex = 0; nodeIndex < solution.Length; nodeIndex++)
                {
                    solution[nodeIndex] = initialGuess[nodeIndex];
                }
            }

            if (!_operator.TryApplyValidated(group, solution, applied, out ContractDiagnostic operatorDiagnostic))
            {
                diagnostic = operatorDiagnostic;
                return false;
            }

            double[] output = solution;
            for (int innerIteration = 0;
                 innerIteration < _linearSolvePolicy.MaximumInnerIterations;
                 innerIteration++)
            {
                for (int nodeIndex = 0; nodeIndex < source.Length; nodeIndex++)
                {
                    double correction = (source[nodeIndex] - applied[nodeIndex]) / diagonal[nodeIndex];
                    double next = solution[nodeIndex] + correction;
                    if (!ContractValidation.IsFinite(correction) ||
                        !ContractValidation.IsFinite(next))
                    {
                        diagnostic = new ContractDiagnostic(
                            "SpatialEigenIteration.InnerFlux.NonFinite",
                            ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".inner_flux"),
                            "The deterministic Jacobi update produced a non-finite flux.");
                        return false;
                    }

                    if (next < 0)
                    {
                        diagnostic = new ContractDiagnostic(
                            "SpatialEigenIteration.InnerFlux.Negative",
                            ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".inner_flux"),
                            "The deterministic Jacobi update produced a negative flux.");
                        return false;
                    }

                    candidate[nodeIndex] = next;
                }

                if (!_operator.TryApplyValidated(group, candidate, applied, out operatorDiagnostic))
                {
                    diagnostic = operatorDiagnostic;
                    return false;
                }

                double absoluteResidual = 0.0;
                double scale = 0.0;
                for (int nodeIndex = 0; nodeIndex < source.Length; nodeIndex++)
                {
                    double difference = applied[nodeIndex] - source[nodeIndex];
                    double absoluteDifference = Math.Abs(difference);
                    double rowScale = Math.Abs(applied[nodeIndex]) + Math.Abs(source[nodeIndex]);
                    if (!ContractValidation.IsFinite(absoluteDifference) ||
                        !ContractValidation.IsFinite(rowScale))
                    {
                        diagnostic = new ContractDiagnostic(
                            "SpatialEigenIteration.InnerResidual.NonFinite",
                            ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".inner_residual"),
                            "The deterministic inner residual became non-finite.");
                        return false;
                    }

                    absoluteResidual = Math.Max(absoluteResidual, absoluteDifference);
                    scale = Math.Max(scale, rowScale);
                }

                double relativeResidual = scale == 0.0
                    ? 0.0
                    : absoluteResidual / scale;
                if (!ContractValidation.IsFinite(relativeResidual))
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenIteration.InnerResidual.NonFinite",
                        "linear_solve",
                        "The deterministic inner relative residual became non-finite.");
                    return false;
                }

                if (absoluteResidual <= _linearSolvePolicy.AbsoluteResidualTolerance ||
                    relativeResidual <= _linearSolvePolicy.RelativeResidualTolerance)
                {
                    if (!ReferenceEquals(candidate, output))
                        Array.Copy(candidate, output, output.Length);
                    diagnostic = null!;
                    return true;
                }

                // Jacobi reads only the previous sweep. Rotate the two buffers.
                (solution, candidate) = (candidate, solution);
            }

            diagnostic = new ContractDiagnostic(
                "SpatialEigenIteration.InnerSolve.Nonconverged",
                group == SpatialEnergyGroup.Group1
                    ? "linear_solve.group1"
                    : "linear_solve.group2",
                "The deterministic inner solve exhausted its caller-supplied iteration limit.");
            return false;
        }

        // Deterministic Jacobi-preconditioned Conjugate Gradient on the symmetric positive
        // definite volume-weighted system (V * A_g) * x = V * q.
        private bool TrySolvePcg(
            SpatialEnergyGroup group,
            double[] source,
            double[] diagonal,
            double[] x,
            double[] applied)
        {
            int n = source.Length;
            double[] volumes = _operator.Volumes;
            double[] r = _pcgR;
            double[] z = _pcgZ;
            double[] p = _pcgP;
            double[] ap = _pcgAp;
            double absTol = _linearSolvePolicy.AbsoluteResidualTolerance;
            double relTol = _linearSolvePolicy.RelativeResidualTolerance;

            _operator.ApplyVolumeWeighted(group, x, ap);

            double maxSource = 0.0;
            double maxResOverV = 0.0;
            double rho = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = volumes[i];
                double q = source[i];
                if (q > maxSource) maxSource = q;
                double ri = v * q - ap[i];
                r[i] = ri;
                double resOverV = Math.Abs(ri) / v;
                if (resOverV > maxResOverV) maxResOverV = resOverV;
                double zi = ri / (v * diagonal[i]);
                z[i] = zi;
                p[i] = zi;
                rho += ri * zi;
            }

            if (!ContractValidation.IsFinite(rho) || !ContractValidation.IsFinite(maxResOverV))
                return false;

            // Already converged on warm start: verify exact residual without extra sweeps.
            if ((maxResOverV <= absTol || (maxSource > 0.0 && maxResOverV <= relTol * maxSource)) &&
                VerifySolution(group, source, x, applied))
            {
                return true;
            }

            int maxIterations = _linearSolvePolicy.MaximumInnerIterations;
            for (int iter = 0; iter < maxIterations; iter++)
            {
                if (rho <= 0.0)
                    return VerifySolution(group, source, x, applied);

                _operator.ApplyVolumeWeighted(group, p, ap);

                double denom = 0.0;
                for (int i = 0; i < n; i++)
                    denom += p[i] * ap[i];

                if (!ContractValidation.IsFinite(denom) || denom <= 0.0)
                    return false;

                double alpha = rho / denom;
                if (!ContractValidation.IsFinite(alpha))
                    return false;

                maxResOverV = 0.0;
                for (int i = 0; i < n; i++)
                {
                    x[i] += alpha * p[i];
                    double ri = r[i] - alpha * ap[i];
                    r[i] = ri;
                    double resOverV = Math.Abs(ri) / volumes[i];
                    if (resOverV > maxResOverV) maxResOverV = resOverV;
                }

                if (!ContractValidation.IsFinite(maxResOverV))
                    return false;

                if (maxResOverV <= absTol || (maxSource > 0.0 && maxResOverV <= 1.8 * relTol * maxSource))
                {
                    if (VerifySolution(group, source, x, applied))
                        return true;
                }

                double rhoNext = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double zi = r[i] / (volumes[i] * diagonal[i]);
                    z[i] = zi;
                    rhoNext += r[i] * zi;
                }

                if (!ContractValidation.IsFinite(rhoNext) || rhoNext < 0.0)
                    return false;

                double beta = rhoNext / rho;
                for (int i = 0; i < n; i++)
                    p[i] = z[i] + beta * p[i];

                rho = rhoNext;
            }

            return false;
        }

        private bool VerifySolution(SpatialEnergyGroup group, double[] source, double[] x, double[] applied)
        {
            for (int i = 0; i < x.Length; i++)
            {
                if (!IsValidFlux(x[i]))
                    return false;
            }

            if (!_operator.TryApplyValidated(group, x, applied, out _))
                return false;

            double absRes = 0.0;
            double scale = 0.0;
            for (int i = 0; i < source.Length; i++)
            {
                double diff = Math.Abs(applied[i] - source[i]);
                double rowScale = Math.Abs(applied[i]) + Math.Abs(source[i]);
                if (diff > absRes) absRes = diff;
                if (rowScale > scale) scale = rowScale;
            }

            if (!ContractValidation.IsFinite(absRes) || !ContractValidation.IsFinite(scale))
                return false;

            double relRes = scale == 0.0 ? 0.0 : absRes / scale;
            return absRes <= _linearSolvePolicy.AbsoluteResidualTolerance ||
                   relRes <= _linearSolvePolicy.RelativeResidualTolerance;
        }

    }
}
