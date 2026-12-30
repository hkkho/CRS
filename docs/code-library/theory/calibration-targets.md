# Physics & calibration targets

These targets and benchmarks describe the default CRS game profile. The equilibrium fit uses the DRAGON reference fuel library, all 14 liquid zones at 50% fill, a 0.68 m radial heavy-water slab reflector and a 0.22 m axial extrapolation distance at each end. The browser uses the shipped fit as its reference, and a seeded run starts with a perturbed inventory. [Profile](../../../data/profiles/bundle37.json) · [Shipped cycle](../../../data/profiles/bundle37-cycle.json) · [Model and assumptions](../../physics/bundle-library.md)

## Equilibrium fuel cycle

| Quantity | Target or basis | Shipped result |
| --- | --- | --- |
| Core thermal power | 2,064 MWₜₕ | 2,064 MWₜₕ |
| Heavy-metal mass | 19.1 kg per bundle | 19.1 kg per bundle |
| Relative channel-power RMS error | ≤0.4% | 0.396% |
| Maximum absolute relative channel-power error | ≤3.2% | 3.058% |
| Reactivity magnitude | ≤0.01 mk | +0.00158 mk signed reactivity |
| Added thermal absorption (`gameThermalLossPerM`) | 0 m⁻¹ | 0 m⁻¹ |
| Peak channel power | ≤6.6 MW | 6.515 MW |
| Peak bundle power | ≤820 kW | 807.8 kW |
| Mean discharge burnup | Throughput-weighted fit output | 8.8400 MWd/kg heavy metal |
| Refuelling throughput | Fit output at full power | 12.2243 bundles/day |

Channel errors divide each channel's power by its own target and subtract one. The fit mirrors the scanned Rouben CANDU 6 half-core channel map and normalizes it to 2,064 MW. The source is a calculated channel-power map with 0.1 MW transcription granularity (2.5–3% on 3–4 MW peripheral channels) and no axial bundle targets. A mk is 0.001 in dimensionless reactivity, with reactivity defined as 1 − 1/k. [Channel map and provenance](../../physics/channel-power-study.md) · [Fit and acceptance checks](../../../src/ReactorSim.Core/Domain/PracticeBurnupCalibration.cs) · [Generator](../../../tools/BundleCycle/Program.cs)

The published typical CANDU 6 figures are 7.5 MWd/kg and 15 bundles per full-power day. At this game's fixed power and bundle mass, exactly 15 bundles/day would imply 7.2042 MWd/kg. The transport fit solves for criticality and channel shape with zero added thermal absorption, yielding the reported DRAGON E6MLIB equilibrium burnup and rate. [Fuel-cycle reference and calculation](../../physics/bundle-library.md#fuel-cycle-targets)

## Devices and neutron balance

| Audit quantity | Shipped slab cycle | Earlier offline circular fit |
| --- | ---: | ---: |
| Adjuster withdrawal worth | +15.436 mk | +14.872 mk |
| Liquid-zone span, empty minus full | +6.040 mk | +5.623 mk |
| Axial escape per 1,000 produced | 7.880 | — |
| Radial escape per 1,000 produced | 15.798 | — |
| Radial reflector capture per 1,000 produced | 1.525 | — |
| Total escape per 1,000 produced | 23.678 | 23.097 |
| Solver k | 1.00000158 | 1.00000086 |
| k reconstructed from neutron balance | 1.00000162 | 1.00000072 |

