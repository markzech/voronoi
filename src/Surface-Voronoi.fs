FeatureScript 3149;
import(path : "onshape/std/geometry.fs", version : "3149.0");

// Surface Voronoi | Stages 1-5 | Independent Feature Studio
// Select a cylindrical or conical wall, a prismatic loop, or a panel
// with bends. Freeform mode is opt-in. Source is preserved. Hide it
// after accepting to see the openings. All layout lengths are in mm.
// Full cylinders use a periodic layout. Real trims alone get a border.
// Complex masks, winding cells and zero border use developed sheets.
// No external imports beyond the Onshape standard library.

const SV_GRID = { (unitless) : [12, 24, 56] } as IntegerBoundSpec;
const SV_ANGLE = { (degree) : [-360, 0, 360] } as AngleBoundSpec;
const LATTICE_WIDTH = { (millimeter) : [0.01, 2, 10000] } as LengthBoundSpec;
const LATTICE_BORDER = { (millimeter) : [0, 2, 10000] } as LengthBoundSpec;
const LATTICE_RADIUS = { (millimeter) : [0, 1, 10000] } as LengthBoundSpec;
const LATTICE_DEPTH = { (millimeter) : [0.01, 3, 100000] } as LengthBoundSpec;
const RADIUS_PERCENT = { (unitless) : [0, 100, 100] } as RealBoundSpec;
const VOR_COUNT = { (unitless) : [1, 30, 150] } as IntegerBoundSpec;
const VOR_VARIATION = { (unitless) : [0, 50, 100] } as IntegerBoundSpec;
const VOR_SEED = { (unitless) : [1, 42, 1000000] } as IntegerBoundSpec;

export enum VorEdgeStyle
{
    annotation { "Name" : "Straight" }
    STRAIGHT,
    annotation { "Name" : "Bézier" }
    BEZIER
}
const VOR_RIB_TAPER = { (unitless) : [0, 50, 90] } as RealBoundSpec;
const VOR_BEZIER_PULL = { (unitless) : [0, 60, 100] } as RealBoundSpec;

function vorCurved(def is map) returns boolean
{
    return def.edgeStyle == VorEdgeStyle.BEZIER;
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

// The guide already has the requested midspan width. Preserve both
// tangents and draw the corner farther inside the opening, leaving more
// material at the junction. At zero taper use the original single cubic.
function vorRibSpan(sk is Sketch, label is string, a is Vector, b is Vector,
                    h is Vector, k is Vector, relief is ValueWithUnits)
{
    const bow = 0.375 * norm(h - k);
    if (relief <= 0 * millimeter || bow < 1e-5 * millimeter)
    {
        skBezier(sk, label, { "points" : [a, a + h, b - k, b] });
        return;
    }
    // A reduced pull at the corner gives two matching cubic halves.
    // Cap the retreat to keep the controls ordered even on short sides.
    const q = 1 - min(0.25, relief / bow);
    const center = (a + b) / 2 + 0.375 * q * (h - k);
    const tangent = (b - a) / 4 - q * (h + k) / 8;
    skBezier(sk, label ~ "a", { "points" : [a, a + h / 2, center - tangent, center] });
    skBezier(sk, label ~ "b", { "points" : [center, center + tangent, b - k / 2, b] });
}

// Opposed handles at each retained anchor share the same tangent and
// magnitude on both spans. The closing span uses the same cyclic rule.
function vorMidLoop(sk is Sketch, label is string, guide is array, def is map)
{
    const pull = def.bezierPull / 100;
    const sides = pull > 0 && def.smoothShort != false ? vorSmoothSides(guide) : guide;
    const n = size(sides);
    if (n < 2)
        throw regenError("The opening has too few sides to form a curve.", ["edgeStyle"]);
    var handles = [];
    for (var i = 0; i < n; i += 1)
    {
        const side = sides[i];
        handles = append(handles, side.dir * (pull * side.half));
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
            vorRibSpan(sk, name, a, b, h, k, def.relief);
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
            if (!def.rectangular && isQueryEmpty(context, qContainsPoint(def.region, planeToWorld(pl, p * millimeter))))
                continue;
            accepted += 1;
            var nearest2 = 1e30;
            for (var site in sites)
            {
                var d = p - site;
                if (def.period > 0)
                    d[0] -= round(d[0] / def.period) * def.period;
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

function vorTools(sk is Sketch, sites is array, lo is Vector, hi is Vector, originals is number)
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
            if (node.owner > i && (node.owner % originals) != (i % originals) && norm(node.p - prev) > 1e-5)
                skLineSegment(sk, "e" ~ i ~ "_" ~ node.owner,
                    { "start" : prev * millimeter, "end" : node.p * millimeter });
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
        const curve = evCurveDefinition(context, { "edge" : edge });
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
                        autoScale is number, openEnds is boolean, def is map)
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
        throw regenError("Opening " ~ label ~ " is too small. Reduce border, rib width or count.", ["width", "count"]);
    if (vorCurved(def))
    {
        var sides = [];
        for (var k = 0; k < n; k += 1)
        {
            const a = pts[k];
            const b = pts[(k + 1) % n];
            const extended = openEnds && (b[0] <= lo[0] + halfWidth + 1e-5 ||
                    b[1] <= lo[1] + halfWidth + 1e-5 || b[0] >= hi[0] - halfWidth - 1e-5 ||
                    b[1] >= hi[1] - halfWidth - 1e-5);
            sides = append(sides, { "mid" : (a + b) / 2, "dir" : normalize(b - a),
                    "half" : norm(b - a) / 2, "end" : b, "extend" : extended });
        }
        vorMidLoop(sk, label, sides, def);
        return;
    }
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

// For trimmed and non-convex cells the kernel supplies the inset outline.
// Replace that temporary solid with its midpoint profile before cutting.
function vorMidTool(context is Context, subId is Id, guide is Query, pl is Plane,
                    depth is ValueWithUnits, def is map) returns Query
{
    const base = qCoincidesWithPlane(qOwnedByBody(guide, EntityType.FACE), pl);
    const skId = subId + "profile";
    const sk = newSketchOnPlane(context, skId, { "sketchPlane" : pl });
    var index = 0;
    for (var face in evaluateQuery(context, base))
    {
        vorMidFace(context, sk, "loop" ~ index, face, pl, def);
        index += 1;
    }
    skSolve(sk);
    const profiles = qSketchRegion(skId, true);
    if (size(evaluateQuery(context, profiles)) != index || index == 0)
        throw regenError("A curved opening did not close. Adjust pull or change the seed.", ["edgeStyle", "seed"]);
    const punch = latticeExtrude(context, subId + "punch", profiles, pl, depth);
    opDeleteBodies(context, subId + "remove", { "entities" : qUnion([guide, qCreatedBy(skId, EntityType.BODY)]) });
    return punch;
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
    for (var l = 0; l < size(lengths); l += 1)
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
function svRoundCutter(context is Context, subId is Id, tool is Query, pl is Plane, def is map, allowPlan is boolean) returns map
{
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
                const loopPoints = allowPlan ? convexInsetLoop(context, tool, pl) : [];
                if (size(loopPoints) >= 3)
                    candidate = openingPlan(loopPoints, size(loopPoints), def.autoScale, false,
                                            vector(0, 0), vector(0, 0), 0);
            }
            // Prefer the exact arc solution unless the new minimum is
            // measurably larger. Compare both at the same percentage.
            if (allowPlan && candidate != undefined &&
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
                throw regenError("Inside radius does not fit a boundary cell. Reduce it or change the seed.", ["radius", "seed"]);
            }
        }
    }
    return { "tool" : tool, "adjusted" : adjusted };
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
            opOffsetFace(context, subId + "inset", { "moveFaces" : walls, "offsetDistance" : -half });
        else
        {
            const rimWalls = qIntersection([walls, rimHistory]);
            if (isQueryEmpty(context, rimWalls))
                throw regenError("Could not identify perimeter.");
            const innerWalls = qSubtraction(walls, rimWalls);
            if (!isQueryEmpty(context, innerWalls))
                opOffsetFace(context, subId + "rib", { "moveFaces" : innerWalls, "offsetDistance" : -half });
            if (!isQueryEmpty(context, rimWalls))
                opOffsetFace(context, subId + "rim", { "moveFaces" : rimWalls, "offsetDistance" : -inset });
        }
    }
    catch
    {
        throw regenError("A boundary opening cannot be inset. Reduce the border or rib width.", ["width", "customBorder"]);
    }
    if (vorCurved(def))
    {
        return { "tool" : vorMidTool(context, subId + "mid", tool, pl, depth, def), "adjusted" : 0 };
    }
    return svRoundCutter(context,subId,tool,pl,def,true);
}

// A chart has matching tangent frames in model space and in XY.
// For cylindrical charts the model frame is outward, with x along
// increasing angle and y along the axis. The flat frame carries parity.
function svFaces(b is Query) returns Query
{
    return qOwnedByBody(b, EntityType.FACE);
}
function svEdges(f is Query) returns Query
{
    return qAdjacent(f, AdjacencyType.EDGE, EntityType.EDGE);
}
// Stops limit automatic propagation. Explicitly selected faces always win.
function svExpand(context is Context, picked is Query, stops is Query) returns Query
{
    var selected = picked;
    var frontier = picked;
    while (!isQueryEmpty(context,frontier))
    {
        const joins = qEdgeConvexityTypeFilter(qSubtraction(svEdges(frontier),stops),EdgeConvexityType.SMOOTH);
        const adjacent = qAdjacent(joins,AdjacencyType.EDGE,EntityType.FACE);
        const additions = evaluateQuery(context,qSubtraction(adjacent,selected));
        if (size(additions) == 0)
            break;
        frontier = qUnion(additions);
        selected = qUnion([selected,frontier]);
    }
    return selected;
}
function svBodies(op is Id) returns Query
{
    return qCreatedBy(op, EntityType.BODY);
}
function svDrop(context is Context, id is Id, q is Query)
{
    if (!isQueryEmpty(context, q))
        opDeleteBodies(context, id, { "entities" : q });
}
function svXY() returns Plane
{
    return plane(vector(0,0,0) * millimeter, vector(0,0,1), vector(1,0,0));
}
function svOutward(context is Context, face is Query, cyl is Cylinder) returns boolean
{
    const e = qNthElement(svEdges(face), 0);
    const ref = evFaceTangentPlaneAtEdge(context, { "face" : face, "edge" : e, "parameter" : 0.5 });
    return dot(ref.normal, ref.origin - cyl.coordSystem.origin) > 0 * meter;
}
function svRadial(cyl is Cylinder, point is Vector) returns Vector
{
    const delta = point - cyl.coordSystem.origin;
    const axis = cyl.coordSystem.zAxis;
    return normalize(delta - dot(delta, axis) * axis);
}
function svCylinderFrame(cyl is Cylinder, angle is ValueWithUnits) returns Plane
{
    const z = cyl.coordSystem.zAxis;
    const a = abs(z[0]) < 0.9 ? vector(1,0,0) : vector(0,1,0);
    const u = normalize(a - dot(a,z) * z);
    const n = cos(angle)*u + sin(angle)*cross(z,u);
    return plane(cyl.coordSystem.origin + n * cyl.radius, n, cross(z,n));
}
function svMapped(ch is map, pt is Vector) returns Vector
{
    if (ch.cyl == undefined)
        return planeToWorld(ch.flat, worldToPlane(ch.src, pt));
    const r = svRadial(ch.cyl, pt);
    const theta = atan2(dot(r, ch.src.x), dot(r, ch.src.normal));
    const height = dot(pt - ch.src.origin, ch.cyl.coordSystem.zAxis);
    return planeToWorld(ch.flat, vector(ch.cyl.radius * (theta / radian), height));
}
function svShared(a is Query, b is Query) returns Query
{
    return qIntersection([svEdges(a), svEdges(b)]);
}
function svWrap(context is Context, id is Id, entities is Query, ch is map, back is boolean)
{
    const flat = makeWrapPlane(ch.flat, ch.flat.origin, ch.flat.x);
    const bent = (ch.cyl is Cone) ? makeWrapCone(ch.cyl, ch.src.origin, ch.src.x) : makeWrapCylinder(ch.cyl, ch.src.origin, ch.src.x);
    opWrap(context, id, { "entities" : entities, "wrapType" : WrapType.SIMPLE,
        "source" : (back ? flat : bent), "destination" : (back ? bent : flat),
        "orientWithDestination" : (back ? ch.outward : ch.flat.normal[2] > 0) });
}
function svPose(ch is map) returns Transform
{
    return toWorld(planeToCSys(ch.flat)) * fromWorld(planeToCSys(ch.src));
}

