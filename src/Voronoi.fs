FeatureScript 3149;
import(path : "onshape/std/geometry.fs", version : "3149.0");

// Paste this entire file into a new Feature Studio and commit.
// Select one shaded region of a finished sketch. Hide the source sketch
// after accepting the feature to select the new profiles more easily.
// Use surface output for holes, ellipses and splines. A sketch would also
// make the interiors of holes selectable. A surface keeps them empty.

const VOR_COUNT = { (unitless) : [1, 30, 150] } as IntegerBoundSpec;
const VOR_VARIATION = { (unitless) : [0, 50, 100] } as IntegerBoundSpec;
const VOR_SEED = { (unitless) : [1, 42, 1000000] } as IntegerBoundSpec;

export enum VorEdgeStyle
{
    annotation { "Name" : "Straight" }
    STRAIGHT,
    annotation { "Name" : "Spline" }
    SPLINE,
    annotation { "Name" : "Bézier" }
    BEZIER
}
const VOR_SPLINE_PULL = { (unitless) : [0, 80, 100] } as RealBoundSpec;
const VOR_BEZIER_PULL = { (unitless) : [0, 60, 100] } as RealBoundSpec;

function vorCurved(def is map) returns boolean
{
    return def.edgeStyle == VorEdgeStyle.SPLINE || def.edgeStyle == VorEdgeStyle.BEZIER;
}

// A tiny bevel between longer sides leaves almost no room for its two
// handles. Bridge it with a single span bounded by the neighbouring
// tangents. Use the original loop for every decision, including the seam.
function vorTurn2(a is Vector, b is Vector) returns number
{
    return a[0] * b[1] - a[1] * b[0];
}

function vorSmoothSides(sides is array) returns array
{
    const n = size(sides);
    if (n <= 3)
        return sides;
    var area = 0;
    for (var i = 0; i < n; i += 1)
        area += vorTurn2(sides[i].mid - sides[0].mid, sides[(i + 1) % n].mid - sides[0].mid);
    const sense = area < 0 ? -1 : 1;
    var kept = [];
    for (var i = 0; i < n; i += 1)
    {
        const prev = sides[(i + n - 1) % n];
        const here = sides[i];
        const nextSide = sides[(i + 1) % n];
        // One quarter of the harmonic mean of the neighbouring lengths.
        const limit = 0.5 * prev.half * nextSide.half / (prev.half + nextSide.half);
        if (here.half < limit && prev.extend != true && here.extend != true &&
            sense * vorTurn2(prev.dir, here.dir) > 1e-6 &&
            sense * vorTurn2(here.dir, nextSide.dir) > 1e-6 &&
            sense * vorTurn2(prev.dir, nextSide.dir) > 1e-6)
            continue;
        kept = append(kept, here);
    }
    return size(kept) >= 3 ? kept : sides;
}

// Opposed handles at each retained anchor share the same tangent and
// magnitude on both spans. The closing span uses the same cyclic rule.
function vorMidLoop(sk is Sketch, label is string, guide is array, def is map)
{
    const spline = def.edgeStyle == VorEdgeStyle.SPLINE;
    const pull = (spline ? def.splinePull : def.bezierPull) / 100;
    const sides = pull > 0 && def.smoothShort != false ? vorSmoothSides(guide) : guide;
    const n = size(sides);
    if (n < 2)
        throw regenError("The opening has too few sides to form a curve.", ["edgeStyle"]);
    var handles = [];
    for (var i = 0; i < n; i += 1)
    {
        const side = sides[i];
        var reach = side.half;
        if (spline)
        {
            // Use one tangent magnitude for both spans at this anchor.
            // Half the harmonic mean of chord lengths damps long/short transitions.
            const left = norm(side.mid - sides[(i + n - 1) % n].mid);
            const right = norm(side.mid - sides[(i + 1) % n].mid);
            if (min(left, right) < 1e-6)
                throw regenError("Two side midpoints coincide. Change the seed or cell count.", ["seed", "count"]);
            reach = min(reach, left * right / (left + right));
        }
        handles = append(handles, side.dir * (pull * reach));
    }
    for (var i = 0; i < n; i += 1)
    {
        const j = (i + 1) % n;
        const a = sides[i].mid * millimeter;
        const b = sides[j].mid * millimeter;
        const name = label ~ "span" ~ i;
        if (sides[i].extend == true)
        {
            // This vertex is on the artificial clipping frame. Carry both
            // sides past the real boundary so a zero rim stays open.
            const corner = sides[i].end * millimeter;
            skLineSegment(sk, name ~ "a", { "start" : a, "end" : corner });
            skLineSegment(sk, name ~ "b", { "start" : corner, "end" : b });
        }
        else if (pull == 0 && n > 2)
            skLineSegment(sk, name, { "start" : a, "end" : b });
        else
        {
            const h = handles[i] * millimeter;
            const k = handles[j] * millimeter;
            if (n == 2 && pull == 0)
                throw regenError("A two-sided opening needs positive pull.", ["edgeStyle"]);
            if (spline)
                skFitSpline(sk, name, { "points" : [a, b], "parameters" : [0, 1],
                            "startDerivative" : 3 * h, "endDerivative" : 3 * k });
            else
                skBezier(sk, name, { "points" : [a, a + h, b - k, b] });
        }
    }
}

