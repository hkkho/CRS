# Active two-group diffusion solver

This document describes the active `ReactorSim.Core` spatial solver. The browser
displays observations from one `GameSession` over a 380-channel by 12-position
topology.

The active pack is the project-authored compact coefficient table used by the
game. Its values, units, material rows, topology, and solver policy are part of
the deterministic runtime contract.

## Pack and fresh material row

The embedded pack has data-pack version
`candu6-two-group-diffusion-v1-xenon-v11-bundle-mass-v12`, units profile
`SI-v1`, energy-group order `fast, thermal`, model ID
`candu6-two-group-full-core-diffusion-v1`, and solver ID
`spatial-eigen-jacobi-v1`. The `NAT-U-SYNTHETIC` table is queried at the first
row, whose burnup is exactly `0 J/kg_HM`.

The fresh row contains the following material values. Group 1 is fast and
group 2 is thermal.

| Quantity | Value | Units | Role |
| --- | ---: | --- | --- |
| `Sigma_a1` | `0.30` | m^-1 | Fast absorption |
| `Sigma_a2` | `0.16` | m^-1 | Thermal absorption |
| `Sigma_f1` | `0.035` | m^-1 | Fast fission rate for power |
| `Sigma_f2` | `0.1545382857142857` | m^-1 | Thermal fission rate for power |
| `nuSigma_f1` | `0.0856539290262777` | m^-1 | Fast neutron production |
| `nuSigma_f2` | `0.37819461018325856` | m^-1 | Thermal neutron production |
| `Sigma_s12` | `0.200` | m^-1 | Fast-to-thermal downscatter |
| `chi1` | `1.0` | dimensionless | Fast fission spectrum fraction |
| `chi2` | `0.0` | dimensionless | Derived as `1 - chi1` |
| `E_fission` | `3.204353268e-11` | J/fission | Power conversion |

The pack node volume is `V = 0.04044276185625 m^3`. The following conductances are used by the 380-channel by 12-position model. Interior values come directly from the pack; boundary values are calculated from its geometry and interior conductances.

| Face relation | Group 1 | Group 2 | Units |
| --- | ---: | ---: | --- |
| Axial interior edge | `0.0024728365384615383` | `0.0012364182692307692` | m^2 |
| Transverse interior edge | `0.0074295` | `0.00371475` | m^2 |
| Radial circle face at distance d (m) | `0.0074295 * 0.28575 / d` | `0.00371475 * 0.28575 / d` | m^2 |
| Axial extrapolated zero-flux face | `0.0026190440233080296` | `0.0013095220116540148` | m^2 |

The [geometry calibration](../../data/calibration/diffusion-v10/README.md) uses effective fast and thermal diffusion coefficients of 0.015 m and 0.0075 m. The radial circle radius is 5.55 m. Each exposed face uses the distance from its node centre to the circle along the outward X/Y ray. See the [xenon calibration](xenon-calibration.md) for capture, worth and neutron production.
See [calibration provenance](calibration-provenance.md) for the source geometry,
device absorption, fitted boundary leakage, and the included xenon reference.

## Live 380 × 12 design

The live game maps every `(channel, position)` pair to one diffusion node, for
`380 × 12 = 4560` nodes. The bundle inventory remains present at every node so
that identity, burnup, refuelling, and presentation state stay aligned with
the spatial solve.

When developer geometry commands set `hasFuel = false`, the solver keeps the inventory record
but replaces the fuel coefficient row with the explicit moderator row below.
The zero fission terms make the configured cell carry no fission source or
local power; its flux still participates in leakage and downscatter.

| Quantity | Nonfuel value | Units | Role |
| --- | ---: | --- | --- |
| `Sigma_a1` | `0.025` | m^-1 | Fast absorption |
| `Sigma_a2` | `0.012` | m^-1 | Thermal absorption |
| `Sigma_f1`, `Sigma_f2` | `0`, `0` | m^-1 | No local fission power |
| `nuSigma_f1`, `nuSigma_f2` | `0`, `0` | m^-1 | No local neutron production |
| `Sigma_s12` | `0.080` | m^-1 | Fast-to-thermal downscatter |
| `chi1`, `chi2` | `1.0`, `0.0` | dimensionless | Fission spectrum row |
| `E_fission` | `1.0` | J/fission | Inactive power conversion |

