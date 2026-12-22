# Axial end response for the offline benchmark

The two channel ends use separate material depths in metres. End A and End B are fixed geometric faces. Reversing the refuelling direction never swaps those faces. The sensitivity study uses **0.22 m of D₂O-equivalent material per end** as an example. Its value is borrowed from the previous extrapolation distance for comparison. Reusing that number does not reproduce the old boundary condition.

Run the [circular benchmark](circular-time-average.md) from the repository root. The two depths after the filename specify End A and End B respectively. Omitting both selects 0.22 m at each end. An optional integer after both depths sets radial subdivisions per pitch (1–8, default 4).

```sh
dotnet run --project tools/BundleCycle -c Release -- --circular output.csv 0.22 0.22
```

## Scope of the approximation

[The CANDU 6 calandria and end-shield description, section 2](https://canteach.candu.org/Content%20Library/20044603.pdf#page=3) describes 0.914 m end shields containing steel balls and ordinary water, penetrated by lattice tubes. The two stainless steel tube sheets are 51 and 76 mm thick. Those dimensions alone cannot establish group constants or a returning neutron spectrum. The available reference does not provide a two-group end-shield response matched to this model's fuel, energy split and boundary locations.

The experiment therefore reuses the [heavy-water reflector material and finite-volume calculation](reflector.md). The adjustable depths represent effective neutron return. They are neither physical shield thicknesses nor measured CANDU 6 material data. Steel absorption, water displacement, tube streaming, end fittings, and lateral transport between channels and around corners remain unresolved.

## Numerical treatment

For each physical end the calculation eliminates a nonmultiplying plane slab with two-way intergroup scattering, capture and an outer Marshak vacuum. Equal depths share one immutable slab response. Each fuel interface adds resistance `bundle length / (2 D_g)` using the local group diffusion coefficient before applying the face area. The same response gives net current, exterior escape and material capture. Group transfer cancels in the sum of both current components. Escape and capture must be tallied once each.

Each depth is constrained to 0–1 m for this numerical study. A zero-depth end gives the vacuum response directly through half a fuel bundle. For group g the resulting net current per unit area and unit flux is `1 / (2 + bundle length / (2 D_g))`. The other end can retain a finite slab.

The focused tests check the zero-depth analytic limit, independent end selection, conservation under fast and thermal incidence, and rejection of invalid depths or transverse faces.

```sh
dotnet test tests/ReactorSim.Core.Tests -c Release --filter FullyQualifiedName~AxialEndReflectorTests
```
