# Voronoi for Onshape

Three standalone FeatureScripts turn a sketch or surface into a repeatable pattern. Generate individual cells, give the dividing lines width, or wrap the lattice around a part.

![A Voronoi diagram, a ribbed panel and a continuous cylindrical lattice](docs/assets/examples.webp)

| Choose a script | Start with | Get | Guide |
| --- | --- | --- | --- |
| [Voronoi cells](src/Voronoi.fs) | One closed sketch region | Sketch profiles or a split surface | [Cells](guides/cells.md) |
| [Voronoi lattice](src/Voronoi-Lattice.fs) | One closed sketch region | A ribbed sketch or extruded part | [Flat lattice](guides/lattice.md) |
| [Surface Voronoi](src/Surface-Voronoi.fs) | Connected faces or a sheet | A continuous lattice sheet or solid | [Surfaces](guides/surfaces.md) |

## Install

1. Open a script above and copy the entire file from **Raw**.
2. In Onshape, create a **Feature Studio**. Replace the starter text and **Commit**. Use one studio per script.
3. In a Part Studio, select **Add custom features** and choose the feature from the current document.

## Shape the cells

![The same 30 sites with straight, spline and Bézier dividers](docs/assets/curves.svg)

All three features have a **Cell edges** menu. Keep **Straight** for a conventional Voronoi pattern. Choose **Spline** for flowing or S-shaped sides and **Bézier** for controlled bows. The seed fixes the sites while you tune the curves.

The illustration uses 30 cells and seed 42. The two curved examples use 14% Bend. The spline uses 62% Wave mix and 95% End slope. The Bézier example uses 38% Handle length and 48% Handle bias.

For a gentle wave, try **Spline** with **12% Bend**, **30% Wave mix** and **90% End slope**. For a softer asymmetric bow, try **Bézier** with **10% Bend**, **35% Handle length** and **40% Handle bias**. [See the controls and limits](guides/cells.md#cell-edges).

## Try a frameless panel

Sketch a **100 × 60 mm** rectangle. Finish the sketch, start **Voronoi lattice** and select the shaded region. Set **50 cells**, **0% variation**, **seed 42**, **2 mm ribs** and **Custom border width → 0 mm**. Enable **Create solid** for a 3 mm extrusion.

A fixed seed repeats the layout for the same inputs. Low variation spreads sites more evenly. **Freeform pilot** is experimental. Check rib widths and thickness on curved parts.

[Project page source](docs/) · [Onshape custom features](https://cad.onshape.com/help/Content/PartStudio/add_custom_features.htm)
