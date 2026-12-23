# Voronoi cells

[All three features](../README.md) · [Voronoi.fs](../src/Voronoi.fs)

With straight edges, each point gets the region closest to it. Use the resulting profiles to select individual cells for extrusion, colour or a second operation. For ribs with a physical width, use [Voronoi lattice](lattice.md).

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

## Cell edges

Start with the same seed and switch styles to compare the shapes. The controls apply to all generated edges. Individual handle dragging is outside the feature. Setting **Bend** to zero restores the straight layout.

| Control | Range | Default | Effect |
| --- | --- | --- | --- |
| Cell edges | Straight, Spline, Bézier | Straight | Selects the divider shape. |
| Bend | 0–25% | 10% | Sets the target displacement as a fraction of each span. Crowded corners, short spans and wide ribs limit the bend locally. |
| Spline · Wave mix | 0–100% | 20% | Blends a bow into an S curve. Try 60% for a more pronounced wave. |
| Spline · End slope | 0–150% | 100% | At zero the tangents follow the straight chord at each end. Higher values turn the curve more sharply at the junctions. |
| Bézier · Handle length | 15–45% | 33% | Sets the distance along the chord from each end to its control point. Longer handles broaden the bow. |
| Bézier · Handle bias | −100–100% | 0% | Increases one handle’s transverse displacement and reduces the other. Reverse the sign to swap ends. |

The initial layout uses nearest-site cells. Curved dividers keep the original interior junctions and can move the intersections with the outer trim. Each shared edge is drawn once. The seed and the neighbouring site numbers choose its direction and strength. The resulting curved cells no longer follow the exact nearest-site rule. Very small bends are left straight.

## Choosing the output

**Surface output** is off by default. Sketch output preserves lines and arcs. With curved edges it refits trimmed curves as splines or one or more cubic Béziers. This introduces a small approximation. Turn on surface output for exact trims, holes, elliptical or spline outlines, or when the reconstructed profile count differs. It keeps the original trimmed outline as a sheet divided into faces.

If the feature cannot place enough points inside a narrow outline, reduce the count or increase variation. For a failed split, try another seed.
