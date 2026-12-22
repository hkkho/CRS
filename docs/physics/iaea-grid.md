# IAEA69 lattice feedback grid

The [study table](../../data/comparisons/iaea-study.json) contains 288 two-group states for the offline time-average calculation. The [independent library comparison](independent-lattice.md) explains the microscopic data and isotope mapping. The reference rows reproduce the 32-point IAEA69 calculation exactly.

## Transport histories

The generator uses CFC-CELL with a common reference depletion at 31.9713 MW/t, 960.15 K fuel and moderator density 1082.88 kg/m³. At every exposure, FLUXP recovers the four irradiated fuel mixtures (6–9) from the same BFILE. It then repeats shielding, transport and condensation with perturbed fuel temperature and moderator density. All eight branches share the reference EFILE and BFILE. This approximates the instantaneous response to state changes. Irradiation history remains fixed, so the table cannot represent long-term changes in depletion due to those perturbations.

| Fuel temperature | 758.016 kg/m³ | 1082.88 kg/m³ | 1191.168 kg/m³ |
|---|---|---|---|
| 303.15 K | coldFuelDiluteModerator | coldFuel | coldFuelDenseModerator |
| 960.15 K | diluteModerator | reference | denseModerator |
| 2073.15 K | hotFuelDiluteModerator | hotFuel | hotFuelDenseModerator |

The two-group structure starts at 10 MeV, splits at 0.625 eV and ends at 0.00001 eV. The table covers the nine coordinates used by the runtime feedback lookup. Separate specific-power histories and other optional perturbations are outside this export. This study does not independently validate the local temperature or density response to power.

## Structural materials

The pressure tube, calandria tube and sheath entries in the pinned CFC-CELL source, including B-10, total 99.9516733, 98.4990460 and 98.4990463 wt% respectively. The adapter sums isotope weights by element using decimal arithmetic. It preserves these original totals without inventing additional materials. It verifies each elemental sum and maps Zr, Nb, Fe, Cr and Ni to IAEA69 identifiers 91, 93, 2056, 52 and 58 respectively. The resulting LIBRY procedure matches the one used in the independent reference calculation byte for byte.

## Reproduction

Run in Linux from the repository root using the pinned DRAGON build and microscopic library described in the [independent lattice setup](independent-lattice.md). Choose new run directories. The reference must retain both checkpoints and the original inputs.

```sh
ulimit -s unlimited
base="$HOME/candu-study"
ref="$base/independent/fine"
python3 tools/IndependentLattice/generate_iaea.py "$base" "$ref" --steps 32
python3 tools/IndependentLattice/grid.py "$base" "$ref" "$base/grid" --workers 8
python3 tools/IndependentLattice/grid.py "$base" "$ref" "$base/grid" --export data/comparisons/iaea-study.json
python3 -m unittest discover -s tools/IndependentLattice
```

The [exporter](../../tools/IndependentLattice/grid.py) checks the input procedures and decks, the microscopic library and checkpoint hashes, actual temperatures, densities and purities echoed by DRAGON, normal termination and group ordering. It requires consistent burnup, Xe-135, Sm-149 and Np-239 inventories, distinct branch responses, and reconstruction of the reported infinite-medium multiplication factor and critical spectrum within 0.00001. The tests also exercise interpolation inside all four quadrants.

## Independent feedback check

The [holdout calculation](../../data/comparisons/iaea-holdout.json) solves the transport problem at 1100 K fuel and 1060 kg/m³ moderator at all 32 exposures. The history and inventory match the grid. None of these state points enters the interpolation table. Maximum absolute deviation in the interpolated k∞ field is 0.001298. The separate full-core calculation interpolates group constants, so this value cannot be applied directly to core reactivity.

| Coefficient | Maximum absolute relative deviation |
|---|---:|
| Fast / thermal diffusion | 0.529% / 0.713% |
| Fast / thermal absorption | 0.115% / 0.090% |
| Fast / thermal fission | 0.013% / 0.125% |
| Fast / thermal neutron production | 0.016% / 0.125% |
| Downscatter / upscatter | 0.089% / 0.895% |

These deviations test one hot, dilute-moderator state at the exposure knots. They do not bound interpolation error throughout the grid or between burnup points. The moderator density is below the example game's local feedback range.

```sh
python3 tools/IndependentLattice/grid.py "$base" "$ref" "$base/holdout" --holdout
python3 tools/IndependentLattice/grid.py "$base" "$ref" "$base/holdout" --holdout --export data/comparisons/iaea-holdout.json
```
