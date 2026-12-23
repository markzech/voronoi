# Voronoi lattice

[All three features](../README.md) · [Voronoi-Lattice.fs](../src/Voronoi-Lattice.fs) · [Pattern settings](cells.md#shared-pattern-controls)

Select one shaded region of a finished sketch. With straight edges the feature offsets each side of an internal cell boundary by half the rib width. The perimeter gets the full width by default.

## Two starting points

Use a 100 × 60 mm rectangle and seed 42. Keep the original sketch hidden after accepting the feature.

| Control | Framed panel | Open mesh |
| --- | --- | --- |
| Number of cells | 30 | 50 |
| Cell size variation | 50% | 0% |
| Rib width | 2 mm | 2 mm |
| Custom border width | Off | On, 0 mm |
| Inside radius | 1 mm | 1 mm |
| Create solid | Off, returns a sketch | On, 3 mm extrusion |

## Rib taper

Choose **Bézier** and set **Rib taper** between 0 and 90%. The default is 50%. Taper narrows the rib at midspan and lets the material flare into the junctions. The default border keeps the nominal rib width. A custom border also keeps its setting, including zero.

**Midspan target = rib width × (1 − taper / 100)**

![A 2 mm nominal rib measures 1 mm in the middle and 3.02 mm at 6 mm either side](../docs/assets/rib-taper.svg)

This example uses square cells on a 20 mm pitch, 2 mm nominal ribs, 85% pull and 50% taper. Onshape measured 1.00 mm across the centre, 1.63 mm at 4 mm from the centre and 3.02 mm at 6 mm. The dimension lines show cross-sections perpendicular to the rib.

The target sets the gap between the guide sides. In irregular cells the two midpoints may be offset, and the finished width can vary. Measure critical sections before manufacturing. Set taper to **0%** to restore the earlier Bézier profile.

## Midpoint curves

[Bézier pull](cells.md#cell-edges) controls how far the handles extend along the guide edges. Increase pull for fuller openings. [Smooth short sides](cells.md#smooth-short-sides) bridges tiny sides by default. Switch it off for exact midpoint placement on every side. Radius controls apply to straight cells only.

With a zero border the feature extends the openings past the perimeter and clips them back to the panel. This leaves the rib ends open. Framed sketch output draws the midpoint curves directly. Open sketch output reconstructs trimmed spans, which may require several pieces. Check tight concave trims and use solid output to keep native cut edges.

## Width, thickness and corners

- **Rib width** sets the nominal width before taper.
- **Custom border width** is the absolute width measured inward from the outline. For 2 mm ribs and a 4 mm border, enter 4 mm. Zero leaves open rib ends and can produce disconnected pieces.
- **Inside radius** (Straight only) sets a fixed corner radius in the sketch plane. Set it to zero for sharp corners.
- **Maximise radii** (Straight only) fits neighbouring corners together. **Radius percentage** defaults to 100%. A corner fitted at 3 mm becomes 1.5 mm at 50%. Very short edges can merge into one arc.
- **Create solid** extrudes the lattice normal to the sketch. **Extrusion depth** defaults to 3 mm. Leave the option off to use the lattice profiles in a later operation.

## If an opening fails

For curves, adjust pull or reduce the rib or border. For straight sides, try a smaller fixed radius. A different seed can remove very short edges. For complex curved boundaries, use solid output. A warning about adjusted corners means some boundary fillets were reduced or omitted. Inspect those corners before manufacturing.
