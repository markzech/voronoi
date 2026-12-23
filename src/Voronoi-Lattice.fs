FeatureScript 2815;
import(path : "onshape/std/geometry.fs", version : "2815.0");

// Voronoi lattice. Paste the entire file into its own Feature Studio.
// Circular boundary cells use line and arc tangencies without trial copies.
// For convex cells a second profile can span short perimeter fragments.
// This profile uses inward chords (0.01 mm maximum chord sagitta)
// when it improves the smallest blend. The outside outline stays exact.
// A rejected boundary fillet is retried locally and reported as a warning.
// Rib width is measured across a straight shared edge. The border follows
// rib width unless overridden. Zero trims the ribs flush with the outline. Radius is measured in the plane of the sketch.
// Default output is a closed lattice sketch. Solid creates a new part.
// Use solid output for spline or elliptical boundaries. Small cells that
// cannot fit the requested dimensions cause a diagnostic, not a rescale.

const LATTICE_WIDTH = { (millimeter) : [0.01, 2, 10000] } as LengthBoundSpec;
const LATTICE_BORDER = { (millimeter) : [0, 2, 10000] } as LengthBoundSpec;
const LATTICE_RADIUS = { (millimeter) : [0, 1, 10000] } as LengthBoundSpec;
const LATTICE_DEPTH = { (millimeter) : [0.01, 3, 100000] } as LengthBoundSpec;
const RADIUS_PERCENT = { (unitless) : [0, 100, 100] } as RealBoundSpec;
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

// Identify convex, straight-sided cells by testing both endpoints of
// each segment against every supporting line. No edge ordering assumed.
// Other cells use the native offset and fillet operations below.
function latticePlanes(context is Context, face is Query, pl is Plane) returns array
{
    var ends = [];
    var lines = [];
    for (var edge in evaluateQuery(context, qAdjacent(face, AdjacencyType.EDGE, EntityType.EDGE)))
    {
        const curve = evCurveDefinition(context, { "edge" : edge, "returnBSplinesAsOther" : true });
        if (!(curve is Line))
            return [];
        const pair = evEdgeTangentLines(context, { "edge" : edge, "parameters" : [0, 1] });
        const a = worldToPlane(pl, pair[0].origin) / millimeter;
        const b = worldToPlane(pl, pair[1].origin) / millimeter;
        const d = normalize(b - a);
        lines = append(lines, { "p" : a, "n" : vector(d[1], -d[0]),
                "rim" : !isQueryEmpty(context, qEdgeTopologyFilter(edge, EdgeTopology.ONE_SIDED)) });
        ends = append(append(ends, a), b);
    }
    var result = [];
    for (var ln in lines)
    {
        var low = 0;
        var high = 0;
        for (var p in ends)
        {
            const h = dot(p - ln.p, ln.n);
            low = min(low, h);
            high = max(high, h);
        }
        if (high > 1e-6 && low < -1e-6)
            return [];
        result = append(result, { "p" : ln.p, "rim" : ln.rim, "n" : (high > -low ? -ln.n : ln.n) });
    }
    return result;
}

// Grow all unconstrained radii at the same rate. For an exterior turn A,
// the tangent length on each adjacent side is R*tan(A/2). Once a side
// fills, its two ends freeze. Remaining radii keep growing independently.
// The percentage is applied only after the entire allocation is solved.
function fitExtraRadii(p is array, n is number, openEnds is boolean,
                       lo is Vector, hi is Vector, halfWidth is number) returns array
{
    var lengths = [];
    var normals = [];
    var factors = [];
    var radii = [];
    var active = [];
    for (var i = 0; i < n; i += 1)
    {
        const d = p[(i + 1) % n] - p[i];
        lengths = append(lengths, norm(d));
        normals = append(normals, normalize(vector(d[1], -d[0])));
        radii = append(radii, 0);
    }
    for (var i = 0; i < n; i += 1)
    {
        const u = normals[(i + n - 1) % n];
        const v = normals[i];
        const f = norm(u - v) / max(1e-14, norm(u + v));
        factors = append(factors, f);
        // Never round a corner on the artificial clipping rectangle.
        const margin = min(min(p[i][0] - lo[0], hi[0] - p[i][0]),
                           min(p[i][1] - lo[1], hi[1] - p[i][1]));
        active = append(active, f > 1e-9 && (!openEnds || margin > halfWidth + 1e-5));
    }
    for (var pass = 0; pass < n; pass += 1)
    {
        var stepSize = 1e30;
        var limiting = -1;
        for (var i = 0; i < n; i += 1)
        {
            const j = (i + 1) % n;
            const rate = (active[i] ? factors[i] : 0) + (active[j] ? factors[j] : 0);
            if (rate == 0)
                continue;
            const freeLength = lengths[i] - radii[i] * factors[i] - radii[j] * factors[j];
            if (freeLength / rate < stepSize)
            {
                stepSize = max(0, freeLength / rate);
                limiting = i;
            }
        }
        if (limiting < 0)
            break;
        for (var k = 0; k < n; k += 1)
            if (active[k])
                radii[k] += stepSize;
        active[limiting] = false;
        active[(limiting + 1) % n] = false;
    }
    return radii;
}

