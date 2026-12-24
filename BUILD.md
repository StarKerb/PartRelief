# BUILD.md — exact build, packaging and installation

## Prerequisites
- Windows 64-bit, KSP1 Retooled (observed Unity runtime 6000.7.0f1, D3D11). Current readable game install: C:\Games\KSP\KSP Stock. Older user path: E:\Games\KSP\KSP Stock; use actual path.
- Unity Hub editor **6000.7.1f1**, default executable C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe, Windows standalone build support, signed-in/activated Unity license, D3D11 graphics device. Do not substitute 6000.7.0f1 merely because it is the game runtime. Batchmode must use -force-d3d11, not -nographics.
- UnityProject/Packages/manifest.json intentionally includes com.unity.modules.assetbundle 1.0.0. This module is required; do not remove it. Unity imports source assets; no generated Library/Temp caches needed. ProjectVersion.txt is retained.
- Microsoft .NET SDK (dotnet --list-sdks; original compiler Roslyn 4.13.0); Node.js for numeric reference tests. Optional Windows SDK FXC for isolated HLSL or compute compilation.
- KSP managed assemblies used from <KspRoot>\KSP_x64_Data\Managed, not copied or distributed: mscorlib, System, System.Core, netstandard, Assembly-CSharp, UnityEngine, UnityEngine.CoreModule, UnityEngine.IMGUIModule, UnityEngine.InputLegacyModule, UnityEngine.AssetBundleModule, UnityEngine.UI, UnityEngine.UIModule, UnityEngine.AnimationModule, UnityEngine.ManagedKernelModule. Build uses latest installed SDK Roslyn csc.dll with /noconfig /nostdlib+ /target:library /optimize+ /langversion:latest.
- Deferred and KSPRaytracing optional for compatibility tests, not required to compile; install separately. No manual normal or height assets, third-party NuGet dependency or .csproj required (compiler directly references installed assemblies).

## Install ready baseline (no build required)
Close KSP. Extract Releases\PartRelief-0.6.0-Retooled.zip into the actual KSP root so GameData\PartRelief\Plugins\PartRelief.dll and GameData\PartRelief\Shaders\partrelief06.unity3d merge into GameData. Retain PluginData/settings-v4.cfg; ensure enable parallax checked. Never install Archive/Diagnostics/observed-settings-v4.cfg. Start game, Alt+P, confirm v0.6.0 and Ready | Deferred PBR + RT materials.

## Compile + validate + release
Open PowerShell at the project root.
```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-Release.ps1 -KspRoot "C:\Games\KSP\KSP Stock"
```
Use -Unity "actual path\Unity.exe" if different. Omit -KspRoot to let original script inspect first 50 lines of Player.log or prompt. Use -Install only when explicitly installing and KSP is closed. Build-Release.cmd accepts the same arguments. The existing Build-and-Install.cmd is preserved unchanged and uses the original Build.ps1 directly.

The release wrapper runs Tests/solver-test.js, verifies synchronized version and bundle names, invokes original Build.ps1 to compile plugin then launch Unity editor, reopens and validates bundle, verifies the DLL version, and writes only the two runtime files into Releases\PartRelief-<version>-Retooled.zip. The original Build.ps1 also produces a root PartRelief-<version>-alpha.zip; only the wrapper Releases folder is the canonical distribution. If build fails, the previous release remains intact. Same-version rebuild archives the previous ZIP with timestamp/GUID. Do not ship generated root Unity manifests, prior shader bundles, settings or source in install-only release. The source migration archive is separate.

### Build version procedure
Update AssemblyVersion and UI/startup text in Source/PartRelief.cs, runtime Shaders/partreliefXX.unity3d filename, BuildRelief.cs assetBundleName, and all Build.ps1 versioned bundle/ZIP/install strings together. Keep the bundle unique for each incompatible runtime shader change. Maintain explicit shader asset names and pass/kernel validation. Do not change supported editor/runtime without real testing.

### Verification
```powershell
node .\Tests\solver-test.js
Get-FileHash .\Releases\PartRelief-0.6.0-Retooled.zip -Algorithm SHA256
```
Open ZIP, confirm exactly GameData/PartRelief/Plugins/PartRelief.dll and expected shader bundle. Build.ps1 checks output freshness, Unity exit code, and shader-build.log marker RELIEF_BUILD_OK 6000.7.1f1 Direct3D11. If failure, read actual shader-build.log, do not simply weaken validation. Unity reopen verifies both shader names, DEFERRED pass, expected material properties and all nine kernels. Isolated FXC body is not full ShaderLab compilation. In-game test editor, flight, stock parts, ReStock, Deferred and KSPRaytracing, normal/height/offset/UV grid/synthetic and extreme on/off. Profile fps/frame time and VRAM. Runtime diagnostics: <KspRoot>\KSP.log and %USERPROFILE%\AppData\LocalLow\Squad\Kerbal Space Program\Player.log. Check enabled=True and actual material/map counts.

## Migration verification
Source-builder files byte-for-byte matched archived 0.6.0. Installed DLL differs only at one PE timestamp byte and 16 GUID bytes with same length; actual installed 0.6 bundle manifest lists two shaders and height compute, no dependencies. Startup/Ready logged. Recovered pair in Releases, no fresh Unity rebuild during migration. Current user-side effect quality not confirmed. External dependencies listed above must remain available. Missing original generated Unity test/build log for the installed bundle; no need to distribute generated caches. Source and project files needed for rebuild are present.

The previously delivered archive in Archive/Source-builds is a historical builder, not a GameData-ready ZIP. The recovered runtime install-ready ZIP has both binary assets. 
