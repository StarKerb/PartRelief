const fs=require('fs');
function decodeDDS(p,level=0){
 const b=fs.readFileSync(p);let w=b.readUInt32LE(16),h=b.readUInt32LE(12),off=128;
 for(let i=0;i<level;i++){off+=Math.ceil(w/4)*Math.ceil(h/4)*16;w=Math.max(1,w>>1);h=Math.max(1,h>>1);}
 let r=new Float32Array(w*h),g=new Float32Array(w*h),a=new Float32Array(w*h);
 function colors(c){return [((c>>11)&31)/31,((c>>5)&63)/63,(c&31)/31];}
 for(let by=0;by<Math.ceil(h/4);by++)for(let bx=0;bx<Math.ceil(w/4);bx++,off+=16){
  let a0=b[off],a1=b[off+1],ap=[a0,a1];
  for(let i=1;i<=(a0>a1?6:4);i++)ap.push(((a0>a1?7:5)-i)*a0/(a0>a1?7:5)+i*a1/(a0>a1?7:5));
  if(a0<=a1)ap.push(0,255);
  let ai=0n;for(let i=0;i<6;i++)ai|=BigInt(b[off+2+i])<<BigInt(i*8);
  let c0=colors(b.readUInt16LE(off+8)),c1=colors(b.readUInt16LE(off+10));
  let cp=[c0,c1,c0.map((v,i)=>(2*v+c1[i])/3),c0.map((v,i)=>(v+2*c1[i])/3)],ci=b.readUInt32LE(off+12);
  for(let j=0;j<16;j++){
   let x=bx*4+(j&3),y=by*4+(j>>2);if(x>=w||y>=h)continue;
   let k=y*w+x,c=cp[(ci>>>(j*2))&3];r[k]=c[0];g[k]=c[1];a[k]=ap[Number((ai>>BigInt(j*3))&7n)]/255;
  }
 }
 return{w,h,r,g,a};
}
function stats(x){let a=Array.from(x).sort((a,b)=>a-b);return [0,.005,.01,.05,.25,.5,.75,.95,.99,.995,1].map(p=>+a[Math.floor(p*(a.length-1))].toFixed(4));}
function solve(p,cap=512,radius=16){
 let level=Math.max(0,Math.round(Math.log2(1024/cap))),prev=null,pw=0,ph=0; const full=decodeDDS(p,0);let red=0,alpha=0;for(let y=0;y<16;y++)for(let x=0;x<16;x++){let j=Math.floor((y+.5)*full.h/16)*full.w+Math.floor((x+.5)*full.w/16);red+=full.r[j];alpha+=full.a[j];}const useA=Math.abs(alpha/256-.5)<Math.abs(red/256-.5)+.035;
 for(let l=6;l>=level;l--){
  let m=decodeDDS(p,l),{w,h,r,g,a}=m,n=w*h,dx=new Float32Array(n),dy=new Float32Array(n),div=new Float32Array(n),out=new Float32Array(n),b=new Float32Array(n);
  let step=1024/w,lambda=(step/radius)**2;
  for(let k=0;k<n;k++){let xx=(useA?a[k]:r[k])*2-1,yy=g[k]*2-1,z=Math.max(.32,Math.sqrt(Math.max(0,1-xx*xx-yy*yy)));dx[k]=Math.max(-1.8,Math.min(1.8,-xx/z));dy[k]=Math.max(-1.8,Math.min(1.8,-yy/z));}
  const read=(v,x,y)=>v[Math.max(0,Math.min(h-1,y))*w+Math.max(0,Math.min(w-1,x))];
  const sample=(v,w,h,u,vv)=>{let x=Math.max(0,Math.min(w-1,u*w-.5)),y=Math.max(0,Math.min(h-1,vv*h-.5)),i=Math.floor(x),j=Math.floor(y),p=x-i,q=y-j;return (v[j*w+i]*(1-p)+v[j*w+Math.min(i+1,w-1)]*p)*(1-q)+(v[Math.min(j+1,h-1)*w+i]*(1-p)+v[Math.min(j+1,h-1)*w+Math.min(i+1,w-1)]*p)*q;};
  for(let y=0;y<h;y++)for(let x=0;x<w;x++){let i=y*w+x;div[i]=.5*step*(read(dx,x+1,y)-read(dx,x-1,y)+read(dy,x,y+1)-read(dy,x,y-1));if(prev)out[i]=sample(prev,pw,ph,(x+.5)/w,(y+.5)/h);}
  let it=l===6?16:l===level?10:12;
  for(let j=0;j<it;j++){for(let y=0;y<h;y++)for(let x=0;x<w;x++){let i=y*w+x;b[i]=out[i]*.2+.8*(read(out,x-1,y)+read(out,x+1,y)+read(out,x,y-1)+read(out,x,y+1)-div[i])/(4+lambda);} [out,b]=[b,out];}
  prev=out;pw=w;ph=h;
  if(l===level){let bins=new Uint32Array(64),count=0;for(let y=0;y<h;y+=2)for(let x=0;x<w;x+=2){let z=Math.abs(out[y*w+x]);if(z>.1){bins[Math.min(63,Math.floor(z*16))]++;count++;}}let total=0,bin=0;for(;bin<64;bin++){total+=bins[bin];if(total>=Math.ceil(count*.90))break;}let range=count<8?1:Math.max(.45,Math.min(3,(bin+.5)/16));let old=out.map(h=>.5+.125*h/Math.sqrt(1+h*h/16)),newh=out.map(h=>{let d=Math.sign(h)*Math.max(0,Math.abs(h)-.045);return .5+.47*d/Math.sqrt(d*d+range*range);});function intersect(field,span,x,y){let steps=Math.min(48,Math.max(4,Math.ceil(span*w/1024*1.5)+2));let fn=(t)=>t-(1-sample(field,w,h,(x+.5+span*w/1024*(.5-t))/w,(y+.5)/h));let lo=0,hi=0,lf=fn(0),hf=lf;for(let j=1;j<=steps&&hf<0;j++){lo=hi;lf=hf;hi=j/steps;hf=fn(hi);}if(lo===hi)return span*.5;for(let j=0;j<2;j++){let mid=(lo+hi)*.5,f=fn(mid);if(f>=0){hi=mid;hf=f;}else{lo=mid;lf=f;}}return Math.abs(span*(.5-(lo+(hi-lo)*Math.max(0,Math.min(1,-lf/Math.max(hf-lf,1e-5))))));}let rayOld=[],rayNew=[];for(let y=8;y<h-8;y+=4)for(let x=16;x<w-16;x+=4){rayOld.push(intersect(old,20,x,y));rayNew.push(intersect(newh,24,x,y));}console.log(JSON.stringify({path:p,packing:useA?"AG":"RG",cap,radius,range,activeFraction:count/(Math.ceil(w/2)*Math.ceil(h/2)),oldHeightStats:stats(old),newHeightStats:stats(newh),oldRayOffset:stats(rayOld),newRayOffset:stats(rayNew),oldAbsoluteOffsetAt20:stats(old.map(x=>Math.abs(x-.5)*20)),newAbsoluteOffsetAt24:stats(newh.map(x=>Math.abs(x-.5)*24))},null,2));}
 }
}
for(const p of process.argv.slice(2))solve(p);


