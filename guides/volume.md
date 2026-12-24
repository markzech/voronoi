# Voronoi Volume

[FeatureScript source](../src/Voronoi-Volume.fs) · [All generators](../README.md)

Generate a connected random or Kelvin lattice inside a rectangular solid. The surface pattern comes from the same clipped cells as the interior. Each box edge is split at cell intersections so that the surface struts meet the frame at shared nodes.

![Uniform and reinforced Kelvin lattices](../docs/assets/kelvin.svg)

Both 40 mm cubes use 20 mm pitch and 1.5 mm internal struts. The render uses the calculated network with trimming off. Orange identifies external members and nodes.

## Try it in Onshape

1. Paste the entire source into a new Feature Studio and commit. Add **Voronoi Volume** to a Part Studio.
2. Select a rectangular solid or enable **Use 20 mm demo cube**. Hide the selected original after confirming the feature. It stays in the Part Studio.
3. Enable **Random distribution** for 12 cells, 4 mm minimum diameter, 1 mm clear core and 1.5 mm struts. Inspect the wireframe first.
4. Set **External diameter multiplier** to 1.5 and enable **Create solid**. The centreline layout stays fixed while the effective minimum remains unchanged. Surface and frame struts have a nominal diameter of 2.25 mm. All interior struts retain 1.5 mm, even where they meet a boundary node.
5. Keep **Trim flush to envelope** on for a precise fit. Turn it off for fully round struts that extend past the surface.

The multiplier ranges from 1 to 5. It scales diameter, so 1.5× gives 2.25× the nominal circular area. Spherical junctions are 1.2× the local diameter. Trimming cuts surface struts in half and frame struts into quarters along their spans. Node overlaps also affect volume. For a full circular beam model, use the untrimmed geometry as the reference.

## Random distribution (default)

![Two calculated random lattices with different minimum diameters](../docs/assets/random-volume.svg)

Green dots show the seed positions. Orange lines mark the exterior and frame. Both 20 mm cubes use 12 cells, 100% randomness and seed 42. The diagrams show centrelines with effective minimum diameters of 1 and 6 mm. For the 1 mm example, set 0.5 mm struts, 1× reinforcement and 0 mm clear core.

| Control | Default | Effect |
| --- | ---: | --- |
| Cell count | 12 | Requests 1–250 cells inside the box. |
| Randomness (%) | 85 | 100 takes the first valid random candidate. Lower settings favour the best spaced of up to eight valid candidates. Even zero uses random positions. |
| Random seed | 42 | Repeat the same sampling sequence or choose a new layout. |
| Minimum cell diameter | 4 mm | Reserve a sphere of this diameter at every seed before adding material. |
| Minimum clear core | 1 mm | Reserve a smaller sphere free of struts and junctions in the finished lattice. |

The enforced cell diameter is the larger of the requested minimum and **clear core + 1.2 × strut diameter × external multiplier**. The second term uses the largest junction diameter throughout the box. Increasing strut thickness or reinforcement can move seeds. To compare several diameters on one layout, set the minimum for the thickest configuration first.

All seeds come from random samples inside the box. Each must clear every box wall and every pairwise bisector by at least half the enforced diameter. The tests use physical distances after X/Y/Z scaling. In this mode axis ratios control the shape of the cells. Multiplying all three scales equally leaves the diagram unchanged. Cell count controls density.

The core protects space at each seed. Short edges, small face openings and closed passages remain possible. Inspect the solid if flow or powder removal matters. If sampling reaches 300 attempts for a site, the feature reports the count reached. Try another seed, fewer cells or a smaller minimum. Reaching the limit does not prove a packing is impossible.

### Tested example with thick struts

In a 30 mm cube, set 30 cells, seed 42, 85% randomness, X/Y/Z scales 1.25 / 0.8 / 1.5, 2.5 mm struts and 1.5× reinforcement. With a 4 mm minimum and 1 mm clear core the enforced diameter is 5.5 mm. Onshape returned one trimmed solid with 304 struts and 154 nodes. Measuring the seed distance to every clipped cell face gave a smallest centred diameter of 5.503 mm.

