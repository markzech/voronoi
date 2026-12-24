FeatureScript 3149;
import(path : "onshape/std/common.fs", version : "3149.0");

// Voronoi Volume | Kelvin lattice in a rectangular solid
const VOLUME_PITCH = { (millimeter) : [0.1, 20, 10000] } as LengthBoundSpec;
const MEMBER_DIAMETER = { (millimeter) : [0.01, 1.5, 1000] } as LengthBoundSpec;
const REINFORCEMENT = { (unitless) : [1, 1, 5] } as RealBoundSpec;

// All clipping math uses quarter-pitch units. A Kelvin cell has vertices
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

function cutCell(faces, axis, signum, limit)
{
    var result = [];
    var rim = {};
    for (var face in faces)
    {
        var poly = [];
        var a = face[size(face) - 1];
        var da = signum * a[axis] - limit;
        for (var b in face)
        {
            var db = signum * b[axis] - limit;
            if ((da > 1e-9 && db < -1e-9) || (da < -1e-9 && db > 1e-9))
            {
                var p = a + (b - a) * (da / (da - db));
                p[axis] = signum * limit;
                poly = append(poly, p);
                rim[nodeKey(p)] = p;
            }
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

function network(half)
{
    const template = kelvinFaces();
    var lookup = {};
    var nodes = [];
    var edges = [];
    var seen = {};
    var cells = 0;
    var outer = 0;
    var frame = 0;
    // Interleaved simple cubic grids. Include sites beyond the envelope.
    for (var shift in [0, 2])
    {
        var start = vector(0,0,0);
        for (var i = 0; i < 3; i += 1)
            start[i] = 4 * ceil((-half[i]-2+1e-9-shift)/4) + shift;
        for (var x = start[0]; x < half[0]+2-1e-9; x += 4)
        for (var y = start[1]; y < half[1]+2-1e-9; y += 4)
        for (var z = start[2]; z < half[2]+2-1e-9; z += 4)
        {
            const c = vector(x,y,z);
            var faces = template;
            for (var i = 0; i < 3; i += 1)
                for (var s in [-1,1])
                {
                    const limit = half[i] - s*c[i];
                    if (limit < 2-1e-9)
                        faces = cutCell(faces, i, s, limit);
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
    }
    return { "nodes" : nodes, "edges" : edges, "cells" : cells, "outer" : outer, "frame" : frame };
}

function makeVolume(context, id, def)
{
    const faces = evaluateQuery(context, qOwnedByBody(def.target, EntityType.FACE));
    if (size(faces) != 6 || size(evaluateQuery(context, qGeometry(qOwnedByBody(def.target, EntityType.FACE), GeometryType.PLANE))) != 6)
        throw regenError("Select a rectangular solid with six planar faces.", ["target"]);
    const z = evPlane(context, { "face" : faces[0] }).normal;
    var x = undefined;
    for (var face in faces)
    {
        const n = evPlane(context, { "face" : face }).normal;
        if (abs(dot(n,z)) < 1e-10)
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
    const unit = def.pitch / 4;
    const half = dims / (2 * unit);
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
    const g = network(half);
    const radius = def.diameter / 2;
    var points = [];
    for (var node in g.nodes)
        points = append(points, toWorld(cs, center + node.p * unit));
    var index = 0;
    for (var edge in g.edges)
    {
        const eid = id + "member" + unstableIdComponent(index);
        const a = points[edge.a];
        const b = points[edge.b];
        const r = radius * (edge.kind > 0 ? def.factor : 1);
        if (norm(a-b) < 0.0001 * millimeter)
            throw regenError("Near-coincident section. Adjust pitch slightly.", ["pitch"]);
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
            throw regenError("Lattice did not form one solid. Adjust pitch or diameter.");
    }
    return [g.cells, size(g.nodes), size(g.edges), g.outer, g.frame];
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
        annotation { "Name" : "Kelvin pitch" }
        isLength(definition.pitch, VOLUME_PITCH);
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
            totals[2] ~ " struts including " ~ totals[3] ~ " external (" ~ totals[4] ~ " frame).");
    }, { "demo" : true, "pitch" : 20*millimeter, "diameter" : 1.5*millimeter,
         "factor" : 1, "solid" : false, "trim" : true });
