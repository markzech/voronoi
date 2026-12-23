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

![Straight, spline and Bézier openings from the same 30 sites](docs/assets/curves.svg)

With **Spline** or **Bézier**, the Voronoi polygons guide a new set of closed loops. Handles follow the guide sides at their midpoints. **Smooth short sides** is on by default and lets a single curve span a tiny side to avoid a sharp point. [Compare the same junction with smoothing off and on](guides/cells.md#smooth-short-sides). **Pull** controls how closely the loop follows its guide. Only straight cells have corner radius settings.

The examples use seed 42, 30 cells and 2 mm ribs. The middle panel uses 72% spline pull and the right panel uses 85% Bézier pull. Turn on **Show guides** in the project page preview to see the anchors and handles. [How pull works](guides/cells.md#cell-edges).

Updating from the earlier curved version changes the geometry. Replace each Feature Studio’s contents, commit and check any downstream face or edge selections.

## Try a frameless panel

Sketch a **100 × 60 mm** rectangle. Finish the sketch, start **Voronoi lattice** and select the shaded region. Set **50 cells**, **0% variation**, **seed 42**, **2 mm ribs** and **Custom border width → 0 mm**. Enable **Create solid** for a 3 mm extrusion.

A fixed seed repeats the layout for the same inputs. Low variation spreads sites more evenly. **Freeform pilot** is experimental. Check rib widths and thickness on curved parts.

[Project page source](docs/) · [Onshape custom features](https://cad.onshape.com/help/Content/PartStudio/add_custom_features.htm)
