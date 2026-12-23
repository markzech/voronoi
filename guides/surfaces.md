# Surface Voronoi

[All three features](../README.md) · [Surface-Voronoi.fs](../src/Surface-Voronoi.fs) · [Pattern settings](cells.md#shared-pattern-controls) · [Ribs and radii](lattice.md#width-thickness-and-corners)

Select connected faces on one body or a whole sheet. The feature makes a separate sheet or part and keeps the source. **Hide the source** to see the openings. Cells continue across shared edges. A physical boundary gets a border unless its width is zero.

## Two reference models

| Continuous sleeve | Folded panel |
| --- | --- |
| <img src="../docs/assets/sleeve.webp" width="200" alt="Continuous cylindrical lattice"> | <img src="../docs/assets/fold.webp" width="240" alt="Lattice continuing across a right angle"> |
| Select the curved wall of a Ø60 × 90 mm cylinder. Use 48 cells. Leave the caps out. | Select two 60 × 90 mm wings meeting at 90°. Use 32 cells. |

Both illustrations use seed 42, 50% variation, 2 mm ribs, a matching border and 65% maximised radii. Start with **Create solid** off to inspect the sheet, then use **3 mm symmetric** thickness. The reference cylinder should measure Ø63 mm outside and Ø57 mm inside. The images are renders of numerical examples.

## Curved ribs

The [Cell edges controls](cells.md#cell-edges) work in the developed layout. Folded panels share the curves across joins. Full cylinders and closed strips repeat the same bend direction and handle bias across the seam. Try the sleeve with **Bézier**, **8% Bend**, **35% Handle length** and **25% Handle bias**. Check the sheet before thickening.

Full frustums and the freeform pilot use individual opening planes. On those surfaces each opening bows inward, so the ribs can widen between junctions. High **Wave mix** produces two inward lobes there. Check the local width and the border on the finished part. If regeneration fails, reduce Bend or use a smaller fixed radius.

## Choosing the faces

| Geometry | Selection and limits |
| --- | --- |
| Cylinder | Select the complete wall for a continuous wrap. Partial walls, trimmed ends and windows keep their real boundaries. |
| Fold or bend | Select both faces of sharp creases explicitly. Cylindrical bends in a mixed strip need straight joins along the generators and a sweep up to 180° per bend face. |
| Closed prism | Select all side walls and exclude the caps. The faces must unfold to one repeating strip with a perpendicular closure edge. |
| Cone | Trim off the apex. Use a full frustum with two complete circular ends or a single open sector. Full frustums with windows are unsupported. |
| Sphere or smooth patch | Enable **Freeform pilot**. See the limits below. |

**Include tangent neighbours** follows smooth joins. **Stop edges** limit automatic expansion. Explicitly selected faces stay included. Avoid disconnected faces, branches and overlapping flat layouts.

**Layout angle** rotates a sleeve or frustum, changes a planar sampling frame, or shifts the pattern around a rectangular strip. On a 40 × 60 mm prism, 90° advances by 50 mm. The optional **Cylinder reference** takes a transverse edge or a mate connector's X axis as the angular origin.

**Normal thickness** is the total solid thickness. Symmetric puts half on each side. The one-sided options follow or oppose the face normal. If only thickening fails, inspect the sheet at folds and reduce or reverse the thickness.

## Freeform pilot

For a first trial, use a Ø60 mm sphere, 30 cells and 24 subdivisions. A full sphere has no perimeter. Spherical caps and bands need parallel circular rims. Other smooth patches need complete rectangular surface parameter domains with matching samples on tangent joins. Arbitrary holes, sharp folds and singular patches are outside this mode.

The pilot uses spherical distances or a triangulated surface approximation. It fits radii in local tangent planes. Turn on **Check refinement** at 36 subdivisions to compare with 24. A warning appears if neighbours change or a cell junction moves more than 0.10 mm. This measures the layout before rounding. Check finished rib widths, corner radii and normal thickness separately.

## Troubleshooting

- If one opening collapses, reduce rib width, border or count. Change the seed to move a short edge.
- If one cell turns too far around a narrow end, increase the count or lower variation.
- For complex trims start with 15–50 cells. Higher subdivision counts and refinement checks increase regeneration cost.
- A visible face split can remain at a seam. Inspect a section for a gap or an extra wall.

The numerical examples were checked outside Onshape. The full range of wrap, trim, join and solid operations still needs validation in native Part Studios.