// B-rep edges are unordered. Follow connected endpoints and reverse the
// tangent with the edge. For curved trims use the half-arc-length tangent.
function vorMidFace(context is Context, sk is Sketch, label is string, face is Query, pl is Plane, def is map)
{
    const axisY = cross(pl.normal, pl.x);
    var edges = [];
    for (var edge in evaluateQuery(context, qAdjacent(face, AdjacencyType.EDGE, EntityType.EDGE)))
    {
        const loc = evEdgeTangentLines(context, { "edge" : edge, "parameters" : [0, 0.5, 1],
                                                 "arcLengthParameterization" : true });
        const a = worldToPlane(pl, loc[0].origin) / millimeter;
        const b = worldToPlane(pl, loc[2].origin) / millimeter;
        const mid = worldToPlane(pl, loc[1].origin) / millimeter;
        const d = loc[1].direction;
        if (norm(a - b) < 1e-6)
        {
            // A whole circle or periodic edge has no distinct end vertices.
            const ring = evEdgeTangentLines(context, { "edge" : edge, "parameters" : [0, 0.25, 0.5, 0.75],
                                                       "arcLengthParameterization" : true });
            var anchors = [];
            for (var pos in ring)
                anchors = append(anchors, { "mid" : worldToPlane(pl, pos.origin) / millimeter,
                    "dir" : vector(dot(pos.direction, pl.x), dot(pos.direction, axisY)),
                    "half" : evLength(context, { "entities" : edge }) / (8 * millimeter) });
            vorMidLoop(sk, label ~ "ring" ~ size(edges), anchors, def);
            edges = append(edges, { "used" : true });
        }
        else
            edges = append(edges, { "a" : a, "b" : b, "mid" : mid, "used" : false,
                "dir" : vector(dot(d, pl.x), dot(d, axisY)), "half" : min(norm(a - mid), norm(b - mid)) });
    }
    for (var start = 0; start < size(edges); start += 1)
    {
        if (edges[start].used)
            continue;
        var point = edges[start].a;
        var sides = [];
        for (var step = 0; step < size(edges); step += 1)
        {
            var found = false;
            for (var k = 0; k < size(edges); k += 1)
            {
                const side = edges[k];
                if (side.used)
                    continue;
                const forward = norm(point - side.a) < 1e-5;
                if (!forward && norm(point - side.b) >= 1e-5)
                    continue;
                sides = append(sides, { "mid" : side.mid, "half" : side.half,
                                  "dir" : forward ? side.dir : -side.dir });
                edges[k].used = true;
                point = forward ? side.b : side.a;
                found = true;
                break;
            }
            if (!found)
                throw regenError("Could not follow the cell outline. Try another seed.", ["seed"]);
            if (norm(point - edges[start].a) < 1e-5)
                break;
        }
        vorMidLoop(sk, label ~ "loop" ~ start, sides, def);
    }
}

// Park-Miller generator. Integer products remain exactly representable.
function nextVorState(state is number) returns number
{
    return (48271 * state) % 2147483647;
}

// All 2D coordinates in the numerical routines are in millimetres.
function vorSites(context is Context, def is map, pl is Plane, lo is Vector, hi is Vector) returns array
{
    const areaMM = evArea(context, { "entities" : def.region }) / (millimeter * millimeter);
    const spacing = 0.88 * (1 - def.variation / 100) * sqrt(areaMM / def.count);
    const target2 = spacing * spacing;
    var state = nextVorState(nextVorState(def.seed));
    var sites = [];
    var attempts = 0;
    for (var i = 0; i < def.count; i += 1)
    {
        var best = lo;
        var best2 = -1;
        var accepted = 0;
        // A bounded best-candidate fallback avoids stalling at high density.
        while (accepted < 24)
        {
            attempts += 1;
            if (attempts > 20000)
                throw regenError("Very thin region. Reduce the count or increase variation.", ["count", "variation"]);
            state = nextVorState(state);
            const u = state / 2147483647;
            state = nextVorState(state);
            const v = state / 2147483647;
            const p = lo + vector(u * (hi[0] - lo[0]), v * (hi[1] - lo[1]));
            if (isQueryEmpty(context, qContainsPoint(def.region, planeToWorld(pl, p * millimeter))))
                continue;
            accepted += 1;
            var nearest2 = 1e30;
            for (var site in sites)
            {
                const d = p - site;
                nearest2 = min(nearest2, dot(d, d));
            }
            if (nearest2 > best2)
            {
                best2 = nearest2;
                best = p;
            }
            if (best2 >= target2 && best2 > 1e-10)
                break;
        }
        if (best2 <= 1e-10)
            throw regenError("Sites are too close. Reduce the count.", ["count"]);
        sites = append(sites, best);
    }
    return sites;
}

