# Local author-editor bridge to the already built, trusted host.
# Accepts an isolated manifest and optionally the configured official manifest root.
# It never mounts a package, executes ERB, launches the game, or compiles the host.
param(
    [Parameter(Mandatory)][string]$AssemblyPath,
    [Parameter(Mandatory)][string]$ManifestPath,
    [string]$OfficialRoot,
    [string]$ProjectRoot,
    [string]$CommunityPathsJson
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$diagnostics = [Collections.Generic.List[object]]::new()
$proof = [ordered]@{
    host = 'host_not_checked'
    manifest = 'not_checked'
    registry = 'not_checked'
    scope = 'candidate_only'
    mount = 'not_checked'
    behavior = 'unverified'
}
function Add-Diagnostic([string]$Code, [string]$Message, [string]$Path) {
    $diagnostics.Add([ordered]@{ code = $Code; message = $Message; path = $Path })
}
function Read-Manifest([string]$Path, [bool]$Official) {
    $file = Get-Item -LiteralPath $Path
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $file.Length -le 0 -or $file.Length -gt 32768) {
        throw [IO.InvalidDataException]::new('Expected an ordinary manifest file of 1 to 32768 bytes.')
    }
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $json = [Text.UTF8Encoding]::new($false, $true).GetString($bytes)
    return [pscustomobject]@{
        Manifest = $parse.Invoke($null, [object[]]@($json, $Official))
        Revision = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
    }
}
function Get-ProjectManifest([string]$Relative) {
    if (-not $Relative -or $Relative.Contains('\') -or [IO.Path]::IsPathRooted($Relative)) {
        throw 'Expected a community package directory relative to the configured author project.'
    }
    $current = $projectDirectory.FullName
    foreach ($part in $Relative.Split('/')) {
        if (-not $part -or $part -in @('.', '..', '.git', '.eratw-next', 'exports') -or
            $part.Contains(':') -or $part.EndsWith('.') -or $part.EndsWith(' ')) {
            throw 'Unsafe community package directory.'
        }
        $item = Get-Item -LiteralPath (Join-Path $current $part)
        if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Expected a regular community package directory.'
        }
        $current = $item.FullName
    }
    return (Join-Path $current 'manifest.json')
}
function Add-Community($record, [string]$relative) {
    $manifest = $record.Manifest
    $manifests.Add($manifest)
    $paths[$manifest.Id] = $relative
    $community.Add([ordered]@{ id = $manifest.Id; version = $manifest.Version
        path = $relative; manifest_revision = $record.Revision })
}
function Registry-Hint($item) {
    $owner = $manifests | Where-Object { $_.Id -ceq $item.Id } | Select-Object -First 1
    switch ($item.Code) {
        'missing' {
            $required = $owner.Requires[$item.Detail]
            return ("Select dependency '{0}' at exact version '{1}' in the same author project." -f $item.Detail, $required)
        }
        'version' { return ("Select the required exact dependency version shown in '{0}', or revise the dependent package and review its compatibility." -f $item.Detail) }
        'blocked' { return ("Resolve the selected dependency '{0}' first, then recheck this set." -f $item.Detail) }
        'cycle' { return ("Remove an unnecessary ordering edge or revise a true dependency in the cycle '{0}', then recheck." -f $item.Detail) }
        'slot' { return ("Choose one owner of the shared slot shown in '{0}', or revise a package to a distinct supported slot." -f $item.Detail) }
        'conflict' { return ("Choose one of the incompatible packages (peer '{0}') or resolve the declared conflict in reviewed packages." -f $item.Detail) }
        'duplicate-id' { return 'Select one package for this ID; do not resolve duplicate identities by load order.' }
        default { return 'Inspect the selected package and the actual host diagnostic, then recheck the same selection.' }
    }
}
function Unwrap-Exception($error) {
    $failure = $error.Exception
    while ($null -ne $failure.InnerException -and
           ($failure -is [Reflection.TargetInvocationException] -or
            $failure -is [Management.Automation.MethodInvocationException])) {
        $failure = $failure.InnerException
    }
    return $failure
}