Reflective face selections are also part of the live design. A selected outer
face is retained as an explicit reflective boundary with zero boundary
conductance. A selected interior face removes the shared neighbor edge and
creates reciprocal reflective boundary records on both cells, so the leakage
term is zero from either side. Unselected outer faces remain vacuum boundaries;
unselected interior faces retain their reciprocal neighbor edge. The game
builds and solves a candidate topology, stencil, coefficient binding, and
equilibrium projection before committing the design as one transaction.

The fixed one-cell model described below is a Core benchmark for these same
operator and boundary records. It is not a second browser reactor or a
separate game mode.

## Finite-volume operator

For node `i`, group `g`, flux `phi_g,i`, volume `V_i`, interior neighbors
`j`, and explicit boundary faces `b`, Core applies the matrix-free operator

```text
L_1(phi_1)_i = (Sigma_a1_i + Sigma_s12_i) * phi_1,i
  + (1 / V_i) * [ sum_j C_1,ij * (phi_1,i - phi_1,j)
                 + sum_b C_1,ib * phi_1,i ]

L_2(phi_2)_i = Sigma_a2_i * phi_2,i
  + (1 / V_i) * [ sum_j C_2,ij * (phi_2,i - phi_2,j)
                 + sum_b C_2,ib * phi_2,i ]
```

`C` is a two-group conductance in m^2. The interior term is the reciprocal
edge current contribution. A vacuum boundary contributes its conductance times
the node flux. A reflective boundary contributes zero. At nonreflective axial ends, flux is
extrapolated to zero 0.22 m beyond the end face. With cell length
`h = 0.4953 m`, `D_g = C_interior,g h^2/V` and `A = V/h`, the node-centred end
conductance is `C_end,g = D_g A/(h/2 + 0.22 m)`. Every removal and
leakage term has the same volumetric source units after division by volume.

The fission production source is

```text
F_i = nuSigma_f1_i * phi_1,i + nuSigma_f2_i * phi_2,i
```

The two-group eigenproblem solved by Core is

```text
L_1(phi_1)_i = chi1_i * F_i / k

L_2(phi_2)_i = Sigma_s12_i * phi_1,i + chi2_i * F_i / k
```

There is no upscatter term in this active model. `Sigma_f` is used for the
fission power rate, while `nuSigma_f` is used for neutron production and the
eigenvalue source. The two fields are deliberately kept separate.

## Inner solve and outer eigen iteration

For each group and node, Core forms the positive Jacobi diagonal

```text
D_1,i = Sigma_a1_i + Sigma_s12_i
        + (sum_j C_1,ij + sum_b C_1,ib) / V_i

D_2,i = Sigma_a2_i
        + (sum_j C_2,ij + sum_b C_2,ib) / V_i
```

It then performs the deterministic Jacobi correction

```text
phi_g,i^(m+1) = phi_g,i^m
  + [ S_g,i - L_g(phi_g^m)_i ] / D_g,i
```

where `S_1 = chi1 * F / k` and
`S_2 = Sigma_s12 * phi_1 + chi2 * F / k`. The inner iteration accepts when
the infinity norm of `L(phi) - S` is at most the absolute tolerance or when the
relative value is at most the relative tolerance. The relative denominator is
the maximum over rows of `abs(L(phi)) + abs(S)`; a zero denominator gives a
relative residual of zero. Non-finite residuals fail the solve.

The outer `SpatialEigenSolve` starts with a positive eigenvalue and a unit
flux seed when the caller does not supply a warm start. The iteration normalizes
either supplied or default initial flux to the target power before the first
outer step. Each outer step:

1. Computes `F` from the current normalized flux.
2. Solves group 1 with the fission source divided by the current `k`.
3. Builds the group 2 source from downscatter and the fission spectrum.
4. Solves group 2.
5. Computes volume-weighted neutron production for the trial and current
   states and updates

   ```text
   k_new = k_old * (sum_i V_i * F_trial_i) /
                    (sum_i V_i * F_current_i)
   ```

