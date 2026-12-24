<#
.SYNOPSIS
Release check: lists changes since the last release that may change what Frosty writes
(ModData or cache) and says which games' numbers in FrostySdk/DataVersions.cs weren't raised.

.DESCRIPTION
Run from anywhere inside the repo:
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Check-DataVersions.ps1
By default it compares against the newest full release on GitHub (betas are skipped).
Run it on main. Area branches still hold older commits that main got as squashes, and those show up again.
The file lists below are a review aid, not proof: read each listed commit and decide.
Exit code: 0 nothing to review, 1 commits to review, 2 error.

.PARAMETER Since
Tag or commit to compare from, e.g. 2026.12.10.2. Default: the newest full GitHub release.

.PARAMETER Until
Commit to compare to. Default: HEAD.

.PARAMETER Skip
Commits already checked and known not to change output (hash prefixes are fine).
#>
[CmdletBinding()]
param(
    [string]$Since,
    [string]$Until = 'HEAD',
    [string[]]$Skip = @()
)

# Continue, not Stop: Windows PowerShell 5.1 turns redirected git stderr into errors. Failures throw below.
$ErrorActionPreference = 'Continue'
$repoApi = 'https://api.github.com/repos/dduttonnc/FrostyToolsuite/releases/latest'
$dataVersionsPath = 'FrostySdk/DataVersions.cs'
$assetManagerPath = 'FrostySdk/Managers/AssetManager.cs'

# Files that can change what a mod apply writes into ModData.
$modDataPaths = @(
    '^FrostyModSupport/',
    '^FrostySdk/',
    '^FrostyPlugin/Mod/',
    '^FrostyPlugin/IO/FrostyModReader\.cs$',
    '^FrostyPlugin/Handlers/',
    '^FrostyPlugin/Legacy/',
    '^Plugins/[^/]+/Handlers/',
    '^Plugins/[^/]+/[^/]*CustomActionHandler\.cs$',
    '^Plugins/BiowareLocalizationPlugin/LocalizedResources/',
    '^Plugins/DifficultyWeaponTableDataPlugin/Resources/',
    '^Plugins/MeshSetPlugin/Resources/ShaderBlockDepot\.cs$'
)

# Files that can change what the cache holds.
$cachePaths = @(
    '^FrostySdk/Managers/',
    '^FrostySdk/IO/[^/]*Reader[^/]*\.cs$',
    '^FrostySdk/IO/(CacheReadStream|FileWindowStream)\.cs$',
    '^FrostySdk/Deobfuscators/',
    '^FrostySdk/BaseProfile/',
    '^FrostySdk/Profiles',
    '^FrostySdk/(DbObject|TypeLibrary|Utils|Sha1)\.cs$'
)

# Never output: logging, timing, launch-only code, notes, UI, version stamps.
$ignorePaths = @(
    '^FrostySdk/DataVersions\.cs$',
    '^FrostySdk/(DiagnosticLog|LoadTimings|MemoryPeak|HandlerTiming|WineLaunch)\.cs$',
    '^FrostyModSupport/(ModDataDiagnostics|StartupShim)\.cs$',
    '/Properties/AssemblyInfo\.cs$',
    '\.(md|xaml|png|ico|svg|csproj)$'
)

# Apply call sites outside the folders above, found by what the changed lines mention.
$callSitePaths = '^(FrostyModManager|FrostyEditor)/'
$callSiteText = 'FrostyModExecutor|FileSystemManager|\.Initialize\(|KeyManager'

# Names in DataVersions.cs, and words in commit text that point at a game. Hints only.
$gameNames = [ordered]@{
    'DragonAgeInquisition'  = 'DAI'
    'MassEffectAndromeda'   = 'MEA'
    'DragonAgeTheVeilguard' = 'DAV'
    'DeadSpace'             = 'Dead Space'
    'NeedForSpeedUnbound'   = 'NFS Unbound'
}
$gameWords = [ordered]@{
    'DragonAgeInquisition'  = '\bDAI\b|Inquisition'
    'MassEffectAndromeda'   = '\bMEA\b|Andromeda'
    'DragonAgeTheVeilguard' = '\bDAV\b|Veilguard'
    'DeadSpace'             = 'Dead ?Space'
    'NeedForSpeedUnbound'   = '\bNFS\b|Unbound'
}

