# Voronoi cells

[All three features](../README.md) · [Voronoi.fs](../src/Voronoi.fs)

In straight mode each point gets the region closest to it. Use the resulting profiles to select individual cells for extrusion, colour or a second operation. For ribs with a physical width, use [Voronoi lattice](lattice.md).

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

Choose **Straight** for a conventional Voronoi partition. With **Spline** or **Bézier**, the polygon guides a closed curve. The feature places an anchor halfway along each side and joins consecutive anchors across the intervening corner. At each anchor the incoming and outgoing handles have equal length and opposite directions along the side.

| Mode | Pull | What changes |
| --- | --- | --- |
| Spline | 0–100%, default 80% | Scales the tangent at each midpoint. A short neighbouring span limits the pull for smoother transitions. |
| Bézier | 0–100%, default 60% | Moves each control point from the midpoint towards the corresponding vertex. At 100% the two controls of a span meet at the corner. |

For a 20 mm straight side, 60% Bézier pull puts the handles 6 mm either side of its midpoint. For splines, the maximum handle length is half the harmonic mean of the adjacent midpoint distances, capped at half the side length. On both modes, set pull to zero for straight chords between midpoints. A two-sided opening requires positive pull.

In the page preview, **Show guides** overlays the guide polygons, midpoint anchors and pull handles. Reducing the cell count makes them easier to see. In Onshape, change pull in the feature dialog. The guides are temporary geometry.

## Choosing the output

**Surface output** is off by default. In curved modes the feature makes one sketch or sheet per cell. Adjacent loops touch at their shared midpoint and leave gaps around the original vertices. Each loop has a separate sketch so those gaps do not become extra profiles. For a continuous part, use a lattice feature.

In straight mode, sketch output reconstructs straight lines and circular arcs. Turn on surface output for holes, splines and ellipses, or when the reconstructed profile count differs. It keeps the original trimmed outline as a sheet divided into faces.

On a curved trim the anchor follows half the edge length and the handles follow its tangent. A closed edge with no corners uses four equally spaced anchors. Inspect tight curved trims and concave shapes for crossings.

If the feature cannot place enough points inside a narrow outline, reduce the count or increase variation. For a failed split, try another seed.
