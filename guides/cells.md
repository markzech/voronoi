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

Choose **Straight** for a conventional Voronoi partition. **Bézier** joins side midpoints with cubic curves. At each retained midpoint the two handles have equal lengths and point in opposite directions along the side. The last curve meets the first with the same tangent.

**Bézier pull** ranges from 0 to 100% and defaults to 60%. On a 20 mm straight side, 60% pull extends each handle 6 mm from the midpoint. At 100% each reaches its corner. Zero gives straight chords between midpoints. A two-sided opening requires positive pull.

In the preview, choose **Cells** and enable **Show guides** to see polygons, anchors and handles. The cells feature draws outlines. To control the width of material between cells, use [Rib taper](lattice.md#rib-taper) in either lattice feature.

## Smooth short sides

![Close-up of the central junction in the 30-cell example, before and after smoothing](../docs/assets/short-sides.svg)

The 30-cell example at 0% taper includes a 0.30 mm guide side between two sides about 13 mm long. Its short handles force the direction to change very quickly, even when both spans share the same tangent.

With **Smooth short sides** enabled, a single span runs between the neighbouring midpoints. This can widen a junction or separate two touching loops. Turn the option off to keep every midpoint. Both close-ups use 85% pull and 0% taper.

The feature checks each side against a quarter of the harmonic mean of its two neighbours’ lengths. It only bridges short sides where both turns are convex and the combined turn is less than 180°. It protects open ends and keeps at least three anchors on polygonal loops. With zero pull the original midpoint polygon stays angular.

## Choosing the output

**Surface output** is off by default. In Bézier mode the feature makes one sketch or sheet per cell. Adjacent loops touch where both retain the same midpoint and leave gaps around the original vertices. Each loop has a separate sketch so those gaps do not become extra profiles. For a continuous part, use a lattice feature.

In straight mode, sketch output reconstructs straight lines and circular arcs. Turn on surface output for holes or complex curved boundaries, or when the reconstructed profile count differs. It keeps the original trimmed outline as a sheet divided into faces.

On a curved trim the anchor follows half the edge length and the handles follow its tangent. A closed edge with no corners uses four equally spaced anchors. Inspect tight curved trims and concave shapes for crossings.

If the feature cannot place enough points inside a narrow outline, reduce the count or increase variation. For a failed split, try another seed.
