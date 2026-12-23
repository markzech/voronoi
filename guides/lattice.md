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

## Curved ribs

Choose [Cell edges](cells.md#cell-edges) after setting the seed. **Spline** with 12% Bend and 30% Wave mix makes flowing ribs. For a broad arch, try **Bézier** with 10% Bend and 40% Handle length.

Both sides of the rib are offset from a shared curve. The corner radius controls still apply at the junctions. Curved walls use native offsets and fillets, which can take longer. If a tight bend fails, first lower **Bend** or **Wave mix**. For a failed fillet, reduce **Inside radius** or **Radius percentage**.

Sketch output refits the offset curves. A single side may need several Bézier pieces. Use **Create solid** to retain the kernel offsets for manufacturing.

## Width, thickness and corners

- **Rib width** is the full width between openings, measured away from junctions.
- **Custom border width** is the absolute width measured inward from the outline. For 2 mm ribs and a 4 mm border, enter 4 mm. Zero leaves open rib ends and can produce disconnected pieces.
- **Inside radius** sets a fixed corner radius in the sketch plane. Set it to zero for sharp corners.
- **Maximise radii** fits neighbouring corners together. **Radius percentage** defaults to 100%. A corner fitted at 3 mm becomes 1.5 mm at 50%. Very short edges can merge into one arc.
- **Create solid** extrudes the lattice normal to the sketch. **Extrusion depth** defaults to 3 mm. Leave the option off to use the lattice profiles in a later operation.

## If an opening fails

Try a smaller fixed radius first, then a smaller rib or border. A different seed can remove very short edges. For spline or elliptical boundaries, use solid output. A warning about adjusted corners means some boundary fillets were reduced or omitted. Inspect those corners before manufacturing.