// Clip a convex polygon to the half-plane nearer site i than site j.
// Each vertex carries the index of the neighbour across its INCOMING edge.
// A negative index marks an artificial bounding edge.
function vorClip(poly is array, a is Vector, b is Vector, j is number) returns array
{
    const delta = b - a;
    const midPoint = (a + b) / 2;
    var outPoly = [];
    var prev = poly[size(poly) - 1];
    var lastD = dot(prev.p - midPoint, delta);
    for (var curr in poly)
    {
        const d = dot(curr.p - midPoint, delta);
        if ((lastD <= 0) != (d <= 0))
        {
            const hit = prev.p + (curr.p - prev.p) * (lastD / (lastD - d));
            outPoly = append(outPoly, { "p" : hit, "owner" : (lastD <= 0 ? curr.owner : j) });
        }
        if (d <= 0)
            outPoly = append(outPoly, curr);
        prev = curr;
        lastD = d;
    }
    return outPoly;
}

function vorTools(sk is Sketch, sites is array, lo is Vector, hi is Vector)
{
    const pad = norm(hi - lo) * 0.05;
    const s = lo - vector(pad, pad);
    const t = hi + vector(pad, pad);
    const frame = [{ "p" : s, "owner" : -1 },
                   { "p" : vector(t[0], s[1]), "owner" : -1 },
                   { "p" : t, "owner" : -1 },
                   { "p" : vector(s[0], t[1]), "owner" : -1 }];
    for (var i = 0; i < size(sites); i += 1)
    {
        var poly = frame;
        for (var j = 0; j < size(sites); j += 1)
        {
            if (j != i)
                poly = vorClip(poly, sites[i], sites[j], j);
        }
        var prev = poly[size(poly) - 1].p;
        for (var node in poly)
        {
            // Emit each shared edge exactly once.
            if (node.owner > i && norm(node.p - prev) > 1e-5)
                skLineSegment(sk, "e" ~ i ~ "_" ~ node.owner,
                    { "start" : prev * millimeter, "end" : node.p * millimeter });
            prev = node.p;
        }
    }
}

// Rebuild the trimmed network using native sketch primitives.
function vorSketch(context is Context, sketchId is Id, pl is Plane, edges is array)
{
    const sk = newSketchOnPlane(context, sketchId, { "sketchPlane" : pl });
    var k = 0;
    for (var edge in edges)
    {
        const curve = evCurveDefinition(context, { "edge" : edge });
        const samples = evEdgeTangentLines(context, { "edge" : edge, "parameters" : [0, 0.5, 1] });
        const a = worldToPlane(pl, samples[0].origin);
        const b = worldToPlane(pl, samples[2].origin);
        const label = "segment" ~ k;
        if (curve is Line)
            skLineSegment(sk, label, { "start" : a, "end" : b });
        else if (curve is Circle)
        {
            if (norm(a - b) < 1e-8 * meter)
                skCircle(sk, label, { "center" : worldToPlane(pl, curve.coordSystem.origin), "radius" : curve.radius });
            else
                skArc(sk, label, { "start" : a, "mid" : worldToPlane(pl, samples[1].origin), "end" : b });
        }
        else
            throw regenError("Enable surface output to preserve this boundary curve.", ["surfaceOutput"]);
        k += 1;
    }
    skSolve(sk);
}