// Set the zero meridian from a projected direction. The default origin
// is independent of the seam location in the cylinder definition.
function svReferenceAngle(context is Context, reference is Query, cyl is Cylinder) returns ValueWithUnits
{
    if (isQueryEmpty(context,reference))
        return 0*degree;
    var direction = vector(0,0,0);
    if (!isQueryEmpty(context,qBodyType(reference,BodyType.MATE_CONNECTOR)))
        direction = evMateConnector(context,{ "mateConnector" : reference }).xAxis;
    else
        direction = evAxis(context,{ "axis" : reference }).direction;
    const frame = svCylinderFrame(cyl,0*degree);
    const x = dot(direction,frame.normal);
    const y = dot(direction,frame.x);
    if (x*x+y*y < 1e-14)
        throw regenError("Choose a direction transverse to the cylinder axis. A mate connector uses its X axis.", ["reference"]);
    return atan2(y,x);
}

// Classify a single cylindrical support independently of face splits.
function svSupport(context is Context, faces is array)
{
    var common = undefined;
    var allRound = true;
    var firstPlane = -1;
    for (var i = 0; i < size(faces); i += 1)
    {
        const s = evSurfaceDefinition(context, { "face" : faces[i] });
        if (s is Plane)
        {
            if (firstPlane < 0)
                firstPlane = i;
            allRound = false;
        }
        else if (s is Cylinder)
        {
            if (common == undefined)
                common = s;
            else
            {
                const z = common.coordSystem.zAxis;
                if (norm(cross(s.coordSystem.zAxis,z)) > 1e-8 ||
                    abs(s.radius-common.radius) > 1e-7*meter ||
                    norm(cross(s.coordSystem.origin-common.coordSystem.origin,z)) > 1e-7*meter)
                    allRound = false;
            }
        }
        else
            throw regenError("Select one cone alone, or use Freeform pilot for a smooth curved patch.", ["region"]);
    }
    if (!allRound && firstPlane < 0)
        throw regenError("For a set of bends include a planar starting face.", ["region"]);
    return { "round" : allRound, "cyl" : common, "root" : firstPlane };
}

// Split a trimmed coaxial surface into sectors no larger than half a
// revolution. Assign +/- one period by matching actual shared edges.
// A nonzero cycle translation is a closed wrap, not a physical boundary.
function svCylinderCharts(context is Context, id is Id, sheet is Query, cyl is Cylinder, angle is ValueWithUnits) returns map
{
    const fr = svCylinderFrame(cyl, angle);
    const axis = cyl.coordSystem.zAxis;
    const origin = cyl.coordSystem.origin;
    const system = coordSystem(origin, fr.normal, axis);
    const period = 2 * PI * cyl.radius;
    opPlane(context, id + "cutPlane", { "plane" : plane(origin, fr.x, axis) });
    try silent
    {
        opSplitFace(context, id + "divide", { "faceTargets" : svFaces(sheet),
                   "planeTools" : qCreatedBy(id + "cutPlane", EntityType.FACE) });
    }
    svDrop(context,id + "removePlane",svBodies(id+"cutPlane"));
    const faces = evaluateQuery(context,svFaces(sheet));
    var charts = [];
    var shifts = [];
    for (var face in faces)
    {
        const bounds = evBox3d(context, { "topology" : face, "cSys" : system, "tight" : true });
        if (bounds.minCorner[1] < -1e-6 * meter && bounds.maxCorner[1] > 1e-6 * meter)
            throw regenError("The cylinder could not be divided at this meridian. Change the layout angle.", ["angle"]);
        const plus = bounds.maxCorner[1] + bounds.minCorner[1] > 0 * meter;
        const outward = svOutward(context,face,cyl);
        // Keep axial coordinates increasing regardless of face orientation.
        const ch = { "face" : face, "cyl" : cyl, "outward" : outward,
                     "src" : svCylinderFrame(cyl,angle + (plus ? 90 : 270)*degree),
                     "flat" : plane(vector(plus ? 0.25 : 0.75,0,0)*period, vector(0,0,1), vector(1,0,0)) };
        charts = append(charts,ch);
        shifts = append(shifts,undefined);
    }
    shifts[0] = 0;
    var queue = [0];
    var periodic = false;
    for (var s = 0; s < size(queue); s += 1)
    {
        const i = queue[s];
        for (var j = 0; j < size(faces); j += 1)
        {
            if (j == i)
                continue;
            for (var shared in evaluateQuery(context,svShared(faces[i],faces[j])))
            {
                const p = evEdgeTangentLine(context, { "edge" : shared, "parameter" : 0.5 }).origin;
                const diff = (svMapped(charts[i],p)[0]-svMapped(charts[j],p)[0])/period;
                if (abs(diff-round(diff)) > 1e-7)
                    throw regenError("The cylinder charts do not align.", ["region"]);
                const predicted = shifts[i]+round(diff);
                if (shifts[j] == undefined)
                {
                    shifts[j] = predicted;
                    queue = append(queue,j);
                }
                else if (predicted != shifts[j])
                    periodic = true;
            }
        }
    }
    if (size(queue) != size(faces))
        throw regenError("Select edge-connected cylindrical faces.", ["region"]);
    if (!periodic)
        for (var j = 0; j < size(charts); j += 1)
            charts[j].flat.origin += vector(shifts[j],0,0)*period;
    return { "charts" : charts, "period" : (periodic ? period/millimeter : 0) };
}

// Attach a neighbouring face to its parent's developed edge.
function svAttach(context is Context, parent is map, face is Query, edge is Query) returns map
{
    const surf = evSurfaceDefinition(context, { "face" : face });
    const samples = evEdgeTangentLines(context, { "edge" : edge, "parameters" : [0.25,0.5,0.75] });
    const p = samples[1].origin;
    const pFlat = svMapped(parent,p);
    const z = vector(0,0,1);
    if (parent.cyl == undefined && surf is Plane &&
        norm(cross(parent.src.normal,surf.normal)) < 1e-8)
        return { "face" : face, "src" : parent.src, "flat" : parent.flat };
    if (!(evCurveDefinition(context, { "edge" : edge }) is Line))
        throw regenError("A fold or bend must meet its neighbour along a straight edge.", ["region"]);
    const d = samples[1].direction;
    const dFlat = normalize(svMapped(parent,samples[2].origin) - svMapped(parent,samples[0].origin));
    if (surf is Plane)
        return { "face" : face, "src" : plane(p,surf.normal,d), "flat" : plane(pFlat,z,dFlat) };
    const axis = surf.coordSystem.zAxis;
    if (norm(cross(axis,d)) > 1e-7)
        throw regenError("Select a cylindrical bend joined along its axis direction.", ["region"]);
    const axialFlat = dot(d,axis) > 0 ? dFlat : -dFlat;
    const out = svOutward(context,face,surf);
    const normalFlat = out ? z : -z;
    const around = cross(axialFlat,normalFlat);
    const radial = svRadial(surf,p);
    const tangent = cross(axis,radial);
    // Move the anchor inside the bend so 180-degree returns are unambiguous.
    const oriented = evEdgeTangentLine(context, { "edge" : edge, "parameter" : 0.5, "face" : face });
    const signBend = dot(cross(out ? radial : -radial,oriented.direction),tangent) > 0 ? 1 : -1;
    const alpha = signBend * 90 * degree;
    const midRadial = signBend*tangent;
    return { "face" : face, "cyl" : surf, "outward" : out,
             "src" : plane(p + surf.radius*(midRadial-radial),midRadial,cross(axis,midRadial)),
             "flat" : plane(pFlat + around*(alpha/radian)*surf.radius,normalFlat,around) };
}

function svPanelCharts(context is Context, faces is array, root is number, angle is ValueWithUnits) returns map
{
    // Prefer world Z as the vertical on standing panels. This also keeps
    // the sampling frame stable if an otherwise flat face is split.
    const base = evPlane(context, { "face" : faces[root] });
    const up = abs(base.normal[2]) < 0.999999 ? vector(0,0,1) : vector(0,1,0);
    const src = plane(base.origin,base.normal,normalize(cross(up,base.normal)));
    const dest = plane(vector(0,0,0)*millimeter,vector(0,0,1),vector(cos(angle),sin(angle),0));
    var charts = [];
    for (var l = 0; l < size(faces); l += 1)
        charts = append(charts, {});
    charts[root] = { "face" : faces[root], "src" : src, "flat" : dest };
    var translation = undefined;
    var queue = [root];
    for (var k = 0; k < size(queue); k += 1)
    {
        const i = queue[k];
        for (var j = 0; j < size(faces); j += 1)
        {
            if (i == j)
                continue;
            for (var e in evaluateQuery(context,svShared(faces[i],faces[j])))
            {
                if (charts[j].face == undefined)
                {
                    charts[j] = svAttach(context,charts[i],faces[j],e);
                    if (charts[j].cyl != undefined)
                    {
                        const local = charts[j];
                        const frame = coordSystem(local.cyl.coordSystem.origin,local.src.normal,local.cyl.coordSystem.zAxis);
                        const bounds = evBox3d(context,{ "topology" : faces[j], "cSys" : frame, "tight" : true });
                        if (bounds.minCorner[0] < -0.001*millimeter)
                            throw regenError("Split bends wider than 180 degrees along a generator before selecting the strip.", ["region"]);
                    }
                    queue = append(queue,j);
                }
                // A developable closed strip returns to the same edge with
                // one constant translation. Rotation indicates angular defect.
                const pairs = evEdgeTangentLines(context, { "edge" : e, "parameters" : [0.04,0.5,0.96] });
                var delta = undefined;
                for (var sample in pairs)
                {
                    const offset = svMapped(charts[i],sample.origin)-svMapped(charts[j],sample.origin);
                    if (delta == undefined)
                        delta = offset;
                    if (norm(offset-delta) > 0.001*millimeter)
                        throw regenError("These faces close with a rotation. Select side walls only and omit end caps.", ["region"]);
                }
                if (norm(delta) > 0.001*millimeter)
                {
                    if (translation == undefined)
                        translation = delta;
                    if (min(norm(delta-translation),norm(delta+translation)) > 0.001*millimeter ||
                        abs(dot(normalize(delta),normalize(svMapped(charts[i],pairs[2].origin)-svMapped(charts[i],pairs[0].origin)))) > 1e-6)
                        throw regenError("This surface has incompatible closure directions or a slanted seam.", ["region"]);
                }
            }
        }
    }
    if (size(queue) != size(faces))
        throw regenError("The faces must be connected by common edges.", ["region"]);
    if (translation != undefined)
    {
        const axisX = normalize(translation);
        const axisY = cross(vector(0,0,1),axisX);
        for (var k = 0; k < size(charts); k += 1)
        {
            const f = charts[k].flat;
            charts[k].flat = plane(vector(dot(f.origin,axisX),dot(f.origin,axisY),0*meter),
                f.normal,vector(dot(f.x,axisX),dot(f.x,axisY),0));
        }
        return { "charts" : charts, "period" : norm(translation)/millimeter, "strip" : true };
    }
    return { "charts" : charts, "period" : 0 };
}

