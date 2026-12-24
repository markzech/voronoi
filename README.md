# Voronoi for Onshape

Four standalone FeatureScripts turn a sketch, surface or solid into a repeatable pattern. Generate individual cells, give the dividing lines width, or wrap the lattice around a part.

![A Voronoi diagram, a ribbed panel and a continuous cylindrical lattice](docs/assets/examples.webp)

| Choose a script | Start with | Get | Guide |
| --- | --- | --- | --- |
| [Voronoi cells](src/Voronoi.fs) | One closed sketch region | Sketch profiles or a split surface | [Cells](guides/cells.md) |
| [Voronoi lattice](src/Voronoi-Lattice.fs) | One closed sketch region | A ribbed sketch or extruded part | [Flat lattice](guides/lattice.md) |
| [Surface Voronoi](src/Surface-Voronoi.fs) | Connected faces or a sheet | A continuous lattice sheet or solid | [Surfaces](guides/surfaces.md) |
| [Voronoi Volume](src/Voronoi-Volume.fs) | Rectangular solid | Random or Kelvin lattice with minimum cell size and exterior reinforcement | [Volume](guides/volume.md) |

## Install

1. Open a script above and copy the entire file from **Raw**.
2. In Onshape, create a **Feature Studio**. Replace the starter text and **Commit**. Use one studio per script.
3. In a Part Studio, select **Add custom features** and choose the feature from the current document.

## Shape the cells

![Straight ribs, Bézier ribs without taper and Bézier ribs at 65% taper](docs/assets/curves.svg)

For the volume prototype, see [external reinforcement](guides/volume.md).

For thin spans that flare into the junctions, choose **Bézier** in either lattice feature. Start with **85% pull** and **50% rib taper**. Pull shapes the openings. Taper narrows the ribs between them while keeping the border setting unchanged. A 2 mm rib at 50% taper targets 1 mm at the centre. [See the measured profile](guides/lattice.md#rib-taper).

The panels above use the same 30 sites, seed 42, 50% variation, 2 mm ribs and a 2 mm border. Both Bézier panels use 85% pull. The right panel increases taper to 65%.

The three sketch and surface scripts offer **Straight** and **Bézier**. [Smooth short sides](guides/cells.md#smooth-short-sides) bridges tiny sides by default. In the interactive preview, enable **Show guides** to see how [the handles follow the sides](guides/cells.md#cell-edges).

**Updating an existing model?** Replace the code in its Feature Studio and commit. Reselect the edge mode if the old choice is unavailable. Use **0% taper** for the previous Bézier profile and check downstream selections.

## Try a frameless panel

Sketch a **100 × 60 mm** rectangle. Finish the sketch, start **Voronoi lattice** and select the shaded region. Set **50 cells**, **0% variation**, **seed 42**, **2 mm ribs** and **Custom border width → 0 mm**. Enable **Create solid** for a 3 mm extrusion.

A fixed seed repeats the layout for the same inputs. Low variation spreads sites more evenly. **Freeform pilot** is experimental. Check rib widths and thickness on curved parts.

[Project page source](docs/) · [Onshape custom features](https://cad.onshape.com/help/Content/PartStudio/add_custom_features.htm)
