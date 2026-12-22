# Two-group radial reflector

A bundle-library physics profile can opt into a heavy-water slab at every exposed radial fuel face. Set `practice.radial_reflector_m` to a thickness in metres above zero and at most two. The 0.65 m test case is an illustrative uniform thickness. Omitting the parameter or setting it to zero keeps the existing extrapolated radial boundary and pack identity. Axial end conditions remain unchanged.

## Material

The coefficients come from the DRAGON CFC-CELL reference run, first fresh-fuel state, REFLECTR MACROLIB for moderator mixture 5 at 346.15 K. The two-group boundary is 0.625 eV. The moderation spectrum comes from the fuel lattice. A reflector-specific spectrum, vessel and structural absorbers would require additional calculations.

| Coefficient | Fast | Thermal |
| --- | ---: | ---: |
| Diffusion (m) | 0.0131115723 | 0.00878749132 |
| Absorption (m⁻¹) | 0.000504059926 | 0.00367211724 |
| Transfer to the other group (m⁻¹) | 1.10745104 | 0.00592440665 |

[IAEA-TECDOC-1994, p. 18](https://www-pub.iaea.org/MTCD/Publications/PDF/TE-1994web.pdf#page=29) describes a separate transport benchmark with a half fuel cell at 4,000 MWd/t adjoining 0.68 m of heavy water and vacuum beyond it. The first pitch of heavy water was homogenized in the calculated spectrum without a critical-spectrum correction. Using 0.68 m here matches that geometric depth only.

To verify the constants, run the [bundle generator](bundle-library.md#reproduce-on-linux) for case 1, then run the following command from the repository root.

```sh
python tools/BundleLibrary/reflector.py tmp/bundle37/1/RESULT
```

The archived reference RESULT has SHA-256 `dba46dc58ea761ef3e5bf7aa7bfc7a9ed43698991e85c65a282ff2a76f4dc5fa`. The extractor checks energy boundaries, the scattering layout, absence of fission and both group balances. It converts diffusion length from cm to m and reaction rates from cm⁻¹ to m⁻¹. The ABS entry is net absorption, including the contribution of neutron multiplication in non-fission reactions.

The active code stores these values in [RadialReflector.cs](../../src/ReactorSim.Core/Domain/RadialReflector.cs). The opt-in pack identity includes the thickness, material values and layer count.

## Spatial approximation

Each slab has 256 nonmultiplying finite volumes along the outward normal. The model resolves radial thermalization, upscatter, capture and escape. It neglects redistribution between adjacent slabs, curvature within the face, lateral exchange at corners and axial propagation in the reflector. The stair-step perimeter uses the actual exposed Cartesian faces. A full three-dimensional annulus would be a separate approximation.

The outer surface uses the Marshak vacuum condition J = φ/2. Start there and eliminate layers inward. For a current response J = Cφ at the far side of a segment with diagonal diffusion resistance B, the far-side flux is (I + BC)⁻¹ times the near-side flux. Right-multiply the current, capture and escape matrices by this transfer matrix. At the centre of each volume add its width times the two-group removal matrix to C and its width times the absorption diagonal to capture. The off-diagonal entries of removal are negative incoming transfers. Propagate across both half-widths. Cache the resulting surface response per material and thickness.

At each fuel face include the fuel half-pitch resistance separately using local bundle diffusion coefficients. This enforces a common interface current. Multiply the resulting matrix by face area. Its column sums supply irreversible boundary losses per incident group. The negative off-diagonals supply positive cross-group returns, represented as additional transfer terms in the adjacent fuel node after division by node volume. The two-group forward and transpose operators therefore use the same coefficients without adding fission, power or fuel inventory in the reflector. Reported edge-node transfer entries include this boundary response.

## Calandria and extrapolated dimensions

[IAEA-TECDOC-1444, Table 2.1](https://www-pub.iaea.org/MTCD/Publications/PDF/te_1444_web.pdf#page=25) gives a 7.59 m inside diameter and 5.94 m active length for CANDU 6. The [CANTEACH design description](https://canteach.candu.org/Content%20Library/20044603.pdf#page=2) gives 285.75 mm pitch, 5.944 m between inner tube sheets and approximately 654 mm radial reflector thickness. The overall vessel length is a different dimension.

Run `dotnet run --project tools/BundleCycle -c Release -- --geometry` to check the actual mesh and compare the following cases. The shell radius of 3.795 m is a comparison input to this audit. The separate [circular time-average study](circular-time-average.md) enforces that shell.

* Axial fuel length is 12 × 0.4953 = 5.9436 m. The 0.22 m effective extension at each end puts the zero-flux planes 6.3836 m apart. The terminal node centre is 0.24765 + 0.22 = 0.46765 m from its plane. The [original trial](../../data/calibration/diffusion-v10/README.md#selected-diffusion-fit) selected this distance for game power margin. Its physical equivalence to the end shields is unverified.
* The legacy 3.35 m circle encloses the outermost mesh corner at 3.3324 m. Adding the 2.2 m effective extrapolation gives a 5.55 m zero-flux radius. The Cartesian face-normal paths from the face to that circle span 2.361–3.812 m. Neither circle defines the physical vessel. The slab model replaces this radial conductance completely.
* The equal-area fuel radius is 3.1427 m, giving a nominal 0.6523 m annulus. The 88 exposed faces form a 25.146 m staircase. Independent 0.68 m slabs place their outer face centres at radii 3.371–3.889 m. Of those, 28 exceed 3.795 m. Summed slab cross-sectional area is 17.099 m² versus 14.217 m² between the fuel mesh and ideal shell. This compares geometric support only. It does not imply a proportional error in neutron losses. Extending every slab to its own circle intersection would still allow overlapping moderator regions.

All trials below hold the shipped exposure map, unscaled supercell data, 2064 MW and 50% fills fixed, with no fitted absorption. The third row equalizes the aggregate area only. The last row repeats an earlier end-distance sensitivity. None of these trials refits channel burnup.

| Slab depth (m) | Axial extension per end (m) | k_eff | Axial escape per 1000 | Radial net loss per 1000 | Peak channel MW | Peak bundle kW |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 0.68000 | 0.22 | 1.0097989 | 8.232 | 16.596 | 7.312 | 829.8 |
| 0.65230 | 0.22 | 1.0094881 | 8.252 | 16.736 | 7.396 | 831.7 |
| 0.56538 | 0.22 | 1.0084575 | 8.319 | 17.190 | 7.686 | 837.9 |
| 0.68000 | 0.12 | 1.0090535 | 8.682 | 16.693 | 7.260 | 860.6 |

## Audit

The ordinary boundary tally includes both reflector capture and escape by incident group. `SpatialCoefficientSet.ReflectorBalance` reports radial-only rates separated by final group and outcome. Only the sums over both groups must agree because energy changes within the reflector. Add axial losses separately. Avoid counting reflector capture twice.

[Tests](../../tests/ReactorSim.Core.Tests/RadialReflectorTests.cs) check a single volume against the direct two-equation solution, conservation under independent fast and thermal incidence, the full time-average neutron balance after xenon and zone overlays, and mesh refinement. For the 0.65 m case with 0.28575 m pitch and fuel diffusion coefficients 0.014 and 0.009 m, all four current matrix entries agree with 1,024 layers within 0.005% relative. This checks numerical resolution of the slab approximation only.