// Fast path for a complete straight-ended sleeve. Build each opening
// exactly once in the lift centred on its site, including seam crossers.
// A cell touching its own translated copy needs the tiled solver instead.
function svLift(sites is array, i is number, w is number, lo is Vector, hi is Vector) returns array
{
    const p = sites[i];
    const left = w > 0 ? p[0]-w/2 : lo[0];
    const right = w > 0 ? p[0]+w/2 : hi[0];
    var poly = [{ "p" : vector(left,lo[1]), "owner" : -1 },
                { "p" : vector(right,lo[1]), "owner" : -2 },
                { "p" : vector(right,hi[1]), "owner" : -1 },
                { "p" : vector(left,hi[1]), "owner" : -2 }];
    const turns = w > 0 ? 1 : 0;
    for (var tile = -turns; tile <= turns; tile += 1)
        for (var j = 0; j < size(sites); j += 1)
        {
            if (i == j)
                continue;
            const q = sites[j] + vector(tile*w,0);
            poly = vorClip(poly,p,q,j);
        }
    // Bound every opening by the full rim even if its raw cell just
    // misses the perimeter. A rim can be wider than half a rib.
    var planes = [{ "p" : lo, "n" : vector(0,-1), "rim" : true },
                  { "p" : hi, "n" : vector(0,1), "rim" : true }];
    if (w == 0)
    {
        planes = append(planes,{ "p" : lo, "n" : vector(-1,0), "rim" : true });
        planes = append(planes,{ "p" : hi, "n" : vector(1,0), "rim" : true });
    }
    var last = poly[size(poly)-1].p;
    for (var node in poly)
    {
        if (w > 0 && abs(node.p[0]-p[0]) >= w/2 - 1e-5)
            return [];
        if (node.owner >= 0 && norm(node.p-last) > 1e-7)
        {
            const d = normalize(node.p-last);
            planes = append(planes, { "p" : node.p, "n" : vector(d[1],-d[0]), "rim" : false });
        }
        last = node.p;
    }
    return planes;
}

function svRectProfiles(context is Context, skId is Id, def is map,
                        lo is Vector, hi is Vector, sites is array) returns Query
{
    var loops = [];
    for (var i = 0; i < size(sites); i += 1)
    {
        const constraints = svLift(sites,i,def.period,lo,hi);
        if (size(constraints) < 3)
            return qNothing();
        loops = append(loops,constraints);
    }
    const pl = svXY();
    const sk = newSketchOnPlane(context,skId,{ "sketchPlane" : pl });
    for (var i = 0; i < size(sites); i += 1)
        latticeOpening(sk,"cell" ~ i,loops[i],lo-vector(def.period+1,1),hi+vector(def.period+1,1),
            def.width/(2*millimeter),def.rim/millimeter,def.radius/millimeter,def.autoScale,false,def);
    skSolve(sk);
    const profiles = qSketchRegion(skId);
    if (size(evaluateQuery(context,profiles)) != size(sites))
        throw regenError("Not all opening profiles closed. Reduce the width or change the seed.", ["seed","width"]);
    return profiles;
}

function svSleeve(context is Context, id is Id, def is map, sheet is Query, cyl is Cylinder,
                  profiles is Query) returns boolean
{
    const pl = svXY();
    const frame = svCylinderFrame(cyl,def.angle);
    const ch = { "cyl" : cyl, "src" : frame, "flat" : pl, "outward" : true };
    svWrap(context,id+"wrap",profiles,ch,true);
    const wrapped = svBodies(id+"wrap");
    if (isQueryEmpty(context,wrapped))
        throw regenError("Wrap did not produce any openings.", ["region"]);
    const flatArea = evArea(context,{ "entities" : profiles });
    const wrapArea = evArea(context,{ "entities" : svFaces(wrapped) });
    if (abs(flatArea-wrapArea) > max(flatArea*1e-5,0.001*millimeter*millimeter))
        return false;
    const reach = min(0.1*millimeter,cyl.radius/10);
    opThicken(context,id+"tools",{ "entities" : wrapped,"thickness1" : reach, "thickness2" : reach, "keepTools" : true });
    svDrop(context,id+"clearWrap",wrapped);
    opBoolean(context,id+"cut",{ "targets" : sheet, "tools" : svBodies(id+"tools"),
                                 "operationType" : BooleanOperationType.SUBTRACTION });
    return true;
}

// Keep one uncut sheet for every chart. Solids extruded from these sheets
// form a single mask, removing all interior joins before calculating rims.
function svFlatten(context is Context, id is Id, atlas is map, expected is ValueWithUnits) returns map
{
    var flats = [];
    var parts = [];
    for (var i = 0; i < size(atlas.charts); i += 1)
    {
        const ch = atlas.charts[i];
        const partId = id+("panel" ~ i);
        const flatId = partId+"flat";
        if (ch.cyl == undefined)
        {
            opExtractSurface(context,flatId,{ "faces" : ch.face, "offset" : 0*meter });
            opTransform(context,partId+"lower",{ "bodies" : svBodies(flatId), "transform" : svPose(ch) });
        }
        else
            svWrap(context,flatId,ch.face,ch,false);
        const flat = svBodies(flatId);
        flats = append(flats,flat);
        parts = append(parts,latticeExtrude(context,partId+"prism",svFaces(flat),svXY(),1*millimeter));
    }
    var mask = qUnion(parts);
    if (size(evaluateQuery(context,mask)) > 1)
    {
        opBoolean(context,id+"merge",{ "tools" : mask, "operationType" : BooleanOperationType.UNION });
        mask = qUnion([mask,svBodies(id+"merge")]);
    }
    const bottom = qCoincidesWithPlane(svFaces(mask),svXY());
    const measured = evArea(context,{ "entities" : bottom });
    if (abs(measured-expected) > max(0.0001*millimeter*millimeter,expected*1e-6))
        throw regenError("Overlapping development or an incorrect bend. Select a smaller connected patch.", ["region"]);
    const bounds = evBox3d(context,{ "topology" : bottom, "tight" : true });
    const lo = vector(bounds.minCorner[0],bounds.minCorner[1])/millimeter;
    const hi = vector(bounds.maxCorner[0],bounds.maxCorner[1])/millimeter;
    if (atlas.period == 0 && size(evaluateQuery(context,bottom)) != 1)
        throw regenError("The unfolded panels failed to merge. Check the shared edges.", ["region"]);
    if (atlas.period > 0 && abs(hi[0]-lo[0]-atlas.period) > 0.001)
        throw regenError("The periodic strip does not span one turn. Change the layout angle.", ["angle"]);
    const rectangular = abs(measured/(millimeter*millimeter) - (hi[0]-lo[0])*(hi[1]-lo[1])) < 1e-8;
    return { "rectangular" : rectangular, "flats" : flats, "mask" : mask, "lo" : lo, "hi" : hi };
}

function svRepeat(context is Context, id is Id, mask is Query, period is number) returns Query
{
    const step = vector(period,0,0)*millimeter;
    opPattern(context,id+"repeat",{ "entities" : mask, "instanceNames" : ["before","after"],
                 "transforms" : [transform(-step),transform(step)] });
    const allMasks = qUnion([mask,svBodies(id+"repeat")]);
    opBoolean(context,id+"join",{ "tools" : allMasks, "operationType" : BooleanOperationType.UNION });
    return qUnion([allMasks,svBodies(id+"join")]);
}

function svReturn(context is Context, id is Id, atlas is map, flats is array, cutters is Query) returns Query
{
    var results = [];
    // The cutting tools span both sides of z = 0, including curved tools.
    opTransform(context,id+"centre",{ "bodies" : cutters, "transform" : transform(vector(0,0,-0.5)*millimeter) });
    for (var i = 0; i < size(flats); i += 1)
    {
        const panel = id+("panel" ~ i);
        const ch = atlas.charts[i];
        const cut = panel+"cut";
        opBoolean(context,cut,{ "targets" : flats[i], "tools" : cutters, "keepTools" : true,
                                "operationType" : BooleanOperationType.SUBTRACTION });
        const pieces = qUnion([flats[i],svBodies(cut)]);
        if (isQueryEmpty(context,pieces))
            continue;
        if (ch.cyl == undefined)
        {
            opTransform(context,panel+"restore",{ "bodies" : pieces, "transform" : inverse(svPose(ch)) });
            results = append(results,pieces);
        }
        else
        {
            svWrap(context,panel+"bend",svFaces(pieces),ch,true);
            results = append(results,svBodies(panel+"bend"));
            svDrop(context,panel+"clear",pieces);
        }
    }
    svDrop(context,id+"clearTools",cutters);
    if (size(results) == 0)
        throw regenError("No material remains. Increase rib width or the number of cells.", ["width","count"]);
    const sheets = qUnion(results);
    if (size(evaluateQuery(context,sheets)) == 1)
        return sheets;
    opBoolean(context,id+"sew",{ "tools" : sheets, "operationType" : BooleanOperationType.UNION, "makeSolid" : false });
    return qUnion([sheets,svBodies(id+"sew")]);
}

// Split a continuous mask once. From here on one flat opening can span
// multiple output faces. The central turn gets unbroken periodic cells.
function svCutters(context is Context, id is Id, definition is map, sites is array,
                   lo is Vector, hi is Vector, featureId is Id) returns Query
{
        const pl = svXY();
        const border = definition.rim;
        const openEnds = border == 0 * meter;
        var depth = 1 * millimeter;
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
            vorTools(sk, sites, lo, hi, definition.count);
            skSolve(sk);
            opSplitFace(context, id + "trim", {
                        "faceTargets" : faces,
                        "edgeTools" : qCreatedBy(toolId, EntityType.EDGE),
                        "extendToCompletion" : false });
            opDeleteBodies(context, id + "clearTools", { "entities" : qCreatedBy(toolId, EntityType.BODY) });
        }
        const total = size(evaluateQuery(context, faces));
        if (total < definition.count)
            throw regenError("Some cells were lost. Reduce the border, change the seed or use fewer cells.", ["seed", "count"]);
        if (total > definition.count && definition.period == 0)
            reportFeatureWarning(context, featureId, "The boundary divides some cells into separate pieces. Resulting faces: " ~ total);

        var tools = [];
        var adjusted = 0;
        var polygons = [];
        var plans = [];
        var index = 0;
        for (var face in evaluateQuery(context, faces))
        {
            if (definition.period > 0)
            {
                const limits = evBox3d(context, { "topology" : face, "tight" : true });
                if (limits.maxCorner[0] < (definition.startX-1e-5)*millimeter || limits.minCorner[0] > (definition.startX+definition.period+1e-5)*millimeter)
                    continue;
            }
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
            reportFeatureWarning(context, featureId, "Boundary corners with reduced or omitted radii: " ~ adjusted);
        if (size(polygons) + size(plans) > 0)
        {
            const holesId = id + "openings";
            const holes = newSketchOnPlane(context, holesId, { "sketchPlane" : pl });
            for (var k = 0; k < size(polygons); k += 1)
                latticeOpening(holes, "C" ~ (k + 1), polygons[k], lo, hi,
                               definition.width / (2 * millimeter), (openEnds ? definition.width / 2 : min(border, definition.width / 2)) / millimeter,
                               definition.radius / millimeter, definition.autoScale, openEnds, definition);
            for (var i = 0; i < size(plans); i += 1)
                drawOpeningPlan(holes, "rim" ~ i, plans[i]);
            skSolve(holes);
            const profiles = qSketchRegion(holesId);
            if (size(evaluateQuery(context, profiles)) != size(polygons) + size(plans))
                throw regenError("Opening profiles could not be closed. Try another seed or smaller dimensions.", ["seed", "width"]);
            tools = append(tools, latticeExtrude(context, id + "punches", profiles, pl, depth));
            opDeleteBodies(context, id + "removeProfiles", { "entities" : qCreatedBy(holesId, EntityType.BODY) });
        }
        opDeleteBodies(context, id + "clearSheet", { "entities" : sheet });
        return qUnion(tools);
}