// Offset the original opening inward by d. Each surviving side retains
// its original index. A short bevel can vanish as the supports move.
function insetForBlends(points is array, normals is array, d is number) returns array
{
    var core = [];
    const n = size(normals);
    for (var i = 0; i < n; i += 1)
        core = append(core, { "p" : points[i], "owner" : (i + n - 1) % n });
    for (var i = 0; i < n; i += 1)
    {
        const c = points[i] - d * normals[i];
        core = vorClip(core, c - normals[i], c + normals[i], i);
        if (size(core) < 3)
            return [];
    }
    return core;
}

function safeCore(core is array) returns boolean
{
    const n = size(core);
    if (n < 3)
        return false;
    for (var i = 0; i < n; i += 1)
        if (norm(core[i].p - core[(i + 1) % n].p) < 1e-5)
            return false;
    return true;
}

// A rolling circle establishes a shared baseline before fitting the
// remaining space independently. This avoids freezing two corners at a
// microscopic radius just because they share a very short straight side.
function openingPlan(p is array, n is number,
                      scale is number, openEnds is boolean, lo is Vector, hi is Vector, halfWidth is number) returns map
{
    var normals = [];
    var xMin = p[0][0];
    var xMax = xMin;
    var yMin = p[0][1];
    var yMax = yMin;
    var artificial = false;
    for (var i = 0; i < n; i += 1)
    {
        const v = p[(i + 1) % n] - p[i];
        normals = append(normals, normalize(vector(v[1], -v[0])));
        xMin = min(xMin, p[i][0]);
        xMax = max(xMax, p[i][0]);
        yMin = min(yMin, p[i][1]);
        yMax = max(yMax, p[i][1]);
    }
    if (openEnds)
        artificial = min(min(xMin - lo[0], hi[0] - xMax),
                         min(yMin - lo[1], hi[1] - yMax)) < halfWidth + 1e-5;
    var low = 0;
    var high = min(xMax - xMin, yMax - yMin) / 2;
    // The oversized clipping frame must not set the visible blend size.
    if (artificial)
        high = min(high, norm(hi - lo) / 60);
    for (var pass = 0; pass < 12; pass += 1)
    {
        const test = (low + high) / 2;
        if (size(insetForBlends(p, normals, test)) >= 3)
            low = test;
        else
            high = test;
    }
    // Reserve half the inscribed radius, leaving room for variation.
    var baseRadius = low / 2;
    var core = insetForBlends(p, normals, baseRadius);
    for (var attempt = 0; attempt < 5 && !safeCore(core); attempt += 1)
    {
        baseRadius *= 0.93;
        core = insetForBlends(p, normals, baseRadius);
    }
    if (!safeCore(core))
    {
        baseRadius = 0;
        core = [];
        for (var i = 0; i < n; i += 1)
            core = append(core, { "p" : p[i], "owner" : (i + n - 1) % n });
    }
    const m = size(core);
    var vertices = [];
    for (var node in core)
        vertices = append(vertices, node.p);
    const extra = fitExtraRadii(vertices, m, openEnds, lo, hi, halfWidth + baseRadius);

    // Interpolate the support points of the sharp and fully rounded
    // profiles at each original normal. A vanished side shares one
    // rolling circle between its corners. At 100% emit it as one arc.
    var centers = [];
    var radii = [];
    var dirs = [];
    for (var i = 0; i < m; i += 1)
    {
        const first = core[i].owner;
        const last = core[(i + 1) % m].owner;
        const u = normals[first];
        const v = normals[last];
        const center = core[i].p - extra[i] * 2 * (u + v) / max(1e-20, dot(u + v, u + v));
        const radius = baseRadius + extra[i];
        if (scale == 1)
        {
            centers = append(centers, center);
            radii = append(radii, radius);
            dirs = append(dirs, v);
        }
        else
        {
            const steps = (last + n - first) % n;
            for (var k = 1; k <= steps; k += 1)
            {
                const j = (first + k) % n;
                centers = append(centers, (1 - scale) * p[j] + scale * center);
                radii = append(radii, scale * radius);
                dirs = append(dirs, normals[j]);
            }
        }
    }
    const count = size(dirs);
    if (count != (scale == 1 ? m : n))
        throw regenError("Could not match the opening edges. Try a fixed radius.", ["maximiseRadii"]);
    return { "centers" : centers, "radii" : radii, "dirs" : dirs };
}