Worth is the change in reactivity between two solves with fuel exposure, local feedback and xenon held fixed. An earlier offline study used approximately 17 mk for adjusters and 7 mk for the zone span as tuning targets. The shipped profile uses the four-point burnup-interpolated 89-group E6MLIB transport supercell series (fresh, 3,600, 7,200, and 12,000 MWd/tHM) with 1D bidirectional pressure-tube coolant/fuel feedback, and its worths are audit outputs (re-equilibrated liquid-zone span is +6.041 mk). The circular comparison above used its own exposure fit and earlier fuel-side interface coefficients. [Offline worth targets](../../physics/bundle-library.md#fit-against-a-specified-calculation-target) · [Depleted supercells](../../physics/device-depleted.md) · [Circular fit](../../physics/circular-time-average.md)

The net radial loss is 17.323 per 1,000, combining escape and capture. The balance divides neutron production by active-core absorption plus net radial and axial losses. The audit permits a difference of up to 0.00001 in k between the independent balance and solver. The published CANDU 6 balance gives about 29 escapes per 1,000 produced, a comparison with different geometry and group definitions. [Reflector model](../../physics/reflector.md) · [Audit implementation](../../../tools/BundleCycle/CycleAudit.cs) · [Published leakage comparison](../../physics/bundle-library.md#fit-against-a-specified-calculation-target)

## Xenon calibration

| Equilibrium audit at nominal power | Shipped cycle |
| --- | ---: |
| Mean DRAGON reference Xe-135 density | 1.01795 × 10²⁰ atoms/m³ |
| Mean live Bateman equilibrium Xe-135 density | 9.70054 × 10¹⁹ atoms/m³ |
| Largest relative drift after three hours at fixed equilibrium flux | 5.35 × 10⁻¹⁶ |
| Capture change from reference replacement, per 1,000 neutrons produced | −0.484 |
| Equilibrium xenon worth, with minus without live Xe-135 | −25.716 mk |

The audit averages DRAGON's tabulated density over each bundle position's exposure interval and weights both density summaries by fuel-node volume. The live equilibrium uses the same solved fission rates and fluxes as the three-hour Bateman check. Core interpolates burnup-tabulated DRAGON EDI microscopic Xe-135 capture, fission yields, and fission heating (`bundle37-poison-audit.json`, worth scale 1.0) across 0–30 MWd/kgHM; the 4.7% lower core-wide mean reflects the lower core-average specific power (`23.70 MW/tHM`) and flux shape relative to DRAGON's `31.97 MW/tHM` reference. The frozen worth calculation removes live Xe-135 absorption from both groups while holding the remaining coefficients fixed and solving for the new flux. [Reference data and capture coefficients](../../physics/bundle-library.md#starting-conditions) · [Bateman integration](../../../src/ReactorSim.Core/Domain/PracticeXenonContracts.cs) · [Audit implementation](../../../tools/BundleCycle/CycleAudit.cs)

The spatial oscillation benchmark below used seed 1001 in the historical synthetic v11 model. The step-size comparison gives the sensitivity of that experiment. The KNS natural-uranium study reports damping of −0.02635 h⁻¹ for a different perturbation and regional power metric. On the shipped DRAGON profile, `ShippedDragonProfileSpatialXenonTransientStaysDamped` verifies that an off-centre refuelling perturbation over 24 hours (eight 3-hour steps) stays damped under RRS regulation (<3% peak zone tilt, <1.5% at 24 h). [Historical xenon benchmark and literature](../../physics/xenon-calibration.md)

| Historical seed 1001 result | Hourly steps | 15-minute steps |
| --- | ---: | ---: |
| Held-split period | 25 h | 22–24 h |
| Released period | 25–26 h | 22–25 h |
| First released same-side damping estimate | −0.074 h⁻¹ | −0.098 h⁻¹ |
| Equilibrium xenon worth | −27.75 mk | −27.75 mk |

## Gameplay limits and score

| Reading | Equilibrium fit | Time-based game |
| --- | --- | --- |
| Peak channel power | ≤6.6 MW | ≤7.1 MW instantaneously |
| Peak bundle power | ≤820 kW | ≤900 kW instantaneously |
| Liquid-zone fill | 50% in each zone | 10–90% mean across all 14 zones |
| Global axial tilt | — | −20% to +20% |
| Peak channel ripple | Each solved channel power sets its reference | Below 1.08 for maximum ripple points |

The game checks the operating limits after a fuel move and at the end of a step. Peak ripple is the largest ratio of current channel power to that channel's reference. It earns 0.50 points per simulated hour below 1.08, 0.25 from 1.08 through 1.10, and zero above 1.10. In the recorded Chromium 151 desktop benchmark, seeds 1001–1003 started at 1.099–1.113 peak ripple and completed all nine sampled three-hour steps in 1.40–5.00 seconds each. [Limits and scoring](../manual/score.md) · [Desktop benchmark and reproduction](../../physics/bundle-library.md#browser-performance)

## Reproduce the equilibrium audit

Run from the repository root. The audit reads the shipped exposure cycle and solves it again without writing to the profile. The generator separately refits the cycle and checks the power and criticality criteria. [BundleCycle source](../../../tools/BundleCycle/Program.cs)

```sh
dotnet run --project tools/BundleCycle -c Release -- --audit
```
