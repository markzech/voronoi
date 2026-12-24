FeatureScript 3149;
import(path : "onshape/std/common.fs", version : "3149.0");

// Voronoi Volume | Random or Kelvin lattice in a rectangular solid
const SITE_COUNT = { (unitless) : [1, 12, 250] } as IntegerBoundSpec;
const MIN_CELL = { (millimeter) : [0.01, 4, 10000] } as LengthBoundSpec;
const CORE_SIZE = { (millimeter) : [0, 1, 10000] } as LengthBoundSpec;
const SCATTER = { (unitless) : [0, 85, 100] } as IntegerBoundSpec;
const CELL_SCALE = { (unitless) : [0.1, 1, 10] } as RealBoundSpec;
const VARIATION = { (unitless) : [0, 0, 100] } as IntegerBoundSpec;
const RANDOM_SEED = { (unitless) : [1, 42, 1000000] } as IntegerBoundSpec;
const VOLUME_PITCH = { (millimeter) : [0.1, 20, 10000] } as LengthBoundSpec;
const MEMBER_DIAMETER = { (millimeter) : [0.01, 1.5, 1000] } as LengthBoundSpec;
const REINFORCEMENT = { (unitless) : [1, 1, 5] } as RealBoundSpec;

// Kelvin clipping uses quarter-pitch units. A Kelvin cell has vertices
// given by the signed permutations of (0,1,2). Build its 14 faces once.
function kelvinFaces()
{
    var faces = [];
    for (var s in [-1, 1])
    {
        for (var i = 0; i < 3; i += 1)
        {
            var a = vector(0, 0, 0);
            a[i] = 2 * s;
            var u = vector(0, 0, 0);
            u[(i + 1) % 3] = 1;
            var v = vector(0, 0, 0);
            v[(i + 2) % 3] = 1;
            faces = append(faces, [a + u, a + v, a - u, a - v]);
        }
        for (var t in [-1, 1])
            for (var w in [-1, 1])
                faces = append(faces, [vector(2*s,t,0), vector(s,2*t,0),
                    vector(0,2*t,w), vector(0,t,2*w), vector(s,0,2*w), vector(2*s,0,w)]);
    }
    return faces;
}

// Clip a convex polyhedron and close the cut. The cap also supplies
// the frame segments where two clipping planes intersect.
function nodeKey(p)
{
    return vector(round(p[0]*1e8), round(p[1]*1e8), round(p[2]*1e8));
}

function cutCell(faces, normal, axis, limit)
{
    var result = [];
    var rim = {};
    var clipped = false;
    for (var face in faces)
    {
        var poly = [];
        var a = face[size(face) - 1];
        var da = dot(normal, a) - limit;
        for (var b in face)
        {
            var db = dot(normal, b) - limit;
            if ((da > 1e-9 && db < -1e-9) || (da < -1e-9 && db > 1e-9))
            {
                var p = a + (b - a) * (da / (da - db));

                poly = append(poly, p);
                rim[nodeKey(p)] = p;
            }
            if (db > 1e-9)
                clipped = true;
            if (db <= 1e-9)
            {
                poly = append(poly, b);
                if (abs(db) <= 1e-9)
                    rim[nodeKey(b)] = b;
            }
            a = b;
            da = db;
        }
        if (size(poly) >= 3)
            result = append(result, poly);
    }
    if (!clipped)
        return faces;
    var cap = values(rim);
    if (size(cap) >= 3)
    {
        var mid = vector(0,0,0);
        for (var p in cap)
            mid += p;
        mid /= size(cap);
        const center = mid;
        const x = (axis + 1) % 3;
        const y = (axis + 2) % 3;
        cap = sort(cap, function(a, b)
            {
                return (atan2(a[y]-center[y], a[x]-center[x]) -
                        atan2(b[y]-center[y], b[x]-center[x])) / radian;
            });
        result = append(result, cap);
    }
    return result;
}

