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

const dist = (a,b) => Math.hypot(a[0]-b[0], a[1]-b[1]);
const point = ([x,y]) => x.toFixed(4)+','+(60-y).toFixed(4);

// The rectangular preview clips convex CCW cells. Keep the original pairs
// of endpoints for handle directions when a tiny bevel is bridged.
function guideSides(poly,frame,smoothShort) {
  const atFrame=([x,y])=>frame<0 &&
    (x<=frame+1e-5 || y<=frame+1e-5 || x>=100-frame-1e-5 || y>=60-frame-1e-5);
  const sides=poly.map((a,i)=>{
    const b=poly[(i+1)%poly.length], len=dist(a,b);
    return {mid:[(a[0]+b[0])/2,(a[1]+b[1])/2], end:b, extend:atFrame(b),
            half:len/2,dir:[(b[0]-a[0])/len,(b[1]-a[1])/len]};
  });
  const n=sides.length;
  if(!smoothShort || n<=3) return sides;
  const turn=(a,b)=>a.dir[0]*b.dir[1]-a.dir[1]*b.dir[0];
  const kept=sides.filter((s,i)=>{
    const p=sides[(i+n-1)%n], q=sides[(i+1)%n];
    const limit=.5*p.half*q.half/(p.half+q.half);
    return s.half>=limit || p.extend || s.extend ||
      turn(p,s)<=1e-6 || turn(s,q)<=1e-6 || turn(p,q)<=1e-6;
  });
  return kept.length>=3 ? kept : sides;
}

// The taper narrows the guide first. Move the middle of the corner
// towards the chord while keeping the derivatives equal at every join.
function ribSpan(a,b,h,k,relief) {
  const bow=.375*dist(h,k);
  if(!relief || bow<1e-5) return [[a,a.map((v,i)=>v+h[i]),b.map((v,i)=>v-k[i]),b]];
  const q=1-Math.min(.25,relief/bow);
  const mid=a.map((v,i)=>(v+b[i])/2+.375*q*(h[i]-k[i]));
  const t=a.map((v,i)=>(b[i]-v)/4-q*(h[i]+k[i])/8);
  return [[a,a.map((v,i)=>v+h[i]/2),mid.map((v,i)=>v-t[i]),mid],
          [mid,mid.map((v,i)=>v+t[i]),b.map((v,i)=>v-k[i]/2),b]];
}

function midpointPath(poly,pull,frame,guides,smoothShort,relief) {
  const sides=guideSides(poly,frame,smoothShort && pull>0);
  const n=sides.length, mid=sides.map(s=>s.mid);
  const handles=sides.map(s=>s.dir.map(v=>v*s.half*pull/100));
  const controls=mid.map(p=>[p,p]);
  let d='M'+point(mid[0]), overlay='';
  for(let i=0;i<n;i++) {
    const j=(i+1)%n;
    if(sides[i].extend) d+='L'+point(sides[i].end)+' '+point(mid[j]);
    else if(!pull) d+='L'+point(mid[j]);
    else {
      const curves=ribSpan(mid[i],mid[j],handles[i],handles[j],relief);
      for(const span of curves) d+='C'+span.slice(1).map(point).join(' ');
      controls[i][1]=curves[0][1];
      controls[j][0]=curves.at(-1)[2];
    }
  }
  if(guides) {
    overlay='<polygon points="'+poly.map(point).join(' ')+'" fill="none" stroke="#799ca2" stroke-width=".2" stroke-dasharray=".65 .4"/>';
    for(let i=0;i<n;i++) {
      const [a,b]=controls[i];
      overlay+='<path d="M'+point(a)+'L'+point(b)+'" stroke="#e27636" stroke-width=".2"/>';
      for(const [x,y] of [a,b]) overlay+='<circle cx="'+x+'" cy="'+(60-y)+'" r=".27" fill="#e27636"/>';
      overlay+='<circle cx="'+mid[i][0]+'" cy="'+(60-mid[i][1])+'" r=".46" fill="#10424c" stroke="white" stroke-width=".16"/>';
    }
  }
  return {d:d+'Z',overlay};
}

export function diagram({count,variation,seed,width,border,style='straight',pull=60,guides,smoothShort=true,taper=50}) {
  const sites=sample(count,variation,seed);
  const curved=style==='bezier';
  const relief=curved ? width*taper/200 : 0;
  const half=width/2-relief;
  const frame=curved && width && !border ? -half-.5*Math.sqrt(6000/count) : width ? border : 0;
  let markup='<rect width="100" height="60" fill="'+(width?'#10424c':'#f3f8f6')+'"/>', overlay='';
  let collapsed=0;
  for(const [i,[x,y]] of sites.entries()) {
    let poly=[[frame,frame],[100-frame,frame],[100-frame,60-frame],[frame,60-frame]];
    for(const [j,[a,b]] of sites.entries()) {
      if(i!==j) poly=clip(poly,x,y,a,b,half);
      if(poly.length<3) break;
    }
    poly=poly.filter((p,k)=>dist(p,poly[(k+1)%poly.length])>1e-5);
    if(poly.length<3) {collapsed++;continue;}
    const paint=width?'fill="#f3f8f6"':'fill="none" stroke="#10424c" stroke-width=".28"';
    if(curved) {
      const path=midpointPath(poly,pull,frame,guides,smoothShort,relief);
      markup+='<path d="'+path.d+'" '+paint+'/>';
      overlay+=path.overlay;
    } else {
      markup+='<polygon points="'+poly.map(point).join(' ')+'" '+paint+'/>';
      if(!width) markup+='<circle cx="'+x+'" cy="'+(60-y)+'" r=".56" fill="#cc502b"/>';
    }
  }
  return {markup:markup+overlay,collapsed};
}