annotation { "Feature Type Name" : "Voronoi cells" }
export const voronoiCells = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Closed sketch region", "Filter" : EntityType.FACE && SketchObject.YES, "MaxNumberOfPicks" : 1 }
        definition.region is Query;

        annotation { "Name" : "Number of cells" }
        isInteger(definition.count, VOR_COUNT);

        annotation { "Name" : "Cell size variation (%)", "Description" : "0 favours even spacing. 100 uses independent random points." }
        isInteger(definition.variation, VOR_VARIATION);

        annotation { "Name" : "Random seed" }
        isInteger(definition.seed, VOR_SEED);

        annotation { "Name" : "Cell edges", "Default" : VorEdgeStyle.STRAIGHT }
        definition.edgeStyle is VorEdgeStyle;
        if (definition.edgeStyle == VorEdgeStyle.SPLINE)
        {
            annotation { "Name" : "Spline pull (%)", "Description" : "Pull along each side at its midpoint. Neighbouring spans balance the tangent length. Zero connects midpoints directly." }
            isReal(definition.splinePull, VOR_SPLINE_PULL);
        }
        else if (definition.edgeStyle == VorEdgeStyle.BEZIER)
        {
            annotation { "Name" : "Bézier pull (%)", "Description" : "Move both handles from the midpoint towards the ends of its side. At 100% they reach the vertices." }
            isReal(definition.bezierPull, VOR_BEZIER_PULL);
        }
        if (definition.edgeStyle != VorEdgeStyle.STRAIGHT)
        {
            annotation { "Name" : "Smooth short sides", "Default" : true,
                         "Description" : "Join across very short sides to avoid pointed corners. Turn off to pass through every midpoint." }
            definition.smoothShort is boolean;
        }

        annotation { "Name" : "Surface output", "Default" : false, "Description" : "Keep the split sheet for straight cells or a separate sheet per midpoint loop." }
        definition.surfaceOutput is boolean;
    }
    {
        if (size(evaluateQuery(context, definition.region)) != 1)
            throw regenError("Select one shaded region of a finished sketch.", ["region"]);
        const pl = evOwnerSketchPlane(context, { "entity" : definition.region });
        const bounds = evBox3d(context, { "topology" : definition.region, "cSys" : planeToCSys(pl), "tight" : true });
        const lo = vector(bounds.minCorner[0], bounds.minCorner[1]) / millimeter;
        const hi = vector(bounds.maxCorner[0], bounds.maxCorner[1]) / millimeter;
        const surfaceId = id + "sheet";
        opExtractSurface(context, surfaceId, { "faces" : definition.region, "offset" : 0 * meter });
        const sheet = qCreatedBy(surfaceId, EntityType.BODY);
        const faces = qOwnedByBody(sheet, EntityType.FACE);
        if (definition.count > 1)
        {
            const sites = vorSites(context, definition, pl, lo, hi);
            const toolId = id + "bisectors";
            const sk = newSketchOnPlane(context, toolId, { "sketchPlane" : pl });
            vorTools(sk, sites, lo, hi);
            skSolve(sk);
            opSplitFace(context, id + "trim", {
                        "faceTargets" : faces,
                        "edgeTools" : qCreatedBy(toolId, EntityType.EDGE),
                        "extendToCompletion" : false });
            opDeleteBodies(context, id + "clearTools", { "entities" : qCreatedBy(toolId, EntityType.BODY) });
        }
        const total = size(evaluateQuery(context, faces));
        if (total < definition.count)
            throw regenError("Some cells could not be separated. Try another seed or fewer cells.", ["seed", "count"]);
        if (total > definition.count)
            reportFeatureWarning(context, id, "The boundary divides some cells into separate pieces. Resulting faces: " ~ total);
        if (vorCurved(definition))
        {
            // Adjacent cells touch at a single midpoint. Separate sketches
            // prevent the spaces between three cells becoming extra profiles.
            var index = 0;
            for (var face in evaluateQuery(context, faces))
            {
                const outputId = id + ("profile" ~ index);
                const sk = newSketchOnPlane(context, outputId, { "sketchPlane" : pl });
                vorMidFace(context, sk, "cell", face, pl, definition);
                skSolve(sk);
                const profile = qSketchRegion(outputId, true);
                if (size(evaluateQuery(context, profile)) != 1)
                    throw regenError("The midpoint outline crosses itself. Change pull or seed.", ["edgeStyle", "seed"]);
                if (definition.surfaceOutput)
                {
                    opExtractSurface(context, id + ("cell" ~ index), { "faces" : profile, "offset" : 0 * meter });
                    opDeleteBodies(context, id + ("remove" ~ index), { "entities" : qCreatedBy(outputId, EntityType.BODY) });
                }
                index += 1;
            }
            opDeleteBodies(context, id + "clearSheet", { "entities" : sheet });
            return;
        }
        if (!definition.surfaceOutput)
        {
            const outputId = id + "profiles";
            vorSketch(context, outputId, pl, evaluateQuery(context, qOwnedByBody(sheet, EntityType.EDGE)));
            if (size(evaluateQuery(context, qSketchRegion(outputId))) != total)
                throw regenError("Profile count differs from the trimmed surface. Enable surface output for holes or try another seed.", ["surfaceOutput", "seed"]);
            opDeleteBodies(context, id + "clearSheet", { "entities" : sheet });
        }
    });
