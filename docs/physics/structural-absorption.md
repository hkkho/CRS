# Structural absorption and omitted materials

The 37-element lattice already includes sheath, pressure tube and calandria tube absorption. Adding a second bulk loss for these structures would count them twice. The available exports cannot assign the [offline IAEA69 excess of +5.926 mk](iaea-time-average.md) to missing materials. They report whole-cell reaction coefficients without a capture breakdown by material.

## Which calculation includes what?

| Calculation | Structural treatment |
|---|---|
| Default browser game | Authored two-group coefficients and device overlays. No material inventory can be inferred from the fitted coefficients. |
| [Playable DRAGON profile](bundle-library.md) | Homogenized E6MLIB lattice, authored adjuster and zone overlays, and a fitted thermal loss of 0.01283452 m⁻¹. The loss has no material attribution. |
| [Matched IAEA69 study](iaea-time-average.md) | Homogenized IAEA69 lattice and signed device changes including permanent structures. The study disables authored device overlays and uses no fitted loss. |

Run `dotnet run --project tools/BundleCycle -c Release -- --audit` from the repository root. With the [shipped exposure map](../../data/profiles/bundle37-cycle.json) and half-filled zones, the uncorrected playable profile gives k = 1.02705732. Independent neutron balance gives 1.02705736. The fitted loss brings k to 0.99999997. This checks arithmetic for the modelled terms. A material absent from both sides of the check would pass it.

## Channel materials and alloy weights

The pinned [geometry](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/CFC-CELL_proc/GEOMTY.c2m) and [mixture definitions](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/CFC-CELL_proc/LIBRY.c2m) place fuel rings 6–9 inside sheath 10. Mixtures 1–5 cover coolant, pressure tube, carbon/oxygen annulus gas, calandria tube and moderator. The [IAEA69 adapter](../../tools/IndependentLattice/generate_iaea.py) combines zirconium, niobium, iron, chromium and nickel isotopes by element where present. It retains trace B-10 separately.

| Structure | Listed wt% including B-10 | Unassigned percentage points | Relative weight multiplier |
|---|---:|---:|---:|
| Pressure tube | 99.9516733 | 0.0483267 | 1.00048350 |
| Calandria tube | 98.4990460 | 1.5009540 | 1.01523826 |
| Sheath | 98.4990463 | 1.5009537 | 1.01523826 |

[LIBINP](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/src/LIBINP.f#L755-L759) calls [LIBCON](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/src/LIBCON.f#L56-L83) with the specified mixture density. It divides each listed weight by their sum when computing number densities. The last column is 100 divided by that sum. Rescaling every entry to total 100 would leave the composition unchanged apart from rounding. Tin has no explicit entry. The deficits alone cannot establish the identity or quantity of any omitted constituent.

## Permanent device structures

These changes in net absorption come from subtracting the indicated states in the [depleted IAEA69 export](../../data/comparisons/device-iaea-depleted.json), following [the increment definitions](../../tools/DeviceSupercell/increments.py). Units are m⁻¹ over the whole supercell.

| Change | Positive minus negative | Fast | Thermal |
|---|---|---:|---:|
| Empty assembly | zoneEmpty − bare | 0.000417268 | 0.012117438 |
| Added water | zoneFull − zoneEmpty | 0.000706932 | 0.055932068 |
| Guide | adjusterEmpty − adjusterBare | 0.000111153 | 0.000475393 |
| Inner steel | adjusterInner − adjusterEmpty | 0.001025817 | 0.030805637 |
| Outer steel | adjusterOuter − adjusterEmpty | 0.000882009 | 0.026392565 |

[Core](../../src/ReactorSim.Core/Domain/DeviceSupercell.cs) applies the empty assembly throughout each compartment and adds water over the filled portion. Inserted segments use inserted minus bare, which already includes the guide. Withdrawn positions and the regions beyond the steel retain the guide within the fuel mesh. The [matched geometry](../../tools/DeviceSupercell/matched.py) uses calandria alloy as a tube proxy. The empty assembly includes gas, line water and moderator displacement. Its increment cannot be interpreted as metal capture alone.

## Unresolved materials

* The radial pin model has no separate pellet gap, end plugs, end plates, bearing pads or inter-element spacers. Check what the effective sheath dimensions and density already represent before adding hardware.
* The [radial reflector](reflector.md) uses moderator data. Vessel metal, guide extensions outside the fuel mesh and separate instrumentation penetrations have no explicit material regions.
* The [axial ends](axial-ends.md) approximate neutron return with equivalent water. Steel, light water, lattice tubes and end fittings lack separate responses. Changing the boundary also changes leakage.

To isolate an omission, first establish its composition, occupied volume and displaced material. Compare matched transport cases with the same history and group boundaries, then repeat the nominal-rate solve without refitting a loss term. Until those comparisons exist, the sign and magnitude of the combined bias remain unresolved.
