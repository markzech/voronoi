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

// The same controls are included here so each Feature Studio stands alone.
export enum VorEdgeStyle
{
    annotation { "Name" : "Straight" }
    STRAIGHT,
    annotation { "Name" : "Spline" }
    SPLINE,
    annotation { "Name" : "Bézier" }
    BEZIER
}
const VOR_BEND = { (unitless) : [0, 10, 25] } as RealBoundSpec;
const VOR_WAVE = { (unitless) : [0, 20, 100] } as RealBoundSpec;
const VOR_SLOPE = { (unitless) : [0, 100, 150] } as RealBoundSpec;
const VOR_HANDLE = { (unitless) : [15, 33, 45] } as RealBoundSpec;
const VOR_BIAS = { (unitless) : [-100, 0, 100] } as RealBoundSpec;

function vorCurved(def is map) returns boolean
{
    return (def.edgeStyle == VorEdgeStyle.SPLINE || def.edgeStyle == VorEdgeStyle.BEZIER) && def.bend > 0;
}

// A and B are in millimetres. Limit the transverse slope so a side stays
// in the fan between its endpoints and its site. Far extensions of a
// bisector and tiny spans next to a wide rib need especially gentle bends.
function vorSpan(sk is Sketch, label is string, a is Vector, b is Vector, site is Vector,
                 signValue is number, sense is number, def is map, localOnly is boolean)
{
    const chord = b - a;
    const span = norm(chord);
    const along = chord / span;
    const normal = vector(-along[1], along[0]);
    const height = abs(dot(site - a, normal));
    const reach = max(abs(dot(site - a, along)), abs(dot(site - b, along)));
    var fraction = def.bend / 100;
    var slopeFactor = 1;
    var curvatureFactor = 1;
    if (def.edgeStyle == VorEdgeStyle.BEZIER)
    {
        const handle = def.handleLength / 100;
        slopeFactor = (4 / 3) * (1 + abs(def.handleBias) / 100) / handle;
        curvatureFactor = 12 * (1 + abs(def.handleBias) / 100) * (0.33 / handle)^2;
    }
    else
    {
        slopeFactor = 3.6 * (1 + def.waveMix / 100) * max(1, def.endSlope / 100);
        curvatureFactor = 14 + 0.35 * def.waveMix + 0.4 * abs(def.endSlope - 100);
    }
    fraction = min(fraction, 0.78 * height / (slopeFactor * reach));
    if (def.width != undefined)
        fraction = min(fraction, 1.25 * span / (curvatureFactor * (def.width / millimeter)));
    const lift = span * fraction * signValue;
    if (abs(lift) < 0.0001 || span < 0.005)
    {
        skLineSegment(sk, label, { "start" : a * millimeter, "end" : b * millimeter });
        return;
    }
    if (def.edgeStyle == VorEdgeStyle.BEZIER)
    {
        const advance = chord * (def.handleLength / 100);
        const bias = sense * def.handleBias / 100;
        const handle = normal * (4 * lift / 3);
        const p = a + advance + handle * (1 + bias);
        const q = b - advance + handle * (1 - bias);
        skBezier(sk, label, { "points" : [a * millimeter, p * millimeter, q * millimeter, b * millimeter] });
    }
    else
    {
        // Local punches bend only inward. Blend to a double lobe there.
        const mix = def.waveMix / 100;
        var pts = [a * millimeter];
        for (var k = 1; k < 4; k += 1)
        {
            const u = k / 4;
            const wave = sin(360 * u * degree);
            const y = (1 - mix) * sin(180 * u * degree) + mix * (localOnly ? abs(wave) : sense * wave);
            pts = append(pts, (a + u * chord + normal * (lift * y)) * millimeter);
        }
        const slope = normal * (PI * lift * def.endSlope / 100);
        const first = 1 - mix + 2 * mix * (localOnly ? 1 : sense);
        const last = localOnly ? -first : mix - 1 + 2 * mix * sense;
        skFitSpline(sk, label, { "points" : append(pts, b * millimeter),
                    "parameters" : [0, 0.25, 0.5, 0.75, 1],
                    "startDerivative" : (chord + first * slope) * millimeter,
                    "endDerivative" : (chord + last * slope) * millimeter });
    }
}

// Use the original site numbers, including on translated copies. Reversing
// a pair reverses the normal, wave and handle bias together at a seam.
function vorDivider(sk is Sketch, label is string, a is Vector, b is Vector, site is Vector,
                    i is number, j is number, def is map)
{
    if (!vorCurved(def))
    {
        skLineSegment(sk, label, { "start" : a * millimeter, "end" : b * millimeter });
        return;
    }
    const p = i % def.count;
    const q = j % def.count;
    const sense = p < q ? 1 : -1;
    const phase = sin((12.9898 * min(p, q) + 78.233 * max(p, q) + 1.713 * def.seed) * radian);
    const weight = (phase < 0 ? -1 : 1) * (0.65 + 0.35 * abs(phase));
    vorSpan(sk, label, a, b, site, sense * weight, sense, def, false);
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

function vorTools(sk is Sketch, sites is array, lo is Vector, hi is Vector, def is map)
{
    const pad = norm(hi - lo) * (vorCurved(def) ? 0.005 : 0.05);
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
                vorDivider(sk, "e" ~ i ~ "_" ~ node.owner, prev, node.p, sites[i], i, node.owner, def);
            prev = node.p;
        }
    }
}

