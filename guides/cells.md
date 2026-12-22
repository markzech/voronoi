# Voronoi cells

[All three features](../README.md) · [Voronoi.fs](../src/Voronoi.fs)

Each point gets the region closest to it. Use the resulting profiles to select individual cells for extrusion, colour or a second operation. For ribs with a physical width, use [Voronoi lattice](lattice.md).

## First pattern

1. Finish a closed sketch. Select one shaded region in **Voronoi cells**.
2. Start with **30 cells**, **50% variation** and **seed 42**. Accept the feature.
3. Hide the source sketch so the new profiles are easier to select. Extrude any subset of the cells.

## Shared pattern controls

All three features use these controls.

| Parameter | Range | Default | Effect |
| --- | --- | --- | --- |
| Number of cells | 1–150 | 30 | Sets the number of sites. A concave outline or cut-out can divide a cell into separate pieces. |
| Cell size variation | 0–100% | 50% | Lower values favour spacing between sites. At 0% the cells can still have different areas. At 100% points are sampled independently. |
| Random seed | 1–1,000,000 | 42 | Change the seed for a new layout. Keep the inputs and sketch orientation fixed to repeat a layout. |

## Choosing the output

**Surface output** is off by default. Sketch output reconstructs straight lines and circular arcs. Turn on surface output for holes, splines and ellipses, or when the reconstructed profile count differs. It keeps the original trimmed outline as a sheet divided into faces.

If the feature cannot place enough points inside a narrow outline, reduce the count or increase variation. For a failed split, try another seed.