// A site depends only on its integer BCC coordinates and the seed.
// Mix the state nonlinearly, keeping intermediate integers below 2^53.
function displaced(c, seed, amplitude)
{
    var state = 1000000000 + seed + c[0]*7385609 + c[1]*1934963 + c[2]*8349271;
    var d = vector(0,0,0);
    for (var i = 0; i < 3; i += 1)
    {
        state = (state*48271) % 67108859;
        state = (state*state + 15485863) % 67108859;
        d[i] = state/33554429.5 - 1;
    }
    return c + d * (amplitude / sqrt(3));
}

function seedList(half, amplitude, seed)
{
    var sites = [];
    // The covering radius of the unperturbed BCC grid is sqrt(5).
    // No point can be farther than sqrt(5)+amplitude from its closest site.
    const radius = sqrt(5) + amplitude;
    const pad = amplitude == 0 ? 2-1e-9 : radius + amplitude;
    for (var shift in [0, 2])
    {
        var start = vector(0,0,0);
        for (var i = 0; i < 3; i += 1)
            start[i] = 4 * ceil((-half[i]-pad-shift)/4) + shift;
        for (var x = start[0]; x < half[0]+pad; x += 4)
        for (var y = start[1]; y < half[1]+pad; y += 4)
        for (var z = start[2]; z < half[2]+pad; z += 4)
        {
            var c = vector(x,y,z);
            if (amplitude > 0)
            {
                c = displaced(c, seed, amplitude);
                var distance2 = 0;
                for (var i = 0; i < 3; i += 1)
                    distance2 += max(0,abs(c[i])-half[i])^2;
                if (distance2 > radius^2)
                    continue;
            }
            sites = append(sites,c);
        }
    }
    return sites;
}

// Start in site-local coordinates. Clip to the box and a conservative
// radius bound before applying nearby perpendicular bisectors.
function irregularCell(c, sites, half, radius)
{
    var lo = vector(0,0,0);
    var hi = vector(0,0,0);
    for (var i = 0; i < 3; i += 1)
    {
        lo[i] = max(-radius,-half[i]-c[i]);
        hi[i] = min(radius,half[i]-c[i]);
    }
    var faces = [];
    for (var i = 0; i < 3; i += 1)
    {
        const j = (i+1)%3;
        const k = (i+2)%3;
        for (var level in [lo[i],hi[i]])
        {
            var a = lo;
            a[i] = level;
            var b = a;
            b[j] = hi[j];
            var d = a;
            d[k] = hi[k];
            var e = b;
            e[k] = hi[k];
            faces = append(faces,[a,b,e,d]);
        }
    }
    var neighbors = [];
    for (var other in sites)
    {
        const n = other-c;
        const dist2 = dot(n,n);
        if (dist2 > 0 && dist2 <= 4*radius^2)
            neighbors = append(neighbors, { "n" : n, "limit" : dist2/2 });
    }
    for (var planeData in sort(neighbors,function(a,b) { return a.limit-b.limit; }))
    {
        const n = planeData.n;
        // Neighbours are distance-sorted. Once a bisector lies beyond
        // every vertex, no more distant plane can change this cell.
        var far2 = 0;
        for (var face in faces)
            for (var vertex in face)
                far2 = max(far2,dot(vertex,vertex));
        if (2*far2 < planeData.limit)
            break;
        var axis = 0;
        for (var i in [1,2])
            if (abs(n[i]) > abs(n[axis]))
                axis = i;
        faces = cutCell(faces,n,axis,planeData.limit);
        if (size(faces) < 4)
            return [];
    }
    return faces;
}

// Random mode works in scaled coordinates. In physical space the plane
// between sites separated by n has normal n/scale and offset dot(n,n)/2.
// Thus this is the squared diameter of the largest sphere centred at
// either site that stays on its side of that plane.
function bisectorClearance2(n, scale)
{
    const normal = vector(n[0]/scale[0], n[1]/scale[1], n[2]/scale[2]);
    const d2 = dot(n,n);
    if (d2 == 0)
        return 0;
    return d2*d2/dot(normal,normal);
}

