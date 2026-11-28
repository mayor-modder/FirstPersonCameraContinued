param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$managed = [Environment]::GetEnvironmentVariable('CSII_MANAGEDPATH', 'User')
if (-not $managed) { throw 'CSII_MANAGEDPATH is not configured.' }
$resources = Join-Path (Split-Path $managed -Parent) 'resources.assets'
$bundle = Join-Path $projectRoot 'Resources/TerrainRoadClip.bundle'
Push-Location $projectRoot
try {
    & uv run --offline --no-project --with UnityPy==1.25.4 python Tools/Build-TerrainBundle.py $resources $bundle
    if ($LASTEXITCODE -ne 0) { throw 'Terrain bundle generation failed.' }
    & uv run --offline --no-project --with UnityPy==1.25.4 python Tools/test_terrain_bundle.py $resources $bundle
    if ($LASTEXITCODE -ne 0) { throw 'Terrain bundle regression check failed.' }
    & dotnet build FirstPersonCameraContinued.csproj -c $Configuration --no-restore --maxcpucount:1 -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'Camera mod build failed.' }
} finally { Pop-Location }