function Invoke-Git {
    $out = & git @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed" }
    return $out
}

function Test-Match([string]$path, [string[]]$patterns) {
    foreach ($p in $patterns) { if ($path -match $p) { return $true } }
    return $false
}

# Returns @{ Cache = @{name=n}; ModData = @{name=n} }, 'default' for the other games.
function Get-DataVersions([string]$rev) {
    $result = @{ Cache = @{}; ModData = @{} }
    $text = & git show "${rev}:$dataVersionsPath" 2>$null
    if ($LASTEXITCODE -ne 0) { return $result }
    $section = $null
    foreach ($line in $text) {
        if ($line -match '\bCacheRevision\b') { $section = 'Cache' }
        elseif ($line -match '\bModDataVersion\b') { $section = 'ModData' }
        if (-not $section) { continue }
        if ($line -match 'case\s+ProfileVersion\.(\w+)\s*:\s*return\s+(\d+)') { $result[$section][$Matches[1]] = [int]$Matches[2] }
        elseif ($line -match 'default\s*:\s*return\s+(\d+)') { $result[$section]['default'] = [int]$Matches[1] }
    }
    return $result
}

function Get-CacheVersion([string]$rev) {
    $text = & git show "${rev}:$assetManagerPath" 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    foreach ($line in $text) { if ($line -match 'const\s+uint\s+CacheVersion\s*=\s*(\d+)') { return [int]$Matches[1] } }
    return $null
}