$status = 'blocked'
$stage = 'host'
$path = 'manifest.json'
try {
    $assemblyFile = Get-Item -LiteralPath $AssemblyPath
    if ($assemblyFile.PSIsContainer -or ($assemblyFile.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Expected a locally configured trusted host assembly.'
    }
    $assembly = [Reflection.Assembly]::LoadFrom($assemblyFile.FullName)
    $manifestType = $assembly.GetType('EraTW.Next.GEmuera.ModManifest', $true)
    $registryType = $assembly.GetType('EraTW.Next.GEmuera.ModRegistry', $true)
    $parse = $manifestType.GetMethod('Parse', [Reflection.BindingFlags]'Public, Static',
        $null, [type[]]@([string], [bool]), $null)
    $resolve = $registryType.GetMethod('Resolve', [Reflection.BindingFlags]'Public, Static')
    if ($null -eq $parse -or $null -eq $resolve) { throw 'Required host Mod APIs are unavailable.' }
    $proof.assembly_sha256 = (Get-FileHash -LiteralPath $assemblyFile.FullName -Algorithm SHA256).Hash.ToLowerInvariant()

    $stage = 'manifest'
    $candidateRelative = 'manifest.json'
    $relativePeers = @()
    if ($ProjectRoot) {
        $projectDirectory = Get-Item -LiteralPath $ProjectRoot
        if (-not $projectDirectory.PSIsContainer -or
            ($projectDirectory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Expected the configured author project directory.'
        }
        $manifestFullPath = [IO.Path]::GetFullPath($ManifestPath)
        $candidateDir = [IO.Path]::GetRelativePath($projectDirectory.FullName, [IO.Path]::GetDirectoryName($manifestFullPath)).Replace('\', '/')
        $expectedPath = if ($candidateDir -eq '.') { Join-Path $projectDirectory.FullName 'manifest.json' } else { Get-ProjectManifest $candidateDir }
        if ($expectedPath -ne $manifestFullPath) { throw 'Candidate is outside the configured author project.' }
        $candidateRelative = if ($candidateDir -eq '.') { 'manifest.json' } else { $candidateDir + '/manifest.json' }
    }
    if ($CommunityPathsJson) {
        if (-not $ProjectRoot) { throw 'Community package selection requires an author project root.' }
        $parsed = ConvertFrom-Json -InputObject $CommunityPathsJson -NoEnumerate
        if ($parsed -isnot [array] -or $parsed.Count -gt 127) { throw 'Expected up to 127 selected community package directories.' }
        $relativePeers = @($parsed)
        $unique = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        [void]$unique.Add($candidateDir)
        foreach ($entry in $relativePeers) {
            if ($entry -isnot [string] -or -not $unique.Add($entry)) {
                throw 'Each selected community package directory must be a distinct relative string.'
            }
        }
    }
    $proof.requested_community = @($candidateRelative) + @($relativePeers | ForEach-Object { $_ + '/manifest.json' })
    $candidateRecord = Read-Manifest $ManifestPath $false
    $candidate = $candidateRecord.Manifest
    $proof.host = 'checked'
    $proof.manifest = 'accepted'
    $manifests = [Collections.Generic.List[object]]::new()
    $paths = @{}
    $community = [Collections.Generic.List[object]]::new()
    Add-Community $candidateRecord $candidateRelative
    $proof.selected_community = $community
    foreach ($entry in $relativePeers) {
        $stage = 'community'
        $path = $entry + '/manifest.json'
        Add-Community (Read-Manifest (Get-ProjectManifest $entry) $false) $path
    }
    if ($relativePeers.Count -gt 0) { $proof.scope = 'selected_community' }

    if ($OfficialRoot) {
        $stage = 'official'
        $path = 'official'
        $root = Get-Item -LiteralPath $OfficialRoot
        if (-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Expected the configured official manifest directory.'
        }
        $dirs = @(Get-ChildItem -LiteralPath $root.FullName -Directory -Force)
        if ($dirs.Count -gt 128) { throw 'Too many official package directories.' }
        foreach ($dir in $dirs) {
            $path = "official/$($dir.Name)/manifest.json"
            if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked official package directory.' }
            $manifest = (Read-Manifest (Join-Path $dir.FullName 'manifest.json') $true).Manifest
            $manifests.Add($manifest)
            $paths[$manifest.Id] = $path
        }
        $proof.scope = if ($relativePeers.Count -gt 0) { 'selected_community_and_configured_official' } else { 'candidate_and_configured_official' }
    }

    $stage = 'registry'
    $path = 'manifest.json'
    $typed = [Array]::CreateInstance($manifestType, $manifests.Count)
    for ($i = 0; $i -lt $manifests.Count; $i++) { $typed.SetValue($manifests[$i], $i) }
    $registry = $resolve.Invoke($null, [object[]]@(,$typed))
    foreach ($item in $registry.Diagnostics) {
        $where = $paths[$item.Id]
        Add-Diagnostic $item.Code ("{0}: {1}" -f $item.Id, $item.Detail) $where
        $diagnostics[$diagnostics.Count - 1].hint = Registry-Hint $item
    }
    $selected = @($registry.Ordered | Where-Object { $_.Id -ceq $candidate.Id -and -not $_.Official })
    $proof.registry = 'checked_selected_set'
    $proof.ordered_ids = @($registry.Ordered | ForEach-Object { $_.Id })
    $orderedCommunity = @($registry.Ordered | Where-Object { -not $_.Official })
    if ($selected.Count -eq 1 -and $orderedCommunity.Count -eq $community.Count) { $status = 'accepted' }
    elseif ($diagnostics.Count -eq 0) { Add-Diagnostic 'not-selected' 'Candidate is not in the resolved manifest set.' $path }
}
catch {
    $failure = Unwrap-Exception $_
    if ($stage -eq 'host' -or
        $failure -is [IO.FileLoadException] -or $failure -is [TypeLoadException] -or
        $failure -is [MissingMethodException]) {
        $proof.host = 'host_not_checked'
        Add-Diagnostic 'host-not-checked' $failure.Message $path
    } else {
        $proof.host = 'checked'
        if ($stage -eq 'manifest') { $proof.manifest = 'blocked' }
        Add-Diagnostic ("$stage-rejected") $failure.Message $path
    }
}
$result = [ordered]@{ status = $status; diagnostics = @($diagnostics.ToArray()); proof = $proof }
[Console]::Out.WriteLine((ConvertTo-Json -InputObject $result -Depth 8 -Compress))
if ($status -eq 'accepted') { exit 0 }
exit 2
