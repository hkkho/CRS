# Matched IAEA69 device supercells

The [fresh](../../data/comparisons/device-iaea-fresh.json) and [irradiated](../../data/comparisons/device-iaea-depleted.json) exports use DRAGON 5.1 with the same WIMSD4 IAEA69 library and [CFC-CELL isotope mapping](independent-lattice.md) as the basic lattice. Each export contains seven absolute whole-supercell states. The [signed differences and projection](device-integration.md) apply unchanged. Use the appropriate bare state for each geometry. The lower energy cutoff is 0.00001 eV and the split is 0.625 eV.

## Shared fuel history

The [checkpoint driver](../../tools/DeviceSupercell/history.py) uses the 32-point 31.9713 MW/t depletion schedule through the first 22 states. One additional step reaches 3.6 MWd/kgHM, approximately half the nominal discharge. It saves shielded microlibs at zero exposure and this endpoint. The two channels in each three-dimensional supercell have identical four-ring fuel inventories. All seven calculations at each exposure use the same checkpoint. Device insertion changes the three-dimensional flux and group condensation while leaving depletion and basic-lattice shielding fixed.

The first 22 exported rows match all 18 stored fields of the [independent reference history](../../data/comparisons/independent-lattice.json) at the precision of the ASCII export. The extra endpoint is 3600.00073 MWd/t with homogenized Xe-135 number density 1.11275905 × 10²⁰ m⁻³. The fresh checkpoint is captured only in the first iteration, after shielding. The exporter verifies identical inventory hashes and timestamps across the seven states for each exposure.

The [matched transport driver](../../tools/DeviceSupercell/matched.py) uses the same geometry, 0.976 g/cm³ light water and calandria alloy guide proxy as the [E6MLIB study](device-depleted.md). The 70/19/11 stainless proxy uses the IAEA69 elemental Fe/Cr/Ni evaluations. The zone gas uses IAEA69 helium-4 at 0.0014 g/cm³ following the [upstream zone procedure](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/proc_LZC/MicWULZC.c2m). The E6MLIB case used a near-void approximation. Library comparisons therefore include material representation differences.

One selected set of increments per core fit approximates the variation across local exposures. The two-group diffusion estimates still use transport-corrected totals. Both limitations carry into the inferred core worths.

## Reproduction

Use a clean Linux directory containing Dragon/src/Dragon, Dragon/data and the little-endian IAEA69 file from the [independent lattice study](independent-lattice.md). Run from the repository root.

```sh
ulimit -s unlimited
base="$HOME/candu-study"
python3 tools/DeviceSupercell/history.py "$base" --iaea
python3 tools/DeviceSupercell/matched.py "$base" fresh FRESH --iaea --workers 5
python3 tools/DeviceSupercell/matched.py "$base" depleted BFILE --iaea --workers 4
python3 tools/DeviceSupercell/export.py "$base/dev-iaea/fresh" data/comparisons/device-iaea-fresh.json --matched --iaea
python3 tools/DeviceSupercell/export.py "$base/dev-iaea/depleted" data/comparisons/device-iaea-depleted.json --matched --iaea
python3 -m unittest discover -s tools/DeviceSupercell
```
