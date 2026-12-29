# Circular reflector time average

The recorded offline fit reached the channel and criticality targets at 2064 MW with all 14 zones half full. It predicted 12.61 bundles/day against a goal of 15. The current [DRAGON game profile](bundle-library.md) uses the slab reflector and its own fitted cycle.

![Channel maps and power profiles](circular-fit.png)

See the [depletion and device study](depletion-study.md) for a repeat with 32 depletion points and an independent fit at 15 bundles/day.

## Reproduce

Run from the repository root with a new output filename for each trial.

```sh
dotnet run --project tools/BundleCycle -c Release -- --circular study.csv 0.22 0.22 4
```

The [saved fit](../../data/comparisons/circular-time-average.csv) contains the 380 circularFit rows. Each includes the normalized target, model power, discharge burnup and 12 physical bundle powers. The [target transcription](channel-power-study.md) comes from a scanned, calculated channel map. Its precision limits interpretation of small differences and it provides no axial validation.

## Boundary model

The transverse mesh clips shared two-group moderator cells to a 3.795 m radius around the stepped fuel lattice. It covers 14.217132 m² of moderator with 23.844688 m of outer Marshak boundary. Neutrons can leave one channel and return to another. The solver precomputes 120 responses for 60 peripheral channels and two groups, then reuses them independently in each of 12 planes. The current interface uses the fresh DRAGON reference diffusion coefficients by default. The measurements below used the earlier synthetic fuel-side coefficients of 0.015 and 0.0075 m. The whole-core neutron balance includes the moderator return currents.

The [axial ends](axial-ends.md) use separate equivalent heavy-water layers. The model omits axial transport in the outer moderator and coupling around the corners. The circular operator supports forward studies only.

## Comparison

All runs use unscaled device supercell increments. The first three hold exposure fixed. The last adjusts global and individual discharge burnups with zero added loss.

| Case | k_eff | Channel RMS | Peak MW | Peak bundle kW |
|---|---:|---:|---:|---:|
| Independent radial slabs | 1.00979894 | 8.36% | 7.312 | 829.8 |
| Circular radial mesh | 1.01024316 | 6.76% | 7.191 | 815.66 |
| Circular mesh and equivalent ends | 1.01043879 | 6.81% | 7.205 | 807.65 |
| Both boundaries after fit | 1.00000086 | 0.492% | 6.510 | 799.19 |

The independent balance gives k_eff 1.00000072 with 23.097 escapes per thousand produced. All 4,560 powers replay exactly. The mean discharge burnup is 8.573 MWd/kg. G02 and G21 reach the 12 MWd/kg ceiling. G21 has the largest relative error at 1.452%. Frozen adjuster and zone worths are 14.872 and 5.623 mk respectively.

The 14 reference powers in mapping order, in MW, sum to 2064 before rounding.

```text
132.198  133.103  175.098  151.983  175.021  132.869  131.727
132.869  131.727  175.098  151.983  175.021  132.198  133.103
```

Doubling radial resolution to eight subdivisions gives 0.412% RMS, 1.492% maximum error, a 799.57 kW peak and 12.62 bundles/day. At four subdivisions, refitting with 0.12 or 0.32 m per end gives 811.31 or 789.12 kW respectively. The nominal 800 kW check depends on an uncertain end response.

Two native Release runs measured three warmed fixed-exposure solves per case. The slab medians were 417 and 419 ms, versus 452 and 435 ms for both new boundaries. Setup took about 0.33 s once. The fit took 23 passes and 9.3 s. Browser solve speed remains unmeasured for this offline option.
