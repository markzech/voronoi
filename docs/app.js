import {diagram} from './diagram.js';

const el = id => document.getElementById(id);
function choose(active, inactive) {
  el(active).setAttribute('aria-pressed', 'true');
  el(inactive).setAttribute('aria-pressed', 'false');
}
function model(id) {
  const sleeve = id === 'sleeve';
  choose(id, sleeve ? 'fold' : 'sleeve');
  el('render').classList.toggle('fold', !sleeve);
  el('render').src = 'assets/'+id+'.webp';
  el('render').alt = sleeve ? 'Continuous cylindrical lattice' : 'Lattice crossing the fold of a right-angle panel';
  el('measure').textContent = sleeve ? 'Ø60 × 90 mm · 48 cells' : '60 × 60 × 90 mm · 32 cells';
}
for (const id of ['sleeve','fold']) el(id).onclick = () => model(id);

let seed = 42;
let pulls = {spline:80,bezier:60};
let lattice = true;
function draw() {
  const count = +el('count').value;
  const variation = +el('variation').value;
  const border = el('frame').checked ? 2 : 0;
  choose(lattice ? 'lattice':'cells', lattice ? 'cells':'lattice');
  el('frame').disabled = !lattice;
  el('num').textContent = count;
  el('pct').textContent = variation+'%';
  el('seed').textContent = seed;
  const style = el('edgeStyle').value;
  const curved=style!=='straight';
  const guides=curved && el('guides').checked;
  el('curveControls').hidden=!curved;
  if(curved) {
    el('pullLabel').textContent=style==='spline'?'Spline pull':'Bézier pull';
    el('pull').value=pulls[style];
    el('pullValue').textContent=pulls[style]+'%';
  }
  const {markup, collapsed} = diagram({count,variation,seed,width:lattice?2:0,border,style,pull:pulls[style],guides,smoothShort:el('smoothShort').checked});
  el('pattern').innerHTML = markup;
  el('pattern').setAttribute('aria-label', style+' edges, '+count+' sites at '+variation+'% variation, '+(lattice?'2 mm ribs':'cell outlines'));
  el('note').textContent = collapsed ? 'Some openings close at 2 mm. Try fewer cells or another seed.' :
    guides ? 'Dashed polygons show the guides. Dark dots mark active midpoints. Orange lines show the pull handles.' :
    curved ? (lattice ? 'The openings follow the inset side midpoints. Ribs widen near junctions.' : 'Neighbouring loops touch where both use the same midpoint.') :
    (lattice ? 'Illustration with 2 mm ribs. Fit corner radii in Onshape.' : 'The dots mark the seed points. Each cell surrounds its nearest point.');
}
el('controls').oninput = event => {
  if(event.target.id==='pull') pulls[el('edgeStyle').value]=+el('pull').value;
  draw();
};
el('lattice').onclick = () => {lattice=true; draw()};
el('cells').onclick = () => {lattice=false; draw()};
el('reset').onclick = () => {HTMLFormElement.prototype.reset.call(el('controls')); seed=42; pulls={spline:80,bezier:60}; lattice=true; draw()};
el('shuffle').onclick = () => {seed = seed%1000000+1; draw()};
draw();
