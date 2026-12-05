// SPDX-License-Identifier: GPL-3.0-only
// Runs original upstream TypeScript with Node's built-in type stripping. Provide
// the checkout path and output file. The vector shim implements only operations
// exercised by these fixtures; non-physics browser modules are stubbed.
import {registerHooks} from 'node:module';
import {writeFileSync,readFileSync} from 'node:fs';
import {resolve,dirname} from 'node:path';
import {pathToFileURL,fileURLToPath} from 'node:url';

const root=resolve(process.argv[2]);
const vectors=`
export class Vector3 {
  constructor(x=0,y=0,z=0) {this.set(x,y,z)}
  set(x,y,z){Object.assign(this,{x,y,z});return this}
  setZ(z){this.z=z;return this}
  copy(b){return this.set(b.x,b.y,b.z)}
  clone(){return new Vector3(this.x,this.y,this.z)}
  addScaledVector(b,s){return this.set(this.x+b.x*s,this.y+b.y*s,this.z+b.z*s)}
  add(b){return this.addScaledVector(b,1)}
  sub(b){return this.addScaledVector(b,-1)}
  subVectors(a,b){return this.copy(a).sub(b)}
  multiplyScalar(s){return this.set(this.x*s,this.y*s,this.z*s)}
  lengthSq(){return this.dot(this)}
  dot(b){return this.x*b.x+this.y*b.y+this.z*b.z}
  length(){return Math.sqrt(this.lengthSq())}
  normalize(){return this.multiplyScalar(1/(this.length()||1))}
  cross(b){return this.set(this.y*b.z-this.z*b.y,this.z*b.x-this.x*b.z,this.x*b.y-this.y*b.x)}
  lerp(b,t){return this.set(this.x+(b.x-this.x)*t,this.y+(b.y-this.y)*t,this.z+(b.z-this.z)*t)}
  applyAxisAngle(u,a){
    const c=Math.cos(a),s=Math.sin(a),dot=this.dot(u);
    const r=u.clone().cross(this).multiplyScalar(s).addScaledVector(u,dot*(1-c));
    return this.multiplyScalar(c).add(r);
  }
}
`;
const stubs={
  three:vectors,
  '../view/ballmesh':'export class BallMesh{}',
  '../view/ballappearance':'export class BallAppearance{}',
  './physics/pocket':'export class Pocket{}',
  '../events/eventtype':'export const EventType={}',
  '../events/recorder':'export class Recorder{}',
};
registerHooks({resolve(spec,ctx,next){
  if(Object.hasOwn(stubs,spec)) return {url:'data:text/javascript,'+encodeURIComponent(stubs[spec]),shortCircuit:true};
  if(spec.startsWith('.') && !spec.endsWith('.ts') && ctx.parentURL?.startsWith('file:')){
    const candidate=resolve(dirname(fileURLToPath(ctx.parentURL)),spec+'.ts');
    if(candidate.startsWith(root)) return next(pathToFileURL(candidate).href,ctx);
  }
  return next(spec,ctx);
},load(url,ctx,next){
  if(url.startsWith('file:') && url.endsWith('.ts')){
    const file=fileURLToPath(url);
    // Intentionally isolate the reference algorithms from browser dependencies.
    if(file.endsWith('mathavan.ts')) return {format:'module',source:'export class Mathavan{}',shortCircuit:true};
    if(file.endsWith('constants.ts')||file.endsWith('physics.ts')||file.endsWith('collision.ts')||
       file.endsWith('collisionthrow.ts')||file.endsWith('ball.ts')||file.endsWith('three-utils.ts')||file.endsWith('utils.ts'))
      return next(url,{...ctx,format:'module-typescript'});
  }
  return next(url,ctx);
}});
const base=(p)=>import(pathToFileURL(resolve(root,'src/model',p)).href);
const {cueStrike,bounceHanBlend,rotateApplyUnrotate}=await base('physics/physics.ts');
const {Collision}=await base('physics/collision.ts');
const {Ball,State}=await base('ball.ts');
const {setR,setm,setmu}=await base('physics/constants.ts');
const {Vector3}=await import('data:text/javascript,'+encodeURIComponent(vectors));
setR(.028575);setm(.17);setmu(.007);
const arr=v=>[v.x,v.y,v.z];
const ball=(p,v,w,state=State.Sliding)=>{
  const b=new Ball(new Vector3(...p));
  b.vel.set(...v);b.rvel.set(...w);b.state=state;return b;
};
const out=[];
for(const [angle,power,offset,elevation=0] of [[0,4,[0,0,0]],[.543,2.7,[.18,-.24,0]],[-2.9,.52,[-.29,.31,0]],[.42,2.8,[.35,-.17,0],Math.PI/4],[-1.2,1.6,[-.28,.31,0],Math.PI/3],[1.7,3,[0,.3,0],.37]]){
  const {vel,rvel}=cueStrike(angle,power,new Vector3(...offset),elevation);
  out.push({kind:'strike',angle,power,offset,elevation,expected:[...arr(vel),...arr(rvel)]});
}
for(const [v,w,angle] of [[[2,.25,0],[1,12,-4],0],[[.5,2,0],[-8,10,16],-Math.PI/2]]){
  const vv=new Vector3(...v),ww=new Vector3(...w);
  const d=rotateApplyUnrotate(angle,vv,ww,bounceHanBlend);
  out.push({kind:'rail',v,w,angle,expected:[...arr(vv.add(d.v)),...arr(ww.add(d.w))]});
}
for(const [v,w,steps] of [[[2,.4,0],[1,5,-3],100],[[.4,.1,0],[-3.49956,13.99825,2],500],[[0,0,0],[0,0,2],700]]){
  const b=ball([0,0,0],v,w);
  for(let i=0;i<steps;++i){b.update(1/480);b.fround()}
  out.push({kind:'cloth',v,w,steps,expected:[...arr(b.pos),...arr(b.vel),...arr(b.rvel)]});
}
for(const [v,w,n] of [[[2,0,0],[0,0,0],[1,0,0]],[[1.8,.4,0],[.9,-5,12],[.8,.6,0]]]){
  const a=ball([0,0,0],v,w),b=ball(n.map(x=>x*.05715),[0,0,0],[0,0,0],State.Stationary);
  Collision.collide(a,b);
  out.push({kind:'impact',v,w,n,expected:[...arr(a.vel),...arr(a.rvel),...arr(b.vel),...arr(b.rvel)]});
}
writeFileSync(process.argv[3],JSON.stringify(out,null,2)+'\n');

