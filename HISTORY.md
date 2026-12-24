# HISTORY.md — append-only development history

## 2026-12-23 — v0.1.x / initial direction and loading failures
- User requested an adjustable, as-fast-as-possible part normal-map-to-POM mod for KSP Retooled, without hand-authored height maps.
- v0.1.0 did not load; user screenshot showed no apparent effect. Installer initially required Unity 6000.7.0f1 even though the user's 6000.7.1f1 editor worked for ExhaustFX. User specifically insisted on using the working 1f1 editor.
- v0.1.1 build/shader validation failed; missing Unity AssetBundle module was the key project setup issue. v0.1.2 included com.unity.modules.assetbundle:1.0.0 and pinned editor 6000.7.1f1, D3D11. User subsequently showed a loaded v0.1.2 UI.
- v0.1.2 used multiscale normal-derived edge differences, raw UV depth and ray caps. User showed distorted, stretched rivets and panel lines and jagged/angular edges; requested actual research on quality/performance. User clarified chrome shading was a KSPRaytracing side effect and should not be fixed in PartRelief at that point.
- Archived original builder ZIPs for all available variants, including 0.1.0, 0.1.1 and both 0.1.2 delivery variants.

## 2026-12-23 — v0.3.0 screened Poisson and bounded POM
- Replaced edge detector with screened Poisson slope integration using GPU coarse-to-fine weighted Jacobi, native texel units, RHalf/RFloat mip output. Adaptive bounded POM, first-crossing estimate and two binary refinements, explicit derivatives, atlas/distance/footprint/grazing fades, adjustable paint shift, 64 MiB LRU, one bake per frame.
- Research references: Tatarchuk Practical Parallax Occlusion Mapping for Detailed Surface Rendering (SIGGRAPH 2006); SideFX normal-to-height; Liam Tyler normal-to-height GPU multiscale; GPU Gems 3 relaxed cone stepping considered but not used because short bounded rays did not justify extra acceleration maps. See source-builder README for URLs and numerical evidence.
- New settings-v3.cfg because raw UV settings and texel units incompatible. Lighting kept unchanged. C# and compute and isolated POM tests compiled, synthetic reference tests passed. User screenshot showed mod loaded (79 materials / 28 maps, 32 skipped) but parallax very weak/invisible despite sliders at maximum. The source did not establish in-game quality.

## 2026-12-23 — v0.4.0 restore stronger relief
- Offline Squad and ReStock cupola DDS analysis showed AG packing and earlier normalized height values too concentrated near .5; previous short capped sweep suppressed visible motion. Corrected AG/RG detection and adaptive active-height normalization with histogram; retained nine GPU kernels and 64 MiB cache. Added global controls and clone adoption after log showed PartRelief shader clones skipped, added Offset view and one small async diagnostic readback.
- Increased depth and span, improved grazing fade. Balanced: depth20/span24/max24/512px/30m; Cinematic depth32/span36/max40/1024px/50m. Old settings-v3 not loaded, settings-v4.cfg. Offline estimates at capped oblique ray: stock P95 offset 1.41 -> 6.22 texels; ReStock 2.01 -> 7.51. These are CPU/reference estimates, not live GPU or FPS. C#, nine compute kernels, isolated POM body and numerical solver passed; Unity license blocked batch bundle generation in agent environment.
- Preserve source and history from archived 0.3/0.4 builder README files. Do not regress to raw UV units or the original edge-detection heuristic.

## 2026-12-23 — v0.5.0 Deferred and raytracing
- User explicitly requested shading compatibility with KSP Deferred and KSPRaytracing. Inspected local KSPRaytracing NativeScene.cs material extractor: legacy _SpecColor/_Shininess with _MainTex alpha or _SpecMap; standard _Glossiness branch. Legacy-to-GGX smoothness = 1 - sqrt(sqrt(2/(max(1,shininess*128)+2))). Stock specular tints were previously taken directly as PBR Fresnel causing overly reflective results.
- Added separate diffuse and specular StandardSpecular variants, conservative F0, matching RT-visible values/masks, emission, deferred pass validation. No changes to KSPRaytracing itself or global reflections. Source not exact Blackrack conversion; secondary rays do not intersect virtual POM geometry.
- Kept settings-v4 and POM controls. C# compile, isolated shader body and numerical solver passed locally. In-game compatibility remained untested.

