param([Parameter(Mandatory)][string]$BuildRoot, [ValidateSet(1,2)][int]$Stage = 1)
$ErrorActionPreference = 'Stop'
$dll = Join-Path $BuildRoot 'host/.godot/mono/temp/bin/Debug/gemuera-c#.dll'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $dll).Path)
$entry = if ($Stage -eq 1) { 'ModPlatformTests' } else { 'ModOfficialTests' }
$type = $assembly.GetType("EraTW.Next.GEmuera.$entry", $true)
$method = $type.GetMethod('Run', [Reflection.BindingFlags]'Public, Static')
if ($null -eq $method) { throw "Missing $entry.Run" }
try {
    [string[]]$paths = @([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../mods/official')))
    $result = [string]$method.Invoke($null, $paths)
    if (-not $result.StartsWith('PASS: ', [StringComparison]::Ordinal)) { throw 'Missing positive receipt' }
    $result
} catch {
    [Console]::Error.WriteLine($_.Exception.GetBaseException().ToString())
    exit 1
}
