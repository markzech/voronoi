FeatureScript 3149;
import(path : "onshape/std/geometry.fs", version : "3149.0");

// Voronoi lattice. Paste the entire file into its own Feature Studio.
// Circular boundary cells use line and arc tangencies without trial copies.
// For convex cells a second profile can span short perimeter fragments.
// This profile uses inward chords (0.01 mm maximum chord sagitta)
// when it improves the smallest blend. The outside outline stays exact.
// A rejected boundary fillet is retried locally and reported as a warning.
// Rib width is measured across a straight shared edge. The border follows
// rib width unless overridden. Zero trims the ribs flush with the outline. Radius is measured in the plane of the sketch.
// Default output is a closed lattice sketch. Solid creates a new part.
// Use solid output for complex curved boundaries. Small cells that
// cannot fit the requested dimensions cause a diagnostic, not a rescale.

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
        if (def.drawDirect == true)
            return { "tool" : tool, "adjusted" : 0 };
        return { "tool" : vorMidTool(context, subId + "mid", tool, pl, depth, def), "adjusted" : 0 };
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
                throw regenError("Inside radius does not fit a boundary cell. Reduce it or change the seed.", ["radius", "seed"]);
            }
        }
    }
    return { "tool" : tool, "adjusted" : adjusted };
}

// Rebuild the trimmed network using native sketch primitives.
// Recover trimmed cubics for open ends. Split a fit if samples miss
// by over 0.002 mm. All pieces share the exact sampled endpoints.
function vorRefit(context is Context, sk is Sketch, label is string, pl is Plane, edge is Query)
{
    var params = [];
    for (var k = 0; k <= 24; k += 1)
        params = append(params, k / 24);
    const samples = evEdgeTangentLines(context, { "edge" : edge, "parameters" : params,
                                                  "arcLengthParameterization" : false });
    var pts = [];
    for (var sample in samples)
        pts = append(pts, worldToPlane(pl, sample.origin));
    const axisY = cross(pl.normal, pl.x);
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
            // The point fit estimates handle lengths. Lock their directions
            // to the actual edge tangents, also at internal refit joins.
            const first = samples[startIndex].direction;
            const last = samples[startIndex + step].direction;
            const u0 = normalize(vector(dot(first, pl.x), dot(first, axisY)));
            const u1 = normalize(vector(dot(last, pl.x), dot(last, axisY)));
            const b = a + u0 * norm((2 * w - z) / 18 - a);
            const c = d - u1 * norm(d - (2 * z - w) / 18);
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

function vorOutline(context is Context, sk is Sketch, pl is Plane, edges is array, def is map)
{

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
            vorRefit(context, sk, label, pl, edge);
        else
            throw regenError("Enable solid output to preserve this boundary curve.", ["solidOutput"]);
        k += 1;
    }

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
        if (vorCurved(definition))
            definition.radius = 0 * millimeter;
        else if (definition.maximiseRadii == true)
        {
            definition.autoScale = definition.radiusPercent / 100;
            definition.radius = 0 * millimeter;
        }
        const pl = evOwnerSketchPlane(context, { "entity" : definition.region });
        const bounds = evBox3d(context, { "topology" : definition.region, "cSys" : planeToCSys(pl), "tight" : true });
        var lo = vector(bounds.minCorner[0], bounds.minCorner[1]) / millimeter;
        var hi = vector(bounds.maxCorner[0], bounds.maxCorner[1]) / millimeter;
        const border = definition.customBorder == true ? definition.borderWidth : definition.width;
        // Save the border first. Only the internal half-width is tapered.
        definition.relief = 0 * millimeter;
        if (vorCurved(definition) && definition.ribTaper > 0)
        {
            definition.relief = definition.width * (definition.ribTaper / 200);
            definition.width -= 2 * definition.relief;
        }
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
            throw regenError("Some cells were lost. Reduce the border, change the seed or use fewer cells.", ["seed", "count"]);
        if (total > definition.count)
            reportFeatureWarning(context, id, "The boundary divides some cells into separate pieces. Resulting faces: " ~ total);
        var depth = 1 * millimeter;
        if (definition.solidOutput)
            depth = definition.depth;
        definition.drawDirect = vorCurved(definition) && !openEnds && !definition.solidOutput;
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
        if (definition.drawDirect)
        {
            // Preserve the actual midpoint entities and handle positions in
            // framed sketch output. Only open ends need a Boolean trim.
            const outId = id + "lattice";
            const resultSketch = newSketchOnPlane(context, outId, { "sketchPlane" : pl });
            const outer = qAdjacent(definition.region, AdjacencyType.EDGE, EntityType.EDGE);
            vorOutline(context, resultSketch, pl, evaluateQuery(context, outer), definition);
            for (var k = 0; k < size(polygons); k += 1)
                latticeOpening(resultSketch, "opening" ~ k, polygons[k], lo, hi,
                    definition.width / (2 * millimeter), min(border, definition.width / 2) / millimeter,
                    0, -1, false, definition);
            for (var k = 0; k < size(tools); k += 1)
            {
                const bottom = qCoincidesWithPlane(qOwnedByBody(tools[k], EntityType.FACE), pl);
                var part = 0;
                for (var baseFace in evaluateQuery(context, bottom))
                {
                    vorMidFace(context, resultSketch, "trim" ~ k ~ "_" ~ part, baseFace, pl, definition);
                    part += 1;
                }
            }
            skSolve(resultSketch);
            if (size(evaluateQuery(context, qSketchRegion(outId))) < total + 1)
                throw regenError("Some midpoint loops failed. Check pull or rib width.", ["edgeStyle", "width"]);
            opDeleteBodies(context, id + "clearGuides", { "entities" : qUnion(append(append(tools, sheet), plate)) });
            return;
        }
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
            const sketch = newSketchOnPlane(context, outputId, { "sketchPlane" : pl });
            vorOutline(context, sketch, pl, evaluateQuery(context, perimeter), definition);
            skSolve(sketch);
            if (size(evaluateQuery(context, qSketchRegion(outputId))) < (openEnds ? 1 : total + 1))
                throw regenError("Sketch profiles could not be resolved. Try solid output.", ["solidOutput"]);
            opDeleteBodies(context, id + "clearPlate", { "entities" : resultBodies });
        }
    });