## 2026-12-23 — v0.6.0 extreme debugging (current)
- User: "the parallax is literally invisible", asks extreme adjustment for debugging and speed. Added temporary Extreme debug toggle, 32–1024 native source texels, default 384, sweep max 2x depth, no fade, mip0, full paint shift, minimum 4x contrast. 48 ray march steps max plus refinement retained.
- Added UV grid and synthetic analytic height, forced oblique diagnostic view option, Offset view white at 8 texels, explicit normal/height dimensions set on replacement materials. No changes to 0.5 deferred material mapping. Intentional aliasing and distortion at extreme values. Standard defaults retained.
- C# compiled with Roslyn 4.13.0 against game references, isolated ps_5_0 body compiled by Windows FXC, 1,006 numeric ray cases, flat/polarity/locality and normalization checks passed. User-side builder released as PartRelief-0.6.0-Retooled-build.zip (source builder, not directly installable). Actual rendering and FPS still unverified.

## 2026-12-24 — migration / recovered install-ready baseline
- User requested full source handoff, AGENTS/PROJECT/HISTORY/BUILD and automatic versioned archives; no feature rewrite. All latest source and original Unity/build/test files retained. Verified SHA256 match for every file in the 0.6.0 source-builder ZIP against original workspace. Original source-builder ZIPs stored in Archive/Source-builds.
- Discovered installed 0.6.0 bundle in C:\Games\KSP\KSP Stock\GameData\PartRelief\Shaders\partrelief06.unity3d, 42,096 bytes, UnityVersion 6000.7.1f1, three expected assets, no dependencies (manifest). Player.log reports 0.6.0 startup and Ready | Deferred PBR + RT materials on runtime Unity 6000.7.0f1 D3D11. Installed DLL and earlier compiled DLL both 29,696 bytes; only byte ranges 136 and 25988–26003 differ, consistent with build timestamp and generated module GUID rather than changed IL. Binary equivalence aside from those bytes was measured. Bundle cannot be proven byte-equivalent to an independent fresh Unity build because the earlier source-only archive lacked it. Pair recovered from same installed mod; not rebuilt here.
- IMPORTANT: installed settings-v4.cfg had enabled=False, depth=40.12698, span=24, steps=24. Snapshot saved in Archive/Diagnostics, NOT released with the mod. Re-enable before testing. Latest Player.log had startup/Ready but no later PartRelief material/height messages in inspected excerpt. This is a diagnostic lead, not proof of the cause of all prior invisibility.
- Generated Releases/PartRelief-0.6.0-Retooled.zip with only installed matching version DLL and bundle. Checked entries and size; reference tests passed again; added reusable Build-Release.ps1 and Build-Release.cmd; parser passed; fresh Unity compile and live rendering not executed during migration. No changes to runtime source or existing functionality. External KSP, Unity and SDK binaries not bundled.
- Requested target C:\Users\Stephen\Documents\KSP Modding\PartRelief is outside agent writable roots. Migration staged under the current Codex workspace for user extraction to that exact path; no game folder or existing user project changed.
- Next task: check enable switch, start Flight/VAB, run Normal/Height/Offset then Extreme with synthetic vs actual height, force-angle if needed; send screenshots and relevant Player.log. If synthetic grid moves but actual does not, investigate height signal/bake; if neither moves, inspect material adoption, globals, tangent view ray and displacement. Verify Deferred and RT side-by-side and profile real performance. Keep existing shading and inspect actual error logs rather than guessing.

Append future tasks below, never overwrite this history.

Migration release SHA256: 9E06C0BDD6006746424C8284AB13B4F49FAFFBCA1E27141083A84F897DDFF775
Relative release path: Releases\PartRelief-0.6.0-Retooled.zip
Intended destination: C:\Users\Stephen\Documents\KSP Modding\PartRelief\Releases\PartRelief-0.6.0-Retooled.zip

