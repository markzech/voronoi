# Voronoi Volume

[FeatureScript source](../src/Voronoi-Volume.fs) · [All generators](../README.md)

Generate a connected Kelvin lattice inside a rectangular solid. The surface pattern comes from the same clipped cells as the interior. Each box edge is split at cell intersections so that the surface struts meet the frame at shared nodes.

![Uniform and reinforced Kelvin lattices](../docs/assets/kelvin.svg)

Both 40 mm cubes use 20 mm pitch and 1.5 mm internal struts. The render uses the calculated network with trimming off. Orange identifies external members and nodes.

## Try it in Onshape

1. Paste the entire source into a new Feature Studio and commit. Add **Voronoi Volume** to a Part Studio.
2. Select a rectangular solid or enable **Use 20 mm demo cube**. Hide the selected original after confirming the feature. It stays in the Part Studio.
3. Start with **Kelvin pitch** of 20 mm and **Strut diameter** of 1.5 mm. Inspect the wireframe first.
4. Set **External diameter multiplier** to 1.5 and enable **Create solid**. The centreline layout stays fixed. Surface and frame struts have a nominal diameter of 2.25 mm. All interior struts retain 1.5 mm, even where they meet a boundary node.
5. Keep **Trim flush to envelope** on for a precise fit. Turn it off for fully round struts that extend past the surface.

The multiplier ranges from 1 to 5. It scales diameter, so 1.5× gives 2.25× the nominal circular area. Spherical junctions are 1.2× the local diameter. Trimming cuts surface struts in half and frame struts into quarters along their spans. Node overlaps also affect volume. For a full circular beam model, use the untrimmed geometry as the reference.

## Randomness and axis scaling

![Three views of the calculated network](../docs/assets/kelvin-scales.svg)

These 20 mm cubes use 20 mm pitch and seed 42. The orange lines show the exterior and frame. The dark lines show internal struts.

| Control | Range | Default |
| --- | --- | --- |
| Randomness (%) | 0–100 | 0 |
| Random seed | 1–1,000,000 | 42 |
| X, Y and Z scale | 0.1–10 each | 1 each |

Each axis pitch equals the base pitch times its scale. A 20 mm pitch with X 1.25, Y 0.8 and Z 1.5 gives 25 × 16 × 30 mm repeats. Larger values stretch the cells along that axis. Box dimensions, circular diameters and the exterior multiplier stay fixed. For a rotated box, local Z uses the face normal closest to world +Z. Local X uses the remaining perpendicular normal closest to world +X. Y completes the right-handed frame. At equal angles face order can decide ties.

At zero randomness the seed has no effect. Higher settings move each BCC site by a repeatable vector before reconstructing cells from perpendicular bisectors. At 100% the displacement is bounded by 35% of the pitch in unscaled space. This retains a minimum spacing between sites. The algorithm stretches the resulting diagram along each axis and clips it to the box. Changing scale can change which cells intersect the surface. Keep the seed fixed to compare shapes. Random sites can produce short struts and increase regeneration time.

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

Use six planar faces forming a rectangular box. Rotated boxes use the local face axes. Curved envelopes and organic blends are outside this version. The prototype stops above 250 estimated regular candidate cells to limit regeneration cost. Increase pitch for larger parts. Very short clipped edges can cause Boolean failures. Adjust pitch slightly if that happens. Large diameters can close openings.