// Rebuild the trimmed network using native sketch primitives.
// A trim or offset of a spline need not be a polynomial cubic. Refit
// splines in arc length or subdivide a cubic fit where its samples miss
// by over 0.002 mm. All pieces share the exact sampled endpoints.
function vorRefit(context is Context, sk is Sketch, label is string, pl is Plane, edge is Query, def is map)
{
    const cubic = def.edgeStyle == VorEdgeStyle.BEZIER;
    var params = [];
    for (var k = 0; k <= 24; k += 1)
        params = append(params, k / 24);
    const samples = evEdgeTangentLines(context, { "edge" : edge, "parameters" : params,
                                                  "arcLengthParameterization" : !cubic });
    var pts = [];
    for (var sample in samples)
        pts = append(pts, worldToPlane(pl, sample.origin));
    if (!cubic)
    {
        const yAxis = cross(pl.normal, pl.x);
        const length = evLength(context, { "entities" : edge });
        const first = samples[0].direction;
        const last = samples[24].direction;
        skFitSpline(sk, label, { "points" : pts, "parameters" : params,
                   "startDerivative" : vector(dot(first, pl.x), dot(first, yAxis)) * length,
                   "endDerivative" : vector(dot(last, pl.x), dot(last, yAxis)) * length });
        return;
    }
    var startIndex = 0;
    while (startIndex < 24)
    {
        var step = 24;
        while (startIndex + step > 24)
            step /= 2;
        const a = pts[startIndex];
        while (true)
        {
            const d = pts[startIndex + step];
            const w = 27 * pts[startIndex + step / 3] - 8 * a - d;
            const z = 27 * pts[startIndex + 2 * step / 3] - a - 8 * d;
            const b = (2 * w - z) / 18;
            const c = (2 * z - w) / 18;
            var fits = true;
            for (var k = 1; k < step; k += 1)
            {
                const u = k / step;
                const v = 1 - u;
                const estimate = v^3 * a + 3 * v^2 * u * b + 3 * v * u^2 * c + u^3 * d;
                if (norm(estimate - pts[startIndex + k]) > 0.002 * millimeter)
                    fits = false;
            }
            if (fits || step <= 3)
            {
                skBezier(sk, label ~ "_" ~ startIndex, { "points" : [a, b, c, d] });
                startIndex += step;
                break;
            }
            step /= 2;
        }
    }
}

function vorSketch(context is Context, sketchId is Id, pl is Plane, edges is array, def is map)
{
    const sk = newSketchOnPlane(context, sketchId, { "sketchPlane" : pl });
    var k = 0;
    for (var edge in edges)
    {
        const curve = evCurveDefinition(context, { "edge" : edge, "returnBSplinesAsOther" : true });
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
        else if (vorCurved(def))
            vorRefit(context, sk, label, pl, edge, def);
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
        if (definition.edgeStyle != VorEdgeStyle.STRAIGHT)
        {
            annotation { "Name" : "Bend (%)", "Description" : "Target bend relative to the span. Short and crowded edges are limited locally. Zero restores straight dividers." }
            isReal(definition.bend, VOR_BEND);
            if (definition.edgeStyle == VorEdgeStyle.SPLINE)
            {
                annotation { "Name" : "Wave mix (%)", "Description" : "Blend a single bow into an S-shaped wave." }
                isReal(definition.waveMix, VOR_WAVE);
                annotation { "Name" : "End slope (%)", "Description" : "Zero aligns the end tangents with the chord. 100 follows the wave." }
                isReal(definition.endSlope, VOR_SLOPE);
            }
            else
            {
                annotation { "Name" : "Handle length (%)", "Description" : "Distance of both control points along the chord, measured from their respective ends." }
                isReal(definition.handleLength, VOR_HANDLE);
                annotation { "Name" : "Handle bias (%)", "Description" : "Shift the bow toward one end. Zero gives balanced handles." }
                isReal(definition.handleBias, VOR_BIAS);
            }
        }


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
            vorTools(sk, sites, lo, hi, definition);
            skSolve(sk);
            opSplitFace(context, id + "trim", {
                        "faceTargets" : faces,
                        // Bézier control polygons must never split the sheet.
                        "edgeTools" : qConstructionFilter(qCreatedBy(toolId, EntityType.EDGE), ConstructionObject.NO),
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
            vorSketch(context, outputId, pl, evaluateQuery(context, qOwnedByBody(sheet, EntityType.EDGE)), definition);
            if (size(evaluateQuery(context, qSketchRegion(outputId))) != total)
                throw regenError("Profile count differs from the trimmed surface. Enable surface output for holes or try another seed.", ["surfaceOutput", "seed"]);
            opDeleteBodies(context, id + "clearSheet", { "entities" : sheet });
        }
    });
