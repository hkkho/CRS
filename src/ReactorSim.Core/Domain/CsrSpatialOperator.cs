using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ReactorSim.Core
{
    /// <summary>
    /// Matrix-free application of the approved removal-plus-leakage operator.
    /// The caller owns and reuses the input/output arrays.
    /// </summary>
    public sealed class SpatialOperator
    {
        private readonly SpatialStencil _stencil;
        private readonly int _nodeCount;
        // Flat CSR layout: contiguous per-node and per-face arrays eliminate pointer chasing
        // and per-node energy-group branches while preserving exact canonical summation order.
        private readonly double[] _volumeM3;
        private readonly double[] _absG1;
        private readonly double[] _absG2;
        private readonly double[] _removalG1;
        private readonly double[] _removalG2;
        private readonly int[] _neighborOffsets;
        private readonly int[] _neighborTargets;
        private readonly double[] _neighborG1;
        private readonly double[] _neighborG2;
        private readonly int[] _boundaryOffsets;
        private readonly double[] _boundaryG1;
        private readonly double[] _boundaryG2;
        private readonly CircularBoundary? _circular;
        private readonly ParallelOptions _parallelOptions;
#if CPU_PARALLEL
        public const int DefaultWorkerCount = 2;
#else
        public const int DefaultWorkerCount = 1;
#endif

        private SpatialOperator(
            SpatialStencil stencil,
            double[] volumeM3,
            double[] absG1,
            double[] absG2,
            double[] removalG1,
            double[] removalG2,
            int[] neighborOffsets,
            int[] neighborTargets,
            double[] neighborG1,
            double[] neighborG2,
            int[] boundaryOffsets,
            double[] boundaryG1,
            double[] boundaryG2,
            int workerCount,
            CircularBoundary? circular)
        {
            _stencil = stencil;
            _nodeCount = volumeM3.Length;
            _volumeM3 = volumeM3;
            _absG1 = absG1;
            _absG2 = absG2;
            _removalG1 = removalG1;
            _removalG2 = removalG2;
            _neighborOffsets = neighborOffsets;
            _neighborTargets = neighborTargets;
            _neighborG1 = neighborG1;
            _neighborG2 = neighborG2;
            _boundaryOffsets = boundaryOffsets;
            _boundaryG1 = boundaryG1;
            _boundaryG2 = boundaryG2;
            _circular = circular;
            WorkerCount = Math.Min(workerCount, _nodeCount);
            _parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = WorkerCount };
        }

        public int WorkerCount { get; }

        public int NodeCount
        {
            get { return _nodeCount; }
        }

        public static ContractValidationResult<SpatialOperator> TryCreate(
            SpatialStencil stencil,
            SpatialCoefficientSet coefficients,
            int workerCount = DefaultWorkerCount)
        {
            if (workerCount < 1 || workerCount > 8)
            {
                return ContractValidationResult<SpatialOperator>.Invalid(
                    "SpatialOperator.WorkerCount.Invalid", "worker_count",
                    "CPU operator execution requires between one and eight partitions.");
            }
            if (stencil == null)
            {
                return ContractValidationResult<SpatialOperator>.Invalid(
                    "SpatialOperator.Stencil.Missing",
                    "stencil",
                    "Operator construction requires an assembled stencil.");
            }

            if (coefficients == null)
            {
                return ContractValidationResult<SpatialOperator>.Invalid(
                    "SpatialOperator.Coefficients.Missing",
                    "coefficients",
                    "Operator construction requires validated coefficients.");
            }

            if (!ReferenceEquals(stencil, coefficients.Stencil))
            {
                return ContractValidationResult<SpatialOperator>.Invalid(
                    "SpatialOperator.Binding.Mismatch",
                    "coefficients",
                    "Coefficients must be bound to the exact stencil used to build the operator.");
            }

            int nodeCount = stencil.NodeCount;
            int totalNeighbors = 0;
            int totalBoundaries = 0;
            for (int i = 0; i < nodeCount; i++)
            {
                SpatialNodeStencil node = stencil.Nodes[i];
                totalNeighbors += node.NeighborTerms.Count;
                totalBoundaries += node.BoundaryTerms.Count;
            }

            var volumeM3 = new double[nodeCount];
            var absG1 = new double[nodeCount];
            var absG2 = new double[nodeCount];
            var removalG1 = new double[nodeCount];
            var removalG2 = new double[nodeCount];
            var neighborOffsets = new int[nodeCount + 1];
            var neighborTargets = new int[totalNeighbors];
            var neighborG1 = new double[totalNeighbors];
            var neighborG2 = new double[totalNeighbors];
            var boundaryOffsets = new int[nodeCount + 1];
            var boundaryG1 = new double[totalBoundaries];
            var boundaryG2 = new double[totalBoundaries];

            int nPos = 0;
            int bPos = 0;
            for (int nodeIndex = 0; nodeIndex < nodeCount; nodeIndex++)
            {
                SpatialNodeStencil node = stencil.Nodes[nodeIndex];
                SpatialNodeCoefficients c = coefficients.Nodes[nodeIndex];
                volumeM3[nodeIndex] = c.VolumeM3;
                absG1[nodeIndex] = c.AbsorptionGroup1PerM;
                absG2[nodeIndex] = c.AbsorptionGroup2PerM;
                removalG1[nodeIndex] = c.AbsorptionGroup1PerM + c.DownscatterGroup1To2PerM;
                removalG2[nodeIndex] = c.AbsorptionGroup2PerM + c.UpscatterGroup2To1PerM;

                neighborOffsets[nodeIndex] = nPos;
                for (int termIndex = 0; termIndex < node.NeighborTerms.Count; termIndex++)
                {
                    SpatialNeighborTerm term = node.NeighborTerms[termIndex];
                    if (!coefficients.TryGetEdge(
                            new SpatialEdgeKey(node.Node, term.TargetNode),
                            out SpatialConductancePair conductance))
                    {
                        return ContractValidationResult<SpatialOperator>.Invalid(
                            "SpatialOperator.EdgeBinding.Missing",
                            ContractValidation.NodePath(node.Node, ".neighbors"),
                            "Every stencil neighbor must have a bound conductance.");
                    }

                    neighborTargets[nPos] = term.TargetFlatIndex;
                    neighborG1[nPos] = conductance.Group1;
                    neighborG2[nPos] = conductance.Group2;
                    nPos++;
                }

                boundaryOffsets[nodeIndex] = bPos;
                for (int termIndex = 0; termIndex < node.BoundaryTerms.Count; termIndex++)
                {
                    SpatialBoundaryTerm term = node.BoundaryTerms[termIndex];
                    if (!coefficients.TryGetBoundary(
                            new SpatialBoundaryKey(node.Node, term.Face),
                            out SpatialConductancePair conductance))
                    {
                        return ContractValidationResult<SpatialOperator>.Invalid(
                            "SpatialOperator.BoundaryBinding.Missing",
                            ContractValidation.NodePath(node.Node, ".boundary_faces"),
                            "Every stencil boundary face must have a bound conductance.");
                    }

                    boundaryG1[bPos] = conductance.Group1;
                    boundaryG2[bPos] = conductance.Group2;
                    bPos++;
                }
            }
            neighborOffsets[nodeCount] = nPos;
            boundaryOffsets[nodeCount] = bPos;

            return ContractValidationResult<SpatialOperator>.Valid(
                new SpatialOperator(
                    stencil,
                    volumeM3,
                    absG1,
                    absG2,
                    removalG1,
                    removalG2,
                    neighborOffsets,
                    neighborTargets,
                    neighborG1,
                    neighborG2,
                    boundaryOffsets,
                    boundaryG1,
                    boundaryG2,
                    workerCount,
                    coefficients.Circular));
        }

        public bool TryApply(
            SpatialEnergyGroup group,
            double[] flux,
            double[] destination,
            out ContractDiagnostic diagnostic)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("operator-apply");
#endif
            if (group != SpatialEnergyGroup.Group1 && group != SpatialEnergyGroup.Group2)
            {
                ClearIfSupplied(destination);
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Group.Invalid",
                    "group",
                    "The energy group must be Group1 or Group2.");
                return false;
            }

            if (flux == null)
            {
                ClearIfSupplied(destination);
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Flux.Missing",
                    "flux",
                    "A flux vector is required.");
                return false;
            }

            if (destination == null)
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Destination.Missing",
                    "destination",
                    "A destination vector is required.");
                return false;
            }

            if (flux.Length != NodeCount)
            {
                ClearIfSupplied(destination);
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Flux.DimensionMismatch",
                    "flux",
                    "The flux vector length must equal the stencil node count.");
                return false;
            }

            if (destination.Length != NodeCount)
            {
                ClearIfSupplied(destination);
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Destination.DimensionMismatch",
                    "destination",
                    "The destination vector length must equal the stencil node count.");
                return false;
            }

            if (ReferenceEquals(flux, destination))
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Buffers.Alias",
                    "destination",
                    "The input and destination buffers must be distinct for deterministic application.");
                Array.Clear(destination, 0, destination.Length);
                return false;
            }

            for (int nodeIndex = 0; nodeIndex < flux.Length; nodeIndex++)
            {
                if (!ContractValidation.IsFinite(flux[nodeIndex]) || flux[nodeIndex] < 0)
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialOperator.Flux.Invalid",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".flux"),
                        "Flux values must be finite and componentwise nonnegative.");
                    Array.Clear(destination, 0, destination.Length);
                    return false;
                }
            }

            return TryApplyValidated(group, flux, destination, out diagnostic);
        }

        // Only for solver-owned, distinct, stencil-sized buffers whose flux was
        // already checked for finiteness and nonnegativity during construction.
        internal bool TryApplyValidated(SpatialEnergyGroup group, double[] flux,
            double[] destination, out ContractDiagnostic diagnostic)
        {
            bool success = WorkerCount == 1
                ? TryApplyRange(group, flux, destination, 0, _nodeCount, out diagnostic)
                : TryApplyParallel(group, flux, destination, out diagnostic);
            if (!success) Array.Clear(destination, 0, destination.Length);
            return success;
        }

        internal double[] Volumes => _volumeM3;

        // Symmetric positive definite volume-weighted operator: (V * A_g * x)_i.
        // Used by Jacobi-preconditioned Conjugate Gradient (PCG); avoids per-node divisions
        // and preserves exact canonical row order across serial and parallel execution.
        internal void ApplyVolumeWeighted(SpatialEnergyGroup group, double[] input, double[] destination)
        {
            if (WorkerCount == 1)
            {
                ApplyVolumeWeightedRange(group, input, destination, 0, _nodeCount);
            }
            else
            {
                Parallel.For(0, WorkerCount, _parallelOptions, partition =>
                {
                    ApplyVolumeWeightedRange(group, input, destination,
                        partition * _nodeCount / WorkerCount,
                        (partition + 1) * _nodeCount / WorkerCount);
                });
            }
        }

        private void ApplyVolumeWeightedRange(SpatialEnergyGroup group, double[] input,
            double[] destination, int first, int end)
        {
            double[] removalArr = group == SpatialEnergyGroup.Group1 ? _removalG1 : _removalG2;
            double[] neighborCond = group == SpatialEnergyGroup.Group1 ? _neighborG1 : _neighborG2;
            double[] boundaryCond = group == SpatialEnergyGroup.Group1 ? _boundaryG1 : _boundaryG2;
            int[] nOffsets = _neighborOffsets;
            int[] nTargets = _neighborTargets;
            int[] bOffsets = _boundaryOffsets;
            double[] volumes = _volumeM3;

            for (int i = first; i < end; i++)
            {
                double xi = input[i];
                double sum = volumes[i] * removalArr[i] * xi;
                int nEnd = nOffsets[i + 1];
                for (int e = nOffsets[i]; e < nEnd; e++)
                {
                    sum += neighborCond[e] * (xi - input[nTargets[e]]);
                }
                int bEnd = bOffsets[i + 1];
                for (int b = bOffsets[i]; b < bEnd; b++)
                {
                    sum += boundaryCond[b] * xi;
                }
                destination[i] = sum;
            }
        }

        // Sum physical losses directly. Internal face currents cancel in pairs,
        // and downscatter transfers neutrons between groups without removing them.
        internal double ComputeNeutronLossRate(double[] fast, double[] thermal)
        {
            double loss = 0;
            for (int i = 0; i < _nodeCount; i++)
            {
                loss += _volumeM3[i] * (_absG1[i] * fast[i] + _absG2[i] * thermal[i]);
                int bEnd = _boundaryOffsets[i + 1];
                for (int b = _boundaryOffsets[i]; b < bEnd; b++)
                    loss += _boundaryG1[b] * fast[i] + _boundaryG2[b] * thermal[i];
            }

            // Compiled faces hold the diagonal current. Return currents remain in the core.
            return _circular == null ? loss : loss - _circular.TotalReturnRate(fast, thermal);
        }

        private bool TryApplyParallel(SpatialEnergyGroup group, double[] flux,
            double[] destination, out ContractDiagnostic diagnostic)
        {
            // Contiguous, disjoint rows; preserve the arithmetic order within each row.
            // Join before inspecting errors or clearing output. The earliest canonical
            // partition supplies the same first failure as serial execution.
            // Keep the capturing lambda here so serial applications allocate no closure.
            var failures = new ContractDiagnostic?[WorkerCount];
            Parallel.For(0, WorkerCount, _parallelOptions, partition =>
            {
                TryApplyRange(group, flux, destination,
                    partition * _nodeCount / WorkerCount,
                    (partition + 1) * _nodeCount / WorkerCount,
                    out ContractDiagnostic failure);
                failures[partition] = failure;
            });
            diagnostic = null!;
            for (int partition = 0; partition < WorkerCount; partition++)
            {
                if (failures[partition] != null) { diagnostic = failures[partition]!; break; }
            }
            return diagnostic == null;
        }

        private bool TryApplyRange(SpatialEnergyGroup group, double[] flux,
            double[] destination, int first, int end, out ContractDiagnostic diagnostic)
        {
            double[] removalArr = group == SpatialEnergyGroup.Group1 ? _removalG1 : _removalG2;
            double[] neighborCond = group == SpatialEnergyGroup.Group1 ? _neighborG1 : _neighborG2;
            double[] boundaryCond = group == SpatialEnergyGroup.Group1 ? _boundaryG1 : _boundaryG2;
            int[] nOffsets = _neighborOffsets;
            int[] nTargets = _neighborTargets;
            int[] bOffsets = _boundaryOffsets;
            double[] volumes = _volumeM3;

            for (int nodeIndex = first; nodeIndex < end; nodeIndex++)
            {
                double fluxI = flux[nodeIndex];
                double removal = removalArr[nodeIndex];
                double result = removal * fluxI;
                double leakage = 0.0;

                if (!ContractValidation.IsFinite(removal) || !ContractValidation.IsFinite(result))
                {
                    return FailRow(
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".operator"),
                        "SpatialOperator.Result.NonFinite",
                        "The removal contribution became non-finite.",
                        out diagnostic);
                }

                // IEEE non-finite terms propagate through the ordered sum.
                // Check once per face set to retain the failing category.
                int nEnd = nOffsets[nodeIndex + 1];
                for (int e = nOffsets[nodeIndex]; e < nEnd; e++)
                {
                    leakage += neighborCond[e] * (fluxI - flux[nTargets[e]]);
                }
                if (!ContractValidation.IsFinite(leakage))
                {
                    return FailRow(
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".operator"),
                        "SpatialOperator.Leakage.NonFinite",
                        "The interior leakage contribution became non-finite.",
                        out diagnostic);
                }

                int bEnd = bOffsets[nodeIndex + 1];
                for (int b = bOffsets[nodeIndex]; b < bEnd; b++)
                {
                    leakage += boundaryCond[b] * fluxI;
                }
                if (!ContractValidation.IsFinite(leakage))
                {
                    return FailRow(
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".operator"),
                        "SpatialOperator.BoundaryLeakage.NonFinite",
                        "The boundary leakage contribution became non-finite.",
                        out diagnostic);
                }

                double leakageContribution = leakage / volumes[nodeIndex];
                result += leakageContribution;
                if (!ContractValidation.IsFinite(leakageContribution) || !ContractValidation.IsFinite(result))
                {
                    return FailRow(
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".operator"),
                        "SpatialOperator.Result.NonFinite",
                        "The removal-plus-leakage result became non-finite.",
                        out diagnostic);
                }

                destination[nodeIndex] = result;
            }

            diagnostic = null!;
            return true;
        }

        private static bool FailRow(string path, string code, string message,
            out ContractDiagnostic diagnostic)
        {
            diagnostic = new ContractDiagnostic(code, path, message);
            return false;
        }

        /// <summary>
        /// Applies the Euclidean transpose of the removal-plus-leakage
        /// operator.  The primal operator stores conductances divided by the
        /// destination row volume, so the transpose accumulates each
        /// off-diagonal contribution into its target using the source row
        /// volume.  This is intentionally a separate API from
        /// <see cref="TryApply"/> so an adjoint solve cannot silently use the
        /// primal operator.
        /// </summary>
        public bool TryApplyTranspose(
            SpatialEnergyGroup group,
            double[] importance,
            double[] destination,
            out ContractDiagnostic diagnostic)
        {
            if (group != SpatialEnergyGroup.Group1 && group != SpatialEnergyGroup.Group2)
            {
                ClearIfSupplied(destination);
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Group.Invalid",
                    "group",
                    "The energy group must be Group1 or Group2.");
                return false;
            }

            if (importance == null)
            {
                ClearIfSupplied(destination);
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.TransposeImportance.Missing",
                    "importance",
                    "An adjoint importance vector is required.");
                return false;
            }

            if (destination == null)
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Destination.Missing",
                    "destination",
                    "A destination vector is required.");
                return false;
            }

            if (importance.Length != NodeCount)
            {
                ClearIfSupplied(destination);
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.TransposeImportance.DimensionMismatch",
                    "importance",
                    "The adjoint importance vector length must equal the stencil node count.");
                return false;
            }

            if (destination.Length != NodeCount)
            {
                ClearIfSupplied(destination);
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Destination.DimensionMismatch",
                    "destination",
                    "The destination vector length must equal the stencil node count.");
                return false;
            }

            if (ReferenceEquals(importance, destination))
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialOperator.Buffers.Alias",
                    "destination",
                    "The input and destination buffers must be distinct for deterministic application.");
                Array.Clear(destination, 0, destination.Length);
                return false;
            }

            for (int nodeIndex = 0; nodeIndex < importance.Length; nodeIndex++)
            {
                if (!ContractValidation.IsFinite(importance[nodeIndex]) || importance[nodeIndex] < 0)
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialOperator.TransposeImportance.Invalid",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".importance"),
                        "Adjoint importance values must be finite and componentwise nonnegative.");
                    Array.Clear(destination, 0, destination.Length);
                    return false;
                }
            }

            Array.Clear(destination, 0, destination.Length);
            double[] removalArr = group == SpatialEnergyGroup.Group1 ? _removalG1 : _removalG2;
            double[] neighborCond = group == SpatialEnergyGroup.Group1 ? _neighborG1 : _neighborG2;
            double[] boundaryCond = group == SpatialEnergyGroup.Group1 ? _boundaryG1 : _boundaryG2;

            for (int nodeIndex = 0; nodeIndex < _nodeCount; nodeIndex++)
            {
                double removal = removalArr[nodeIndex];
                double conductanceSum = 0.0;
                int nStart = _neighborOffsets[nodeIndex];
                int nEnd = _neighborOffsets[nodeIndex + 1];
                for (int e = nStart; e < nEnd; e++)
                {
                    conductanceSum += neighborCond[e];
                }

                int bStart = _boundaryOffsets[nodeIndex];
                int bEnd = _boundaryOffsets[nodeIndex + 1];
                for (int b = bStart; b < bEnd; b++)
                {
                    conductanceSum += boundaryCond[b];
                }

                double volume = _volumeM3[nodeIndex];
                double diagonal = removal + conductanceSum / volume;
                double impI = importance[nodeIndex];
                double diagonalContribution = diagonal * impI;
                if (!ContractValidation.IsFinite(diagonal) ||
                    !ContractValidation.IsFinite(diagonalContribution))
                {
                    return FailAndClear(
                        destination,
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".transpose_operator"),
                        "SpatialOperator.Transpose.Result.NonFinite",
                        "The transpose diagonal contribution became non-finite.",
                        out diagnostic);
                }

                destination[nodeIndex] += diagonalContribution;
                if (!ContractValidation.IsFinite(destination[nodeIndex]))
                {
                    return FailAndClear(
                        destination,
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".transpose_operator"),
                        "SpatialOperator.Transpose.Result.NonFinite",
                        "The transpose result became non-finite.",
                        out diagnostic);
                }

                double inverseVolume = 1.0 / volume;
                for (int e = nStart; e < nEnd; e++)
                {
                    double contribution = -neighborCond[e] * inverseVolume * impI;
                    if (!ContractValidation.IsFinite(contribution))
                    {
                        return FailAndClear(
                            destination,
                            ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".transpose_operator"),
                            "SpatialOperator.Transpose.Leakage.NonFinite",
                            "The transpose leakage contribution became non-finite.",
                            out diagnostic);
                    }

                    int target = _neighborTargets[e];
                    destination[target] += contribution;
                    if (!ContractValidation.IsFinite(destination[target]))
                    {
                        return FailAndClear(
                            destination,
                            ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".transpose_operator"),
                            "SpatialOperator.Transpose.Result.NonFinite",
                            "The transpose result became non-finite.",
                            out diagnostic);
                    }
                }
            }

            diagnostic = null!;
            return true;
        }

        private static bool FailAndClear(
            double[] destination,
            string path,
            string code,
            string message,
            out ContractDiagnostic diagnostic)
        {
            Array.Clear(destination, 0, destination.Length);
            diagnostic = new ContractDiagnostic(code, path, message);
            return false;
        }

        private static void ClearIfSupplied(double[] destination)
        {
            if (destination != null)
            {
                Array.Clear(destination, 0, destination.Length);
            }
        }
    }

}
