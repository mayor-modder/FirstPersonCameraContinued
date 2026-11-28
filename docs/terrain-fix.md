# Local terrain clipping fix

Version 1.7.8-local-fixes includes the terrain correction for game builds 1.6.3f1 and 1.6.4f1. **General > Camera > Fix terrain clipping** is on by default and takes effect immediately on a supported build.

Press **Escape** while following a citizen or vehicle to center the city view on their position at that moment. In free camera, Escape centers the view on your final FPCC position. Both restore the city camera's entry angle and zoom. Native follow resumes if its original target is still valid and matches the rider or their current vehicle. An unrelated target is cleared. If FPCC cannot resolve an exit position, it restores the entry view and resumes the original native follow if that target still exists.

When entering from photo mode, Escape keeps the saved photo angle and altitude and frames the exit point when it lies within camera range at that angle. A level view, a point behind the camera, or a point outside its clipping range restores the saved photo pose. The animation ends at the position handed back to the photo camera. These cases have been checked in the camera harness; in-game photo-mode verification is pending.

The selected citizen stays selected across vehicle attachments. The camera updates its scope and offsets when the attachment changes. Upstream v1.7's richer station naming replaces the older blanket rail-name fallback, with local normalization and guarded address lookup retained. Run `dotnet test Tests/FollowTargetStateTests.csproj` to verify the state and name-formatting regressions.

At low camera positions the game's road clipping volume can produce the wrong terrain cutout parity. The local shader changes only pass 0's stencil inversion from depth pass to depth fail. The shader programs, other passes, depth test, and stencil masks remain unchanged. Only the active, settled follow camera's terrain prepass gets the replacement material. Normal city cameras, entry/exit transitions, free mode, PiP and cascade/shadow passes retain the game material. Both temporary substitutions are restored after the render call, including exceptions.

The hook checks exact matched Game/HDRP assembly pairs for 1.6.3f1 and 1.6.4f1, Unity 2022.3.71f1 and Direct3D 11. Other builds log that the fix is inactive, including their actual identifiers, and retain normal rendering. A settings toggle cannot override a failed compatibility check. A game update requires regenerating and validating the shader and reviewing the compatibility checks. The code never edits installed game assets.

For 1.6.4f1, the complete decoded RoadClip shader, decompiled TerrainSystem, and normalized IL for the HDRP terrain prepass and valid-surface lookup match the previously validated baseline. This permits retaining both exact build pairs with the same correction. Unknown or mixed pairs remain disabled; acceptance of the new build still requires its own in-game rendering check.

## Build locally

Use the normal CS2 modding toolchain, restored NuGet dependencies, `UIMod/node_modules`, and a cached `uv` environment containing UnityPy 1.25.4. Run `Tools/Build-Local.ps1`. It reads `resources.assets` beside the configured Managed folder and checks the SHA-256 digest of the complete original RoadClip shader before generating the ignored `Resources/TerrainRoadClip.bundle`. The C# build checks the generated bundle's digest before embedding it, including when reusing an existing bundle. A new digest requires a fresh compatibility review. The bundle contains local game shader bytecode and must stay local.

The C# postprocessor and UI build stage their output together in `bin/Release/net48` (the installed toolchain selects .NET 4.8). Automatic deployment is disabled. Close Cities: Skylines II, back up the installed `Mods/FirstPersonCameraContinued` folder, and replace it with that staged output. Move `Mods/FirstPersonTerrainDiagnostic` outside `Mods` if present so the old companion cannot run simultaneously. Keep unrelated mods and shared dependencies untouched.

## Verification

The local build retains the official managed IL postprocessor but omits native platform targets: this camera mod has no Burst entry points or job interfaces. A before/after guard fails the build if these are introduced later. This avoids Burst 1.8.23's rejection of dangling type scopes in the merged Harmony 2.3.3 DLL. The runtime Harmony dependency stays byte-identical; no third-party assembly is patched. Standalone UI builds also stage locally in `UIMod/build` unless `FPC_UI_OUTPUT` is supplied.

The bundle regression compares the complete decoded shader to the installed original, permitting only the shader name and two pass-0 stencil values to differ. The earlier runtime prototype passed same-position wall comparisons, a tunnel-exit comparison and an ordinary-road check; normal and transition views did not receive the correction.

Additional checks: `dotnet test Tests/FollowTargetStateTests.csproj`, `npm.cmd test` in `UIMod`, and `pwsh -NoProfile -File Tests/Test-CameraReturn.ps1 -VerifyPreviousWriterFails -VerifyPreviousCaptureFails`. Settings tests use the actual settings class and game JSON reader, with test-only host and keybinding-data stubs; they do not verify native shortcut registration. The camera regression compiles the production capture/update methods into a deterministic host with distinct gameplay/orbit controllers and checks callback ordering, restoration, native follow, deleted targets and repeated sessions; it does not render a Unity camera. The UI regression runs the actual TSX entry point with controlled hooks, bindings and timers.

The integrated assembly needs its own next-launch check: the mod log should say **Built-in terrain clipping fix ready**, then **applied** on settled follow entry. At the affected wall/tunnel, the ground and sidewalk should render correctly. Toggle the setting off/on at the same paused location to compare, then leave follow mode and check the normal city view. An unsupported build logs **inactive**; an initialization error logs **disabled**. This is a local playtest build, not a public release.