function randomSites(half, scale, minimum, count, seed, randomness)
{
    var extent = half;
    for (var i = 0; i < 3; i += 1)
    {
        extent[i] -= minimum/(2*scale[i]);
        if (extent[i] < 0)
            throw regenError("The required cell diameter exceeds a box dimension. Reduce the minimum or the strut size.", ["minCell","diameter"]);
    }
    // Park-Miller generator. The extra initial step mixes nearby seeds.
    var state = (seed*48271) % 2147483647;
    var sites = [];
    const samples = 1 + round((100-randomness)*0.07);
    const threshold = minimum*minimum;
    for (var j = 0; j < count; j += 1)
    {
        var best = undefined;
        var score = -1;
        var accepted = 0;
        for (var attempt = 0; attempt < 300 && accepted < samples; attempt += 1)
        {
            var p = vector(0,0,0);
            for (var i = 0; i < 3; i += 1)
            {
                state = (state*48271) % 2147483647;
                p[i] = extent[i]*(state/1073741823.5-1);
            }
            var nearest = 1e30;
            for (var q in sites)
            {
                nearest = min(nearest,bisectorClearance2(p-q,scale));
                if (nearest < threshold)
                    break;
            }
            if (nearest < threshold)
                continue;
            accepted += 1;
            if (nearest > score)
            {
                best = p;
                score = nearest;
            }
        }
        if (best == undefined)
            throw regenError("Placed " ~ j ~ " of " ~ count ~ " sites before reaching the sampling limit. Try fewer cells, a smaller minimum, less reinforcement or another seed.", ["cellCount","minCell"]);
        sites = append(sites,best);
    }
    return sites;
}

function network(half, variation, seed, randomPoints)
{
    const template = kelvinFaces();
    var lookup = {};
    var nodes = [];
    var edges = [];
    var seen = {};
    var cells = 0;
    var outer = 0;
    var frame = 0;
    const amplitude = variation / 100 * 1.4;
    const sites = randomPoints == undefined ? seedList(half, amplitude, seed) : randomPoints;
    for (var c in sites)
    {
        var faces = template;
        if (randomPoints != undefined)
            faces = irregularCell(c, sites, half, 2*norm(half));
        else if (variation > 0)
            faces = irregularCell(c, sites, half, sqrt(5)+amplitude+1e-6);
        else
            for (var i = 0; i < 3; i += 1)
                for (var s in [-1,1])
                {
                    const limit = half[i] - s*c[i];
                    if (limit < 2-1e-9)
                    {
                        var normal = vector(0,0,0);
                        normal[i] = s;
                        faces = cutCell(faces, normal, i, limit);
                    }
                }
        if (size(faces) < 4)
            continue;
        cells += 1;
        for (var face in faces)
        {
            var ids = [];
            for (var local in face)
            {
                const p = local + c;
                const key = nodeKey(p);
                if (lookup[key] == undefined)
                {
                    var boundary = false;
                    for (var i = 0; i < 3; i += 1)
                        if (abs(abs(p[i])-half[i]) < 1e-8)
                            boundary = true;
                    lookup[key] = size(nodes);
                    nodes = append(nodes, { "p" : p, "outer" : boundary });
                }
                ids = append(ids, lookup[key]);
            }
            var a = ids[size(ids)-1];
            for (var b in ids)
            {
                const pair = [min(a,b), max(a,b)];
                if (a != b && seen[pair] == undefined)
                {
                    seen[pair] = true;
                    const mid = (nodes[a].p + nodes[b].p) / 2;
                    var count = 0;
                    for (var i = 0; i < 3; i += 1)
                        if (abs(abs(mid[i])-half[i]) < 1e-8)
                            count += 1;
                    if (count > 0)
                        outer += 1;
                    if (count == 2)
                        frame += 1;
                    edges = append(edges, { "a" : a, "b" : b, "kind" : count });
                }
                a = b;
            }
        }
    }
    return { "nodes" : nodes, "edges" : edges, "cells" : cells, "outer" : outer, "frame" : frame };
}

