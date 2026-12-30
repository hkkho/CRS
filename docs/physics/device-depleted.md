# E6MLIB supercells at two exposures

[Fresh](../../data/comparisons/device-e6-fresh.json) and [irradiated](../../data/comparisons/device-depleted.json) calculations use the same 89-group E6MLIB, bundle geometry, composition convention, temperatures, densities and power as the reference CFC-CELL branch. The 0.625 eV split and 0.0002 eV lower energy boundary match the basic lattice. Both paired states share the same irradiated fuel in each comparison. The device does not alter the depletion history.

## History and geometry

The [history driver](../../tools/DeviceSupercell/history.py) uses the [CFC-CELL example](https://github.com/Ahmed-Naceur/DRAGON5/tree/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/CFC-CELL_proc) with 32 points to 30000 MWd/t at 31.9713 MW/t. It retains the schedule through point 22 near 3064 MWd/t, then advances directly to 3600 MWd/t. FRESH and BFILE store complete shielded microlibs at the initial and final points, preserving each fuel ring's nuclides, including xenon and other fission products. Both channels use the same four fuel mixtures and structural mixtures. Shielding comes from the unperturbed basic lattice. DRAGON recomputes the three-dimensional flux and condensed data in each device geometry.

[Geometry and subtraction conventions](device-supercell.md) follow the earlier IAEA69 calculation with the following changes.

* The pressure tube and calandria radii use the reference CFC-CELL dimensions. Both guides and internal zirconium tubes use the CFC-CELL calandria alloy.
* The 70/19/11 Fe/Cr/Ni stainless proxy uses isotope mass fractions in the E6MLIB basis. The gas regions use near-void deuterium at 10⁻⁸ g/cm³ because this file lacks helium. Zone water uses 0.976 g/cm³ light water at 346.15 K.
* K-mode transport on the paired supercells uses the upstream coarse DIFC/TMT procedure. Diffusion coefficients are estimated from the transport-corrected group totals as in the fresh IAEA69 case. The basic lattice uses B1 leakage correction. The two discrete exposure samples cannot establish a general interpolation or quantify device-induced local burnup history.

Comparing the two E6MLIB files isolates exposure for the specified common conditions. Comparing either with the earlier IAEA69 calculation also includes changes in shielding, material states, geometry rounding and isotope treatment.

## Reproduction

Use a clean Linux directory containing Dragon/src/Dragon, Dragon/data and E6MLIB from the pinned [bundle library build](bundle-library.md). Run from this repository root. The driver creates new subdirectories under the specified build directory and refuses to overwrite runs.

```sh
ulimit -s unlimited
base="$HOME/candu-study"
python3 tools/DeviceSupercell/history.py "$base"
python3 tools/DeviceSupercell/matched.py "$base" fresh FRESH --workers 7
python3 tools/DeviceSupercell/matched.py "$base" depleted BFILE --workers 7
python3 tools/DeviceSupercell/export.py "$base/dev/fresh" data/comparisons/device-e6-fresh.json --matched
python3 tools/DeviceSupercell/export.py "$base/dev/depleted" data/comparisons/device-depleted.json --matched
python3 -m unittest discover -s tools/DeviceSupercell
```

## Results and checks

Each irradiated EDI state records 3600.00073 MWd/t at 112.600990 days. The bare supercell k of 1.04102015 is a point value, distinct from an integrated lattice mean or full-core k. Both device families use the same physical support volume and separate bare meshes.

| Whole-cell thermal absorption difference (1/m) | Fresh | Irradiated |
| --- | ---: | ---: |
| Empty zone minus bare | 0.0119291 | 0.0127250 |
| Full minus empty zone | 0.0577974 | 0.0573694 |
| Withdrawn adjuster minus bare | 0.0004904 | 0.0005340 |
| Inner segment minus withdrawn | 0.0297556 | 0.0315750 |
| Outer segment minus withdrawn | 0.0254832 | 0.0270503 |

All fourteen cases completed with reported external convergence. The largest absolute difference between flux k and k reconstructed from the condensed rates was 0.0000391 for fresh full water and below 0.0000013 in the irradiated set. The export checks common timestamps and inventory hashes within each set. Re-exporting the same raw files produced identical JSON. Sensitivity to transport mesh, angular order and intermediate exposures remains unquantified.

The [follow-up device audit](dragon-donjon-issue-audit.md#burnup-dependent-device-supercells) adds matched exposures and an offline interpolation comparison.