function svDevelop(context is Context, id is Id, def is map, sheet is Query, support is map,
                   originalArea is ValueWithUnits, featureId is Id) returns Query
{
    var atlas = {};
    if (support.partial != undefined)
        atlas = support.partial;
    else if (support.round)
        atlas = svCylinderCharts(context,id+"charts",sheet,support.cyl,def.angle);
    else
        atlas = svPanelCharts(context,evaluateQuery(context,svFaces(sheet)),support.root,def.angle);
    const layout = svFlatten(context,id+"layout",atlas,originalArea);
    svDrop(context,id+"clearOriginal",sheet);
    const pl = svXY();
    def.period = atlas.period;
    def.region = qCoincidesWithPlane(svFaces(layout.mask),pl);
    def.rectangular = layout.rectangular;
    def.startX = layout.lo[0];
    var central = vorSites(context,def,pl,layout.lo,layout.hi);
    if (atlas.strip == true && layout.rectangular)
    {
        // Phase along the perimeter, independent of the arbitrary unfold cut.
        const phase = def.period * (def.angle/(360*degree));
        for (var k = 0; k < size(central); k += 1)
            central[k][0] = def.startX + (central[k][0]-def.startX+phase+2*def.period)%def.period;
    }
    // A flat rectangle (even across a fold) can use analytic supports.
    // The clipping mask still determines the final shape of each panel.
    if (layout.rectangular && def.rim > 0*meter && (def.period == 0 || atlas.strip == true))
    {
        const profileId = id+"analytic";
        const profiles = svRectProfiles(context,profileId,def,layout.lo,layout.hi,central);
        if (!isQueryEmpty(context,profiles))
        {
            const punches = latticeExtrude(context,id+"punch",profiles,pl,1*millimeter);
            var allPunches = punches;
            if (def.period > 0)
            {
                const advance = vector(def.period,0,0)*millimeter;
                opPattern(context,id+"across",{ "entities" : punches, "instanceNames" : ["minus","plus"],
                            "transforms" : [transform(-advance),transform(advance)] });
                allPunches = qUnion([punches,svBodies(id+"across")]);
            }
            svDrop(context,id+"clearProfiles",svBodies(profileId));
            svDrop(context,id+"clearRect",layout.mask);
            return svReturn(context,id+"rectReturn",atlas,layout.flats,allPunches);
        }
    }
    var sites = central;
    var mask = layout.mask;
    var lo = layout.lo;
    var hi = layout.hi;
    if (def.period > 0)
    {
        const shift = vector(def.period,0);
        mask = svRepeat(context,id+"tile",mask,def.period);
        def.region = qCoincidesWithPlane(svFaces(mask),pl);
        lo -= shift;
        hi += shift;
        for (var site in central)
            sites = append(sites,site-shift);
        for (var site in central)
            sites = append(sites,site+shift);
    }
    const cutters = svCutters(context,id+"open",def,sites,lo,hi,featureId);
    svDrop(context,id+"clearMask",mask);
    return svReturn(context,id+"restore",atlas,layout.flats,cutters);
}

// Stage 4. Work in slant distance and developed angle. Each opening
// gets its own meridian. The periodic images are rotations by 2*pi*sin(a).
function svConeInfo(context is Context, sheet is Query, faces is array, con is Cone, area is ValueWithUnits) returns map
{
    const cs = con.coordSystem;
    for (var face in faces)
    {
        const c = evSurfaceDefinition(context,{"face":face});
        if (!(c is Cone) || norm(c.coordSystem.origin-cs.origin)>1e-4*millimeter ||
            norm(c.coordSystem.zAxis-cs.zAxis)>1e-7 || abs(c.halfAngle-con.halfAngle)>1e-6*degree)
            throw regenError("Select just the side of a single cone. Exclude both caps.",["region"]);
    }
    const bounds = evBox3d(context,{"topology":sheet,"cSys":cs,"tight":true});
    const low = bounds.minCorner[2]/(cos(con.halfAngle)*millimeter);
    const high = bounds.maxCorner[2]/(cos(con.halfAngle)*millimeter);
    const period = 2*PI*sin(con.halfAngle);
    if (low*sin(con.halfAngle)<0.001 || high<=low)
        throw regenError("Trim the tip of the cone before applying the lattice.",["region"]);
    const expected = (high*high-low*low)*period/2;
    return {"low":low,"high":high,"period":period,
            "full":abs(area/(millimeter*millimeter)-expected)<1e-8*expected};
}

function svPartialCone(context is Context, faces is array, con is Cone, angle is ValueWithUnits) returns map
{
    if (size(faces)!=1)
        throw regenError("For a partial cone select one continuous sector.",["region"]);
    const face = faces[0];
    const periodic = evFacePeriodicity(context,{"face":face});
    if (periodic[0] || periodic[1])
        throw regenError("A closed frustum requires two complete circular ends.",["region"]);
    const mid = evFaceTangentPlane(context,{"face":face,"parameter":vector(0.5,0.5)});
    const g = normalize(mid.origin-con.coordSystem.origin);
    const outward = dot(mid.normal,con.coordSystem.zAxis)<0;
    const ch = {"face":face,"cyl":con,"outward":outward,
                "src":plane(mid.origin,outward ? mid.normal : -mid.normal,g),
                "flat":plane(vector(0,0,0)*millimeter,vector(0,0,1),vector(cos(angle),sin(angle),0))};
    return {"charts":[ch],"period":0};
}

function svPolar(s is number, theta is number) returns Vector
{
    return s*vector(cos(theta*radian),sin(theta*radian));
}

function svConeSites(def is map, band is map) returns array
{
    const span2 = band.high*band.high-band.low*band.low;
    const spacing = 0.88*(1-def.variation/100)*sqrt(span2*band.period/(2*def.count));
    var state = nextVorState(nextVorState(def.seed));
    var sites = [];
    for (var i = 0; i < def.count; i += 1)
    {
        var best = vector(0,0);
        var score = -1;
        for (var k = 0; k < 24; k += 1)
        {
            state = nextVorState(state);
            const theta = band.period*state/2147483647;
            state = nextVorState(state);
            const r = sqrt(band.low*band.low+span2*state/2147483647);
            var nearest = 1e30;
            for (var other in sites)
            {
                const d = abs(theta-other[1]);
                nearest = min(nearest,norm(vector(r,0)-svPolar(other[0],min(d,band.period-d))));
            }
            if (nearest > score)
            {
                score = nearest;
                best = vector(r,theta);
            }
            if (score >= spacing)
                break;
        }
        sites = append(sites,best);
    }
    return sites;
}

// Clip in a local chart. Omit images beyond the opposite generator.
// A candidate reaching a chart limit inside the band is rejected, so
// artificial radial edges can never create a wall through an opening.
function svConePoly(sites is array, i is number, period is number, inner is number, outer is number, half is number) returns array
{
    const site = sites[i];
    const p = vector(site[0],0);
    const h = outer*1.1;
    var poly = [{"p":vector(0,-h),"owner":-1},{"p":vector(h,-h),"owner":-1},
                {"p":vector(h,h),"owner":-1},{"p":vector(0,h),"owner":-1}];
    if (period<PI)
    {
        for (var side in [-1,1])
        {
            const n = vector(-sin(period*radian/2),side*cos(period*radian/2));
            poly = vorClip(poly,-n,n,-1);
        }
    }
    for (var j = 0; j < size(sites); j += 1)
    {
        if (j==i)
            continue;
        const delta = sites[j][1]-site[1];
        for (var turn in [-1,0,1])
        {
            const angle = delta+turn*period;
            if (abs(angle)>min(PI,period)+1e-10)
                continue;
            const q = svPolar(sites[j][0],angle);
            const u = normalize(q-p);
            const c = (p+q)/2-half*u;
            poly = vorClip(poly,c-u,c+u,j);
            if (size(poly)<3)
                return [];
        }
    }
    var pts = [];
    var last = poly[size(poly)-1].p;
    for (var node in poly)
    {
        if (norm(node.p-last)>1e-5)
        {
            if (node.owner<0)
            {
                const d = node.p-last;
                const f = max(0,min(1,-dot(last,d)/dot(d,d)));
                if (norm(last+f*d)<outer+1e-5 && max(norm(last),norm(node.p))>inner-1e-5)
                    throw regenError("Conical cell " ~ (i+1) ~ " spans too much of the circumference. Use more cells, less variation or a larger small end.",["count","variation"]);
            }
            pts = append(pts,node.p);
        }
        last = node.p;
    }
    return pts;
}

function svConePunch(context is Context, id is Id, def is map, con is Cone, band is map,
                     sites is array, i is number, annulus is Query) returns map
{
    const pl = svXY();
    const pts = svConePoly(sites,i,band.period,band.inner,band.outer,def.width/(2*millimeter));
    if (size(pts)<3)
        throw regenError("Conical cell " ~ (i+1) ~ " collapsed. Reduce rib width.",["width"]);
    const sk = newSketchOnPlane(context,id+"poly",{"sketchPlane":pl});
    for (var k = 0; k < size(pts); k += 1)
        skLineSegment(sk,"s" ~ k,{"start":pts[k]*millimeter,"end":pts[(k+1)%size(pts)]*millimeter});
    skSolve(sk);
    const slab = latticeExtrude(context,id+"slab",qSketchRegion(id+"poly"),pl,1*millimeter);
    svDrop(context,id+"cleanSketch",svBodies(id+"poly"));
    opBoolean(context,id+"limit",{"targets":slab,"tools":annulus,"keepTools":true,
                                  "operationType":BooleanOperationType.SUBTRACT_COMPLEMENT});
    var body = qUnion([slab,svBodies(id+"limit")]);
    if (size(evaluateQuery(context,body))!=1)
        throw regenError("The end rings split or consumed conical cell " ~ (i+1) ~ ". Reduce the border.",["customBorder","width"]);
    var rounded = { "adjusted" : 0 };
    if (vorCurved(def))
        body = vorMidTool(context,id+"mid",body,pl,1*millimeter,def);
    else
        rounded = svRoundCutter(context,id+"round",body,pl,def,false);
    const base = qCoincidesWithPlane(svFaces(body),pl);
    const a = con.halfAngle;
    const cs = con.coordSystem;
    const phi = sites[i][1]*radian/sin(a)+def.angle;
    const radial = cos(phi)*cs.xAxis+sin(phi)*cross(cs.zAxis,cs.xAxis);
    const g = sin(a)*radial+cos(a)*cs.zAxis;
    const r = sites[i][0]*millimeter;
    // Looking along the generator, increasing physical azimuth is to
    // the right. Reverse the source plane normal to preserve this sense.
    const flat = makeWrapPlane(plane(vector(0,0,0)*millimeter,vector(0,0,-1),vector(1,0,0)),
                               vector(1,0,0)*r,vector(1,0,0));
    const bent = makeWrapCone(con,cs.origin+r*g,g);
    opWrap(context,id+"map",{"entities":base,"source":flat,"destination":bent,"wrapType":WrapType.SIMPLE});
    const mapped = svBodies(id+"map");
    const a0 = evArea(context,{"entities":base});
    if (abs(evArea(context,{"entities":svFaces(mapped)})-a0)>max(a0*1e-4,0.001*millimeter*millimeter))
        throw regenError("Conical wrap changed an opening area. Change the seed or cell count.",["seed","count"]);
    svDrop(context,id+"cleanSlab",body);
    return {"mapped":mapped,"adjusted":rounded.adjusted};
}