function drawOpeningPlan(sk is Sketch, label is string, plan is map)
{
    const centers = plan.centers;
    const radii = plan.radii;
    const dirs = plan.dirs;
    const count = size(dirs);
    for (var i = 0; i < count; i += 1)
    {
        const nextIndex = (i + 1) % count;
        const u = dirs[(i + count - 1) % count];
        const v = dirs[i];
        const a = centers[i] + radii[i] * u;
        const b = centers[i] + radii[i] * v;
        const c = centers[nextIndex] + radii[nextIndex] * v;
        if (norm(b - a) > 1e-7)
        {
            const mid = centers[i] + radii[i] * normalize(u + v);
            if (norm(mid - (a + b) / 2) > 1e-7)
                skArc(sk, label ~ "a" ~ i, { "start" : a * millimeter,
                            "mid" : mid * millimeter, "end" : b * millimeter });
            else
                skLineSegment(sk, label ~ "t" ~ i, { "start" : a * millimeter, "end" : b * millimeter });
        }
        if (norm(c - b) > 1e-7)
            skLineSegment(sk, label ~ "s" ~ i, { "start" : b * millimeter, "end" : c * millimeter });
    }
}

// Inset each side by its allowance plus R, then expand with a rolling circle of
// radius R. Short sides may disappear without overlapping fillet arcs.
function latticeOpening(sk is Sketch, label is string, planes is array,
                        lo is Vector, hi is Vector, halfWidth is number, border is number, r is number,
                        autoScale is number, openEnds is boolean)
{
    var poly = [{ "p" : lo, "owner" : -1 },
                { "p" : vector(hi[0], lo[1]), "owner" : -1 },
                { "p" : hi, "owner" : -1 },
                { "p" : vector(lo[0], hi[1]), "owner" : -1 }];
    for (var ln in planes)
    {
        const inset = ln.rim ? border : halfWidth;
        const c = ln.p - (inset + r) * ln.n;
        poly = vorClip(poly, c - ln.n, c + ln.n, 0);
        if (size(poly) < 3)
            break;
    }
    var pts = [];
    for (var node in poly)
    {
        if (size(pts) == 0 || norm(pts[size(pts) - 1] - node.p) > 1e-5)
            pts = append(pts, node.p);
    }
    var n = size(pts);
    if (n > 1 && norm(pts[0] - pts[n - 1]) <= 1e-5)
        n -= 1;
    if (n < 3)
        throw regenError("Opening " ~ label ~ " is too small. Reduce border, rib width, radius or count.", ["width", "radius", "count"]);
    if (autoScale > 0)
    {
        drawOpeningPlan(sk, label, openingPlan(pts, n, autoScale, openEnds, lo, hi, halfWidth));
        return;
    }
    for (var i = 0; i < n; i += 1)
    {
        const a = pts[(i + n - 1) % n];
        const b = pts[i];
        const c = pts[(i + 1) % n];
        const u = normalize(b - a);
        const v = normalize(c - b);
        const m = vector(u[1], -u[0]);
        const t = vector(v[1], -v[0]);
        const startPt = b + r * m;
        const endPt = b + r * t;
        skLineSegment(sk, label ~ "s" ~ i, { "start" : (a + r * m) * millimeter,
                                             "end" : startPt * millimeter });
        if (r > 0 && norm(startPt - endPt) > 1e-6)
            skArc(sk, label ~ "a" ~ i, { "start" : startPt * millimeter,
                    "mid" : (b + r * normalize(m + t)) * millimeter, "end" : endPt * millimeter });
    }
}

function latticeExtrude(context is Context, opId is Id, profiles is Query, pl is Plane, depth is ValueWithUnits) returns Query
{
    opExtrude(context, opId, { "entities" : profiles, "direction" : pl.normal,
                "endBound" : BoundingType.BLIND, "endDepth" : depth });
    return qCreatedBy(opId, EntityType.BODY);
}

// Solve tangencies on the already inset cutter in millimetres. Each
// side points away from the joint. Positive curvature bends inward.
function boundaryJoint(sides is array) returns map
{
    if (size(sides) != 2)
        return {};
    const a = sides[0].dir;
    const b = sides[1].dir;
    const cosine = dot(a, b);
    const sine = norm(cross(a, b));
    if (sine < 1e-8)
        return {};
    const na = (b - cosine * a) / sine;
    const nb = (a - cosine * b) / sine;
    const ka = dot(sides[0].bend, na);
    const kb = dot(sides[1].bend, nb);
    // For center z, n.z = r + k*(|z|^2-r^2)/2 on each support.
    const u = (a + b) / sine;
    const v = (ka * b + kb * a) / sine;
    return { "sides" : sides, "normals" : [na, nb], "curvatures" : [ka, kb],
             "u" : u, "v" : v, "uv" : dot(u, v), "vv" : dot(v, v),
             "uu" : max(0, dot(u, u) - 1) };
}