6. Computes the trial fission power and scales both trial flux groups by

   ```text
   alpha = target_power_w / P_trial
   phi_new = alpha * phi_trial
   ```

   with

   ```text
   P = sum_i V_i * E_fission_i
                    * (Sigma_f1_i * phi_1,i + Sigma_f2_i * phi_2,i)
   ```

7. Re-evaluates the normalized state and records the eigenvalue change,
   source-shape change, eigen-equation residual, and power-balance error.

The outer result is converged only when the eigenvalue absolute or relative
criterion is satisfied and all of residual, source-shape, and power-balance
criteria are satisfied. A nonconverged result has no usable final state.

The embedded pack stores the normal runtime policy: Jacobi absolute residual
`1e-11`, relative residual `1e-7`, 128 inner iterations, outer `k` tolerances
`2e-7` and `2e-6`, residual tolerance `2e-5`, source-shape tolerance `1e-5`,
power-balance tolerance `1e-12`, and 1600 outer iterations. The fixed
single-cell benchmark uses the same solver implementation with tighter
acceptance settings: `1e-13` inner absolute and relative residual tolerances,
`1e-12` for each outer metric, 2048 inner iterations, and 256 outer
iterations.

## Fixed one-cell Core benchmark

For the fresh row and six reflective faces, every leakage term is zero. The
operator therefore reduces to

```text
L_1 = (0.30 + 0.20) * phi_1 = 0.50 * phi_1
L_2 = 0.16 * phi_2
```

Because `chi1 = 1` and `chi2 = 0`, the thermal equation gives

```text
phi_2 / phi_1 = Sigma_s12 / Sigma_a2
                = 0.200 / 0.16
                = 1.25
```

Substitution into the fast equation gives the infinite-medium eigenvalue

```text
k_inf = (nuSigma_f1 + nuSigma_f2 * (phi_2 / phi_1)) /
        (Sigma_a1 + Sigma_s12)
      = (0.0856539290262777 + 0.37819461018325856 * 1.25) / 0.50
      = 1.1167943835107017
```

The one-watt normalization is computed from the actual `Sigma_f`, energy, and
volume values:

```text
1 W = 0.04044276185625 m^3 * 3.204353268e-11 J/fission
     * (0.035 * phi_1 + 0.1545382857142857 * phi_2)
```

The resulting fluxes are
`phi_1 = 3.38185376172163e12 n/m^2/s` and
`phi_2 = 4.22731720215204e12 n/m^2/s`. These values are an analytic check on
the assembled one-cell equations. Core regression tests independently run
`SpatialEigenIteration` and `SpatialEigenSolve` and compare their result.

## Actual Core result

The passing `SingleCellReflectiveDiffusionFixtureTests` verify:

| Result | Value |
| --- | ---: |
| Status | `Converged` |
| Effective `k` | `1.1167943835107017` (10 decimal places) |
| Fast flux | Within `1e-11` relative of the analytic value |
| Thermal flux | Within `1e-11` relative of the analytic value |
| Total power | `1 W` |
| Relative residual infinity | At most `1e-12` |
| Relative power balance | At most `1e-12` |

`SingleCellReflectiveDiffusionFixture` is a Core regression benchmark for
the six-face reflective boundary assembly. It runs the same
`SpatialEigenIteration` and `SpatialEigenSolve` implementation used by the
live full-core session. Game publishes the accepted channel and bundle readings
from the live solve.

## Experimental lattice sensitivity grid

Load [the lattice grid profile](../../data/profiles/lattice-grid.json) in
**Custom physics**. This selects a reconstruction based on published
perturbations. The original illustrative curves remain available for
comparisons and replay. Core rejects simultaneous use of both models.

### Data and assumptions

