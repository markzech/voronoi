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
function clip(poly, x, y, a, b, half, owner) {
  const dx = a-x, dy = b-y;
  const offset = half * Math.hypot(dx,dy);
  const dist = ([u,v]) => (u-(a+x)/2)*dx + (v-(b+y)/2)*dy + offset;
  const out = [];
  let p = poly.at(-1), d = dist(p);
  for (const q of poly) {
    const next = dist(q);
    if ((d > 0) !== (next > 0)) {
      const t = d / (d - next);
      out.push([p[0]+t*(q[0]-p[0]), p[1]+t*(q[1]-p[1]),d<=0?q[2]:owner]);
    }
    if (next <= 0) out.push(q);
    p = q;
    d = next;
  }
  return out;
}

// The curved preview strokes a shared path. Use the same control values
// as the CAD tools, with SVG clipping in place of offsets and fillets.
function divider(a,b,site,i,j,opts) {
  const {style,bend,handleLength,handleBias,waveMix,endSlope,seed,width} = opts;
  const dx=b[0]-a[0], dy=b[1]-a[1], length=Math.hypot(dx,dy);
  if (length<1e-5) return '';
  const nx=-dy/length, ny=dx/length;
  const x=site[0]-a[0], y=site[1]-a[1];
  const reach=(x*dx+y*dy)/length;
  const fan=Math.abs(x*nx+y*ny)/Math.max(Math.abs(reach),Math.abs(reach-length));
  const cubic=style==='bezier', handle=handleLength/100, bias=handleBias/100, mix=waveMix/100;
  const slope=cubic ? 4/3*(1+Math.abs(bias))/handle : 3.6*(1+mix)*Math.max(1,endSlope/100);
  const curvature=cubic ? 12*(1+Math.abs(bias))*(.33/handle)**2 :
    14+.35*waveMix+.4*Math.abs(endSlope-100);
  const phase=Math.sin(12.9898*i+78.233*j+1.713*seed);
  const lift=length*Math.min(bend/100,.78*fan/slope,width?1.25*length/(curvature*width):1)*
    (phase<0?-1:1)*(.65+.35*Math.abs(phase));
  const point=(u,h)=> (a[0]+u*dx+nx*h).toFixed(5)+','+(60-a[1]-u*dy-ny*h).toFixed(5);
  let path='M'+point(0,0);
  if (length<.005 || Math.abs(lift)<.0001) return path+'L'+point(1,0);
  if (cubic) return path+'C'+point(handle,4/3*lift*(1+bias))+' '+
    point(1-handle,4/3*lift*(1-bias))+' '+point(1,0);
  // Clamped cubic interpolation in four equal intervals. Solve the
  // tridiagonal system for the three interior derivatives.
  const h=[0,1,2,3,4].map(k=>lift*((1-mix)*Math.sin(Math.PI*k/4)+mix*Math.sin(Math.PI*k/2)));
  const d=Math.PI*lift*endSlope/400;
  const m=[d*(1+mix),0,0,0,d*(3*mix-1)];
  const left=3*(h[2]-h[0])-m[0], right=3*(h[4]-h[2])-m[4];
  m[2]=(12*(h[3]-h[1])-left-right)/14;
  m[1]=(left-m[2])/4;
  m[3]=(right-m[2])/4;
  for(let k=0;k<4;k++) path+='C'+point((k+1/3)/4,h[k]+m[k]/3)+' '+
    point((k+2/3)/4,h[k+1]-m[k+1]/3)+' '+point((k+1)/4,h[k+1]);
  return path;
}

function curvedDiagram(sites,opts) {
  const {width,border}=opts;
  const extra=width&&!border ? width+2+.5*Math.sqrt(6000/sites.length) : 0;
  const pad=extra+.005*Math.hypot(100+2*extra,60+2*extra);
  let lines='',dots='';
  for(const [i,site] of sites.entries()) {
    let poly=[[-pad,-pad],[100+pad,-pad],[100+pad,60+pad],[-pad,60+pad]];
    for(const [j,[x,y]] of sites.entries())
      if(i!==j) poly=clip(poly,...site,x,y,0,j);
    let a=poly.at(-1);
    for(const b of poly) {
      if(b[2]>i) lines+=divider(a,b,site,i,b[2],opts);
      a=b;
    }
    if(!width) dots+='<circle cx="'+site[0]+'" cy="'+(60-site[1])+'" r=".56" fill="#cc502b"/>';
  }
  const rim=width?border:.14;
  const markup='<rect width="100" height="60" fill="#f3f8f6" stroke="#10424c" stroke-width="'+
    (2*rim)+'"/><path d="'+lines+'" fill="none" stroke="#10424c" stroke-linecap="round" stroke-width="'+
    (width||.28)+'"/>'+dots;
  return {markup,collapsed:0};
}

export function diagram(opts) {
  const {count, variation, seed, width, border}=opts;
  const sites = sample(count, variation, seed);
  if (opts.style && opts.style!=='straight' && opts.bend>0) return curvedDiagram(sites,opts);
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
