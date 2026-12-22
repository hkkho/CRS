# Fresh 37-element DRAGON device supercells

[Seven calculated states](../../data/comparisons/device-supercell.json) support an offline test of incremental device properties. All seven ran with DRAGON 5.1.0, IAEA69, fresh natural uranium, no depletion and no critical spectrum correction. The support contains two parallel 37-element bundles and one vertical interstitial device. Dimensions are 57.15 cm across channels, 28.575 cm vertically, and 49.53 cm along the channels. Thus a homogenized change occupies **two lattice cells**. Preserve its volume integral when spreading it over the core mesh.

The [upstream Gentilly-2 LZC example](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/RegtestLZC_mccg.x2m) supplies 2-D fuel shielding and a coarse 3-D NXT geometry with MCCGT transport. The [procedures](https://github.com/Ahmed-Naceur/DRAGON5/tree/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/proc_LZC) specify 941.26 K fuel, 560.66 K coolant and 345.66 K moderator. The driver uses the first DIFC/TMT solution with 8 angular subdivisions and a tracking density parameter of 10. Each case is solved independently. EDI condenses the entire volume at 0.625 eV using its own flux.

[The increment table](../../data/comparisons/device-increments.csv) records each positive state minus its negative state. It separates permanent hardware from the moving water and steel. Add the guide and one steel segment for an inserted adjuster. The C# loader computes the equivalent difference directly from the seven states at full precision. The CSV is provided for inspection.

## Reference and inserted states

* Liquid zones use upstream type 32, with three scavenger and two feeder tubes. NO replaces the device with moderator. OUT retains helium, structure and water in the specified lines. IN fills the compartment with light water. The assembly increment is OUT minus NO. The moving water increment is IN minus OUT. Partial fill applies to the latter via vertical overlap.
* Adjuster radii follow [IAEA-TECDOC-1994, Table 10](https://www-pub.iaea.org/MTCD/Publications/PDF/TE-1994web.pdf#page=30). The geometry contains a steel shim, moderator, steel tube, moderator and zirconium alloy guide. The guide uses the example's calandria-tube mixture 4 as a proxy. Steel uses assumed 70/19/11 Fe/Cr/Ni by weight at 7.9 g/cm³. These are modelling choices. The withdrawn state retains the guide. The bare reference fills every device region with moderator. The outer segment changes shim and tube radii within the same envelope. The bare and withdrawn controls use the inner radial partitions.
* For an inserted adjuster relative to the basic lattice use the corresponding segment minus adjusterBare. For withdrawal retain adjusterEmpty minus adjusterBare. Do not also apply steel-area scaling. The two bare geometry families differ slightly in tracking, so each has its own reference.

| Inserted minus reference | ΔΣa fast (/m) | ΔΣa thermal (/m) | ΔνΣf thermal (/m) | ΔΣ fast to thermal (/m) |
| --- | ---: | ---: | ---: | ---: |
| Empty zone minus bare | 0.0004993 | 0.0113871 | 0.0010224 | −0.0082875 |
| Full minus empty zone | 0.0016594 | 0.0565765 | −0.0034936 | 0.1052232 |
| Withdrawn adjuster minus bare | 0.0001104 | 0.0004774 | 0.0000533 | −0.0005016 |
| Inner minus withdrawn | 0.0010231 | 0.0290720 | 0.0025196 | −0.0017527 |
| Outer minus withdrawn | 0.0008790 | 0.0248998 | 0.0022107 | −0.0015056 |

The file stores absolute SI coefficients so the differences remain auditable. Absorption, fission, neutron production and scattering come directly from EDI. The K calculation has no DIFF record. The exporter estimates diffusion in metres as 0.01 / [3 (NTOT0 − TRANC)] from the group totals and WIMS transport corrections in inverse centimetres. This approximation needs separate validation. The IAEA69 lower energy cutoff is 0.00001 eV versus 0.0002 eV for the game's E6MLIB fuel library. The fuel histories, moderator purity, transport library and spectrum treatment also differ. Applying these differences to irradiated E6MLIB nodes is a transfer experiment. A matched burnup-dependent device library remains future work.

## Reproduce and verify

Build the pinned source above and obtain little-endian IAEA69 from the [Polytechnique Montréal non-regression archive](https://merlin.polymtl.ca/version5.htm). Unzip the microscopic file locally. The generator checks both input hashes. Run from the repository root on Linux with a new work directory.

```sh
ulimit -s unlimited
python3 tools/DeviceSupercell/generate.py dragon/Dragon/bin/Linux_x86_64/Dragon dragon/Dragon/data IAEA69 work --workers 4
python3 tools/DeviceSupercell/export.py work data/comparisons/device-supercell.json
python3 tools/DeviceSupercell/increments.py
python3 -m unittest discover -s tools/DeviceSupercell
```

Keep case.x2m, procedures, log and RESULT in each run directory. The JSON records raw RESULT digests for this run. Platform and compiler differences may affect those files. The exporter checks termination, convergence, support volume, energy bounds, scattering layout, reaction balance and reconstructed homogeneous k. The bare LZC result 1.11426222 agrees with the first upstream check 1.114261. All seven reconstructed k values agreed with the original flux solutions within 0.000002. Reducing tracking density from 10 to 1.5 changed individual k by at most 0.000545. This sensitivity does not establish mesh or angular convergence.