// Return the two consumed arc lengths, or no solution if the offset
// supports no longer meet on the branch that starts at this corner.
function boundaryTravel(joint is map, r is number) returns array
{
    if (r <= 0)
        return [0, 0];
    const b = 1 - r * joint.uv;
    const c = r * r * joint.uu;
    const disc = b * b - joint.vv * c;
    if (disc <= 0 || b <= 0)
        return [];
    const z = r * joint.u + (c / (b + sqrt(disc))) * joint.v;
    var travel = [];
    for (var k = 0; k < 2; k += 1)
    {
        const curvature = joint.curvatures[k];
        const along = dot(z, joint.sides[k].dir);
        if (along < 0 || r * curvature >= 1)
            return [];
        var distanceMM = along;
        if (abs(curvature) > 1e-10)
            distanceMM = atan2(abs(curvature) * along, 1 - curvature * dot(z, joint.normals[k])) /
                         radian / abs(curvature);
        travel = append(travel, distanceMM);
    }
    return travel;
}

// Check one simultaneous growth step. The limiting edge freezes both
// endpoints. Negative codes distinguish a corner limit from a side limit.
function boundaryLimit(joints is array, lengths is array, values is array, active is array, stepMM is number) returns number
{
    var used = [];
    for (var k = 0; k < size(lengths); k += 1)
        used = append(used, 0);
    for (var i = 0; i < size(joints); i += 1)
    {
        if (joints[i].sides == undefined)
            continue;
        const travel = boundaryTravel(joints[i], values[i] + (active[i] ? stepMM : 0));
        if (size(travel) != 2)
            return -i - 2;
        for (var k = 0; k < 2; k += 1)
        {
            const idx = joints[i].sides[k].idx;
            used[idx] += travel[k];
            // Leave a small land so Parasolid can retain the original edge.
            if (used[idx] > lengths[idx] - min(0.001, 0.01 * lengths[idx]))
                return idx;
        }
    }
    return -1;
}

function boundaryRadii(context is Context, tool is Query, pl is Plane, points is array) returns array
{
    const bottom = qCoincidesWithPlane(qOwnedByBody(tool, EntityType.FACE), pl);
    const outline = qAdjacent(bottom, AdjacencyType.EDGE, EntityType.EDGE);
    var links = [];
    var lengths = [];
    var span = 0;
    for (var edge in evaluateQuery(context, outline))
    {
        const ends = evEdgeTangentLines(context, { "edge" : edge, "parameters" : [0, 1] });
        const curve = evCurveDefinition(context, { "edge" : edge, "returnBSplinesAsOther" : true });
        const len = evLength(context, { "entities" : edge }) / millimeter;
        span += len;
        for (var k = 0; k < 2; k += 1)
        {
            var bend = vector(0, 0, 0);
            if (curve is Circle)
                bend = normalize(curve.coordSystem.origin - ends[k].origin) / (curve.radius / millimeter);
            links = append(links, { "idx" : size(lengths), "p" : worldToPlane(pl, ends[k].origin),
                      "dir" : (k == 0 ? ends[k].direction : -ends[k].direction), "bend" : bend });
        }
        lengths = append(lengths, len);
    }
    var joints = [];
    var values = [];
    var active = [];
    for (var pt in points)
    {
        const p = worldToPlane(pl, pt);
        var sides = [];
        for (var link in links)
            if (norm(p - link.p) < 1e-5 * millimeter)
                sides = append(sides, link);
        const joint = boundaryJoint(sides);
        joints = append(joints, joint);
        active = append(active, joint.sides != undefined);
        values = append(values, 0);
    }
    for (var pass = 0; pass < size(joints); pass += 1)
    {
        var anyActive = false;
        for (var flag in active)
            anyActive = anyActive || flag;
        if (!anyActive)
            break;
        var low = 0;
        var high = max(span, 1);
        for (var grow = 0; grow < 10 && boundaryLimit(joints, lengths, values, active, high) == -1; grow += 1)
            high *= 2;
        var limiting = boundaryLimit(joints, lengths, values, active, high);
        for (var iter = 0; iter < 32 && high - low > 1e-6; iter += 1)
        {
            const test = (low + high) / 2;
            const hit = boundaryLimit(joints, lengths, values, active, test);
            if (hit == -1)
                low = test;
            else
            {
                high = test;
                limiting = hit;
            }
        }
        for (var i = 0; i < size(joints); i += 1)
        {
            if (!active[i])
                continue;
            values[i] += low;
            if (limiting == -1 || limiting == -i - 2 ||
                joints[i].sides[0].idx == limiting || joints[i].sides[1].idx == limiting)
                active[i] = false;
        }
    }
    return values;
}

