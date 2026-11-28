param([Parameter(Mandatory)][string]$Assembly)
$ErrorActionPreference = 'Stop'
$unityProject = [Environment]::GetEnvironmentVariable('CSII_UNITYMODPROJECTPATH', 'User')
$cecil = Join-Path $unityProject 'Library/PackageCache/com.unity.nuget.mono-cecil@1.11.5/Mono.Cecil.dll'
[Reflection.Assembly]::LoadFrom($cecil) | Out-Null
function Get-ModTypes($types) {
    foreach ($type in $types) {
        $type
        Get-ModTypes $type.NestedTypes
    }
}
$definition = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Assembly).Path)
try {
    $types = @(Get-ModTypes $definition.MainModule.Types)
    $attributes = @($definition.CustomAttributes) + @($types | ForEach-Object {
        $_.CustomAttributes
        foreach ($method in $_.Methods) { $method.CustomAttributes }
    })
    if ($attributes | Where-Object { $_.AttributeType.FullName -eq 'Unity.Burst.BurstCompileAttribute' }) {
        throw 'This mod now has Burst entry points. Restore native postprocessing before building it.'
    }
    if ($types | ForEach-Object { $_.Interfaces } | Where-Object { $_.InterfaceType.FullName -match '^Unity\.(Jobs|Entities)\.IJob' }) {
        throw 'This mod now declares jobs. Review native postprocessing before building it.'
    }
    Write-Output 'Verified managed-only assembly: no Burst entry points.'
} finally { $definition.Dispose() }