# Drops // comments outside strings, then whitespace, so comment-only edits compare equal.
function Get-CodePart([string]$line) {
    $inString = $false
    for ($i = 0; $i -lt $line.Length; $i++) {
        $c = $line[$i]
        if ($inString) {
            if ($c -eq '\') { $i++ } elseif ($c -eq '"') { $inString = $false }
        }
        elseif ($c -eq '"') { $inString = $true }
        elseif ($c -eq '/' -and $i + 1 -lt $line.Length -and $line[$i + 1] -eq '/') { $line = $line.Substring(0, $i); break }
    }
    $code = ($line -replace '\s+', ' ').Trim()
    if ($code -match '^(/\*|\*)') { return '' }
    return $code
}

function Get-ChangedLines([string]$sha, [string[]]$files) {
    $result = @{ Added = @(); Removed = @(); Hunks = @() }
    if ($files.Count -eq 0) { return $result }
    # git is called directly: PowerShell drops a bare -- passed to a function
    $diff = & git -c core.quotepath=off show --format= --no-color --no-ext-diff -U0 $sha -- @files
    if ($LASTEXITCODE -ne 0) { throw "git show $sha failed" }
    $hunk = $null
    foreach ($line in $diff) {
        if ($line.StartsWith('@@') -or $line.StartsWith('diff --git')) {
            $hunk = @{ Added = New-Object System.Collections.Generic.List[string]; Removed = New-Object System.Collections.Generic.List[string] }
            $result.Hunks += $hunk
            continue
        }
        if ($null -eq $hunk -or $line.StartsWith('+++') -or $line.StartsWith('---')) { continue }
        if ($line.StartsWith('+')) { $hunk.Added.Add($line.Substring(1)); $result.Added += $line.Substring(1) }
        elseif ($line.StartsWith('-')) { $hunk.Removed.Add($line.Substring(1)); $result.Removed += $line.Substring(1) }
    }
    return $result
}

# Each hunk must keep the same code in the same order; moved code counts as a change.
function Test-CommentOnly($lines) {
    # binary files and renames have no text lines: never comment-only
    if ($lines.Added.Count -eq 0 -and $lines.Removed.Count -eq 0) { return $false }
    foreach ($h in $lines.Hunks) {
        $a = @($h.Added | ForEach-Object { Get-CodePart $_ } | Where-Object { $_ })
        $r = @($h.Removed | ForEach-Object { Get-CodePart $_ } | Where-Object { $_ })
        if ($a.Count -ne $r.Count) { return $false }
        for ($i = 0; $i -lt $a.Count; $i++) { if ($a[$i] -cne $r[$i]) { return $false } }
    }
    return $true
}

$oldOutputEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
    $Skip = @($Skip | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $root = Invoke-Git rev-parse --show-toplevel
    Set-Location $root -ErrorAction Stop
    if (-not (Test-Path $dataVersionsPath)) { throw "$dataVersionsPath not found: run this inside the FrostyToolsuite repo." }

    if (-not $Since) {
        try {
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            $release = Invoke-RestMethod -Uri $repoApi -Headers @{ 'User-Agent' = 'release-check' } -TimeoutSec 20 -ErrorAction Stop
            $Since = $release.tag_name
            Write-Host "Last full release on GitHub: $($release.name)"
        }
        catch {
            throw "Couldn't read the last release from GitHub ($($_.Exception.Message)). Run again with -Since <tag>, e.g. -Since 2026.12.10.2."
        }
    }

    & git rev-parse --verify --quiet "$Since^{commit}" > $null
    if ($LASTEXITCODE -ne 0) { throw "'$Since' isn't in this clone. Fetch tags first (Git > Fetch, or git fetch --tags) or check the name." }
    $sinceSha = (Invoke-Git rev-parse --short "$Since^{commit}")
    $untilSha = (Invoke-Git rev-parse --short "$Until^{commit}")
    & git merge-base --is-ancestor $sinceSha $untilSha
    if ($LASTEXITCODE -ne 0) { Write-Host "Warning: $Since isn't an ancestor of $Until, so the list may include or miss commits." -ForegroundColor Yellow }

    Write-Host "Comparing $Since ($sinceSha) to $Until ($untilSha)"
    Write-Host ''

    $old = Get-DataVersions $sinceSha
    $new = Get-DataVersions $untilSha
    $oldCacheBase = Get-CacheVersion $sinceSha
    $newCacheBase = Get-CacheVersion $untilSha
    $cacheBaseRaised = ($null -ne $oldCacheBase -and $null -ne $newCacheBase -and $newCacheBase -gt $oldCacheBase)

    $notRaised = @{ Cache = New-Object System.Collections.Generic.List[string]; ModData = New-Object System.Collections.Generic.List[string] }
    $rows = @()
    foreach ($key in @($gameNames.Keys) + 'default') {
        $label = if ($key -eq 'default') { 'Other games' } else { $gameNames[$key] }
        $row = [ordered]@{ Game = $label }
        foreach ($kind in 'Cache', 'ModData') {
            $o = $old[$kind][$key]; $n = $new[$kind][$key]
            if ($null -eq $o) { $o = $old[$kind]['default'] }
            if ($null -eq $n) { $n = $new[$kind]['default'] }
            $raised = ($null -ne $n) -and (($null -eq $o) -or ($n -gt $o))
            if ($kind -eq 'Cache' -and $cacheBaseRaised) { $raised = $true }
            if ($null -ne $o -and $null -ne $n -and $n -lt $o) { Write-Host "Warning: $label $kind number went DOWN ($o -> $n)." -ForegroundColor Red }
            $row[$kind] = if ($null -eq $o) { "new, $n" } elseif ($raised) { "$o -> $n raised" } else { "$n" }
            if (-not $raised) { $notRaised[$kind].Add($label) }
        }
        $rows += [pscustomobject]$row
    }
    Write-Host 'DataVersions.cs numbers:'
    $rows | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
    if ($cacheBaseRaised) { Write-Host "AssetManager CacheVersion raised ($oldCacheBase -> $newCacheBase): every game's cache rebuilds." }

    $commits = Invoke-Git -c core.quotepath=off log --no-merges --date=short "--format=%H%x09%h%x09%ad%x09%s" "$sinceSha..$untilSha"
    $flagged = @{ ModData = @(); Cache = @() }
    $commentOnly = @()
    $skipped = @()
    foreach ($entry in $commits) {
        $parts = $entry -split "`t", 4
        $sha = $parts[0]; $short = $parts[1]; $date = $parts[2]; $subject = $parts[3]
        if ($Skip | Where-Object { $_ -and $sha.StartsWith($_) }) { $skipped += "$short $subject"; continue }

        $files = @(Invoke-Git -c core.quotepath=off diff-tree --no-commit-id -r --name-only $sha | Where-Object { -not (Test-Match $_ $ignorePaths) })
        $modFiles = @($files | Where-Object { Test-Match $_ $modDataPaths })
        $cacheFiles = @($files | Where-Object { Test-Match $_ $cachePaths })
        foreach ($f in @($files | Where-Object { ($_ -match $callSitePaths) -and -not (Test-Match $_ $modDataPaths) })) {
            $l = Get-ChangedLines $sha @($f)
            if (@($l.Added + $l.Removed | Where-Object { (Get-CodePart $_) -match $callSiteText }).Count -gt 0) { $modFiles += $f }
        }
        if ($modFiles.Count -eq 0 -and $cacheFiles.Count -eq 0) { continue }

        $all = @($modFiles + $cacheFiles | Select-Object -Unique)
        $lines = Get-ChangedLines $sha $all
        if (Test-CommentOnly $lines) { $commentOnly += "$short $subject"; continue }

        $hints = @()
        $text = (@($lines.Added + $lines.Removed) -join "`n")
        foreach ($key in $gameNames.Keys) {
            if ($text -match "ProfileVersion\.$key\b" -or $subject -match $gameWords[$key]) { $hints += $gameNames[$key] }
        }
        $item = [pscustomobject]@{
            Short   = $short
            Date    = $date
            Subject = $subject
            Hint    = if ($hints.Count) { $hints -join ', ' } else { 'not named, maybe every game' }
        }
        if ($modFiles.Count) { $flagged.ModData += [pscustomobject]@{ Commit = $item; Files = $modFiles } }
        if ($cacheFiles.Count) { $flagged.Cache += [pscustomobject]@{ Commit = $item; Files = $cacheFiles } }
    }

    $needsReview = $false
    foreach ($kind in 'ModData', 'Cache') {
        $what = if ($kind -eq 'ModData') { 'ModData (mod apply)' } else { 'cache' }
        $number = if ($kind -eq 'ModData') { 'ModDataVersion' } else { 'CacheRevision' }
        Write-Host "== $what ==" -ForegroundColor Cyan
        if ($flagged[$kind].Count -eq 0) { Write-Host "No $what changes found."; Write-Host ''; continue }
        if ($notRaised[$kind].Count -eq 0) {
            Write-Host "$($flagged[$kind].Count) change(s) found, and every game's $number was raised. OK." -ForegroundColor Green
            Write-Host ''
            continue
        }
        $needsReview = $true
        Write-Host "$number NOT raised for: $($notRaised[$kind] -join ', ')" -ForegroundColor Yellow
        Write-Host "Check whether each commit below changes what Frosty writes for those games. If it does, raise that game's $number."
        Write-Host ''
        foreach ($f in $flagged[$kind]) {
            $c = $f.Commit
            Write-Host "  $($c.Short)  $($c.Date)  $($c.Subject)" -ForegroundColor Yellow
            Write-Host "      game hint: $($c.Hint)"
            foreach ($file in $f.Files) { Write-Host "      $file" -ForegroundColor DarkGray }
        }
        Write-Host ''
    }

    if ($commentOnly.Count) {
        Write-Host 'Left out, comments or whitespace only:' -ForegroundColor DarkGray
        $commentOnly | ForEach-Object { Write-Host "  $_" -ForegroundColor DarkGray }
        Write-Host ''
    }
    if ($skipped.Count) {
        Write-Host 'Left out with -Skip:' -ForegroundColor DarkGray
        $skipped | ForEach-Object { Write-Host "  $_" -ForegroundColor DarkGray }
        Write-Host ''
    }

    if ($needsReview) {
        Write-Host 'Once a commit is checked and changes nothing Frosty writes, run again with -Skip <hash>,<hash> to leave it out.'
        exit 1
    }
    Write-Host 'Nothing to review.' -ForegroundColor Green
    exit 0
}
catch {
    Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red
    exit 2
}
finally {
    [Console]::OutputEncoding = $oldOutputEncoding
}