function svFrustum(context is Context, id is Id, def is map, sheet is Query, con is Cone, band is map, featureId is Id)
{
    const border = def.rim/millimeter;
    // Open ends extend beyond the true end rings before cutting.
    const overrun = min(0.2*band.low, max(def.width/millimeter,0.04*(band.high-band.low)));
    band.inner = band.low+(border==0 ? -overrun : border);
    band.outer = band.high-(border==0 ? -overrun : border);
    if (band.inner>=band.outer)
        throw regenError("The border consumes the conical band.",["width","customBorder"]);
    const pl = svXY();
    const sk = newSketchOnPlane(context,id+"rings",{"sketchPlane":pl});
    skCircle(sk,"inside",{"center":vector(0,0)*millimeter,"radius":band.inner*millimeter});
    skCircle(sk,"outside",{"center":vector(0,0)*millimeter,"radius":band.outer*millimeter});
    skSolve(sk);
    const ring = qContainsPoint(qSketchRegion(id+"rings"),vector((band.inner+band.outer)/2,0,0)*millimeter);
    const annulus = latticeExtrude(context,id+"annulus",ring,pl,1*millimeter);
    svDrop(context,id+"clearRings",svBodies(id+"rings"));
    const sites = svConeSites(def,band);
    var pieces = [];
    var adjusted = 0;
    for (var i = 0; i < size(sites); i += 1)
    {
        const cell = svConePunch(context,id+("opening" ~ i),def,con,band,sites,i,annulus);
        pieces = append(pieces,cell.mapped);
        adjusted += cell.adjusted;
    }
    svDrop(context,id+"cleanBand",annulus);
    const reach = min(0.1*millimeter,0.03*band.inner*sin(con.halfAngle)*millimeter);
    opThicken(context,id+"dies",{"entities":qUnion(pieces),"thickness1":reach,"thickness2":reach,"keepTools":true});
    svDrop(context,id+"clearMaps",qUnion(pieces));
    opBoolean(context,id+"pierce",{"targets":sheet,"tools":svBodies(id+"dies"),"operationType":BooleanOperationType.SUBTRACTION});
    if (adjusted>0)
        reportFeatureWarning(context,featureId,"Conical corners with reduced or omitted radii: " ~ adjusted);
}

// Stage 5. Units inside the numerical solver are millimetres. A vertex
// stores a position and a normal. Triangle tags below -2 and equal to -2 mean a
// physical boundary and a mesh-only edge respectively.
function svUnit(v is Vector) returns Vector
{
    if (norm(v)<1e-10)
        throw regenError("Singular surface sample. Increase the subdivisions or choose a regular patch.",["grid"]);
    return normalize(v);
}
function svSphericalBand(context is Context, face is Query, sphereDef is Sphere, area is ValueWithUnits, angle is ValueWithUnits) returns map
{
    const cs = sphereDef.coordSystem;
    var z = cs.zAxis;
    for (var edge in evaluateQuery(context,qEdgeTopologyFilter(svEdges(face),EdgeTopology.ONE_SIDED)))
    {
        const c = evCurveDefinition(context,{"edge":edge});
        if (c is Circle)
        {
            z = c.coordSystem.zAxis;
            break;
        }
    }
    const a = abs(z[0])<0.9 ? vector(1,0,0) : vector(0,1,0);
    const u = normalize(a-z*dot(z,a));
    const x = cos(angle)*u+sin(angle)*cross(z,u);
    const bounds = evBox3d(context,{"topology":face,"cSys":coordSystem(cs.origin,x,z),"tight":true});
    const low = max(-1,bounds.minCorner[2]/sphereDef.radius);
    const high = min(1,bounds.maxCorner[2]/sphereDef.radius);
    const expected = 2*PI*sphereDef.radius*sphereDef.radius*(high-low);
    if (abs(expected-area)>area*1e-6)
        throw regenError("Use a full sphere or a spherical patch bounded by parallel circular rims.",["region"]);
    return {"origin":cs.origin/millimeter,"r":sphereDef.radius/millimeter,
            "x":x,"y":cross(z,x),"z":z,"low":low,"high":high};
}
function svSpherePoint(b is map, az is number, h is number) returns map
{
    const t = 2*PI*az*radian;
    const n = h*b.z+sqrt(max(0,1-h*h))*(cos(t)*b.x+sin(t)*b.y);
    return {"p":b.origin+b.r*n,"n":n};
}

// Cache the metric of a triangle for a continuous wavefront arriving
// through the opposite edge. The optimum is allowed inside the edge.
function svMetric(a is Vector, b is Vector, c is Vector) returns map
{
    const l = norm(c-b);
    const ab = norm(a-b);
    const ac = norm(a-c);
    const x = dot(a-b,c-b)/l;
    return {"ab":ab,"ac":ac,"l":l,"x":x,"h":sqrt(max(0,ab*ab-x*x))};
}
function svTriangle(v is array, ids is array, tags is array, spherical is boolean) returns map
{
    const a = v[ids[0]];
    const b = v[ids[1]];
    const c = v[ids[2]];
    const cr = cross(b.p-a.p,c.p-a.p);
    if (norm(cr)<1e-10 || min(dot(a.n,b.n),min(dot(a.n,c.n),dot(b.n,c.n)))<0.72)
        throw regenError("Under-resolved or singular patch. Increase Surface subdivisions.",["grid"]);
    var metric = [];
    if (!spherical)
        metric = [svMetric(a.p,b.p,c.p),svMetric(b.p,c.p,a.p),svMetric(c.p,a.p,b.p)];
    return {"ids":ids,"tags":tags,"metric":metric,"area":norm(cr)/2,"flip":dot(cr,a.n)<0};
}
function svMesh(context is Context, face is Query, band is map, steps is number, expected is number) returns map
{
    const spherical = band.r != undefined;
    var wrapU = spherical;
    var wrapV = false;
    var cols = steps;
    var rows = steps;
    var south = false;
    var north = false;
    if (spherical)
    {
        cols = 2*steps;
        south = band.low < -1+1e-9;
        north = band.high > 1-1e-9;
        rows = max(6,ceil(steps*((asin(band.high)-asin(band.low))/(PI*radian))));
    }
    else
    {
        const periodic = evFacePeriodicity(context,{"face":face});
        wrapU = periodic[0];
        wrapV = periodic[1];
    }
    var v = [];
    var grid = [];
    for (var j = 0; j <= rows; j += 1)
    {
        var row = [];
        var batch = [];
        if (!spherical)
        {
            var params = [];
            for (var i = 0; i <= cols; i += 1)
                params = append(params,vector(i/cols,j/rows));
            batch = evFaceTangentPlanes(context,{"face":face,"parameters":params,"returnUndefinedOutsideFace":true});
        }
        for (var i = 0; i <= cols; i += 1)
        {
            if (wrapV && j==rows)
                row = append(row,grid[0][i]);
            else if ((wrapU && i==cols) || (i>0 && ((south && j==0) || (north && j==rows))))
                row = append(row,row[0]);
            else
            {
                row = append(row,size(v));
                if (spherical)
                {
                    const h = sin((1-j/rows)*asin(band.low)+(j/rows)*asin(band.high));
                    v = append(v,svSpherePoint(band,i/cols,h));
                }
                else
                {
                    if (batch[i]==undefined)
                        throw regenError("The pilot needs a complete smooth UV patch without internal trims.",["region"]);
                    v = append(v,{"p":batch[i].origin/millimeter,"n":batch[i].normal});
                }
            }
        }
        grid = append(grid,row);
    }
    var triangles = [];
    var total = 0;
    var longest = 0;
    for (var j = 0; j < rows; j += 1)
    {
        for (var i = 0; i < cols; i += 1)
        {
            const a = grid[j][i];
            const b = grid[j][i+1];
            const c = grid[j+1][i+1];
            const d = grid[j+1][i];
            const bottom = !wrapV && j==0 && !south ? -3 : -2;
            const top = !wrapV && j==rows-1 && !north ? -4 : -2;
            const left = !wrapU && i==0 ? -5 : -2;
            const right = !wrapU && i==cols-1 ? -6 : -2;
            // Each tag belongs to the incoming directed edge.
            for (var side in [0,1])
            {
                if ((side==0 && a==b) || (side==1 && c==d))
                    continue;
                const ids = side==0 ? [a,b,c] : [a,c,d];
                const tags = side==0 ? [-2,bottom,right] : [left,-2,top];
                const tr = svTriangle(v,ids,tags,spherical);
                triangles = append(triangles,tr);
                total += tr.area;
                longest = max(longest,norm(v[a].p-v[c].p));
            }
        }
    }
    if (abs(total-expected)>expected*0.025)
        throw regenError("The mesh differs from the face area by over 2.5%. Refine it or check the trims.",["grid","region"]);
    return {"v":v,"tri":triangles,"area":total,"band":band,"longest":longest,"grid":grid,"rows":rows,"cols":cols};
}

// Merge sampled edges only for faces sharing a real CAD edge. Every
// paired segment must appear twice. A mismatch fails rather than adding
// a border on one side or jumping a gap to a nearby surface.
function svJoinMesh(context is Context, faces is array, steps is number) returns map
{
    var verts = [];
    var tri = [];
    var grids = [];
    var boundary = [];
    var edgeMap = {};
    var area = 0;
    var longest = 0;
    for (var k = 0; k < size(faces); k += 1)
    {
        const face = faces[k];
        const expected = evArea(context,{"entities":face})/(millimeter*millimeter);
        const part = svMesh(context,face,{},steps,expected);
        var ids = makeArray(size(part.v),-1);
        var outer = [];
        for (var j = 0; j <= steps; j += 1)
        {
            outer = append(outer,part.grid[j][0]);
            outer = append(outer,part.grid[j][steps]);
            if (j>0 && j<steps)
            {
                outer = append(outer,part.grid[0][j]);
                outer = append(outer,part.grid[steps][j]);
            }
        }
        for (var prior = 0; prior < k; prior += 1)
        {
            const shared = svShared(faces[prior],face);
            if (isQueryEmpty(context,shared))
                continue;
            var hits = 0;
            var matched = {};
            for (var idx in outer)
            {
                const v = part.v[idx];
                for (var prev in boundary[prior])
                {
                    if (norm(verts[prev].p-v.p)>1e-5)
                        continue;
                    if (isQueryEmpty(context,qContainsPoint(shared,v.p*millimeter)))
                        continue;
                    if (dot(verts[prev].n,v.n)<0.99999)
                        throw regenError("Freeform neighbours must be tangent. Use ordinary mode for sharp folds.",["region"]);
                    ids[idx] = prev;
                    matched[prev] = true;
                    hits += 1;
                    break;
                }
            }
            var lengthMM = 0;
            if (hits>=2)
                for (var t in part.tri)
                    for (var j = 0; j < 3; j += 1)
                    {
                        if (t.tags[j]==-2)
                            continue;
                        const a = ids[t.ids[j]];
                        const b = ids[t.ids[(j+2)%3]];
                        if (matched[a]==true && matched[b]==true)
                            lengthMM += norm(verts[a].p-verts[b].p);
                    }
            const expectedLength = evLength(context,{"entities":shared})/millimeter;
            if (abs(lengthMM-expectedLength)>max(1e-4,0.01*expectedLength))
                throw regenError("The adjacent faces need matching UV edge samples. Use one smooth patch or compatible splits.",["region"]);
        }
        for (var j = 0; j < size(ids); j += 1)
            if (ids[j]<0)
            {
                ids[j] = size(verts);
                verts = append(verts,part.v[j]);
            }
        var outside = [];
        for (var idx in outer)
            outside = append(outside,ids[idx]);
        boundary = append(boundary,outside);
        var g = part.grid;
        for (var j = 0; j <= steps; j += 1)
            for (var i = 0; i <= steps; i += 1)
                g[j][i] = ids[g[j][i]];
        grids = append(grids,g);
        for (var item in part.tri)
        {
            var t = item;
            t.ids = [ids[item.ids[0]],ids[item.ids[1]],ids[item.ids[2]]];
            for (var j = 0; j < 3; j += 1)
            {
                if (t.tags[j]==-2)
                    continue;
                const a = t.ids[j];
                const b = t.ids[(j+2)%3];
                const key = min(a,b) ~ "_" ~ max(a,b);
                const previous = edgeMap[key];
                if (previous==undefined)
                {
                    edgeMap[key] = {"i":size(tri),"j":j};
                    t.tags[j] -= 4*k;
                }
                else
                {
                    if (tri[previous.i].tags[previous.j]==-2)
                        throw regenError("The freeform boundary branches.",["region"]);
                    tri[previous.i].tags[previous.j] = -2;
                    t.tags[j] = -2;
                }
            }
            tri = append(tri,t);
        }
        area += part.area;
        longest = max(longest,part.longest);
    }
    return {"v":verts,"tri":tri,"area":area,"band":{},"longest":longest,
            "grids":grids,"rows":steps,"cols":steps};
}

