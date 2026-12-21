param([Parameter(Mandatory)][string]$BuildRoot, [switch]$BindingOnly, [switch]$DeveloperOnly)
$ErrorActionPreference = 'Stop'
try
{
    $dll = Join-Path $BuildRoot 'host/.godot/mono/temp/bin/Debug/gemuera-c#.dll'
    $officialRoot = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'mods/official'
    if (-not $DeveloperOnly -and -not (Test-Path -LiteralPath $officialRoot -PathType Container))
    { throw "Official mod root is missing: $officialRoot" }
    $assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $dll).Path)
    $checks = $assembly.GetType('EraTW.Next.GEmuera.ModContractTests', $true)
    if ($DeveloperOnly) {
        if ($BindingOnly) { throw 'Choose either -DeveloperOnly or -BindingOnly.' }
        [Console]::Out.WriteLine([string]$checks.GetMethod('RunDeveloper').Invoke($null, $null))
        exit 0
    }
    if ($BindingOnly) {
        [Console]::Out.WriteLine([string]$checks.GetMethod('RunBinding').Invoke($null, $null))
        exit 0
    }
    $run = $checks.GetMethod('Run', [Reflection.BindingFlags]'Public, Static', $null, [type[]]@([string]), $null)
    if ($null -eq $run) { throw 'EraTW.Next.GEmuera.ModContractTests.Run(string) is missing.' }
    [string[]]$paths = @([IO.Path]::GetFullPath($officialRoot))
    [Console]::Out.WriteLine([string]$run.Invoke($null, $paths))
    exit 0
}
catch
{
    $failure = $_.Exception
    while ($failure -is [Reflection.TargetInvocationException] -and $null -ne $failure.InnerException)
    { $failure = $failure.InnerException }
    [Console]::Error.WriteLine('MOD_CHECKS FAIL: ' + $failure.GetType().FullName + ': ' + $failure.Message)
    exit 1
}