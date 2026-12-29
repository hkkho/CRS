# Poison, adjusters and liquid-zone regulation

## Iodine and xenon

Iodine-135 decays into xenon-135. Xenon is removed by radioactive decay and neutron absorption, so its concentration depends on both past exposure and current flux. Core analytically evolves each bundle's isotopes over an interval at the accepted power and flux. Fresh bundles enter with zero iodine and xenon. Retained bundles carry their own isotopes into their new positions.

At a solve, Core replaces the DRAGON library's burnup-dependent xenon absorption contribution with the bundle's live xenon absorption. The default profile derives fast capture from paired DRAGON calculations with and without xenon-135, and derives thermal capture from DRAGON's reference equilibrium balance at 3.064 MWd/kg so live Bateman xenon reproduces DRAGON's homogenized inventory without a core-wide bias. [Xenon calibration and benchmarks](calibration-targets.md#xenon-calibration)

## Fixed adjusters and liquid zones

Twenty-one fixed adjusters shape nearby power. Fourteen liquid-zone compartments change the local coefficients as they fill. The default profile uses transport supercell increments for both device families. The controller measures each region's share of total power and compares it with the same share of the immutable [time-average reference](../../physics/channel-power-reference.md). Custom runs use the reference solved for their pack. A controller result is converged when compensated reactivity is within ±0.05 mk and all fourteen power shares are within one percentage point of their targets. The equilibrium solver separately normalizes the reported total thermal power to the run's configured power.

For a regulation event, the controller starts with the closest modeled reactivity it can reach, then adjusts individual fills to reduce regional power errors while preserving that modeled reactivity. The spatial solver verifies the move and supplies a measured response for one further correction if needed. Fills stay between 0% and 100%. Across the entire regulation event, including any correction, each fill can move at most eight percentage points from its value at the start of that event.

For the default profile, the initial response uses full-core finite differences at 42% and 58% fill for each compartment, holding the other compartments at 50%. These measurements use aged seed 1001 at nominal power with equilibrium xenon held fixed. Edited transport profiles can solve their own local response. The simulator checks controller moves with the full-core solver. [Response calibration](../../IMPLEMENTATION_GUIDE.md)

A zone's headroom is its remaining room to fill or drain. The core average can be within bounds while an individual zone has little room to move. Numerical convergence, controller headroom and terminal game status are separate readings.

See [operating limits and score](../manual/score.md) for game outcomes and [the solver](numerical-model.md) for the interval approximation.
