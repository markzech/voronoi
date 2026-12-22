FeatureScript 2815;
import(path : "onshape/std/geometry.fs", version : "2815.0");

// Paste this entire file into a new Feature Studio and commit.
// Select one shaded region of a finished sketch. Hide the source sketch
// after accepting the feature to select the new profiles more easily.
// Use surface output for holes, ellipses and splines. A sketch would also
// make the interiors of holes selectable. A surface keeps them empty.

const VOR_COUNT = { (unitless) : [1, 30, 150] } as IntegerBoundSpec;
const VOR_VARIATION = { (unitless) : [0, 50, 100] } as IntegerBoundSpec;
const VOR_SEED = { (unitless) : [1, 42, 1000000] } as IntegerBoundSpec;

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

        annotation { "Name" : "Surface output", "Default" : false, "Description" : "Keep the split surface for holes, splines or elliptical edges." }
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
        if (!definition.surfaceOutput)
        {
            const outputId = id + "profiles";
            vorSketch(context, outputId, pl, evaluateQuery(context, qOwnedByBody(sheet, EntityType.EDGE)));
            if (size(evaluateQuery(context, qSketchRegion(outputId))) != total)
                throw regenError("Profile count differs from the trimmed surface. Enable surface output for holes or try another seed.", ["surfaceOutput", "seed"]);
            opDeleteBodies(context, id + "clearSheet", { "entities" : sheet });
        }
    });