function makeVolume(context, id, def)
{
    const faces = evaluateQuery(context, qOwnedByBody(def.target, EntityType.FACE));
    if (size(faces) != 6 || size(evaluateQuery(context, qGeometry(qOwnedByBody(def.target, EntityType.FACE), GeometryType.PLANE))) != 6)
        throw regenError("Select a rectangular solid with six planar faces.", ["target"]);
    // Assign Z first, then X, by nearest positive world axis.
    var z = vector(0,0,-2);
    for (var face in faces)
    {
        const n = evPlane(context, { "face" : face }).normal;
        if (n[2] > z[2])
            z = n;
    }
    var x = undefined;
    for (var face in faces)
    {
        const n = evPlane(context, { "face" : face }).normal;
        if (abs(dot(n,z)) < 1e-10 && (x == undefined || n[0] > x[0]))
            x = n;
    }
    if (x == undefined)
        throw regenError("Select a rectangular box.", ["target"]);
    const cs = coordSystem(vector(0,0,0)*millimeter, x, z);
    const bounds = evBox3d(context, { "topology" : def.target, "cSys" : cs, "tight" : true });
    const center = (bounds.maxCorner + bounds.minCorner) / 2;
    const dims = bounds.maxCorner - bounds.minCorner;
    if (abs(evVolume(context, { "entities" : def.target }) / (dims[0]*dims[1]*dims[2]) - 1) > 1e-7)
        throw regenError("Use a rectangular box without cuts or chamfers.", ["target"]);
    const unit = def.randomMode ? millimeter : def.pitch / 4;
    const scale = vector(def.scaleX, def.scaleY, def.scaleZ);
    const half = vector(dims[0]/scale[0], dims[1]/scale[1], dims[2]/scale[2]) / (2*unit);
    var g;
    var required = 0;
    if (def.randomMode)
    {
        // A junction is the largest primitive, including reinforced frame nodes.
        required = max(def.minCell, def.clearCore + 1.2*def.diameter*def.factor)/unit;
        const sites = randomSites(half,scale,required,def.cellCount,def.seed,def.scatter);
        g = network(half,0,def.seed,sites);
        if (g.cells != def.cellCount)
            throw regenError("A cell collapsed during clipping. Increase minimum diameter or change the random seed.", ["minCell","seed"]);
    }
    else
    {
        var estimate = 0;
        for (var shift in [0,2])
        {
            var count = 1;
            for (var h in half)
                count *= ceil((h+2-1e-9-shift)/4) - ceil((-h-2+1e-9-shift)/4);
            estimate += count;
        }
        if (estimate > 250)
            throw regenError("More than 250 candidate cells. Increase pitch for this prototype.", ["pitch"]);
        g = network(half, def.variation, def.seed, undefined);
    }
    const radius = def.diameter / 2;
    var points = [];
    for (var node in g.nodes)
        points = append(points, toWorld(cs, center + vector(node.p[0]*scale[0], node.p[1]*scale[1], node.p[2]*scale[2]) * unit));
    var index = 0;
    for (var edge in g.edges)
    {
        const eid = id + "member" + unstableIdComponent(index);
        const a = points[edge.a];
        const b = points[edge.b];
        const r = radius * (edge.kind > 0 ? def.factor : 1);
        if (norm(a-b) < 0.0001 * millimeter)
            throw regenError("Near-coincident section. Change seed or adjust spacing.", ["seed"]);
        if (def.solid)
            fCylinder(context, eid, { "bottomCenter" : a, "topCenter" : b, "radius" : r });
        else
        {
            opPolyline(context, eid, { "points" : [a,b] });
            setAttribute(context, { "entities" : qCreatedBy(eid, EntityType.BODY),
                "name" : "kelvinMember", "attribute" : { "start" : edge.a, "end" : edge.b,
                    "kind" : edge.kind, "diameter" : 2*r } });
        }
        index += 1;
    }
    if (def.solid)
    {
        index = 0;
        for (var node in g.nodes)
        {
            opSphere(context, id + "joint" + unstableIdComponent(index),
                { "center" : points[index], "radius" : radius * 1.2 * (node.outer ? def.factor : 1) });
            index += 1;
        }
        const bodies = qBodyType(qCreatedBy(id, EntityType.BODY), BodyType.SOLID);
        opBoolean(context, id + "join", { "tools" : bodies, "operationType" : BooleanOperationType.UNION });
        if (def.trim)
        {
            opPattern(context, id + "copy", { "entities" : def.target,
                "transforms" : [identityTransform()], "instanceNames" : ["envelope"] });
            opBoolean(context, id + "trim", { "tools" : bodies, "operationType" : BooleanOperationType.INTERSECTION });
        }
        if (size(evaluateQuery(context, bodies)) != 1)
            throw regenError("Lattice did not form one solid. Adjust seed or diameter.");
    }
    return [g.cells, size(g.nodes), size(g.edges), g.outer, g.frame, required];
}

