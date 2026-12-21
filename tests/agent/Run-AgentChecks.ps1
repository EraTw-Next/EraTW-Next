param([Parameter(Mandatory)][string]$BuildRoot, [switch]$RepairOnly)
$ErrorActionPreference = 'Stop'
$dll = Join-Path $BuildRoot 'host/.godot/mono/temp/bin/Debug/gemuera-c#.dll'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $dll).Path)
$checks = $assembly.GetType('EraTW.Next.GEmuera.AgentModeTests', $true)
$entry = if ($RepairOnly) { 'RunRepair' } else { 'Run' }
$checks.GetMethod($entry).Invoke($null, $null)