// Some perimeter arcs terminate just before a rib. Preserving every
// endpoint forces an arbitrarily small blend. Build a second candidate
// from the already inset outline, so it cannot make a rib thinner.
// Circular arcs use inscribed chords with at most 0.01 mm sagitta.
// Restrict this alternative to one convex loop. Other cutters retain
// their analytic boundary fit. Coordinates are in the sketch plane (mm).
function convexInsetLoop(context is Context, tool is Query, pl is Plane) returns array
{
    const bottom = qCoincidesWithPlane(qOwnedByBody(tool, EntityType.FACE), pl);
    if (size(evaluateQuery(context, bottom)) != 1)
        return [];
    const edges = qAdjacent(bottom, AdjacencyType.EDGE, EntityType.EDGE);
    var segments = [];
    var hasArc = false;
    for (var edge in evaluateQuery(context, edges))
    {
        const curve = evCurveDefinition(context, { "edge" : edge, "returnBSplinesAsOther" : true });
        var divisions = 1;
        if (curve is Circle)
        {
            hasArc = true;
            const radiusMM = curve.radius / millimeter;
            const sweep = evLength(context, { "entities" : edge }) / curve.radius;
            const increment = 2 * acos(1 - min(0.2, 0.01 / radiusMM)) / radian;
            divisions = max(1, ceil(sweep / increment));
        }
        else if (!(curve is Line))
            return [];
        if (size(segments) + divisions > 96)
            return [];
        var parameters = [];
        for (var k = 0; k <= divisions; k += 1)
            parameters = append(parameters, k / divisions);
        const samples = evEdgeTangentLines(context, { "edge" : edge, "parameters" : parameters,
                                                        "arcLengthParameterization" : true });
        for (var k = 0; k < divisions; k += 1)
        {
            const a = worldToPlane(pl, samples[k].origin) / millimeter;
            const b = worldToPlane(pl, samples[k + 1].origin) / millimeter;
            if (norm(b - a) < 1e-5)
                return [];
            var center = undefined;
            if (curve is Circle)
                center = worldToPlane(pl, curve.coordSystem.origin) / millimeter;
            segments = append(segments, { "a" : a, "b" : b, "center" : center });
        }
    }
    const n = size(segments);
    if (!hasArc || n < 3)
        return [];
    // Orient every chord with its material on the left. A chord that
    // separates vertices, or an inward-curving side, invalidates the fit.
    var oriented = [];
    for (var seg in segments)
    {
        const d = normalize(seg.b - seg.a);
        const left = vector(-d[1], d[0]);
        var low = 0;
        var high = 0;
        for (var other in segments)
        {
            const h1 = dot(other.a - seg.a, left);
            const h2 = dot(other.b - seg.a, left);
            low = min(low, min(h1, h2));
            high = max(high, max(h1, h2));
        }
        if (low < -1e-6 && high > 1e-6)
            return [];
        const forward = high > -low;
        if (seg.center != undefined && dot(seg.center - seg.a, forward ? left : -left) <= 0)
            return [];
        oriented = append(oriented, forward ? seg : { "a" : seg.b, "b" : seg.a });
    }
    var loopPoints = [];
    var current = oriented[0];
    for (var i = 0; i < n; i += 1)
    {
        loopPoints = append(loopPoints, current.a);
        var found = -1;
        for (var k = 0; k < n; k += 1)
        {
            if (norm(current.b - oriented[k].a) < 1e-5)
            {
                if (found >= 0)
                    return [];
                found = k;
            }
        }
        if (found < 0 || ((found == 0) != (i == n - 1)))
            return [];
        current = oriented[found];
    }
    return loopPoints;
}

function smallestBlend(values is array) returns number
{
    var minimum = 1e30;
    for (var value in values)
        minimum = min(minimum, value);
    return minimum;
}

// Re-query the untouched vertical edge after each operation. Retry only
// the rejected corner, and report any reduction to the parent feature.
function fitNativeCorners(context is Context, subId is Id, tool is Query, pl is Plane,
                          points is array, scale is number, values is array) returns number
{
    var adjusted = 0;
    for (var i = 0; i < size(points); i += 1)
    {
        const edge = qContainsPoint(qParallelEdges(qOwnedByBody(tool, EntityType.EDGE), pl.normal), points[i]);
        var applied = false;
        var radiusMM = values[i] * scale;
        if (size(evaluateQuery(context, edge)) == 1)
        {
            for (var attempt = 0; attempt < 7 && radiusMM > 0.00001; attempt += 1)
            {
                try silent
                {
                    opFillet(context, subId + ("joint" ~ i ~ "try" ~ attempt), {
                        "entities" : edge, "radius" : radiusMM * millimeter,
                        "allowEdgeOverflow" : false, "tangentPropagation" : false });
                    applied = true;
                }
                if (applied)
                    break;
                radiusMM *= (attempt == 0 ? 0.995 : 0.75);
            }
        }
        if (!applied || radiusMM < values[i] * scale)
            adjusted += 1;
    }
    return adjusted;
}