function svArrival(db is number, dc is number, m is map) returns number
{
    var t = min(db+m.ab,dc+m.ac);
    const k = (dc-db)/m.l;
    if (abs(k)<0.999999999)
    {
        const g = sqrt(1-k*k);
        const foot = m.x-m.h*k/g;
        const candidate = db+k*m.x+m.h*g;
        if (foot>=0 && foot<=m.l && candidate>=max(db,dc))
            t = min(t,candidate);
    }
    return t;
}

// Sub-grid source correction. Near a site, a coarse first triangle
// imprints its orientation on the arrival time. Estimate normal curvature
// along the chord, using a local circular arc only where the intrinsic
// wavefront agrees. The wavefront wins across folds and distant patches.
function svLocalMetric(mesh is map, site is map, times is array) returns array
{
    for (var k = 0; k < size(times); k += 1)
    {
        const vertex = mesh.v[k];
        const diff = vertex.p-site.p;
        const chord = norm(diff);
        const alignment = dot(vertex.n,site.n);
        if (chord<1e-8 || alignment<0.6 || times[k]>1.35*chord+mesh.longest)
            continue;
        const d = diff/chord;
        const sa = max(-1,min(1,dot(d,site.n)));
        const sb = max(-1,min(1,dot(d,vertex.n)));
        const turn = abs(asin(sa)-asin(sb))/radian;
        const arc = turn<1e-6 ? chord : chord*turn/(2*sin(turn*radian/2));
        const trust = max(0,min(1,2.4-abs(times[k]-arc)/(0.50*mesh.longest+0.025*chord)));
        const blend = trust*min(1,(alignment-0.6)/0.15);
        times[k] += blend*(arc-times[k]);
    }
    return times;
}

// Fast sweeping on triangles. A sphere uses its exact great-circle metric.
function svField(mesh is map, site is map) returns array
{
    var ds = [];
    if (mesh.band.r != undefined)
    {
        for (var vertex in mesh.v)
            ds = append(ds,mesh.band.r*(acos(max(-1,min(1,dot(site.n,vertex.n))))/radian));
        return ds;
    }
    ds = makeArray(size(mesh.v),1e20);
    for (var idx in site.ids)
        ds[idx] = norm(site.p-mesh.v[idx].p);
    const count = size(mesh.tri);
    for (var sweep = 0; sweep < 20; sweep += 1)
    {
        var changed = false;
        for (var k = 0; k < count; k += 1)
        {
            const pos = sweep%2==0 ? k : count-1-k;
            const width = 2*mesh.cols;
            const row = floor(pos/width);
            const tri = mesh.tri[sweep%4<2 ? pos : row*width+width-1-(pos%width)];
            for (var j = 0; j < 3; j += 1)
            {
                const a = tri.ids[j];
                const b = tri.ids[(j+1)%3];
                const c = tri.ids[(j+2)%3];
                if (ds[b]>1e18 && ds[c]>1e18)
                    continue;
                const t = svArrival(ds[b],ds[c],tri.metric[j]);
                if (t+1e-7<ds[a])
                {
                    ds[a] = t;
                    changed = true;
                }
            }
        }
        if (!changed)
            return svLocalMetric(mesh,site,ds);
    }
    throw regenError("Surface distances did not converge. Use a smaller smooth patch.",["region"]);
}

function svSiteAt(mesh is map, chart is number, u is number, v is number) returns map
{
    const x = u*mesh.cols;
    const y = v*mesh.rows;
    const i = min(mesh.cols-1,floor(x));
    const j = min(mesh.rows-1,floor(y));
    const grid = mesh.grids==undefined ? mesh.grid : mesh.grids[chart];
    const a = grid[j][i];
    const c = grid[j+1][i+1];
    const b = x-i>y-j ? grid[j][i+1] : grid[j+1][i];
    const w = vector(1-max(x-i,y-j),abs(x-i-y+j),min(x-i,y-j));
    return {"p":w[0]*mesh.v[a].p+w[1]*mesh.v[b].p+w[2]*mesh.v[c].p,
            "n":svUnit(w[0]*mesh.v[a].n+w[1]*mesh.v[b].n+w[2]*mesh.v[c].n),"ids":[a,b,c],"w":w};
}

// Use a fixed density grid for the random sequence so refining the solve
// does not move the sites in UV. Distances are interpolated on the fine mesh.
function svFields(mesh is map, density is map, def is map) returns array
{
    const sphereMode = mesh.band.r != undefined;
    var cumulative = [];
    var accum = 0;
    if (!sphereMode)
        for (var t in density.tri)
        {
            accum += t.area;
            cumulative = append(cumulative,accum);
        }
    const spacing = 0.88*(1-def.variation/100)*sqrt(density.area/def.count);
    var state = nextVorState(nextVorState(def.seed));
    var fields = [];
    var sites = [];
    for (var i = 0; i < def.count; i += 1)
    {
        var best = {};
        var score = -1;
        for (var attempt = 0; attempt < 24; attempt += 1)
        {
            state = nextVorState(state);
            const u = state/2147483647;
            state = nextVorState(state);
            const v = state/2147483647;
            var p = {};
            var nearest = 1e20;
            if (sphereMode)
            {
                p = svSpherePoint(mesh.band,u,mesh.band.low+v*(mesh.band.high-mesh.band.low));
                for (var other in sites)
                    nearest = min(nearest,mesh.band.r*(acos(max(-1,min(1,dot(p.n,other.n))))/radian));
            }
            else
            {
                state = nextVorState(state);
                const r = state/2147483647;
                var k = 0;
                while (k+1<size(cumulative) && cumulative[k]<r*accum)
                    k += 1;
                const chart = floor(k/(2*density.rows*density.cols));
                const idx = floor(k/2)%(density.rows*density.cols);
                const a = min(u,v);
                const b = max(u,v);
                p = svSiteAt(mesh,chart,((idx%density.cols)+(k%2==0 ? b : a))/density.cols,
                            (floor(idx/density.cols)+(k%2==0 ? a : b))/density.rows);
                for (var field in fields)
                    nearest = min(nearest,p.w[0]*field[p.ids[0]]+p.w[1]*field[p.ids[1]]+p.w[2]*field[p.ids[2]]);
            }
            if (nearest>score)
            {
                best = p;
                score = nearest;
            }
            if (score>=spacing)
                break;
        }
        sites = append(sites,best);
        fields = append(fields,svField(mesh,best));
    }
    return fields;
}

function svBary(v is array, ids is array, w is Vector) returns map
{
    const a = v[ids[0]];
    const b = v[ids[1]];
    const c = v[ids[2]];
    return {"p":w[0]*a.p+w[1]*b.p+w[2]*c.p,"n":svUnit(w[0]*a.n+w[1]*b.n+w[2]*c.n)};
}
function svFieldClip(poly is array, diff is Vector, owner is number) returns array
{
    var outPoly = [];
    var last = poly[size(poly)-1];
    var prev = dot(last.w,diff);
    for (var node in poly)
    {
        const d = dot(node.w,diff);
        if ((d<=0)!=(prev<=0))
            outPoly = append(outPoly,{"w":last.w+(node.w-last.w)*(prev/(prev-d)),
                                      "tag":prev<=0 ? node.tag : owner});
        if (d<=0)
            outPoly = append(outPoly,node);
        last = node;
        prev = d;
    }
    return outPoly;
}
function svVertexScore(d is number, radius) returns number
{
    // On spheres this monotone transform gives exact great-circle bisector
    // planes. On general patches interpolate squared intrinsic distances.
    if (radius!=undefined)
        return 2*radius*radius*(1-cos((d/radius)*radian));
    return d*d;
}
function svEdgesBySite(mesh is map, fields is array) returns array
{
    var edges = makeArray(size(fields),[]);
    var winners = [];
    for (var k = 0; k < size(mesh.v); k += 1)
    {
        var win = 0;
        for (var i = 1; i < size(fields); i += 1)
            if (fields[i][k]<fields[win][k])
                win = i;
        winners = append(winners,win);
    }
    for (var tr in mesh.tri)
    {
        const a = tr.ids[0];
        const b = tr.ids[1];
        const c = tr.ids[2];
        const win = winners[a];
        const single = win==winners[b] && win==winners[c];
        if (single && tr.tags[0]==-2 && tr.tags[1]==-2 && tr.tags[2]==-2)
            continue;
        var ids = [win];
        var scores = [];
        if (!single)
        {
            // A linear field with all vertices above this bound cannot win
            // inside the triangle. Retain even sites absent at the vertices.
            const bound = max(fields[win][a],max(fields[win][b],fields[win][c]));
            ids = [];
            for (var j = 0; j < size(fields); j += 1)
            {
                const f = fields[j];
                if (min(f[a],min(f[b],f[c]))>bound+1e-8)
                    continue;
                ids = append(ids,j);
                scores = append(scores,vector(svVertexScore(f[a],mesh.band.r),svVertexScore(f[b],mesh.band.r),
                                             svVertexScore(f[c],mesh.band.r)));
            }
        }
        for (var i = 0; i < size(ids); i += 1)
        {
            var poly = [{"w":vector(1,0,0),"tag":tr.tags[0]},
                        {"w":vector(0,1,0),"tag":tr.tags[1]},
                        {"w":vector(0,0,1),"tag":tr.tags[2]}];
            for (var j = 0; j < size(ids) && size(poly)>0; j += 1)
                if (i!=j)
                    poly = svFieldClip(poly,scores[i]-scores[j],ids[j]);
            for (var k = 0; k < size(poly); k += 1)
            {
                const tag = poly[k].tag;
                if (tag==-2)
                    continue;
                const start = svBary(mesh.v,tr.ids,poly[(k+size(poly)-1)%size(poly)].w);
                const finish = svBary(mesh.v,tr.ids,poly[k].w);
                if (norm(finish.p-start.p)>1e-7)
                    edges[ids[i]] = append(edges[ids[i]],{"a":tr.flip ? finish : start,
                                                          "b":tr.flip ? start : finish,"tag":tag});
            }
        }
    }
    return edges;
}

