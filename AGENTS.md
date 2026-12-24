# AGENTS.md — mandatory development workflow

This is Stephen / StarKerb's PartRelief KSP1 Retooled project. Treat the existing implementation as the baseline, not a prototype to replace. The user's machine is an ASUS G14 2024, RTX 4060 Laptop, Ryzen 9 8945HS, 16 GB RAM.

## Before every task
1. Read this file, PROJECT.md, HISTORY.md, BUILD.md, and the current source before changing anything. Cross-check the current version and any active known issues.
2. Preserve existing features, behavior, settings compatibility, and the tested Unity/KSP toolchain. Do not rewrite, simplify, discard systems or undo Deferred/RT compatibility without explicit authorization.
3. Diagnose from actual logs and source. Distinguish evidence, hypothesis and untested claims. Do not blame KSPRaytracing's chrome effect unless the user specifically requests changes to that mod.
4. Do not use Python unless explicitly requested. Prefer PowerShell, C#, JavaScript, HLSL/ShaderLab. Do not bundle proprietary KSP/Unity binaries, user assets or unrelated mods.

## Mandatory after every implementation or bug fix
1. Increment the release version and keep AssemblyVersion, startup/UI version, runtime shader bundle filename, Build.ps1 and BuildRelief.cs synchronized. Keep settings schema version unless units/schema need migration.
2. Compile and validate all changes. Run the numerical reference tests, compile C# against the real Retooled assemblies and generate/verify the full Unity shader bundle. Check relevant real game behavior when possible; never call an isolated HLSL compile an in-game test.
3. Run Build-Release.ps1 to produce a new install-ready versioned ZIP in Releases (DLL AND matching Unity bundle). Do not publish a DLL-only/source-only archive as installable. Never replace the last known install-ready release with a failed build.
4. Update HISTORY.md after **every development task**, appending a dated entry. Preserve previous entries. Include user request, changes, decisions, test commands/results, suspected bugs, known limitations, version and exact archive path (or blocker). Update PROJECT.md and BUILD.md whenever actual architecture, requirements or procedure change.
5. Provide the exact local archive file path in the final reply and report unresolved bugs and untested functionality. If a full build cannot run, explicitly report why, retain the previous release, and do not claim a new installable package.
6. Never modify the game install, other mods, or user configuration without authorization; use -Install only when requested, with the game closed.

## Validation priorities
- Confirm correct version, Ready status, and shader bundle on both VAB/SPH and flight; verify Enable parallax is checked.
- Compare identical camera pose with effect on/off, then Height view, Offset view, UV grid, Synthetic height and Extreme mode.
- Check real normal-map packing, reconstructed height signal, actual source texture dimensions, tangent-space view direction, shader globals and UV shift before increasing ray counts.
- Test stock cupola, ReStock and large ships. Avoid texture atlas seam bleeding; check deferred material fidelity with and without KSPRaytracing.
- Measure GPU/frame time and memory on the actual target machine. No invented FPS figures; profile before changing budgets.
