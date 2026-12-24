using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using System;
using System.IO;
public static class BuildRelief {
 static readonly string[] kernels={"DetectPacking","Divergence","InitZero","InitFromCoarse","Relax","ClearHistogram","BuildHistogram","FinalizeRange","EncodeHeight"};
 static void CheckCompute(ComputeShader c){
  if(!c)throw new Exception("Poisson compute asset missing");
  foreach(var k in kernels)if(!c.HasKernel(k))throw new Exception("Missing Poisson kernel "+k);
 }
 public static void Run(){
  if(Application.unityVersion!="6000.7.1f1")throw new Exception("Expected 6000.7.1f1; found "+Application.unityVersion);
  if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11)throw new Exception("Run editor with -force-d3d11.");
  PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,new[]{GraphicsDeviceType.Direct3D11});
  var root=Directory.GetParent(Application.dataPath).Parent.FullName;
  string[] paths={"Assets/PartRelief.shader","Assets/HeightBake.compute","Assets/PartReliefDiffuse.shader"};
  var shader=AssetDatabase.LoadAssetAtPath<Shader>(paths[0]);
  var diffuse=AssetDatabase.LoadAssetAtPath<Shader>(paths[2]);
  if(!diffuse||ShaderUtil.ShaderHasError(diffuse))throw new Exception("Diffuse shader import failed");
  if(!shader||ShaderUtil.ShaderHasError(shader))throw new Exception("Surface shader import failed");
  CheckCompute(AssetDatabase.LoadAssetAtPath<ComputeShader>(paths[1]));
  string output=Path.Combine(root,"GameData/PartRelief/Shaders");
  Directory.CreateDirectory(output);
  var data=new AssetBundleBuild{assetBundleName="partrelief06.unity3d",assetNames=paths};
  var result=BuildPipeline.BuildAssetBundles(output,new[]{data},BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneWindows64);
  if(!result)throw new Exception("AssetBundle build failed");
  foreach(var msg in ShaderUtil.GetShaderMessages(shader))Debug.Log(msg.severity+": "+msg.message);
  if(ShaderUtil.ShaderHasError(shader)||ShaderUtil.ShaderHasError(diffuse))throw new Exception("Surface shader compilation failed");
  var bundle=AssetBundle.LoadFromFile(Path.Combine(output,data.assetBundleName));
  if(!bundle)throw new Exception("Bundle reopen failed. Check AssetBundle package module.");
  try{
   var s=bundle.LoadAsset<Shader>("assets/partrelief.shader");
   CheckCompute(bundle.LoadAsset<ComputeShader>("assets/heightbake.compute"));
   if(!s||!s.isSupported||s.name!="PartRelief/Surface")throw new Exception("Surface shader missing or unsupported");
   var d=bundle.LoadAsset<Shader>("assets/partreliefdiffuse.shader");
   if(!d||!d.isSupported||d.name!="PartRelief/Diffuse")throw new Exception("Diffuse shader missing or unsupported");
   var dm=new Material(d);
   try{if(dm.FindPass("DEFERRED")<0||!dm.HasProperty("_ReliefSourceSize")||!dm.HasProperty("_ReliefHeightSize")||!dm.HasProperty("_Glossiness")||dm.HasProperty("_Shininess"))throw new Exception("Missing diffuse deferred/RT pass or properties");}finally{UnityEngine.Object.DestroyImmediate(dm);}
   var material=new Material(s);
   try{if(material.FindPass("DEFERRED")<0||!material.HasProperty("_ReliefF0")||material.HasProperty("_Glossiness")||!material.HasProperty("_HeightMap")||!material.HasProperty("_ReliefNormalScale")||!material.HasProperty("_ReliefSourceSize")||!material.HasProperty("_ReliefHeightSize"))throw new Exception("Wrong surface variant");}
   finally{UnityEngine.Object.DestroyImmediate(material);}
   Debug.Log("RELIEF_BUILD_OK "+Application.unityVersion+" "+SystemInfo.graphicsDeviceType);
  }finally{bundle.Unload(true);}
 }
}