function svTrace(edges is array, index is number) returns array
{
    const n = size(edges);
    if (n<3)
        throw regenError("Cell " ~ (index+1) ~ " is unresolved. Refine the surface or reduce cell count.",["grid","count"]);
    var used = makeArray(n,false);
    var chain = [];
    var j = 0;
    for (var stepIndex = 0; stepIndex < n; stepIndex += 1)
    {
        if (j<0)
            throw regenError("A curved cell has an open or multiple loop. Refine or change the seed.",["grid","seed"]);
        const e = edges[j];
        used[j] = true;
        chain = append(chain,{"p":e.a.p,"n":e.a.n,"tag":e.tag});
        j = -1;
        var best = 1e-5;
        for (var k = 0; k < n; k += 1)
            if (!used[k])
            {
                const gap = norm(edges[k].a.p-e.b.p);
                if (gap<best)
                {
                    best = gap;
                    j = k;
                }
            }
        if (stepIndex==n-1 && norm(chain[0].p-e.b.p)>1e-5)
            throw regenError("A surface contour failed to close.",["grid"]);
    }
    return chain;
}

// Construct short cutting prisms in the mean tangent frames. The original
// analytic face determines the final intersection. No mesh is output.
function svFrame(loop is array, band is map) returns map
{
    var total = 0;
    var center = vector(0,0,0);
    var normal = vector(0,0,0);
    for (var i = 0; i < size(loop); i += 1)
    {
        const a = loop[i];
        const b = loop[(i+1)%size(loop)];
        const length = norm(b.p-a.p);
        total += length;
        center = center+(a.p+b.p)*length/2;
        normal = normal+(a.n+b.n)*length;
    }
    const z = svUnit(normal);
    const ref = abs(z[0])<0.9 ? vector(1,0,0) : vector(0,1,0);
    const x = svUnit(ref-dot(ref,z)*z);
    const o = band.r==undefined ? center/total : band.origin+band.r*z;
    var half = 0;
    var low = 0;
    var high = 0;
    for (var v in loop)
    {
        if (dot(z,v.n)<0.37)
            throw regenError("A curved cell turns too far for one cutter. Increase the cell count or decrease variation.",["count","variation"]);
        half = max(half,norm(v.p-o));
        low = min(low,dot(v.p-o,z));
        high = max(high,dot(v.p-o,z));
    }
    return {"o":o,"x":x,"y":cross(z,x),"z":z,"half":half,"low":low,"high":high};
}
function svProject(f is map, p is Vector) returns Vector
{
    return vector(dot(p-f.o,f.x),dot(p-f.o,f.y));
}

// Offset along the surface first. The sphere uses exact great-circle
// travel in the inward tangent direction, including on circular rims.
function svOffsetPoint(a is map, inward is Vector, d is number, band is map) returns Vector
{
    if (band.r==undefined)
        return a.p+d*inward;
    const angle = d*radian/band.r;
    return band.origin+band.r*(cos(angle)*a.n+sin(angle)*inward);
}
function svSideSamples(loop is array, first is number, count is number, f is map,
                       band is map, width is number) returns array
{
    const n = size(loop);
    const a = loop[first];
    const b = loop[(first+count)%n];
    var samples = [];
    if (band.r!=undefined)
    {
        const rim = a.tag<0;
        var axis = band.z;
        if (!rim)
            axis = svUnit(cross(a.n,b.n));
        else if (a.tag==-4)
            axis = -axis;
        var sweep = 0;
        for (var k = 0; k < count; k += 1)
        {
            const u = loop[(first+k)%n].n;
            const v = loop[(first+k+1)%n].n;
            sweep += atan2(dot(axis,cross(u,v)),dot(u,v)-dot(axis,u)*dot(axis,v))/radian;
        }
        // Snap a rim subdivision back to the true circle after interpolation.
        const h = rim ? (a.tag==-4 ? -band.high : band.low) : 0;
        const u = svUnit(a.n-dot(a.n,axis)*axis);
        const v = cross(axis,u);
        const steps = max(1,ceil(abs(sweep)/0.08));
        for (var k = 0; k <= steps; k += 1)
        {
            const t = sweep*k*radian/steps;
            const normal = axis*h+sqrt(max(0,1-h*h))*(cos(t)*u+sin(t)*v);
            const inward = svUnit(axis-normal*h);
            samples = append(samples,svProject(f,svOffsetPoint({"n":normal},inward,width,band)));
        }
    }
    else
    {
        for (var k = 0; k <= count; k += 1)
        {
            const pt = loop[(first+k)%n];
            const before = loop[(first+max(0,k-1))%n];
            const after = loop[(first+min(count,k+1))%n];
            const inward = svUnit(cross(pt.n,after.p-before.p));
            samples = append(samples,svProject(f,svOffsetPoint(pt,inward,width,band)));
        }
    }
    return samples;
}

// Subdivide a side only when the projected chord would depart from
// the offset path. A re-entrant side uses a conservative support line.
function svSupports(points is array, tol is number) returns array
{
    var stack = [[0,size(points)-1]];
    var planes = [];
    for (var i = 0; i < size(stack); i += 1)
    {
        const a = stack[i][0];
        const b = stack[i][1];
        const d = points[b]-points[a];
        if (norm(d)<1e-6)
            continue;
        const n = normalize(vector(d[1],-d[0]));
        var highest = tol;
        var lowest = 0;
        var split = -1;
        for (var k = a+1; k < b; k += 1)
        {
            const dev = dot(points[k]-points[a],n);
            lowest = min(lowest,dev);
            if (dev>highest)
            {
                highest = dev;
                split = k;
            }
        }
        if (split>=0 && lowest > -tol)
        {
            stack = append(stack,[a,split]);
            stack = append(stack,[split,b]);
        }
        else
            planes = append(planes,{"p":points[a]+lowest*n,"n":n,"rim":false});
    }
    return planes;
}
function svContour(loop is array, band is map, def is map) returns map
{
    const f = svFrame(loop,band);
    const n = size(loop);
    const halfWidth = def.width/(2*millimeter);
    const clearance = def.rim==0*meter ? -max(0.1,halfWidth) : def.rim/millimeter;
    var planes = [];
    for (var i = 0; i < n; i += 1)
    {
        if (loop[i].tag==loop[(i+n-1)%n].tag)
            continue;
        var count = 1;
        while (count<n && loop[(i+count)%n].tag==loop[i].tag)
            count += 1;
        const samples = svSideSamples(loop,i,count,f,band,loop[i].tag<0 ? clearance : halfWidth);
        const sides = svSupports(samples,min(0.035,halfWidth/15));
        for (var ln in sides)
            planes = append(planes,ln);
    }
    if (size(planes)<3)
        throw regenError("A cell has too few independent sides. Increase cell count or adjust the seed.",["count","seed"]);
    const margin = max(0.15,0.12*f.half)+max(0,-clearance);
    const reach = 2*f.half+2*margin;
    var low = f.low-margin;
    if (band.r!=undefined)
        low = max(low,-0.87*band.r);
    return {"f":f,"planes":planes,"lo":vector(-reach,-reach),"hi":vector(reach,reach),
            "low":low,"high":f.high+margin};
}
// Match the two adjacent side IDs at every junction. A new or missing
// neighbour is a topology change even if the remaining junctions agree.
function svJoints(loop is array, band is map) returns array
{
    var joints = [];
    for (var k = 0; k < size(loop); k += 1)
    {
        const a = loop[(k+size(loop)-1)%size(loop)].tag;
        const b = loop[k].tag;
        if (a==b)
            continue;
        var p = loop[k].p;
        if (band.r!=undefined)
            p = band.origin+band.r*loop[k].n;
        joints = append(joints,{"before":a,"after":b,"p":p});
    }
    return joints;
}
function svCompare(one is array, two is array, band is map) returns number
{
    var worst = 0;
    for (var i = 0; i < size(one); i += 1)
    {
        const a = svJoints(svTrace(one[i],i),band);
        const b = svJoints(svTrace(two[i],i),band);
        if (size(a)!=size(b))
            return -1;
        var used = makeArray(size(b),false);
        for (var pt in a)
        {
            var best = 1e30;
            var found = -1;
            for (var j = 0; j < size(b); j += 1)
            {
                if (used[j] || b[j].before!=pt.before || b[j].after!=pt.after)
                    continue;
                const d = norm(pt.p-b[j].p);
                if (d<best)
                {
                    best = d;
                    found = j;
                }
            }
            if (found<0)
                return -1;
            used[found] = true;
            worst = max(worst,best);
        }
    }
    return worst;
}
function svCheckProfile(profile is map, index is number)
{
    const lo = profile.lo;
    const hi = profile.hi;
    var poly = [{"p":lo,"owner":-1},{"p":vector(hi[0],lo[1]),"owner":-1},
                {"p":hi,"owner":-1},{"p":vector(lo[0],hi[1]),"owner":-1}];
    for (var ln in profile.planes)
    {
        poly = vorClip(poly,ln.p-ln.n,ln.p+ln.n,0);
        if (size(poly)<3)
            throw regenError("Curved cell " ~ (index+1) ~ " collapsed. Reduce the width or border.",["width","customBorder"]);
    }
    for (var pt in poly)
        if (pt.owner<0)
            throw regenError("Unbounded opening in curved cell " ~ (index+1) ~ ". Increase the cell count or change the seed.",["count","seed"]);
}

function svPilot(context is Context, id is Id, def is map, sheet is Query, faces is array,
                 area is ValueWithUnits, featureId is Id) returns Query
{
    const face = faces[0];
    const surf = evSurfaceDefinition(context,{"face":face});
    var band = {};
    if (surf is Sphere)
    {
        for (var patch in faces)
        {
            const test = evSurfaceDefinition(context,{"face":patch});
            if (!(test is Sphere) || abs(test.radius-surf.radius)>1e-5*millimeter ||
                norm(test.coordSystem.origin-surf.coordSystem.origin)>1e-5*millimeter)
                throw regenError("Select faces from one sphere or spherical band.",["region"]);
        }
        band = svSphericalBand(context,svFaces(sheet),surf,area,def.angle);
    }
    const expected = area/(millimeter*millimeter);
    var mesh = {};
    var density = {"area":expected};
    if (size(faces)>1 && band.r==undefined)
    {
        mesh = svJoinMesh(context,faces,def.grid);
        density = svJoinMesh(context,faces,12);
    }
    else
    {
        mesh = svMesh(context,face,band,def.grid,expected);
        if (band.r==undefined)
            density = svMesh(context,face,band,12,expected);
    }
    const segments = svEdgesBySite(mesh,svFields(mesh,density,def));
    var message = "Freeform pilot uses approximate offsets and tangent-plane radii.";
    var warning = false;
    if (def.compareGrid==true)
    {
        const steps = def.grid<18 ? 18 : floor(2*def.grid/3);
        var other = {};
        if (size(faces)>1 && band.r==undefined)
            other = svJoinMesh(context,faces,steps);
        else
            other = svMesh(context,face,band,steps,expected);
        const comparison = svEdgesBySite(other,svFields(other,density,def));
        const errorMM = svCompare(segments,comparison,band);
        if (errorMM<0)
            message = "Freeform cell neighbours change with resolution. Increase subdivisions or change the seed.";
        else
            message = "Freeform junction shift at " ~ def.grid ~ " vs " ~ steps ~ " subdivisions is " ~ (round(1000*errorMM)/1000) ~ " mm maximum. Check rib widths separately.";
        warning = errorMM<0 || errorMM>0.1;
    }
    var punches = [];
    for (var i = 0; i < def.count; i += 1)
    {
        const loop = svTrace(segments[i],i);
        const profile = svContour(loop,band,def);
        svCheckProfile(profile,i);
        const f = profile.f;
        const opId = id+("cell" ~ i);
        const pl = plane((f.o+profile.low*f.z)*millimeter,f.z,f.x);
        const sk = newSketchOnPlane(context,opId+"shape",{"sketchPlane":pl});
        latticeOpening(sk,"free" ~ (i+1),profile.planes,profile.lo,profile.hi,0,0,
                       def.radius/millimeter,def.autoScale,false,def);
        skSolve(sk);
        const opening = qSketchRegion(opId+"shape");
        if (size(evaluateQuery(context,opening))!=1)
            throw regenError("The opening profile failed in curved cell " ~ (i+1) ~ ". Reduce width or change the seed.",["width","seed"]);
        const body = latticeExtrude(context,opId+"punch",opening,pl,(profile.high-profile.low)*millimeter);
        punches = append(punches,body);
        svDrop(context,opId+"cleanup",svBodies(opId+"shape"));
    }
    opBoolean(context,id+"cut",{"targets":sheet,"tools":qUnion(punches),"operationType":BooleanOperationType.SUBTRACTION});
    if (warning)
        reportFeatureWarning(context,featureId,message);
    else
        reportFeatureInfo(context,featureId,message);
    return sheet;
}

