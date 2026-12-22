# Device increments in the time-average solver

Run the offline comparison from the repository root with an exported device file.

```sh
dotnet run --project tools/BundleCycle -c Release -- --transport 0.68 data/comparisons/device-supercell.json
```

The command uses the shared C# solver. The browser and the shipped equilibrium profile retain the authored device model. The benchmark operates on a common fill fraction across all 14 compartments. No DRAGON executable is needed to consume the exported file.

## Input and conventions

`DeviceSupercell.Parse` reads absolute whole-supercell homogenizations for seven states. The two baselines keep geometry tracking consistent within each family. Each row must supply both diffusion coefficients in metres, fast and thermal absorption, fission and neutron production in inverse metres, and downscatter and upscatter in inverse metres. Missing or nonfinite entries, swapped group boundaries and inconsistent support dimensions fail validation. The IAEA69 device grid and E6MLIB fuel grid both start at 10 MeV and split at 0.625 eV. IAEA69 extends to 0.00001 eV while E6MLIB stops at 0.0002 eV. The importer checks the IAEA69 grid exactly. Applying differences to the fuel groups assumes the extra low-energy tail has negligible effect on the increments. No within-group spectral correction is available from these two-group exports. The device file digest identifies the xenon overlay for frozen comparisons.

| Region | Signed change from lattice |
| --- | --- |
| Adjuster inner and outer steel segments | Corresponding inserted state minus `adjusterBare` |
| Withdrawn adjuster or guide beyond steel | `adjusterEmpty` minus `adjusterBare` |
| Empty zone assembly | `zoneEmpty` minus `bare` |
| Water in the filled portion | Additional `zoneFull` minus `zoneEmpty` |

Signed differences are added to the burnup and local feedback dependent fuel constants before computing harmonic interface conductances and boundary responses. The authored adjuster and liquid-zone absorption overlays are disabled in this mode. Xenon remains a live-minus-reference correction. The frozen comparisons reuse the initial equilibrium xenon correction and node powers to reconstruct feedback, then resolve the flux and eigenvalue after each device change.

## Projection and limits

The 0.5715 m × 0.28575 m × 0.4953 m support spans two channels, one vertical pitch and one axial bundle. Each core node receives the intersection volume divided by **node volume**. Both adjacent channels therefore receive the full homogenized change when fully covered. There is no further division by the number of channels or multiplication by the steel area. Axial support straddling a mesh face contributes half on each side.

[IAEA-TECDOC-1994, section 3.3.3 and Table 10](https://www-pub.iaea.org/MTCD/Publications/PDF/TE-1994web.pdf#page=28) describes the stylized two-segment adjuster. Both halves extend three pitches through the inner region and three more through the outer region. The guide continues through the remaining fuel mesh. The reflector outside that mesh has no guide correction. The existing six-tube layout supplies the 14 compartment elevations. The water interface moves bottom-up within each compartment.

This is a fixed-state incremental approximation. It assumes linear spatial superposition of device effects, holds the base fission spectrum and energy per fission fixed, and applies one set of differences across fuel ages. Differences between the device and fuel library spectra and histories remain modelling uncertainties. Integral worth is an independently solved change in reactivity. No scale factors fitted to the 17 and 7 mk targets are applied.

`DeviceSupercellTests` uses manufactured states to isolate support conservation, guide persistence, null increments, signed reaction and diffusion changes and invalid input rejection. These tests exercise the mapping independently of transport accuracy.

The Core test project copies the checked-in DRAGON export into its test output. The integration test automatically checks device worths and reflector escape currents against that file. To run just the device cases, use the following command.

```sh
dotnet test tests/ReactorSim.Core.Tests -c Release --filter FullyQualifiedName~DeviceSupercellTests
```
