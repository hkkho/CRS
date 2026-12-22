namespace ReactorSim.Core
{
    /// <summary>
    /// Presentation pacing policy. It supplies wall
    /// time only as an explicit client request; it never becomes a physics
    /// timestep or a replacement for the existing stable integration policy.
    /// </summary>
    public sealed class PlaybackTimingPolicy
    {
        private PlaybackTimingPolicy(
            uint wallControlTickMilliseconds,
            double maximumPresentationAdvancePerWallTickSeconds,
            double defaultAccelerationFactor,
            double maximumAccelerationFactor)
        {
            WallControlTickMilliseconds = wallControlTickMilliseconds;
            MaximumPresentationAdvancePerWallTickSeconds = maximumPresentationAdvancePerWallTickSeconds;
            DefaultAccelerationFactor = defaultAccelerationFactor;
            MaximumAccelerationFactor = maximumAccelerationFactor;
        }

        public uint WallControlTickMilliseconds { get; }

        public double WallControlTickSeconds
        {
            get { return WallControlTickMilliseconds / 1000.0; }
        }

        public double MaximumPresentationAdvancePerWallTickSeconds { get; }

        public double DefaultAccelerationFactor { get; }

        public double MaximumAccelerationFactor { get; }

        public static ContractValidationResult<PlaybackTimingPolicy> TryCreate(
            uint wallControlTickMilliseconds,
            double maximumPresentationAdvancePerWallTickSeconds,
            double defaultAccelerationFactor,
            double maximumAccelerationFactor,
            bool wallClockMustNotDrivePhysics)
        {
            if (wallControlTickMilliseconds == 0)
            {
                return ContractValidationResult<PlaybackTimingPolicy>.Invalid(
                    "Phase8TimeModel.WallTick.Invalid",
                    "wall_control_tick_ms",
                    "The wall control tick must be a positive number of milliseconds.");
            }

            if (!ContractValidation.IsFinite(maximumPresentationAdvancePerWallTickSeconds) ||
                maximumPresentationAdvancePerWallTickSeconds <= 0)
            {
                return ContractValidationResult<PlaybackTimingPolicy>.Invalid(
                    "Phase8TimeModel.PresentationCap.Invalid",
                    "maximum_presentation_advance_per_wall_tick_s",
                    "The presentation advance cap must be finite and strictly positive SI seconds.");
            }

            if (!ContractValidation.IsFinite(defaultAccelerationFactor) || defaultAccelerationFactor <= 0)
            {
                return ContractValidationResult<PlaybackTimingPolicy>.Invalid(
                    "Phase8TimeModel.DefaultFactor.Invalid",
                    "default_acceleration_factor_simulation_seconds_per_wall_second",
                    "The default acceleration factor must be finite and strictly positive.");
            }

            if (!ContractValidation.IsFinite(maximumAccelerationFactor) ||
                maximumAccelerationFactor < defaultAccelerationFactor)
            {
                return ContractValidationResult<PlaybackTimingPolicy>.Invalid(
                    "Phase8TimeModel.MaximumFactor.Invalid",
                    "maximum_acceleration_factor_simulation_seconds_per_wall_second",
                    "The maximum acceleration factor must be finite and at least the default factor.");
            }

            if (!wallClockMustNotDrivePhysics)
            {
                return ContractValidationResult<PlaybackTimingPolicy>.Invalid(
                    "Phase8TimeModel.WallClockBoundary.Invalid",
                    "wall_clock_must_not_drive_physics",
                    "Wall-clock pacing must not become an implicit physics input.");
            }

            double tickSeconds = wallControlTickMilliseconds / 1000.0;
            if (defaultAccelerationFactor * tickSeconds >
                maximumPresentationAdvancePerWallTickSeconds + 1e-12 ||
                maximumAccelerationFactor * tickSeconds >
                maximumPresentationAdvancePerWallTickSeconds + 1e-12)
            {
                return ContractValidationResult<PlaybackTimingPolicy>.Invalid(
                    "Phase8TimeModel.PresentationCap.Exceeded",
                    "maximum_presentation_advance_per_wall_tick_s",
                    "Every approved acceleration factor must fit within the per-tick presentation cap.");
            }

            return ContractValidationResult<PlaybackTimingPolicy>.Valid(
                new PlaybackTimingPolicy(
                    wallControlTickMilliseconds,
                    maximumPresentationAdvancePerWallTickSeconds,
                    defaultAccelerationFactor,
                    maximumAccelerationFactor));
        }
    }

    public sealed class PracticePlaybackMode
    {
        private PracticePlaybackMode(string modeId, double accelerationFactor)
        {
            ModeId = modeId;
            AccelerationFactor = accelerationFactor;
        }

        public string ModeId { get; }

        public double AccelerationFactor { get; }

        public static ContractValidationResult<PracticePlaybackMode> TryCreate(
            string modeId,
            double accelerationFactor,
            PlaybackTimingPolicy timeModel)
        {
            if (string.IsNullOrWhiteSpace(modeId))
            {
                return ContractValidationResult<PracticePlaybackMode>.Invalid(
                    "Phase8PlaybackMode.Id.Missing",
                    "mode_id",
                    "A playback mode requires a stable nonempty identifier.");
            }

            if (timeModel == null)
            {
                return ContractValidationResult<PracticePlaybackMode>.Invalid(
                    "Phase8PlaybackMode.TimeModel.Missing",
                    "time_model",
                    "A playback mode requires the approved time model.");
            }

            if (!ContractValidation.IsFinite(accelerationFactor) ||
                accelerationFactor <= 0 ||
                accelerationFactor > timeModel.MaximumAccelerationFactor)
            {
                return ContractValidationResult<PracticePlaybackMode>.Invalid(
                    "Phase8PlaybackMode.Factor.Invalid",
                    "acceleration_factor_simulation_seconds_per_wall_second",
                    "The playback factor must be finite, positive, and no greater than the approved maximum.");
            }

            if (accelerationFactor * timeModel.WallControlTickSeconds >
                timeModel.MaximumPresentationAdvancePerWallTickSeconds + 1e-12)
            {
                return ContractValidationResult<PracticePlaybackMode>.Invalid(
                    "Phase8PlaybackMode.PresentationCap.Exceeded",
                    "acceleration_factor_simulation_seconds_per_wall_second",
                    "The playback factor exceeds the approved per-tick presentation cap.");
            }

            return ContractValidationResult<PracticePlaybackMode>.Valid(
                new PracticePlaybackMode(modeId, accelerationFactor));
        }
    }
}