export enum SVPlacement
{
    annotation { "Name" : "Symmetric" }
    SYMMETRIC,
    annotation { "Name" : "Along face normal" }
    ALONG,
    annotation { "Name" : "Opposite face normal" }
    OPPOSITE
}

annotation { "Feature Type Name" : "Surface Voronoi" }
export const surfaceVoronoi = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Faces or sheet", "Filter" : (EntityType.FACE && SketchObject.NO) || (EntityType.BODY && BodyType.SHEET && SketchObject.NO) }
        definition.region is Query;

        annotation { "Name" : "Freeform pilot", "Default" : false,
                     "Description" : "Approximate surface distances on a sphere, spherical cap or smooth UV patches with matching joins." }
        definition.freeform is boolean;
        if (definition.freeform)
        {
            annotation { "Name" : "Surface subdivisions", "Description" : "Increase for smaller cells or stronger curvature. Higher values cost more regeneration time." }
            isInteger(definition.grid, SV_GRID);
            annotation { "Name" : "Check refinement", "Default" : false,
                         "Description" : "Repeat the numerical solve at a second resolution and report the maximum cell junction movement." }
            definition.compareGrid is boolean;
        }

        annotation { "Name" : "Include tangent neighbours", "Default" : false,
                     "Description" : "Also follow tangent faces. Select both sides of any sharp crease explicitly." }
        definition.tangent is boolean;
        if (definition.tangent)
        {
            annotation { "Name" : "Stop edges", "Filter" : EntityType.EDGE && SketchObject.NO,
                         "Description" : "Optional limits on automatic expansion. Explicitly selected faces are always included." }
            definition.stops is Query;
        }

        annotation { "Name" : "Cylinder reference (optional)", "MaxNumberOfPicks" : 1,
                     "Filter" : (EntityType.EDGE && GeometryType.LINE) || BodyType.MATE_CONNECTOR,
                     "Description" : "Zero meridian on a single cylindrical support. Use a transverse straight edge or the X axis of a mate connector." }
        definition.reference is Query;

        annotation { "Name" : "Layout angle", "Description" : "Rotate a cylinder, cone or sphere layout, shift a rectangular closed strip, or rotate a panel sampling frame." }
        isAngle(definition.angle, SV_ANGLE);

        annotation { "Name" : "Number of cells" }
        isInteger(definition.count, VOR_COUNT);

        annotation { "Name" : "Cell size variation (%)", "Description" : "0 favours even spacing. 100 uses independent random points." }
        isInteger(definition.variation, VOR_VARIATION);

        annotation { "Name" : "Random seed" }
        isInteger(definition.seed, VOR_SEED);

        annotation { "Name" : "Cell edges", "Default" : VorEdgeStyle.STRAIGHT }
        definition.edgeStyle is VorEdgeStyle;
        if (definition.edgeStyle == VorEdgeStyle.BEZIER)
        {
            annotation { "Name" : "Bézier pull (%)", "Description" : "Controls how far the handles reach along each side. Higher values make fuller openings." }
            isReal(definition.bezierPull, VOR_BEZIER_PULL);
            annotation { "Name" : "Smooth short sides", "Default" : true,
                         "Description" : "Join across very short sides to avoid pointed corners. Turn off to pass through every midpoint." }
            definition.smoothShort is boolean;
        }


        annotation { "Name" : "Rib width", "Description" : "Nominal rib width before taper. The default border keeps this width." }
        isLength(definition.width, LATTICE_WIDTH);
        if (definition.edgeStyle == VorEdgeStyle.BEZIER)
        {
            annotation { "Name" : "Rib taper (%)", "Description" : "Reduce the guide width at midspan and flare the ribs into the junctions. 50% targets half the nominal width. Zero keeps the original Bézier profile." }
            isReal(definition.ribTaper, VOR_RIB_TAPER);
        }

        annotation { "Name" : "Custom border width", "Default" : false,
                     "Description" : "Off matches the rib width. Enable to set an independent width." }
        definition.customBorder is boolean;
        if (definition.customBorder)
        {
            annotation { "Name" : "Border width", "Description" : "Absolute width inward from the outline. Zero leaves open ends." }
            isLength(definition.borderWidth, LATTICE_BORDER);
        }

        if (definition.edgeStyle == VorEdgeStyle.STRAIGHT)
        {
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
        }

        annotation { "Name" : "Create solid", "Default" : true }
        definition.solidOutput is boolean;
        if (definition.solidOutput)
        {
            annotation { "Name" : "Normal thickness" }
            isLength(definition.depth, LATTICE_DEPTH);
            annotation { "Name" : "Thickness direction" }
            definition.placement is SVPlacement;
        }
    }
    {
        const picked = qEntityFilter(definition.region,EntityType.FACE);
        const bodies = qEntityFilter(definition.region,EntityType.BODY);
        var selected = qUnion([picked,svFaces(bodies)]);
        if (isQueryEmpty(context,selected))
            throw regenError("Select faces on one body or one connected sheet.", ["region"]);
        if (definition.tangent)
            selected = svExpand(context,selected,definition.stops);
        if (size(evaluateQuery(context,qOwnerBody(selected))) != 1)
            throw regenError("Select faces on one body. Join separate sheets first.", ["region"]);
        const originalArea = evArea(context,{ "entities" : selected });
        definition.rim = definition.customBorder == true ? definition.borderWidth : definition.width;
        // Save the border first. Only the internal half-width is tapered.
        definition.relief = 0 * millimeter;
        if (vorCurved(definition) && definition.ribTaper > 0)
        {
            definition.relief = definition.width * (definition.ribTaper / 200);
            definition.width -= 2 * definition.relief;
        }
        if (definition.count == 1 && definition.rim == 0 * meter)
            throw regenError("An open lattice needs at least two cells.", ["count"]);
        definition.autoScale = -1;
        if (vorCurved(definition))
            definition.radius = 0 * millimeter;
        else if (definition.maximiseRadii == true)
        {
            definition.autoScale = definition.radiusPercent/100;
            definition.radius = 0 * millimeter;
        }
        opExtractSurface(context,id+"reference",{ "faces" : selected, "offset" : 0*meter,
                                                  "tangentPropagation" : false });
        const sheet = svBodies(id+"reference");
        if (size(evaluateQuery(context,sheet)) != 1)
            throw regenError("Select one edge-connected surface. Disconnected islands are not supported.", ["region"]);
        const faces = evaluateQuery(context,svFaces(sheet));
        const surface = evSurfaceDefinition(context,{ "face" : faces[0] });
        var support = { "round" : false };
        var result = sheet;
        var done = false;
        if (definition.freeform == true)
        {
            result = svPilot(context,id+"pilot",definition,sheet,faces,originalArea,id);
            done = true;
        }
        else if (surface is Cone)
        {
            const coneInfo = svConeInfo(context,sheet,faces,surface,originalArea);
            if (coneInfo.full)
            {
                svFrustum(context,id+"frustum",definition,sheet,surface,coneInfo,id);
                done = true;
            }
            else
                support.partial = svPartialCone(context,faces,surface,definition.angle);
        }
        else
            support = svSupport(context,faces);
        if (support.round)
        {
            const cyl = support.cyl;
            definition.angle += svReferenceAngle(context,definition.reference,cyl);
            const axis = cyl.coordSystem;
            const bounds = evBox3d(context,{ "topology" : sheet, "cSys" : axis, "tight" : true });
            const height = bounds.maxCorner[2]-bounds.minCorner[2];
            const circumference = 2*PI*cyl.radius;
            const fullArea = circumference*height;
            // Do not fill trimmed windows. Use the actual face mask whenever
            // the selected area does not account for the complete band.
            if (abs(originalArea-fullArea) < 1e-9*fullArea && definition.rim > 0*meter && definition.count > 1)
            {
                const lo = vector(0,bounds.minCorner[2]/millimeter);
                const hi = vector(circumference/millimeter,bounds.maxCorner[2]/millimeter);
                if (height <= 2*definition.rim)
                    throw regenError("The two end borders consume the band.", ["width","customBorder"]);
                definition.period = hi[0];
                definition.rectangular = true;
                definition.region = svFaces(sheet);
                const sites = vorSites(context,definition,svXY(),lo,hi);
                // The only operation touching the reference is the final cut.
                // Discard any failed trial tools before trying half wraps.
                const profileId = id+"profiles";
                const profiles = svRectProfiles(context,profileId,definition,lo,hi,sites);
                if (!isQueryEmpty(context,profiles))
                {
                    const trial = id+"sleeve";
                    try silent
                    {
                        done = svSleeve(context,trial,definition,sheet,cyl,profiles);
                    }
                    if (!done)
                        svDrop(context,id+"clearTrial",svBodies(trial));
                    svDrop(context,id+"clearProfiles",svBodies(profileId));
                }
            }
        }
        if (!done)
            result = svDevelop(context,id+"develop",definition,sheet,support,originalArea,id);
        if (isQueryEmpty(context,result))
            throw regenError("No lattice sheet was produced.", ["region"]);
        const resultArea = evArea(context,{ "entities" : svFaces(result) });
        if (resultArea >= originalArea - 1e-8*millimeter*millimeter)
            throw regenError("The opening tools did not remove material. Check the trim or change the layout angle.", ["region","angle"]);
        if (definition.solidOutput)
        {
            const thickness = definition.depth;
            const first = definition.placement == SVPlacement.SYMMETRIC ? thickness/2 :
                          (definition.placement == SVPlacement.ALONG ? thickness : 0*meter);
            try
            {
                opThicken(context,id+"solid",{ "entities" : result, "thickness1" : first,
                    "thickness2" : thickness-first, "keepTools" : true });
            }
            catch
            {
                throw regenError("The perforated sheet could not be thickened. Try less thickness, reverse direction, or turn off Create solid to inspect the sheet.", ["depth","solidOutput"]);
            }
            svDrop(context,id+"clearResult",result);
            result = svBodies(id+"solid");
        }
        if (size(evaluateQuery(context,result)) > 1)
            reportFeatureWarning(context,id,"The lattice contains separate bodies. Check narrow joins, open ends and border width.");
    });