[The 2018 Seoul National University thesis, section 3.1](https://s-space.snu.ac.kr/bitstream/10371/140599/1/000000151130.pdf)
reports a CANDU-6 lattice sensitivity calculation with a 0.625 eV group
boundary. Tables 3.1 and 3.2 separate a fuel/coolant mixture and moderator
for a density study. Table 3.8 gives percentage changes for a fuel
temperature increase from 960.2 to 965.2 K. These are separate numerical
experiments. The thesis modifies the fission spectrum for verification.
The grid transfers selected relative changes and keeps the game's spectrum.

The [CNSC description of the NESTLE-C library](https://www.cnsc-ccsn.gc.ca/eng/resources/research/technical-papers-and-articles/2019/serpent-based-group-cross-section-data-nestle-c/)
describes a larger set of fuel, reflector and device tables. The public
description did not supply a complete set of branch values for this grid.
The [DRAGON and DONJON study by Frenette](https://publications.polymtl.ca/1379/1/2014_EricFrenette.pdf)
describes interpolating lattice data for core calculations. This implementation
does not read a MULTICOMPO file or perform microscopic depletion.

The embedded game's burnup rows remain the nominal material data. Core
constructs four corner vectors per burnup knot, at two temperatures and
relative moderator number densities 0.99 and 1.01. The density interval is
an authored sensitivity range. It uses the thesis reference moderator number
density of 0.09792 atoms/(barn cm). Each corner holds seven increments in
m⁻¹. Core interpolates them in density, temperature and burnup using the
existing burnup bracket. The nominal point returns exactly zero increments.

| Quantity | Reconstruction |
| --- | --- |
| Fast and thermal fission | Apply the respective Table 3.8 fission percentage changes to each burnup row. |
| Fast and thermal neutron production | Apply the same relative fission changes to νΣf, retaining the pack's group yields. |
| Fast and thermal absorption | Split absorption into fission and capture. Apply the capture percentage changes separately, add moderator capture changes, then recombine. |
| Moderator capture | Estimate each group's share of capture from Tables 3.1–3.2 as moderator capture divided by total nonfission capture. Scale only this share with relative density. |
| Fast-to-thermal scattering | Combine the temperature increment with a linear density increment, assuming all downscatter is moderator-mediated as in the simplified density problem. |
| Leakage, spectrum, fission energy | Retain pack values. Total cross-section changes alone do not determine transport-corrected diffusion coefficients. |

The corner construction assumes additive perturbations, fixed moderator
shares and common relative temperature changes across burnup. It does not
resolve spectral interactions, additional isotopes, upscatter or changing
transport coefficients. The existing xenon replacement, poison, adjusters,
static absorbers and liquid zones remain separate from the grid. The
burnup-dependent capture baseline already includes reference xenon.

### Inputs and comparison

Set independent temperatures and relative densities at zero and twice
nominal mean node power under **Geometry and adjusters**. Core interpolates
the two inputs using the previous committed local power, holding the endpoints
outside that interval. Equal endpoints specify a uniform state. Without
prior power the first solve uses the midpoint. This mapping is an authored
scenario, not a fuel or moderator heat balance. The example spans 5 K and
relative densities 1.004 to 0.996. Inputs outside the grid are rejected.

Use the same build and seeds for both profiles. From the repository root,
run `dotnet run -c Release --project tools/CpuSpatialBenchmark -- data/profiles/lattice-grid.json`
and repeat with `data/profiles/local-response.json`. From the frontend
directory, run the [Pages latency script](../maintenance/hosting.md) with
`--verify-legacy --lattice-grid` and repeat with
`--verify-legacy --local-response`. The native timings cover the frozen
operator. Browser timings include constructing the field, zone trials and
command serialization. Different states can require different iteration
counts. Timings alone do not establish physical accuracy.

## Optional local response in Custom physics

For explicit two-way scattering, material-dependent leakage and transport-derived
fuel feedback, load the [37-element bundle profile](../../data/profiles/bundle37.json).
The [binding guide](bundle-library.md) describes the extended equations and
the branch-specific xenon reference. The illustrative controls below apply to
the original game fuel.

Load [the example profile](../../data/profiles/local-response.json) from
**Custom physics → Load profile**. The controls are under **Geometry and
adjusters**. Both feedback strengths and both insertion fractions default
to zero. The example uses both curves at full strength, a uniform thermal
absorption increment of 0.00001 m⁻¹ and left/right insertions of 0.25 and
0.125. These are synthetic sensitivity studies. No plant measurements,
transport-derived rod worths or thermal-hydraulic calibration are implied.

For a regulation event, Core reads the last committed power at each of the
4,560 nodes, divides by the committed mean node power and multiplies by the
configured thermal power multiplier. At this relative power it interpolates
between adjacent knots, holding the endpoints outside the table.

| Relative power | Fuel temperature proxy (K) | Relative moderator density |
| ---: | ---: | ---: |
| 0 | 550 | 1.004 |
| 0.5 | 725 | 1.002 |
| 1 | 900 | 1.000 |
| 1.5 | 1090 | 0.997 |
| 2 | 1300 | 0.993 |
| 2.5 | 1530 | 0.988 |
| 3 | 1780 | 0.982 |

The fuel response multiplies the burnup-dependent fast absorption by
`1 + 0.01 f (sqrt(T / 900 K) - 1)`. The density response multiplies
fast-to-thermal scattering by `1 + d (relativeDensity - 1)`. The sliders
`f` and `d` range from zero to one. Both factors equal one at nominal
mean power. These separable responses omit interactions between temperature,
density and burnup beyond scaling the existing coefficients. Moderator
poison adds a fixed thermal absorption to every cell, including nonfuel
cells. It has no depletion or transport model.

The time-average reference updates the factors alongside equilibrium xenon
and checks the change in local power. During play, all candidate zone fills
within an event share one prepared field. The next event sees the newly
committed power. This one-event lag saves a nested iteration but can delay
the response to large changes. A standalone diffusion solve without a prior
field uses nominal factors. Its numerical warm start never sets temperature.

The two static absorber footprints straddle the axial midplane at horizontal
offsets of ±3 pitches. Each covers one pitch by one bundle length, divided
equally across four adjacent cells per row. Insertion runs from +8 to −8
pitches. Multiplying the two group increments by the actual overlap with
each row conserves the integrated absorption increment as the tip crosses
cell boundaries. Rods add to fixed adjusters without moving fuel. They
remain fixed throughout a run. Shutdown dynamics are outside the model.

Compare native worker counts from the repository root using
`dotnet run -c Release --project tools/CpuSpatialBenchmark -- --regulated`
and repeat with `data/profiles/local-response.json` replacing `--regulated`.
Both runs freeze the regulated coefficients before timing. For complete
commands run the [Pages latency check](../maintenance/hosting.md) with and
without `--local-response` on the same build.

## Global neutron balance

After convergence, `SpatialSolveDiagnostics.NeutronBalanceRelative` reports
`abs(S - L) / S`. Here `S` is the volume-integrated neutron production rate
divided by the effective eigenvalue. The solver sums both groups' absorption
rates over cell volumes and adds outward boundary currents to obtain `L`.
Internal currents cancel between adjacent cells and downscatter transfers
neutrons between groups. Neither contributes to global loss.

This check is independent of normalization to the requested thermal power.
Opposite local errors can cancel in a global sum, so the existing local
residual and convergence tests still determine acceptance. A failed solve or
an unrepresentable balance returns null. Run
`dotnet run -c Release --project tools/CpuSpatialBenchmark` to inspect the
balance alongside warm and cold timings.

The two-cell test in `SpatialSolveTests` also checks the eigenvalue and
group flux ratio independently of the iteration. Two identical unit-volume
cells share an internal face and each has one vacuum end with conductance
0.4 for both groups. Symmetry makes the internal current zero. The thermal
balance gives a thermal-to-fast flux ratio of `0.1 / (0.2 + 0.4) = 1/6`.
Substituting that ratio into the fast balance gives
`k = (0.15 + 0.25 / 6) / (0.3 + 0.1 + 0.4) = 23/96`.
This exercises leakage that the reflective one-cell case omits.

## Interpretation boundary

The pack metadata, coefficient rows, conductances, and one-cell result define
the deterministic solver contract used by the game. The one-cell result is a
small regression check for the assembled equations; the live game result comes
from solving all 4560 nodes in the configured 380 × 12 topology.
