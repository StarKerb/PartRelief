using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using KSP.UI.Screens;
[assembly: System.Reflection.AssemblyVersion("0.6.0.0")]

namespace PartRelief {
 [KSPAddon(KSPAddon.Startup.MainMenu, true)]
 public sealed class Controller : MonoBehaviour {
  const string Tag="[PartRelief] ";
  const int Budget=64*1024*1024;
  static readonly int HeightId=Shader.PropertyToID("_HeightMap");
  readonly Dictionary<Material,Material> replacements=new Dictionary<Material,Material>();
  readonly Dictionary<Material,Material> originals=new Dictionary<Material,Material>();
  readonly HashSet<Material> ownedMaterials=new HashSet<Material>();
  readonly Dictionary<Texture,RenderTexture> heights=new Dictionary<Texture,RenderTexture>();
  readonly Dictionary<Texture,int> heightCosts=new Dictionary<Texture,int>();
  readonly Dictionary<Texture,int> heightAges=new Dictionary<Texture,int>();
  readonly HashSet<Texture> usedNormals=new HashSet<Texture>();
  readonly List<Material> scanMaterials=new List<Material>(16);
  int cacheClock;
  readonly HashSet<Renderer> touched=new HashSet<Renderer>();
  readonly List<Part> queue=new List<Part>();
  readonly HashSet<string> noted=new HashSet<string>();
  readonly List<MeshRenderer> renderers=new List<MeshRenderer>(64);
  readonly List<Renderer> dead=new List<Renderer>();
  int qIndex, memory, supported, skipped;
  float nextScan, depth=20, steps=24, fade=30, contrast=1, maxSpan=24, radius=16, paint=.65f;
  int resolution=512; float pendingRadius=16;
  bool enabledEffect=true, inverted, open, allVessels, uiHidden;
  int debugMode, completedBakes;
  bool extreme, fixedDebugAngle; float debugDepth=384;
  Rect window=new Rect(80,100,410,660);
  Shader surface, diffuseSurface;
  ApplicationLauncherButton button;
  Texture2D icon;
  ComputeShader heightCompute;
  int kPacking,kDiv,kZero,kCoarse,kRelax,kHistClear,kHist,kRange,kEncode;
  string status="Starting";
  string folder,config;
  bool ready, dirty; int bakedFrame=-1; Vessel active; bool deferBake;
  float saveAt;
  GameScenes scene;
  bool validScene;
  void Awake(){
   DontDestroyOnLoad(gameObject);
   folder=Path.Combine(KSPUtil.ApplicationRootPath,"GameData/PartRelief");
   config=Path.Combine(folder,"PluginData/settings-v4.cfg");
   ReadSettings();pendingRadius=radius;ApplyGlobals();
   Debug.Log(Tag+"0.6.0 startup | runtime "+Application.unityVersion+" | "+SystemInfo.graphicsDeviceType+" | "+folder);
   LoadShaders();
   scene=HighLogic.LoadedScene;
   GameEvents.onHideUI.Add(HideUI); GameEvents.onShowUI.Add(ShowUI);
  }
  void LoadShaders(){
   if(ready)return;
   try{
    var path=Path.Combine(folder,"Shaders/partrelief06.unity3d");
    if(!File.Exists(path))throw new Exception("Shader bundle missing. Run the corrected build script.");
    var bundle=AssetBundle.LoadFromFile(path);
    if(!bundle){
     Debug.LogWarning(Tag+"File load rejected; attempting memory load of the same validated bundle.");
     bundle=AssetBundle.LoadFromMemory(File.ReadAllBytes(path));
    }
    if(!bundle)throw new Exception("Shader bundle rejected. Send Player.log and shader-build.log.");
    foreach(var s in bundle.LoadAllAssets<Shader>()){
     if(s.name=="PartRelief/Surface")surface=s; else if(s.name=="PartRelief/Diffuse")diffuseSurface=s;

    }
    heightCompute=bundle.LoadAsset<ComputeShader>("assets/heightbake.compute");
    if(!heightCompute)throw new Exception("Poisson solver missing from bundle.");
    kPacking=heightCompute.FindKernel("DetectPacking");kHistClear=heightCompute.FindKernel("ClearHistogram");kHist=heightCompute.FindKernel("BuildHistogram");kRange=heightCompute.FindKernel("FinalizeRange");
    kDiv=heightCompute.FindKernel("Divergence");kZero=heightCompute.FindKernel("InitZero");kCoarse=heightCompute.FindKernel("InitFromCoarse");kRelax=heightCompute.FindKernel("Relax");kEncode=heightCompute.FindKernel("EncodeHeight");
    bundle.Unload(false);
    ready=surface&&surface.isSupported&&diffuseSurface&&diffuseSurface.isSupported&&SystemInfo.supportsComputeShaders&&SupportsUav(RenderTextureFormat.RFloat);
    status=ready?"Ready | Deferred PBR + RT materials":"Unsupported graphics API or compute texture format";
    Debug.Log(Tag+status+" | "+SystemInfo.graphicsDeviceType+" | Unity "+Application.unityVersion);
   }catch(Exception ex){status=ex.Message;Debug.LogError(Tag+ex);}
  }
  void EnsureButton(){
   if(button!=null||!ApplicationLauncher.Ready||ApplicationLauncher.Instance==null)return;
   if(!icon){
    icon=new Texture2D(32,32,TextureFormat.RGBA32,false);
    var pixels=new Color32[1024];
    for(int y=0;y<32;y++)for(int x=0;x<32;x++){
     bool band=y>=6&&y<=25&&x>=4&&x<=27;
     bool ridge=band&&(Mathf.Abs(y-(10+(x%8)/2))<=1||Mathf.Abs(y-(18+(x%8)/2))<=1);
     pixels[y*32+x]=ridge?new Color32(180,226,255,255):band?new Color32(35,58,76,255):new Color32(0,0,0,0);
    }
    icon.SetPixels32(pixels);icon.Apply(false,true);
   }
   button=ApplicationLauncher.Instance.AddModApplication(()=>open=true,()=>open=false,null,null,null,null,ApplicationLauncher.AppScenes.FLIGHT|ApplicationLauncher.AppScenes.VAB|ApplicationLauncher.AppScenes.SPH,icon);
  }
  void RemoveButton(){if(button!=null){if(ApplicationLauncher.Instance!=null)ApplicationLauncher.Instance.RemoveModApplication(button);button=null;}}
  void HideUI(){uiHidden=true;} void ShowUI(){uiHidden=false;}
  void Update(){

   if(dirty&&Time.realtimeSinceStartup>=saveAt){SaveSettings();dirty=false;}
   if(scene!=HighLogic.LoadedScene){
    ClearScene();scene=HighLogic.LoadedScene;nextScan=0;open=false;uiHidden=false;
   }
   validScene=HighLogic.LoadedSceneIsFlight||HighLogic.LoadedSceneIsEditor;
   if(!validScene){RemoveButton();return;}
   EnsureButton();
   if(Input.GetKeyDown(KeyCode.P)&&(Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt)))open=!open;
   if(!ready||!enabledEffect)return;
   if(HighLogic.LoadedSceneIsFlight&&!allVessels&&active!=FlightGlobals.ActiveVessel){ClearScene();active=FlightGlobals.ActiveVessel;}
   if(qIndex>=queue.Count && Time.realtimeSinceStartup>=nextScan)Gather();
   // Limit new normal bakes to 1 per frame; renderer work is additionally capped
   // by number of parts. Existing material/cache hits need no GPU conversion.
   int processed=0; int before=heights.Count;
   while(qIndex<queue.Count&&processed<3){
    var part=queue[qIndex++];
    if(part)try{ProcessPart(part);}catch(Exception ex){ReportOnce("Part "+part.name+": "+ex.Message);}
    processed++;
    if(heights.Count>before)break;
   }
  }
  void Gather(){
   queue.Clear();qIndex=0;nextScan=Time.realtimeSinceStartup+1.25f;
   if(HighLogic.LoadedSceneIsEditor){
    if(EditorLogic.fetch!=null&&EditorLogic.fetch.ship!=null)queue.AddRange(EditorLogic.fetch.ship.parts);
   } else if(HighLogic.LoadedSceneIsFlight){
    if(allVessels){
     foreach(var vessel in FlightGlobals.VesselsLoaded)if(vessel!=null&&vessel.loaded)queue.AddRange(vessel.parts);
    }else if(FlightGlobals.ActiveVessel!=null)queue.AddRange(FlightGlobals.ActiveVessel.parts);
   }
   dead.Clear();foreach(var r in touched)if(!r)dead.Add(r);
   foreach(var r in dead)touched.Remove(r);
  }
  void ProcessPart(Part p){
   renderers.Clear();p.GetComponentsInChildren<MeshRenderer>(true,renderers);
   foreach(var renderer in renderers){
    if(!renderer)continue;
    var filter=renderer.GetComponent<MeshFilter>();
    if(!filter||!filter.sharedMesh||!filter.sharedMesh.HasVertexAttribute(VertexAttribute.Tangent))continue;
    scanMaterials.Clear();renderer.GetSharedMaterials(scanMaterials);
    if(scanMaterials.Count==0)continue;
    bool changed=false;
    for(int i=0;i<scanMaterials.Count;i++){
     var src=scanMaterials[i]; if(!src)continue;
     if(originals.ContainsKey(src)){touched.Add(renderer);continue;}
     if(src.shader==surface||src.shader==diffuseSurface){
      AdoptClone(src,renderer);continue;
     }
     Material target;
     if(!replacements.TryGetValue(src,out target)){
      deferBake=false;target=CreateReplacement(src);if(!deferBake)replacements[src]=target;
     }
     if(target){scanMaterials[i]=target;changed=true;}
    }
    if(changed){renderer.SetSharedMaterials(scanMaterials);touched.Add(renderer);}
   }
  }
  Material CreateReplacement(Material src){
   string shaderName=src.shader?src.shader.name:"";
   if(src.renderQueue>2500||src.renderQueue<2000||!src.HasProperty("_MainTex")||!src.HasProperty("_BumpMap"))return null;
   var normal=src.GetTexture("_BumpMap"); if(!normal||normal==Texture2D.normalTexture||normal.width<8||normal.height<8)return null;
   // Conservative opt-in: only simple opaque stock-style normal mapped shaders.
   string name=shaderName.ToLowerInvariant();
   bool known=(name.StartsWith("ksp/")||name.StartsWith("deferred/")||name.StartsWith("ksp deferred/")||name.StartsWith("kspdeferred/")||name.StartsWith("deferred ksp/")) &&
    (name.Contains("bumped diffuse")||name.Contains("bumped specular")||name.Contains("bumpspec")||name.Contains("bumpdiff")||name.EndsWith("/bumped"));
   if(!known||name.Contains("transparent")||name.Contains("cutout")||name.Contains("alpha")||name.Contains("rim")||name.Contains("recolor")){
    skipped++;ReportOnce("Skipped shader: "+shaderName);return null;
   }
   RenderTexture height;
   if(!heights.TryGetValue(normal,out height)||!height||!height.IsCreated()){
    if(bakedFrame==Time.frameCount){deferBake=true;return null;} bakedFrame=Time.frameCount;
    int w=Mathf.Max(8,Mathf.RoundToInt(normal.width*Mathf.Min(1f,(float)resolution/Mathf.Max(normal.width,normal.height))));
    int h=Mathf.Max(8,Mathf.RoundToInt(normal.height*Mathf.Min(1f,(float)resolution/Mathf.Max(normal.width,normal.height))));
    var fmt=SupportsUav(RenderTextureFormat.RHalf)?RenderTextureFormat.RHalf:RenderTextureFormat.RFloat;
    int cost=w*h*(fmt==RenderTextureFormat.RHalf?2:4)*4/3;
    if(heights.ContainsKey(normal))Evict(normal);
    if(!MakeRoom(cost)){ReportOnce("Height cache reached 64 MiB (active maps pinned). Rebuild or lower resolution.");return null;}
    height=new RenderTexture(w,h,0,fmt,RenderTextureReadWrite.Linear){name="PartRelief Poisson "+normal.name,useMipMap=true,autoGenerateMips=false,filterMode=FilterMode.Trilinear,wrapModeU=normal.wrapModeU,wrapModeV=normal.wrapModeV,anisoLevel=2,enableRandomWrite=true};
    if(!height.Create()){Destroy(height);deferBake=true;return null;}
    try{IntegrateHeight(normal,height);}
    catch{height.Release();Destroy(height);throw;}
    heights.Add(normal,height);heightCosts[normal]=cost;memory+=cost;
   }
   heightAges[normal]=++cacheClock;
   usedNormals.Add(normal);
   bool specular=name.Contains("spec");
   var dst=new Material(specular?surface:diffuseSurface){name=src.name+" [PartRelief]",renderQueue=src.renderQueue,enableInstancing=src.enableInstancing};
   dst.SetTexture("_MainTex",src.GetTexture("_MainTex"));dst.SetTextureScale("_MainTex",src.GetTextureScale("_MainTex"));dst.SetTextureOffset("_MainTex",src.GetTextureOffset("_MainTex"));
   dst.SetTexture("_BumpMap",normal);dst.SetTextureScale("_BumpMap",src.GetTextureScale("_BumpMap"));dst.SetTextureOffset("_BumpMap",src.GetTextureOffset("_BumpMap"));
   dst.SetTexture(HeightId,height);
   dst.SetVector("_ReliefSourceSize",new Vector4(normal.width,normal.height,0,0));
   dst.SetVector("_ReliefHeightSize",new Vector4(height.width,height.height,0,0));
   if(src.HasProperty("_Color"))dst.SetColor("_Color",src.GetColor("_Color"));
      // Stock specular tint is not physical Fresnel reflectance.
   Color legacy=src.HasProperty("_SpecTint")?src.GetColor("_SpecTint"):src.HasProperty("_SpecColor")?src.GetColor("_SpecColor"):Color.white;
   Color f0=specular?new Color(Mathf.Clamp01(legacy.r)*.08f,Mathf.Clamp01(legacy.g)*.08f,Mathf.Clamp01(legacy.b)*.08f,1):new Color(.04f,.04f,.04f,1);
   float shine=src.HasProperty("_Shininess")?Mathf.Clamp01(src.GetFloat("_Shininess")):.078f;
   float smooth=specular?1f-Mathf.Sqrt(Mathf.Sqrt(2f/(Mathf.Max(1f,shine*128f)+2f))):.12f;
   dst.SetColor("_SpecColor",f0);
   dst.SetVector("_ReliefF0",new Vector4(f0.r,f0.g,f0.b,1));
   dst.SetFloat("_ReliefSmoothness",smooth);
   if(specular)dst.SetFloat("_Shininess",shine);
   else dst.SetFloat("_Glossiness",smooth);
   dst.SetTexture("_SpecMap",null);
   dst.SetTexture("_Emissive",null);
   if(src.HasProperty("_Gloss"))dst.SetFloat("_Gloss",src.GetFloat("_Gloss"));
   if(src.HasProperty("_BumpScale"))dst.SetFloat("_ReliefNormalScale",src.GetFloat("_BumpScale"));
   if(specular&&src.HasProperty("_SpecMap")&&src.GetTexture("_SpecMap")){
    dst.SetTexture("_SpecMap",src.GetTexture("_SpecMap"));dst.SetTextureScale("_SpecMap",src.GetTextureScale("_SpecMap"));dst.SetTextureOffset("_SpecMap",src.GetTextureOffset("_SpecMap"));dst.SetFloat("_ReliefSpecMapped",1);
   }
   if(src.HasProperty("_Emissive")&&src.GetTexture("_Emissive")){
    dst.SetTexture("_Emissive",src.GetTexture("_Emissive"));dst.SetTextureScale("_Emissive",src.GetTextureScale("_Emissive"));dst.SetTextureOffset("_Emissive",src.GetTextureOffset("_Emissive"));dst.SetFloat("_ReliefEmissive",1);
    if(src.HasProperty("_EmissiveColor"))dst.SetColor("_EmissiveColor",src.GetColor("_EmissiveColor"));
   }
   dst.SetFloat("_ReliefSpec",specular?1:0);
   ReportOnce("Applied shader: "+shaderName);
   originals[dst]=src;ownedMaterials.Add(dst);
   supported++;return dst;
  }
  void AdoptClone(Material clone,Renderer renderer){
   // Other mods may create an instance of our shader material. Globals already
   // control it; associate it with the source for reliable disable/restore.
   Material source=null;
   foreach(var kv in originals){
    if(kv.Key&&kv.Value&&kv.Key.GetTexture(HeightId)==clone.GetTexture(HeightId)&&kv.Key.GetTexture("_MainTex")==clone.GetTexture("_MainTex")&&kv.Key.GetTexture("_BumpMap")==clone.GetTexture("_BumpMap")&&kv.Key.GetTexture("_SpecMap")==clone.GetTexture("_SpecMap")&&kv.Key.GetColor("_Color")==clone.GetColor("_Color")){
     source=kv.Value;break;
    }
   }
   if(source){originals[clone]=source;touched.Add(renderer);}
  }
  static bool SupportsUav(RenderTextureFormat f){return SystemInfo.SupportsRenderTextureFormat(f)&&SystemInfo.SupportsRandomWriteOnRenderTextureFormat(f);}
  RenderTexture Scratch(int w,int h){
   var d=new RenderTextureDescriptor(w,h,RenderTextureFormat.RFloat,0){enableRandomWrite=true,useMipMap=false,autoGenerateMips=false,msaaSamples=1};
   var r=RenderTexture.GetTemporary(d);r.wrapMode=TextureWrapMode.Clamp;r.filterMode=FilterMode.Bilinear;return r;
  }
  void Dispatch(int kernel,int w,int h){heightCompute.Dispatch(kernel,(w+7)/8,(h+7)/8,1);}
  void IntegrateHeight(Texture normal,RenderTexture output){
   var levels=new List<Vector2Int>();
   int w=output.width,h=output.height;
   levels.Add(new Vector2Int(w,h));
   while(Mathf.Max(w,h)>16){w=Mathf.Max(1,(w+1)/2);h=Mathf.Max(1,(h+1)/2);levels.Add(new Vector2Int(w,h));}
   RenderTexture coarse=null;
   var leased=new List<RenderTexture>();
   ComputeBuffer meta=null,hist=null;bool queuedReadback=false;
   var old=RenderTexture.active;
   try{
    meta=new ComputeBuffer(4,sizeof(float),ComputeBufferType.Structured);
    hist=new ComputeBuffer(64,sizeof(uint),ComputeBufferType.Structured);
    heightCompute.SetTexture(kPacking,"_NormalMap",normal);
    heightCompute.SetBuffer(kPacking,"_Meta",meta);heightCompute.Dispatch(kPacking,1,1,1);
    heightCompute.SetVector("_SourceSize",new Vector4(normal.width,normal.height,0,0));
    for(int l=levels.Count-1;l>=0;l--){
     w=levels[l].x;h=levels[l].y;
     var div=Scratch(w,h);leased.Add(div);
     var a=Scratch(w,h);leased.Add(a);
     var b=Scratch(w,h);leased.Add(b);
     heightCompute.SetInts("_Size",w,h);
     heightCompute.SetTexture(kDiv,"_NormalMap",normal);heightCompute.SetBuffer(kDiv,"_Meta",meta);
     heightCompute.SetTexture(kDiv,"_Output",div);
     Dispatch(kDiv,w,h);
     int init=coarse?kCoarse:kZero;
     if(coarse)heightCompute.SetTexture(init,"_Coarse",coarse);
     heightCompute.SetTexture(init,"_Output",a);Dispatch(init,w,h);
     float stride=Mathf.Max((float)normal.width/w,(float)normal.height/h);
     heightCompute.SetFloat("_Lambda",Mathf.Max(.0001f,(stride/radius)*(stride/radius)));
     heightCompute.SetTexture(kRelax,"_Divergence",div);
     int iters=l==levels.Count-1?16:(l==0?10:12);
     for(int j=0;j<iters;j++){
      heightCompute.SetTexture(kRelax,"_Input",a);heightCompute.SetTexture(kRelax,"_Output",b);
      Dispatch(kRelax,w,h);var tmp=a;a=b;b=tmp;
     }
     coarse=a;
    }
    heightCompute.SetInts("_Size",output.width,output.height);
    heightCompute.SetBuffer(kHistClear,"_Histogram",hist);heightCompute.Dispatch(kHistClear,1,1,1);
    heightCompute.SetTexture(kHist,"_Input",coarse);heightCompute.SetBuffer(kHist,"_Histogram",hist);
    heightCompute.Dispatch(kHist,(output.width+15)/16,(output.height+15)/16,1);
    heightCompute.SetBuffer(kRange,"_Histogram",hist);heightCompute.SetBuffer(kRange,"_Meta",meta);heightCompute.Dispatch(kRange,1,1,1);
    heightCompute.SetTexture(kEncode,"_Input",coarse);heightCompute.SetTexture(kEncode,"_Output",output);heightCompute.SetBuffer(kEncode,"_Meta",meta);
    Dispatch(kEncode,output.width,output.height);output.GenerateMips();
    if(SystemInfo.supportsAsyncGPUReadback){
     var metadata=meta;var histogram=hist;string texName=normal.name;
     AsyncGPUReadback.Request(metadata,req=>{
      try{
       if(!req.hasError){var x=req.GetData<float>();if(x.Length>=4){completedBakes++;
        Debug.Log(Tag+"Height "+texName+" | packing "+(x[0]>.5f?"AG":"RG")+" | range "+x[1].ToString("F2")+" | active "+(x[2]*100).ToString("F1")+"%");
       }}
       else Debug.LogWarning(Tag+"Height diagnostics unavailable for "+texName);
      }finally{metadata.Release();histogram.Release();}
     });queuedReadback=true;
    }
   }finally{
    RenderTexture.active=old;foreach(var t in leased)RenderTexture.ReleaseTemporary(t);
    if(!queuedReadback){if(meta!=null)meta.Release();if(hist!=null)hist.Release();}
   }
  }
  bool MakeRoom(int cost){
   while(memory+cost>Budget){
    Texture candidate=null;int age=int.MaxValue;
    foreach(var kv in heightAges)if(!usedNormals.Contains(kv.Key)&&kv.Value<age){age=kv.Value;candidate=kv.Key;}
    if(ReferenceEquals(candidate,null))return false;
    Evict(candidate);
   }
   return true;
  }
  void Evict(Texture normal){
   RenderTexture h;if(heights.TryGetValue(normal,out h)&&h){h.Release();Destroy(h);}
   int c;if(heightCosts.TryGetValue(normal,out c))memory-=c;
   heights.Remove(normal);heightCosts.Remove(normal);heightAges.Remove(normal);usedNormals.Remove(normal);
  }
  void ClearHeights(){
   foreach(var kv in heights)if(kv.Value){kv.Value.Release();Destroy(kv.Value);}
   heights.Clear();heightCosts.Clear();heightAges.Clear();usedNormals.Clear();memory=0;
  }
  void ReportOnce(string msg){if(noted.Add(msg))Debug.Log(Tag+msg);}
  void ApplyGlobals(){
   Shader.SetGlobalFloat("_PartReliefDepth",enabledEffect?depth:0);
   Shader.SetGlobalFloat("_PartReliefSpan",maxSpan);Shader.SetGlobalFloat("_PartReliefPaint",paint);
   Shader.SetGlobalFloat("_PartReliefSteps",steps);Shader.SetGlobalFloat("_PartReliefFade",fade);
   Shader.SetGlobalFloat("_PartReliefInvert",inverted?1:0);Shader.SetGlobalFloat("_PartReliefContrast",contrast);
   Shader.SetGlobalFloat("_PartReliefDebug",enabledEffect?debugMode:0);
   Shader.SetGlobalFloat("_PartReliefExtreme",enabledEffect&&extreme?1:0);
   Shader.SetGlobalFloat("_PartReliefExtremeDepth",debugDepth);
   Shader.SetGlobalFloat("_PartReliefFixedAngle",enabledEffect&&extreme&&fixedDebugAngle?1:0);
  }
  void ApplyAll(){ApplyGlobals();}
  void Restore(){
   foreach(var r in touched){
    if(!r)continue;
    var mats=r.sharedMaterials;bool changed=false;
    for(int i=0;i<mats.Length;i++){Material src;if(mats[i]&&originals.TryGetValue(mats[i],out src)&&src){mats[i]=src;changed=true;}}
    if(changed)r.sharedMaterials=mats;
   }
   touched.Clear();
  }
  void ClearScene(bool invalidateHeight=false){
   Restore();queue.Clear();qIndex=0;
   foreach(var m in ownedMaterials)if(m)Destroy(m);ownedMaterials.Clear();
   originals.Clear();replacements.Clear();usedNormals.Clear();noted.Clear();
   if(invalidateHeight)ClearHeights();
   supported=0;skipped=0;nextScan=0;
  }
  void OnDestroy(){
   GameEvents.onHideUI.Remove(HideUI);GameEvents.onShowUI.Remove(ShowUI);
   RemoveButton();if(icon)Destroy(icon);ClearScene(true);if(dirty)SaveSettings();
  }
  void OnGUI(){
   if(!validScene||!open||uiHidden)return;
   window=GUILayout.Window(0x504F4D,window,Draw,"PartRelief");
  }
  void Draw(int id){
   GUILayout.Label("v0.6.0 | Unity "+Application.unityVersion+" | Alt+P");
   GUILayout.Label(status);
   if(!ready){
    GUILayout.Label("No compatible shader bundle. Original materials untouched.");
    if(GUILayout.Button("Retry shader bundle"))LoadShaders();
    if(GUILayout.Button("Close"))open=false;
    GUI.DragWindow(new Rect(0,0,10000,22));return;
   }
   GUILayout.Label("Materials: "+supported+"   Height maps: "+heights.Count+"   Skipped: "+skipped);
   GUILayout.Label("Height cache: "+(memory/1048576f).ToString("F1")+" / 64 MiB | diagnostics: "+completedBakes);
   bool old=enabledEffect;enabledEffect=GUILayout.Toggle(enabledEffect,"Enable parallax");
   if(old!=enabledEffect){ApplyGlobals();if(!enabledEffect)Restore();else{queue.Clear();qIndex=0;nextScan=0;}Changed();}
   float a=Slider("Relief depth (source texels)",depth,0,48,"F1");
   float e=Slider("Maximum ray span (texels)",maxSpan,4,48,"F1");
   float f=Slider("Paint texture shift",paint,0,1,"F2");
   float b=Mathf.Round(Slider("Maximum ray steps",steps,4,48,"F0"));
   float c=Slider("Distance cutoff (m)",fade,5,100,"F0");
   float d=Slider("Height contrast",contrast,.2f,3,"F2");
   pendingRadius=Mathf.Round(Slider("Reconstruction radius (rebuild)",pendingRadius,4,40,"F0"));
   if(pendingRadius!=radius)GUILayout.Label("Radius change pending: click Apply radius / rebuild");
   bool inv=GUILayout.Toggle(inverted,"Invert reconstructed height");
   GUILayout.BeginHorizontal();
   if(GUILayout.Button(debugMode==0?"Normal view *":"Normal view")){debugMode=0;ApplyGlobals();}
   if(GUILayout.Button(debugMode==1?"Height view *":"Height view")){debugMode=1;ApplyGlobals();}
   if(GUILayout.Button(debugMode==2?"Offset view *":"Offset view")){debugMode=2;ApplyGlobals();}
   GUILayout.EndHorizontal();
      bool ex=GUILayout.Toggle(extreme,"EXTREME debugging (bypass all visual fades)");
   if(ex!=extreme){extreme=ex;ApplyGlobals();}
   if(extreme){
    float dd=Slider("Extreme depth (source texels)",debugDepth,32,1024,"F0");
    bool fa=GUILayout.Toggle(fixedDebugAngle,"Force oblique view ray (diagnostic only)");
    if(dd!=debugDepth||fa!=fixedDebugAngle){debugDepth=dd;fixedDebugAngle=fa;ApplyGlobals();}
   }
   GUILayout.BeginHorizontal();
   if(GUILayout.Button(debugMode==3?"UV grid *":"UV grid")){debugMode=3;ApplyGlobals();}
   if(GUILayout.Button(debugMode==4?"Synthetic height *":"Synthetic height")){debugMode=4;ApplyGlobals();}
   GUILayout.EndHorizontal();
   bool all=GUILayout.Toggle(allVessels,"Process other loaded vessels (flight)");
   if(a!=depth||b!=steps||c!=fade||d!=contrast||e!=maxSpan||f!=paint||inv!=inverted||all!=allVessels){
    bool reset=all!=allVessels;depth=a;steps=b;fade=c;contrast=d;maxSpan=e;paint=f;inverted=inv;allVessels=all;
    if(reset)ClearScene();ApplyAll();Changed();
   }
   GUILayout.BeginHorizontal();if(GUILayout.Button("Fast"))Preset(12,12,18,256,16);if(GUILayout.Button("Balanced"))Preset(20,24,30,512,24);if(GUILayout.Button("Cinematic"))Preset(32,40,50,1024,36);GUILayout.EndHorizontal();
   GUILayout.Label("Height-map cap: "+resolution+" px (rebuild on change)");
   GUILayout.BeginHorizontal();foreach(int n in new[]{256,512,1024})if(GUILayout.Button(n.ToString())&&n!=resolution){resolution=n;ClearScene(true);Changed();}GUILayout.EndHorizontal();
   GUILayout.BeginHorizontal();if(GUILayout.Button("Apply radius / rebuild")){radius=pendingRadius;ClearScene(true);Changed();}if(GUILayout.Button("Close"))open=false;GUILayout.EndHorizontal();
   GUI.DragWindow(new Rect(0,0,10000,22));
  }
  float Slider(string label,float value,float min,float max,string format){
   GUILayout.Label(label+": "+value.ToString(format));return GUILayout.HorizontalSlider(value,min,max);
  }
  void Preset(float dep,float st,float fa,int res,float span){depth=dep;steps=st;fade=fa;maxSpan=span;contrast=1;paint=.65f;if(res!=resolution){resolution=res;ClearScene(true);}ApplyAll();Changed();}
  void Changed(){dirty=true;saveAt=Time.realtimeSinceStartup+.75f;}
  void ReadSettings(){
   try{
    if(!File.Exists(config))return;
    var n=ConfigNode.Load(config);if(n==null)return;
    float x;int i;bool b;
    if(float.TryParse(n.GetValue("depth"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out x))depth=Mathf.Clamp(x,0,48);
    if(float.TryParse(n.GetValue("steps"),out x))steps=Mathf.Clamp(x,4,48);
    if(float.TryParse(n.GetValue("fade"),out x))fade=Mathf.Clamp(x,5,100);
    if(float.TryParse(n.GetValue("contrast"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out x))contrast=Mathf.Clamp(x,.2f,3);
    if(float.TryParse(n.GetValue("maxSpan"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out x))maxSpan=Mathf.Clamp(x,4,48);
    if(float.TryParse(n.GetValue("radius"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out x))radius=Mathf.Clamp(x,4,40);
    if(float.TryParse(n.GetValue("paint"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out x))paint=Mathf.Clamp(x,0,1);
    if(int.TryParse(n.GetValue("resolution"),out i)&&(i==256||i==512||i==1024))resolution=i;
    if(bool.TryParse(n.GetValue("enabled"),out b))enabledEffect=b;
    if(bool.TryParse(n.GetValue("inverted"),out b))inverted=b;
    if(bool.TryParse(n.GetValue("allVessels"),out b))allVessels=b;
   }catch(Exception ex){Debug.LogWarning(Tag+"Settings read: "+ex.Message);}
  }
  void SaveSettings(){
   try{
    Directory.CreateDirectory(Path.GetDirectoryName(config));var n=new ConfigNode();
    var ci=System.Globalization.CultureInfo.InvariantCulture;
    n.AddValue("depth",depth.ToString(ci));n.AddValue("steps",steps.ToString(ci));n.AddValue("fade",fade.ToString(ci));n.AddValue("contrast",contrast.ToString(ci));n.AddValue("resolution",resolution);n.AddValue("maxSpan",maxSpan.ToString(ci));n.AddValue("radius",radius.ToString(ci));n.AddValue("paint",paint.ToString(ci));n.AddValue("enabled",enabledEffect);n.AddValue("inverted",inverted);n.AddValue("allVessels",allVessels);n.Save(config);
   }catch(Exception ex){Debug.LogWarning(Tag+"Settings save: "+ex.Message);}
  }
 }
}