A separate 60 mm cube network check with unit scales, 125 cells, seed 42, 85% randomness and a 6.4 mm effective minimum returned 713 nodes and 1,422 struts. Only the network was checked at this count.

## Kelvin distribution and axis scaling

Disable **Random distribution** to reproduce earlier layouts. The minimum diameter and clear core controls apply only to random distribution.

![Three views of the calculated network](../docs/assets/kelvin-scales.svg)

These 20 mm cubes use 20 mm pitch and seed 42. The orange lines show the exterior and frame. The dark lines show internal struts.

| Control | Range | Default |
| --- | --- | --- |
| Kelvin variation (%) | 0–100 | 0 |
| Random seed | 1–1,000,000 | 42 |
| X, Y and Z scale | 0.1–10 each | 1 each |

Each axis pitch equals the base pitch times its scale. A 20 mm pitch with X 1.25, Y 0.8 and Z 1.5 gives 25 × 16 × 30 mm repeats. Larger values stretch the cells along that axis. Box dimensions, circular diameters and the exterior multiplier stay fixed. For a rotated box, local Z uses the face normal closest to world +Z. Local X uses the remaining perpendicular normal closest to world +X. Y completes the right-handed frame. At equal angles face order can decide ties.

At zero Kelvin variation the seed has no effect. Higher settings move each BCC site by a repeatable vector before reconstructing cells from perpendicular bisectors. At 100% the displacement is bounded by 35% of the pitch in unscaled space. This retains a minimum spacing between sites. The algorithm stretches the resulting diagram along each axis and clips it to the box. Changing scale can change which cells intersect the surface. Keep the seed fixed to compare shapes. Random sites can produce short struts and increase regeneration time.

## Geometry and simulation

Pitch is the conventional body-centred cubic repeat distance. At unit scales and zero randomness a full Kelvin edge measures pitch divided by 2√2. The grid is centred on the box and aligned to its faces. Clipping includes sites outside the box. Cell counts include partial cells.

Wire output creates one body per unique strut. Each carries a named FeatureScript attribute `kelvinMember` with zero-based node indices `start` and `end`, a length-valued `diameter` and `kind` (0 interior, 1 surface, 2 frame). Node indices are local to one regeneration. A solver export is still needed. Generic CAD export may drop attributes.

## Onshape regression cases

All rows use 20 mm pitch, 1.5 mm base diameter and flush trimming. Each solid should yield one connected body, excluding the original.

| Cube | Multiplier | Cells | Nodes | Internal | Surface | Frame | Volume, mm³ |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 20 mm | 1 | 9 | 44 | 12 | 48 | 24 | 442.24 |
| 20 mm | 1.5 | 9 | 44 | 12 | 48 | 24 | 803.29 |
| 60 mm | 1.5 | 91 | 476 | 540 | 360 | 48 | 11170.75 |

Additional Onshape checks with 20 mm pitch and seed 42

- A 60 mm cube at 35% randomness and unit scales produced 128 clipped cells, 619 nodes and 1,234 unique struts.
- A 20 mm cube at 40% randomness and scales 1.25 / 0.8 / 1.5 produced 11 cells, 53 nodes and 102 struts. With the 1.5× exterior multiplier and 1.5 mm base diameter, the trimmed solid measured 934.42 mm³.
- A 30 × 15 × 40 mm box at zero randomness and scales 1.5 / 0.75 / 2 matched the regular 20 mm cube topology.

## Prototype limits

Use six planar faces forming a rectangular box. Rotated boxes use the local face axes. Curved envelopes and organic blends are outside this version. Kelvin mode stops above 250 estimated regular candidate cells to limit regeneration cost. Increase pitch for larger parts. Very short clipped edges can cause Boolean failures. Try another seed or adjust the pitch in Kelvin mode. Large diameters can close openings.
