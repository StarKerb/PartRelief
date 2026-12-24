Shader "PartRelief/Diffuse" {
 Properties {
  _MainTex ("Albedo", 2D) = "white" {}
  _Color ("Tint", Color) = (1,1,1,1)
  _BumpMap ("Normal", 2D) = "bump" {}
  _HeightMap ("Height", 2D) = "gray" {}
  _SpecMap ("Specular map", 2D) = "white" {}
  _Emissive ("Emissive", 2D) = "black" {}
  _EmissiveColor ("Emissive tint", Color) = (0,0,0,1)
  _ReliefSpecMapped ("Use specular map", Float) = 0
  _ReliefEmissive ("Use emission", Float) = 0
  _SpecColor ("RT Fresnel reflectance", Color) = (0.04,0.04,0.04,1)
  _ReliefF0 ("Linear Fresnel reflectance", Vector) = (0.04,0.04,0.04,1)
  _ReliefSmoothness ("PBR smoothness", Range(0,1)) = 0.12
  _Glossiness ("RT smoothness", Range(0,1)) = 0.12
  _Gloss ("Gloss", Range(0,1)) = 0.5
  _ReliefSpec ("Use specular", Float) = 0
  _ReliefNormalScale ("Normal strength", Float) = 1
  _ReliefSourceSize ("Source dimensions", Vector) = (1024,1024,0,0)
  _ReliefHeightSize ("Height dimensions", Vector) = (512,512,0,0)
 }
 SubShader {
  Tags {"RenderType"="Opaque" "Queue"="Geometry"}
  LOD 300
  CGPROGRAM
  #pragma target 3.5
  #pragma surface surf StandardSpecular fullforwardshadows addshadow vertex:vert
  #pragma only_renderers d3d11
  #include "UnityCG.cginc"
  sampler2D _MainTex, _BumpMap, _HeightMap, _SpecMap, _Emissive;
  float4 _MainTex_ST, _BumpMap_ST, _HeightMap_TexelSize, _BumpMap_TexelSize, _SpecMap_ST, _Emissive_ST;
  fixed4 _Color, _EmissiveColor;
  half _ReliefSmoothness,_ReliefSpec,_ReliefNormalScale,_ReliefSpecMapped,_ReliefEmissive;
  float4 _ReliefF0,_ReliefSourceSize,_ReliefHeightSize;
  float _PartReliefExtreme,_PartReliefExtremeDepth,_PartReliefFixedAngle;
  float _PartReliefDepth,_PartReliefSteps,_PartReliefFade,_PartReliefInvert,_PartReliefContrast,_PartReliefDebug,_PartReliefSpan,_PartReliefPaint;
  struct Input { float2 rawUV; float3 viewDir; float3 worldPos; };
  void vert(inout appdata_full v,out Input o){UNITY_INITIALIZE_OUTPUT(Input,o);o.rawUV=v.texcoord.xy;}
  float depthAt(float2 uv,float2 dx,float2 dy){
   float h;
   if(_PartReliefDebug>3.5)h=.5+.48*sin(uv.x*62.831853)*sin(uv.y*62.831853);
   else if(_PartReliefExtreme>.5)h=tex2Dlod(_HeightMap,float4(uv,0,0)).r;
   else h=tex2Dgrad(_HeightMap,uv,dx,dy).r;
   h=saturate((h-.5)*(_PartReliefExtreme>.5?max(4,_PartReliefContrast):_PartReliefContrast)+.5);
   return lerp(1-h,h,_PartReliefInvert);
  }
  void surf(Input IN,inout SurfaceOutputStandardSpecular o){
   float2 uv=IN.rawUV*_BumpMap_ST.xy+_BumpMap_ST.zw, dx=ddx(uv),dy=ddy(uv);
   float3 v=normalize(IN.viewDir);
   bool extreme=_PartReliefExtreme>.5;
   if(_PartReliefFixedAngle>.5)v=normalize(float3(.85,.35,.4));
   // Limit the traversal in native normal-map texels, never raw UV distance.
   float2 sourceSize=max(_ReliefSourceSize.xy,1);
   float2 heightSize=max(_ReliefHeightSize.xy,1);
   float footprint=max(length(dx*heightSize),length(dy*heightSize));
   float fade=(1-smoothstep(1.0,4.0,footprint))*(1-smoothstep(_PartReliefFade*.65,_PartReliefFade,distance(_WorldSpaceCameraPos,IN.worldPos)));
   float graze=smoothstep(.035,.18,v.z);
   float effectiveDepth=extreme?_PartReliefExtremeDepth:_PartReliefDepth;
   float2 rayPixels=v.xy/max(v.z,extreme?.04:.18)*effectiveDepth;
   float span=length(rayPixels);
   // Entire sweep is capped. The centered ray can move an individual hit at most half the cap.
   if(extreme)rayPixels*=min(1,2*_PartReliefExtremeDepth/max(span,1e-4));
   else rayPixels*=min(1,_PartReliefSpan/max(span,1e-4))*fade*graze;
   // Fade toward the outside of the atlas instead of sampling across its wrap.
   float2 border=min(frac(uv),1-frac(uv))*sourceSize;
   if(!extreme)rayPixels*=smoothstep(0, max(2,length(rayPixels)*.5+1),min(border.x,border.y));
   float2 ray=rayPixels/sourceSize;
   float travel=length(ray*heightSize);
   float2 displaced=uv;
   if(effectiveDepth>0.001 && travel>.10){
    if(travel<.75){
     // Sub-texel displacement does not justify a ray-march.
     displaced=uv+ray*(.5-depthAt(uv,dx,dy));
    }else{
     // Aim for ~1 sample per height texel of traversal; use a bounded budget.
     int steps=(int)clamp(ceil(travel*1.5)+2,4,(extreme?48:min(_PartReliefSteps,48)));
     float lo=0,hi=0,loF=-depthAt(uv+ray*.5,dx,dy),hiF=loF;
     float stride=1.0/steps;
     [loop] for(int j=1;j<=48;j++){
      if(j>steps||hiF>=0)break;
      lo=hi;loF=hiF;hi=j*stride;
      hiF=hi-depthAt(uv+ray*(.5-hi),dx,dy);
     }
     if(hi>lo){
      // Local binary refinement preserves the first crossing; linear root estimate removes layer banding.
      [unroll] for(int j=0;j<2;j++){
       float mid=(lo+hi)*.5;
       float f=mid-depthAt(uv+ray*(.5-mid),dx,dy);
       if(f>=0){hi=mid;hiF=f;}else{lo=mid;loF=f;}
      }
      float root=lerp(lo,hi,saturate(-loF/max(hiF-loF,1e-5)));
      displaced=uv+ray*(.5-root);
     } else if(hiF>=0) displaced=uv+ray*.5;
    }
   }
   float2 rawOffset=(displaced-uv)/max(abs(_BumpMap_ST.xy),1e-5)*sign(_BumpMap_ST.xy);

   float2 paintRaw=IN.rawUV+rawOffset*(extreme?1:_PartReliefPaint);
   float2 baseUV=paintRaw*_MainTex_ST.xy+_MainTex_ST.zw;
   fixed4 c=tex2Dgrad(_MainTex,baseUV,ddx(IN.rawUV)*_MainTex_ST.xy,ddy(IN.rawUV)*_MainTex_ST.xy);
   half3 n=UnpackNormal(tex2Dgrad(_BumpMap,displaced,dx,dy)); n.xy*=_ReliefNormalScale; n=normalize(n);
   o.Albedo=c.rgb*_Color.rgb;
   o.Normal=n;
   half3 spec=c.aaa;
   if(_ReliefSpecMapped>.5)spec=tex2Dgrad(_SpecMap,paintRaw*_SpecMap_ST.xy+_SpecMap_ST.zw,ddx(IN.rawUV)*_SpecMap_ST.xy,ddy(IN.rawUV)*_SpecMap_ST.xy).rgb;
   o.Specular=_ReliefF0.rgb*lerp(half3(1,1,1),spec,_ReliefSpec);
   o.Emission=0;
   if(_ReliefEmissive>.5)o.Emission=tex2Dgrad(_Emissive,paintRaw*_Emissive_ST.xy+_Emissive_ST.zw,ddx(IN.rawUV)*_Emissive_ST.xy,ddy(IN.rawUV)*_Emissive_ST.xy).rgb*_EmissiveColor.rgb;
   o.Smoothness=_ReliefSmoothness;
   o.Alpha=1;
      if(_PartReliefDebug>.5){
    float value=1-depthAt(uv,dx,dy);
    if(_PartReliefDebug>1.5)value=saturate(length((displaced-uv)*sourceSize)/8);
    float3 debugColor=value.xxx;
    if(_PartReliefDebug>2.5){
     float2 grid=floor(displaced*40);
     float checker=fmod(abs(grid.x+grid.y),2);
     debugColor=lerp(float3(.03,.08,.15),float3(1,.65,.1),checker);
    }
    o.Albedo=0;o.Specular=0;o.Emission=debugColor;o.Smoothness=0;o.Normal=half3(0,0,1);
   }
  }
  ENDCG
 }
 FallBack Off
}







