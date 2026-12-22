# Independent microscopic-library sensitivity

The [paired table](../../data/comparisons/independent-lattice.json) compares two DRAGON 5.1 CFC-CELL histories at each of two depletion resolutions. The independent variable is the library and associated data treatment. Both calculations use the same transport code. This comparison cannot establish an experimental bias or uncertainty.

The upstream [37-element procedures](https://github.com/Ahmed-Naceur/DRAGON5/tree/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/CFC-CELL_proc) keep fuel at 960.15 K, coolant at 562.15 K and moderator at 346.15 K. Fuel is 0.711 wt% U-235 in uranium. Both histories use 31.9713 MW/t, the same logarithmic time grid through 30 MWd/kg, NXT tracking, SHI self-shielding and B1 critical spectrum. Integrate k-infinity with piecewise linear interpolation in each run's reported burnup through 2064 / (19.1 × 15) MWd/kg. Small differences in actual burnup follow from the depletion calculations.

## Results

| Data | Steps | Mean k∞ through 7.204188 MWd/kg | Discharge at 1.045 (MWd/kg) | Discharge at 1.040 (MWd/kg) |
| --- | ---: | ---: | ---: | ---: |
| E6MLIB | 14 | 1.0521553 | 8.2389 | 8.9546 |
| IAEA69 | 14 | 1.0487727 | 7.7481 | 8.4643 |
| E6MLIB | 32 | 1.0522589 | 8.2004 | 8.8863 |
| IAEA69 | 32 | 1.0488704 | 7.7330 | 8.4155 |

At the target discharge, changing libraries reduces mean k∞ by 0.003389 on the 32-point grid. The corresponding reduction on the 14-point grid is 0.003383. The shift persists under grid refinement. This is a lattice comparison. The effect on full-core reactivity depends on spatial fluxes, leakage, feedback and the device model.

## Library mapping and limitations

- The 89-group E6MLIB control uses WIMSAECL. The 14-point rerun reproduced every stored value in the shipped reference branch at nine significant figures. The 32-point control comes from [the prior depletion comparison](../../data/comparisons/depletion-study.json).
- The 69-group IAEA69 WLUP calculations use WIMSD4. The converter replaces the library and nuclide identifiers in LIBRY only. It follows the upstream [MicWUC example](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/proc_LZC/MicWUC.c2m) and the [IAEA WIMS-D library report](https://nds.iaea.org/wimsd/download/tecdocdraft_old.pdf). The separate Zr, Fe, Cr and Ni isotope mass percentages in each alloy are summed for elemental evaluations. Carbon in the dilute gap uses the available graphite evaluation 2012. The depletion chain, thermal kernels and library masses can differ. Both decks retain the same declared enrichment, material densities, temperatures and water purities.
- The macrolibraries share a 10 MeV upper boundary and a 0.625 eV group split. The lower energy cutoff is 0.00001 eV for IAEA69 and 0.0002 eV for E6MLIB. Each branch records its own limits. Read the EDI MACROLIB directly. Auxiliary CPO conversion reports unrecovered reaction fields outside the exported set.
- The reference and control branches use 32 points. Their names ending in 14 use the coarser grid. The table includes critical buckling, two-group cross sections, diffusion coefficients and homogenized Xe-135, Sm-149 and Np-239 densities. There are no local perturbation branches for this comparison. Never apply E6MLIB feedback as if calculated with IAEA69.

## Reproduce

Use Linux, Python 3.10+, and the same pinned build and library archive as the [bundle library](bundle-library.md). Set ROOT to a directory containing Dragon/src/Dragon, Dragon/data, E6MLIB and IAEA69. Set RUN to an unused directory. Run from the repository root.

```sh
python3 tools/BundleLibrary/generate.py "$ROOT/Dragon/src/Dragon" "$ROOT/Dragon/data" "$ROOT/E6MLIB" "$RUN/control" --cases 1
python3 tools/IndependentLattice/generate_iaea.py "$ROOT" "$RUN/iaea"
python3 tools/IndependentLattice/generate_iaea.py "$ROOT" "$RUN/fine" --steps 32
python3 tools/IndependentLattice/compare.py "$ROOT" "$RUN" data/comparisons/independent-lattice.json
python3 -m unittest discover -s tools/IndependentLattice
```

The checker requires pinned library hashes, intact generated decks and normal DRAGON termination. It rejects a mismatched grid, failed two-group reaction balance or critical-spectrum error above 0.00001. Keep raw logs and RESULT files with the study. The game needs no microscopic library.