// For a curved or re-entrant cell, shrink an individual prismatic cutter.
// Only convex, vertical cutter edges make inside corners on the lattice.
// Some spline walls fail when the kernel tries to offset and merge all
// adjoining faces at once. Instead thicken the sides inward and cut away that band.
// Keep the full requested inset or fail the feature, never thin one rib.
function vorInset(context is Context, opId is Id, walls is Query, amount is ValueWithUnits, def is map)
{
    if (!vorCurved(def))
    {
        opOffsetFace(context, opId, { "moveFaces" : walls, "offsetDistance" : -amount });
        return;
    }
    var done = false;
    try silent
    {
        opOffsetFace(context, opId + "direct", { "moveFaces" : walls, "offsetDistance" : -amount });
        done = true;
    }
    if (!done)
    {
        const owner = qUnion(evaluateQuery(context, qOwnerBody(walls)));
        const bandId = opId + "band";
        opThicken(context, bandId, { "entities" : walls, "thickness1" : 0 * millimeter,
                    "thickness2" : amount, "keepTools" : true });
        opBoolean(context, opId + "removeBand", { "targets" : owner,
                    "tools" : qCreatedBy(bandId, EntityType.BODY),
                    "operationType" : BooleanOperationType.SUBTRACTION });
        if (size(evaluateQuery(context, owner)) != 1 ||
            !isQueryEmpty(context, qSubtraction(qCreatedBy(opId + "removeBand", EntityType.BODY), owner)))
            throw regenError("An offset split the opening.", ["width", "bend"]);
    }
}

function latticeCutter(context is Context, subId is Id, face is Query, pl is Plane,
                       depth is ValueWithUnits, def is map) returns map
{
    const extrudeId = subId + "prism";
    const edges = qAdjacent(face, AdjacencyType.EDGE, EntityType.EDGE);
    const rimEdges = qEdgeTopologyFilter(edges, EdgeTopology.ONE_SIDED);
    const rimHistory = startTracking(context, rimEdges);
    const tool = latticeExtrude(context, extrudeId, face, pl, depth);
    const walls = qNonCapEntity(extrudeId, EntityType.FACE);
    const half = def.width / 2;
    const inset = def.customBorder == true && def.borderWidth > 0 * meter ? min(half, def.borderWidth) : half;
    try
    {
        if (inset == half || isQueryEmpty(context, rimEdges))
            vorInset(context, subId + "inset", walls, half, def);
        else
        {
            const rimWalls = qIntersection([walls, rimHistory]);
            if (isQueryEmpty(context, rimWalls))
                throw regenError("Could not identify perimeter.");
            const innerWalls = qSubtraction(walls, rimWalls);
            if (!isQueryEmpty(context, innerWalls))
                vorInset(context, subId + "rib", innerWalls, half, def);
            if (!isQueryEmpty(context, rimWalls))
                vorInset(context, subId + "rim", rimWalls, inset, def);
        }
    }
    catch
    {
        if (vorCurved(def))
            throw regenError("Cannot offset a curved opening. Reduce bend, rib width or border.", ["bend", "width", "customBorder"]);
        throw regenError("A boundary opening cannot be inset. Reduce the border or rib width.", ["width", "customBorder"]);
    }
    var adjusted = 0;
    if (def.autoScale > 0 || def.radius > 0 * meter)
    {
        var corners = [];
        for (var edge in evaluateQuery(context, qParallelEdges(qOwnedByBody(tool, EntityType.EDGE), pl.normal)))
        {
            if (evEdgeConvexity(context, { "edge" : edge }) == EdgeConvexityType.CONVEX)
                corners = append(corners, edge);
        }
        if (size(corners) > 0 && def.autoScale > 0)
        {
            var points = [];
            for (var corner in corners)
                points = append(points, evEdgeTangentLine(context, { "edge" : corner, "parameter" : 0.5 }).origin);
            const values = boundaryRadii(context, tool, pl, points);
            var candidate = undefined;
            try silent
            {
                const loopPoints = convexInsetLoop(context, tool, pl);
                if (size(loopPoints) >= 3)
                    candidate = openingPlan(loopPoints, size(loopPoints), def.autoScale, false,
                                            vector(0, 0), vector(0, 0), 0);
            }
            // Prefer the exact arc solution unless the new minimum is
            // measurably larger. Compare both at the same percentage.
            if (candidate != undefined &&
                smallestBlend(candidate.radii) > (smallestBlend(values) + 0.01) * def.autoScale)
            {
                opDeleteBodies(context, subId + "removeGuide", { "entities" : tool });
                return { "plan" : candidate, "adjusted" : 0 };
            }
            adjusted = fitNativeCorners(context, subId + "max", tool, pl, points, def.autoScale, values);
        }
        else if (size(corners) > 0)
        {
            try
            {
                opFillet(context, subId + "round", { "entities" : qUnion(corners),
                            "radius" : def.radius, "tangentPropagation" : false });
            }
            catch
            {
                if (!vorCurved(def))
                    throw regenError("Inside radius does not fit a boundary cell. Reduce it or change the seed.", ["radius", "seed"]);
                // A combined fillet can fail when short spline edges meet.
                // Retry separately, retaining the requested fixed radius.
                var origins = [];
                for (var corner in corners)
                    origins = append(origins, evEdgeTangentLine(context, { "edge" : corner, "parameter" : 0.5 }).origin);
                try
                {
                    for (var k = 0; k < size(origins); k += 1)
                    {
                        const joint = qContainsPoint(qParallelEdges(qOwnedByBody(tool, EntityType.EDGE), pl.normal), origins[k]);
                        if (size(evaluateQuery(context, joint)) != 1)
                            throw regenError("Corner consumed.");
                        opFillet(context, subId + ("single" ~ k), { "entities" : joint,
                                    "radius" : def.radius, "tangentPropagation" : false });
                    }
                }
                catch
                {
                    throw regenError("A curved corner cannot take this radius. Reduce it or use Maximise radii.", ["radius", "maximiseRadii"]);
                }
            }
        }
    }
    return { "tool" : tool, "adjusted" : adjusted };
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
            throw regenError("Enable solid output to preserve this boundary curve.", ["solidOutput"]);
        k += 1;
    }
    skSolve(sk);
}

