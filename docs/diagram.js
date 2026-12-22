// Planar illustration for a 100 × 60 mm rectangle. Matches the seeded
// rectangular site sampler. CAD trimming and fillet fitting stay in Onshape.
export function sample(count, variation, seed) {
  function random() {
    seed = (48271 * seed) % 2147483647;
    return seed / 2147483647;
  }
  random();
  random();
  const sites = [];
  const threshold = (0.88 * (1 - variation / 100)) ** 2 * 6000 / count;
  while (sites.length < count) {
    let best, score = -1;
    for (let k = 0; k < 24; k++) {
      const x = 100 * random(), y = 60 * random();
      const distance = Math.min(...sites.map(([a,b]) => (x-a)**2 + (y-b)**2));
      if (distance > score) {
        best = [x,y];
        score = distance;
      }
      if (score >= threshold) break;
    }
    sites.push(best);
  }
  return sites;
}

// Clip a convex polygon by the perpendicular bisector, inset by half a rib.
function clip(poly, x, y, a, b, half) {
  const dx = a-x, dy = b-y;
  const offset = half * Math.hypot(dx,dy);
  const dist = ([u,v]) => (u-(a+x)/2)*dx + (v-(b+y)/2)*dy + offset;
  const out = [];
  let p = poly.at(-1), d = dist(p);
  for (const q of poly) {
    const next = dist(q);
    if ((d > 0) !== (next > 0)) {
      const t = d / (d - next);
      out.push([p[0]+t*(q[0]-p[0]), p[1]+t*(q[1]-p[1])]);
    }
    if (next <= 0) out.push(q);
    p = q;
    d = next;
  }
  return out;
}

export function diagram({count, variation, seed, width, border}) {
  const sites = sample(count, variation, seed);
  const edge = width ? border : 0;
  let markup = '<rect width="100" height="60" fill="#10424c"/>';
  let collapsed = 0;
  for (const [i,[x,y]] of sites.entries()) {
    let poly = [[edge,edge],[100-edge,edge],[100-edge,60-edge],[edge,60-edge]];
    for (const [j,[a,b]] of sites.entries()) {
      if (i !== j) poly = clip(poly, x, y, a, b, width/2);
      if (poly.length < 3) break;
    }
    if (poly.length < 3) {
      collapsed++;
      continue;
    }
    const coords = poly.map(([u,v]) => u.toFixed(4)+','+(60-v).toFixed(4)).join(' ');
    const style = width ? 'fill="#f3f8f6"' : 'fill="#f3f8f6" stroke="#10424c" stroke-width=".28"';
    markup += '<polygon points="'+coords+'" '+style+'/>';
    if (!width) markup += '<circle cx="'+x+'" cy="'+(60-y)+'" r=".56" fill="#cc502b"/>';
  }
  return {markup, collapsed};
}
