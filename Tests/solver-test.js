/* CPU reference test of the numerical scheme used in HeightBake.compute.
   No Unity or game assets required. node Tests/solver-test.js */
"use strict";
const assert=require("node:assert/strict");
const W=128,H=128,R=16;
const clamp=(v,a,b)=>Math.max(a,Math.min(b,v));
function solve(gradient){
 let levels=[];let w=W,h=H;levels.push([w,h]);
 while(Math.max(w,h)>16){w=Math.ceil(w/2);h=Math.ceil(h/2);levels.push([w,h]);}
 let old=null,ow=0,oh=0;
 function sample(a,w,h,u,v){
  let x=clamp(u*w-.5,0,w-1),y=clamp(v*h-.5,0,h-1);
  let i=Math.floor(x),j=Math.floor(y),p=x-i,q=y-j;
  return (a[j*w+i]*(1-p)+a[j*w+Math.min(i+1,w-1)]*p)*(1-q)
       +(a[Math.min(j+1,h-1)*w+i]*(1-p)+a[Math.min(j+1,h-1)*w+Math.min(i+1,w-1)]*p)*q;
 }
 for(let l=levels.length-1;l>=0;l--){
  [w,h]=levels[l];let a=new Float64Array(w*h),b=new Float64Array(w*h),d=new Float64Array(w*h);
  let sx=W/w,sy=H/h,lam=(Math.max(sx,sy)/R)**2;
  function g(u,v){return gradient(clamp(u,.5/w,1-.5/w)*W,clamp(v,.5/h,1-.5/h)*H).map(x=>clamp(x,-1.8,1.8));}
  for(let y=0;y<h;y++)for(let x=0;x<w;x++){
   let u=(x+.5)/w,v=(y+.5)/h;
   d[y*w+x]=.5*((g(u+1/w,v)[0]-g(u-1/w,v)[0])*sx+(g(u,v+1/h)[1]-g(u,v-1/h)[1])*sy);
   if(old)a[y*w+x]=sample(old,ow,oh,u,v);
  }
  function read(a,x,y){return a[clamp(y,0,h-1)*w+clamp(x,0,w-1)];}
  let iter=l===levels.length-1?16:l===0?10:12;
  for(let k=0;k<iter;k++){
   for(let y=0;y<h;y++)for(let x=0;x<w;x++){
    let i=y*w+x,target=(read(a,x-1,y)+read(a,x+1,y)+read(a,x,y-1)+read(a,x,y+1)-d[i])/(4+lam);
    b[i]=a[i]*.2+target*.8;
   }
   [a,b]=[b,a];
  }
  old=a;ow=w;oh=h;
 }
 return old;
}
const gauss=(x,y)=>{let dx=x-W/2,dy=y-H/2,s=5,amp=2.2,e=Math.exp(-(dx*dx+dy*dy)/(2*s*s));return[-amp*dx*e/(s*s),-amp*dy*e/(s*s)];};
const flat=solve(()=>[0,0]),bump=solve(gauss),pit=solve((x,y)=>gauss(x,y).map(v=>-v));
const peak=bump[64*W+64],trough=pit[64*W+64];
const edge=bump[64*W+95];
assert.equal(Math.max(...flat),0);
assert(peak>0.7 && peak<2.5);
assert(Math.abs(peak+trough)<1e-9);
assert(Math.abs(edge)<.12);
function intersect(depthFn,travel,cap=16){
 let steps=clamp(Math.ceil(travel*1.5)+2,4,Math.min(cap,48)),lo=0,hi=0,loF=-depthFn(.5),hiF=loF;
 for(let j=1;j<=steps&&hiF<0;j++){lo=hi;loF=hiF;hi=j/steps;hiF=hi-depthFn(.5-hi);}
 if(hi===lo)return .5;
 for(let j=0;j<2;j++){let mid=(lo+hi)*.5,f=mid-depthFn(.5-mid);if(f>=0){hi=mid;hiF=f;}else{lo=mid;loF=f;}}
 return .5-(lo+(hi-lo)*clamp(-loF/Math.max(hiF-loF,1e-5),0,1));
}
for(let h of [0,.1,.25,.5,.75,1])assert(Math.abs(intersect(()=>1-h,12)-(h-.5))<1e-6);
for(let j=0;j<1000;j++){let x=intersect(u=>clamp(.5+.4*Math.sin(u*13+j),0,1),12);assert(Math.abs(x)<=.500001);}
console.log(JSON.stringify({flatMax:Math.max(...flat),raisedPeakSourceTexels:peak,recessedPeakSourceTexels:trough,farFieldSourceTexels:edge,rays:1006,maxRayDisplacementTexels:6},null,2));
console.log("All numerical checks passed.");



function adaptive(values){
 let hist=new Uint32Array(64),count=0;
 for(let h of values)if(Math.abs(h)>.1){hist[Math.min(63,Math.floor(Math.abs(h)*16))]++;count++;}
 let sum=0,i=0;for(;i<64;i++){sum+=hist[i];if(sum>=Math.ceil(count*.90))break;}
 const range=count<8?1:clamp((i+.5)/16,.45,3);
 return {range,height:values.map(h=>{h=Math.sign(h)*Math.max(0,Math.abs(h)-.045);return .5+.47*h/Math.sqrt(h*h+range*range);})};
}
const aq=adaptive(bump),ap=adaptive(pit),af=adaptive(flat);
assert(af.height.every(h=>h===.5));
assert(aq.height[64*W+64]>.75);
assert(ap.height[64*W+64]<.25);
assert(aq.height.every(h=>h>=.03&&h<=.97));
assert(Math.abs(aq.height[64*W+64]+ap.height[64*W+64]-1)<1e-9);
console.log("Adaptive normalization checks passed; raised center "+aq.height[64*W+64].toFixed(3)+", range "+aq.range.toFixed(3));