annotation { "Feature Type Name" : "Voronoi lattice" }
export const voronoiLattice = defineFeature(function(context is Context, id is Id, definition is map)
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



        annotation { "Name" : "Rib width", "Description" : "Full width between openings. The border follows this width by default." }
        isLength(definition.width, LATTICE_WIDTH);

        annotation { "Name" : "Custom border width", "Default" : false,
                     "Description" : "Off matches the rib width. Enable to set an independent width." }
        definition.customBorder is boolean;
        if (definition.customBorder)
        {
            annotation { "Name" : "Border width", "Description" : "Absolute width inward from the outline. Zero leaves open ends." }
            isLength(definition.borderWidth, LATTICE_BORDER);
        }

        annotation { "Name" : "Maximise radii", "Default" : false,
                     "Description" : "Grow each corner until its neighbours use the available edge length." }
        definition.maximiseRadii is boolean;
        if (definition.maximiseRadii)
        {
            annotation { "Name" : "Radius percentage (%)", "Description" : "100 uses the full fitted radii. 50 halves each radius." }
            isReal(definition.radiusPercent, RADIUS_PERCENT);
        }
        else
        {
            annotation { "Name" : "Inside radius", "Description" : "Fixed in-plane radius for all corners. Zero makes sharp corners." }
            isLength(definition.radius, LATTICE_RADIUS);
        }

        annotation { "Name" : "Create solid", "Default" : false }
        definition.solidOutput is boolean;
        if (definition.solidOutput)
        {
            annotation { "Name" : "Extrusion depth" }
            isLength(definition.depth, LATTICE_DEPTH);
        }
    }
    {
        if (size(evaluateQuery(context, definition.region)) != 1)
            throw regenError("Select one shaded region of a finished sketch.", ["region"]);
        definition.autoScale = -1;
        if (definition.maximiseRadii == true)
        {
            definition.autoScale = definition.radiusPercent / 100;
            definition.radius = 0 * millimeter;
        }
        const pl = evOwnerSketchPlane(context, { "entity" : definition.region });
        const bounds = evBox3d(context, { "topology" : definition.region, "cSys" : planeToCSys(pl), "tight" : true });
        var lo = vector(bounds.minCorner[0], bounds.minCorner[1]) / millimeter;
        var hi = vector(bounds.maxCorner[0], bounds.maxCorner[1]) / millimeter;
        const border = definition.customBorder == true ? definition.borderWidth : definition.width;
        const openEnds = border == 0 * meter;
        if (openEnds && definition.count == 1)
            throw regenError("An open lattice needs at least two cells.", ["count"]);
        var sites = [];
        if (definition.count > 1)
            sites = vorSites(context, definition, pl, lo, hi);
        const surfaceId = id + "sheet";
        if (openEnds)
        {
            // Use an oversized sheet so that corner arcs at its boundary
            // cannot form a rim at the real outline. Keep the original sites.
            const pad = (definition.width + 2 * definition.radius) / millimeter +
                        (vorCurved(definition) ? 0.5 * sqrt(evArea(context, { "entities" : definition.region }) /
                         (millimeter * millimeter * size(sites))) : norm(hi - lo));
            lo -= vector(pad, pad);
            hi += vector(pad, pad);
            const frameId = id + "extendedFrame";
            const frameSketch = newSketchOnPlane(context, frameId, { "sketchPlane" : pl });
            skRectangle(frameSketch, "box", { "firstCorner" : lo * millimeter, "secondCorner" : hi * millimeter });
            skSolve(frameSketch);
            opExtractSurface(context, surfaceId, { "faces" : qSketchRegion(frameId), "offset" : 0 * meter });
            opDeleteBodies(context, id + "clearFrame", { "entities" : qCreatedBy(frameId, EntityType.BODY) });
        }
        else if (border > definition.width / 2)
        {
            // Reserve the excess border globally, including near cells
            // that did not touch the initial outline. Half a rib is then
            // removed from every cell side in the opening operation.
            const blankId = id + "borderBlank";
            const blank = latticeExtrude(context, blankId, definition.region, pl, 1 * millimeter);
            try
            {
                opOffsetFace(context, id + "reserveBorder", {
                        "moveFaces" : qNonCapEntity(blankId, EntityType.FACE),
                        "offsetDistance" : definition.width / 2 - border });
                const bottom = qCoincidesWithPlane(qOwnedByBody(blank, EntityType.FACE), pl);
                opExtractSurface(context, surfaceId, { "faces" : bottom, "offset" : 0 * meter });
            }
            catch
            {
                throw regenError("The border does not fit the outline. Reduce border or rib width.", ["customBorder", "width"]);
            }
            opDeleteBodies(context, id + "clearBlank", { "entities" : blank });
        }
        else
            opExtractSurface(context, surfaceId, { "faces" : definition.region, "offset" : 0 * meter });
        const sheet = qCreatedBy(surfaceId, EntityType.BODY);
        const faces = qOwnedByBody(sheet, EntityType.FACE);
        if (definition.count > 1)
        {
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
            throw regenError("Some cells were lost. Reduce the border, change the seed or use fewer cells.", ["seed", "count"]);
        if (total > definition.count)
            reportFeatureWarning(context, id, "The boundary divides some cells into separate pieces. Resulting faces: " ~ total);
        var depth = 1 * millimeter;
        if (definition.solidOutput)
            depth = definition.depth;
        const plate = latticeExtrude(context, id + "plate", definition.region, pl, depth);
        var tools = [];
        var adjusted = 0;
        var polygons = [];
        var plans = [];
        var index = 0;
        for (var face in evaluateQuery(context, faces))
        {
            const planes = latticePlanes(context, face, pl);
            if (size(planes) == 0)
            {
                const cutter = latticeCutter(context, id + ("boundary" ~ index), face, pl, depth, definition);
                if (cutter.plan != undefined)
                    plans = append(plans, cutter.plan);
                else
                    tools = append(tools, cutter.tool);
                adjusted += cutter.adjusted;
            }
            else
                polygons = append(polygons, planes);
            index += 1;
        }
        if (adjusted > 0)
            reportFeatureWarning(context, id, "Boundary corners with reduced or omitted radii: " ~ adjusted);
        if (size(polygons) + size(plans) > 0)
        {
            const holesId = id + "openings";
            const holes = newSketchOnPlane(context, holesId, { "sketchPlane" : pl });
            for (var k = 0; k < size(polygons); k += 1)
                latticeOpening(holes, "C" ~ (k + 1), polygons[k], lo, hi,
                               definition.width / (2 * millimeter), (openEnds ? definition.width / 2 : min(border, definition.width / 2)) / millimeter,
                               definition.radius / millimeter, definition.autoScale, openEnds);
            for (var i = 0; i < size(plans); i += 1)
                drawOpeningPlan(holes, "rim" ~ i, plans[i]);
            skSolve(holes);
            const profiles = qSketchRegion(holesId);
            if (size(evaluateQuery(context, profiles)) != size(polygons) + size(plans))
                throw regenError("Opening profiles could not be closed. Try another seed or smaller dimensions.", ["seed", "width", "radius"]);
            tools = append(tools, latticeExtrude(context, id + "punches", profiles, pl, depth));
            opDeleteBodies(context, id + "removeProfiles", { "entities" : qCreatedBy(holesId, EntityType.BODY) });
        }
        opDeleteBodies(context, id + "clearSheet", { "entities" : sheet });
        opBoolean(context, id + "perforate", { "targets" : plate, "tools" : qUnion(tools),
                    "operationType" : BooleanOperationType.SUBTRACTION });
        const resultBodies = qUnion([plate, qCreatedBy(id + "perforate", EntityType.BODY)]);
        if (isQueryEmpty(context, resultBodies))
            throw regenError("No ribs remain inside this outline. Increase the cell count.", ["count"]);
        if (!definition.solidOutput)
        {
            const base = qCoincidesWithPlane(qOwnedByBody(resultBodies, EntityType.FACE), pl);
            const perimeter = qAdjacent(base, AdjacencyType.EDGE, EntityType.EDGE);
            const outputId = id + "lattice";
            vorSketch(context, outputId, pl, evaluateQuery(context, perimeter), definition);
            if (size(evaluateQuery(context, qSketchRegion(outputId))) < (openEnds ? 1 : total + 1))
                throw regenError("Sketch profiles could not be resolved. Try solid output.", ["solidOutput"]);
            opDeleteBodies(context, id + "clearPlate", { "entities" : resultBodies });
        }
    });
