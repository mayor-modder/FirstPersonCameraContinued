# Terrain compatibility for game 1.6.4f1

Restore the existing terrain correction after the November 10 game update.

Runtime evidence: the installed `1.7.2-local-fixes` logs that the fix is inactive. Game 1.6.4f1 has Game MVID `46198354-d4f9-4d23-bf32-7e3c085d8b92` and HDRP MVID `b890a9c8-c44c-4eee-a797-bb9dbf452172`; Unity remains 2022.3.71f1 and the renderer remains Direct3D 11.

Approach: accept the exact new Game/HDRP pair while retaining the previously checked pair. Do not accept arbitrary versions or independent combinations of individually known assemblies. Broader automatic compatibility detection would require additional design and validation and is outside this fix.

Validation before accepting the new pair: the entire decompiled TerrainSystem matches the previous baseline; normalized IL for RenderTerrainPrePass and TerrainSurface.GetValidSurface matches the old HDRP assembly; the full decoded RoadClip shader matches the previous corrected bundle except for the intended shader name and pass-0 stencil correction.

Keep the draw wrapper, camera selection, normal/PiP/transition exclusions and material restoration unchanged. Put compatibility selection in a pure helper for tests. Include actual identifiers, Unity version and graphics API in inactive logs and the matched build in ready logs. In-game rendering remains a separate acceptance check.