annotation { "Feature Type Name" : "Voronoi Volume" }
export const voronoiVolume = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Use 20 mm demo cube", "Default" : false }
        definition.demo is boolean;
        if (!definition.demo)
        {
            annotation { "Name" : "Rectangular solid", "Filter" : EntityType.BODY && BodyType.SOLID, "MaxNumberOfPicks" : 1 }
            definition.target is Query;
        }
        annotation { "Name" : "Random distribution", "Default" : true }
        definition.randomMode is boolean;
        if (definition.randomMode)
        {
            annotation { "Name" : "Cell count" }
            isInteger(definition.cellCount, SITE_COUNT);
            annotation { "Name" : "Minimum cell diameter", "Description" : "Diameter of a sphere that must fit around every seed inside its cell before adding struts." }
            isLength(definition.minCell, MIN_CELL);
            annotation { "Name" : "Minimum clear core", "Description" : "Diameter kept free of struts at the seed, allowing for the largest reinforced node." }
            isLength(definition.clearCore, CORE_SIZE);
            annotation { "Name" : "Randomness (%)", "Description" : "100 accepts the first valid point. Lower settings favour more evenly spaced random sites." }
            isInteger(definition.scatter, SCATTER);
        }
        else
        {
            annotation { "Name" : "Kelvin pitch" }
            isLength(definition.pitch, VOLUME_PITCH);
            annotation { "Name" : "Kelvin variation (%)" }
            isInteger(definition.variation, VARIATION);
        }
        annotation { "Name" : "X scale" }
        isReal(definition.scaleX, CELL_SCALE);
        annotation { "Name" : "Y scale" }
        isReal(definition.scaleY, CELL_SCALE);
        annotation { "Name" : "Z scale" }
        isReal(definition.scaleZ, CELL_SCALE);
        annotation { "Name" : "Random seed" }
        isInteger(definition.seed, RANDOM_SEED);
        annotation { "Name" : "Strut diameter" }
        isLength(definition.diameter, MEMBER_DIAMETER);
        annotation { "Name" : "External diameter multiplier", "Description" : "Scales surface and frame diameters and their nodes. 1 gives uniform struts." }
        isReal(definition.factor, REINFORCEMENT);
        annotation { "Name" : "Create solid", "Default" : false }
        definition.solid is boolean;
        if (definition.solid)
        {
            annotation { "Name" : "Trim flush to envelope", "Default" : true }
            definition.trim is boolean;
        }
    }
    {
        if (definition.demo)
        {
            fCuboid(context, id + "demo", { "corner1" : vector(0,0,0)*millimeter,
                "corner2" : vector(20,20,20)*millimeter });
            definition.target = qCreatedBy(id + "demo", EntityType.BODY);
        }
        const totals = makeVolume(context, id + "lattice", definition);
        if (definition.demo)
            opDeleteBodies(context, id + "removeDemo", { "entities" : definition.target });
        reportFeatureInfo(context, id, totals[0] ~ " cells, " ~ totals[1] ~ " nodes, " ~
            totals[2] ~ " struts including " ~ totals[3] ~ " external (" ~ totals[4] ~ " frame)." ~
            (definition.randomMode ? " Minimum cell diameter enforced " ~ (round(totals[5]*1000)/1000) ~ " mm." : ""));
    }, { "demo" : true, "pitch" : 20*millimeter, "diameter" : 1.5*millimeter,
         "randomMode" : true, "cellCount" : 12, "minCell" : 4*millimeter, "clearCore" : millimeter, "scatter" : 85,
         "scaleX" : 1, "scaleY" : 1, "scaleZ" : 1, "variation" : 0, "seed" : 42,
         "factor" : 1, "solid" : false, "trim" : true });
