# Voronoi lattice

[All three features](../README.md) · [Voronoi-Lattice.fs](../src/Voronoi-Lattice.fs) · [Pattern settings](cells.md#shared-pattern-controls)

Select one shaded region of a finished sketch. The feature offsets each side of an internal cell boundary by half the rib width. The perimeter gets the full width by default.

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

## Midpoint curves

Choose [Spline or Bézier](cells.md#cell-edges) to use the sides of each inset opening as a guide. Tangents follow the guide sides. [Smooth short sides](cells.md#smooth-short-sides) bridges tiny sides by default. Switch it off for exact midpoint placement on every side. **Spline pull** or **Bézier pull** replaces all radius controls. Try 80% spline pull or 60% Bézier pull, then increase pull for fuller openings.

Rib and border settings size the polygon before smoothing. The material widens near junctions and can also widen between neighbouring midpoints. With a zero border the feature extends the openings past the perimeter and clips them back to the panel. This leaves the rib ends open.

Framed sketch output draws the midpoint curves directly. Open sketch output reconstructs trimmed spans, which may require several pieces. Check tight concave trims and use solid output to keep native cut edges.

## Width, thickness and corners

- **Rib width** sets the separation of the straight guide sides.
- **Custom border width** is the absolute width measured inward from the outline. For 2 mm ribs and a 4 mm border, enter 4 mm. Zero leaves open rib ends and can produce disconnected pieces.
- **Inside radius** (Straight only) sets a fixed corner radius in the sketch plane. Set it to zero for sharp corners.
- **Maximise radii** (Straight only) fits neighbouring corners together. **Radius percentage** defaults to 100%. A corner fitted at 3 mm becomes 1.5 mm at 50%. Very short edges can merge into one arc.
- **Create solid** extrudes the lattice normal to the sketch. **Extrusion depth** defaults to 3 mm. Leave the option off to use the lattice profiles in a later operation.

## If an opening fails

For curves, adjust pull or reduce the rib or border. For straight sides, try a smaller fixed radius. A different seed can remove very short edges. For spline or elliptical boundaries, use solid output. A warning about adjusted corners means some boundary fillets were reduced or omitted. Inspect those corners before manufacturing.
