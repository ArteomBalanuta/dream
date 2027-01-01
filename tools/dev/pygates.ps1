<#
Runs the repo's standalone Python gates in parallel and reports one line per gate.

  tools\dev\pygates.ps1 [-Group all|quick|golden|gallery|audio|ui|package|art|art-full] [-Python <exe>]
                        [-Throttle N] [-Since <commit>] [-LimitSeconds N] [-List] [-Root <folder>]

Every gate is an independent process that only reads the repo (none writes into dream\), so they parallelise
safely; logs go to artifacts\py-gates\<gate>.log. Exit 0 only when every gate exits 0.

Art checks are found by place, so no list is kept: tools\ui-assets\tests\check_*.py,
tools\ui-assets\tests\<folder>\check_*.py and tools\ui-assets\contracts\check_*.py. A check says when it runs
by a line of its own, GATE = "quick", "integration" or "ui". Without it, a check directly in tests\ is "ui" and
any other is "quick".

  art       the checks marked quick (also part of quick and all), each without options
  art-full  those and the checks marked integration, each with --full. A check with the line PARTS = True is
            asked for its parts (--parts) and runs once for each (--full --part NAME), one after another.
            -Since <commit> hands it the names of the assets changed since then (--changed).

A gate of art or art-full is ended, with its children, after 300 s (art-full: 900 s) or after -LimitSeconds,
and counts as failed. -List prints the gates and their arguments and starts none. -Root runs on another
repository folder.

Not included: check_look.py (measures a capture frame you pass it), the generators (they write tracked files),
and anything dotnet (one test suite at a time - see tools\dev\test.ps1).
#>
param(
    [ValidateSet('all', 'quick', 'golden', 'gallery', 'audio', 'ui', 'package', 'art', 'art-full')][string]$Group = 'all',
    [string]$Python,
    [int]$Throttle = [Math]::Max(2, [Environment]::ProcessorCount - 2),
    [string]$Since,
    [int]$LimitSeconds,
    [switch]$List,
    [string]$Root
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Join-Path $PSScriptRoot '..\..' }
$repo = (Resolve-Path $Root).Path
if (-not $Python) {
    $venv = Join-Path $repo '.venv\Scripts\python.exe'
    $Python = if (Test-Path $venv) { $venv } else { 'python' }
}
$limit = if ($LimitSeconds -gt 0) { $LimitSeconds } elseif ($Group -eq 'art-full') { 900 } else { 300 }

function Stop-WithMessage([string]$message) {
    [Console]::Error.WriteLine($message)
    exit 1
}

# The checks found by place, each with its gate name, its mark and whether it runs in parts.
function Find-Checks {
    $places = @([pscustomobject]@{ Folder = 'tools\ui-assets\tests'; Prefix = ''; Default = 'ui' })
    $tests = Join-Path $repo 'tools\ui-assets\tests'
    if (Test-Path $tests) {
        $places += @(Get-ChildItem $tests -Directory | Sort-Object Name | ForEach-Object {
            [pscustomobject]@{ Folder = "tools\ui-assets\tests\$($_.Name)"; Prefix = "$($_.Name)-"; Default = 'quick' }
        })
    }
    $places += [pscustomobject]@{ Folder = 'tools\ui-assets\contracts'; Prefix = 'contracts-'; Default = 'quick' }

    foreach ($place in $places) {
        $folder = Join-Path $repo $place.Folder
        if (-not (Test-Path $folder)) { continue }
        Get-ChildItem $folder -Filter 'check_*.py' -File |
            Where-Object { $_.Name -ne 'check_look.py' } |
            Sort-Object Name |
            ForEach-Object {
                $path = "$($place.Folder)\$($_.Name)"
                $mark = $place.Default
                $parts = $false
                foreach ($line in [System.IO.File]::ReadAllLines($_.FullName)) {
                    if ($line -cmatch '^PARTS = True\b') { $parts = $true }
                    if ($line -cnotmatch '^GATE\s*[:=]') { continue }
                    if ($line -cnotmatch '^GATE = "(quick|integration|ui)"\s*(#.*)?$') {
                        Stop-WithMessage "$path has an unknown mark: $line"
                    }
                    $mark = $Matches[1]
                }
                [pscustomobject]@{ Name = $place.Prefix + $_.BaseName.Substring(6); Path = $path; Mark = $mark; Parts = $parts }
            }
    }
}

# The names of the assets that differ from a commit, committed or not.
function Get-ChangedNames([string]$commit) {
    $folders = @('tools/ui-assets/equipment', 'tools/ui-assets/clips/human', 'tools/ui-assets/figure',
        'dream/animations/equipment', 'dream/animations/clips/human', 'dream/animations/players', 'dream/animations/npcs')
    # Windows PowerShell turns a native command's error output into a terminating error when a caller redirects it.
    $ErrorActionPreference = 'Continue'
    $changed = @(& git -C $repo -c core.quotepath=false -c core.safecrlf=false diff --name-only --no-renames --relative $commit -- $folders)
    if ($LASTEXITCODE -ne 0) { Stop-WithMessage "-Since ${commit}: git cannot list the changes" }
    $new = @(& git -C $repo -c core.quotepath=false ls-files --others --exclude-standard -- $folders)
    if ($LASTEXITCODE -ne 0) { Stop-WithMessage "-Since ${commit}: git cannot list the new files" }
    $names = @($changed + $new | Where-Object { $_ } | ForEach-Object {
        [System.IO.Path]::GetFileNameWithoutExtension($_) -replace '\.drop$', ''
    })
    $names | Sort-Object -Unique
}

$gates = New-Object System.Collections.Generic.List[object]
function New-Gate($name, [string[]]$arguments, [int]$seconds = 0) {
    [pscustomobject]@{ Name = $name; Args = $arguments; Limit = $seconds }
}
function Add-Gate($name, [string[]]$arguments, [int]$seconds = 0) { $gates.Add((New-Gate $name $arguments $seconds)) }

$checks = @()
if ($Group -in 'all', 'quick', 'ui', 'art', 'art-full') { $checks = @(Find-Checks) }
$parted = New-Object System.Collections.Generic.List[object]
$changedOption = @()
if ($Since -and $Group -eq 'art-full') {
    $names = @(Get-ChangedNames $Since) -join ','
    # An empty value has to be joined to its option: an empty argument of its own would be dropped.
    $changedOption = if ($names) { @('--changed', $names) } else { @('--changed=') }
}

if ($Group -in 'all', 'quick', 'golden') { Add-Gate 'golden' @('-I', 'tools\golden\tests\test_golden.py') }
if ($Group -in 'all', 'quick', 'gallery') { Add-Gate 'gallery' @('-I', 'tools\dev\gallery.py', '--selftest') }
if ($Group -in 'all', 'quick', 'package') { Add-Gate 'package-bundle' @('-I', 'tools\dev\archive_bundle.py', '--selftest') }
if ($Group -in 'all', 'quick', 'audio') { Add-Gate 'audio' @('-I', 'tools\audio\build_all.py', '--check-only') }
if ($Group -in 'all', 'ui') {
    # Every check directly in tests\ belongs here whatever its mark, and one from another folder only by its mark.
    foreach ($check in $checks) {
        if ($check.Path -like 'tools\ui-assets\tests\check_*' -or $check.Mark -eq 'ui') {
            Add-Gate "ui-$($check.Name)" @($check.Path)
        }
    }
}
if ($Group -in 'all', 'quick', 'art') {
    foreach ($check in $checks | Where-Object Mark -eq 'quick') { Add-Gate "art-$($check.Name)" @($check.Path) $limit }
}
if ($Group -eq 'art-full') {
    foreach ($check in $checks | Where-Object Mark -in 'quick', 'integration') {
        if ($check.Parts) {
            $parted.Add((New-Gate "art-$($check.Name)" (@($check.Path, '--parts') + $changedOption) $limit))
        } else {
            Add-Gate "art-$($check.Name)" @($check.Path, '--full') $limit
        }
    }
}

if ($List) {
    foreach ($gate in $gates.ToArray() + $parted.ToArray()) { Write-Output "$($gate.Name) $($gate.Args -join ' ')" }
    exit 0
}

$logDir = Join-Path $repo 'artifacts\py-gates'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null

# Ends a process and everything it started, by process id. Windows PowerShell has no call for a whole tree, so
# the children are found by their parent's id; one that is older than its parent only inherited a reused id.
# The tree is read before anything is ended: a launcher such as a venv's python.exe takes its own child along,
# and what that child started could then no longer be traced to it.
function Stop-ProcessTree($process) {
    if ($PSVersionTable.PSVersion.Major -ge 7) {
        try { $process.Kill($true) } catch { Write-Verbose $_ }
        return
    }
    $born = @{ $process.Id = $process.StartTime }
    do {
        $found = @(Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, CreationDate |
            Sort-Object CreationDate |
            ForEach-Object {
                $id = [int]$_.ProcessId
                $parent = [int]$_.ParentProcessId
                if (-not $born.ContainsKey($id) -and $born.ContainsKey($parent) -and $_.CreationDate -ge $born[$parent]) {
                    $born[$id] = $_.CreationDate
                    $id
                }
            })
        try { $process.Kill() } catch { Write-Verbose $_ }
        foreach ($id in $found) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
    } while ($found.Count -gt 0)
}

function Invoke-Gates($list, [int]$atOnce) {
    $pending = New-Object System.Collections.Generic.Queue[object]
    foreach ($gate in $list) { $pending.Enqueue($gate) }
    $running = @{}
    while ($pending.Count -gt 0 -or $running.Count -gt 0) {
        while ($pending.Count -gt 0 -and $running.Count -lt $atOnce) {
            $gate = $pending.Dequeue()
            $log = Join-Path $logDir "$($gate.Name -replace '[^\w.-]', '_').log"
            $quoted = @($gate.Args | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } })
            $proc = Start-Process -FilePath $Python -ArgumentList $quoted -WorkingDirectory $repo -NoNewWindow -PassThru `
                -RedirectStandardOutput $log -RedirectStandardError "$log.err"
            $null = $proc.Handle   # keep the handle so ExitCode survives the process
            $running[$proc.Id] = [pscustomobject]@{ Gate = $gate; Proc = $proc; Log = $log; Start = Get-Date }
        }
        foreach ($id in @($running.Keys)) {
            $r = $running[$id]
            $seconds = ((Get-Date) - $r.Start).TotalSeconds
            $note = ''
            if (-not $r.Proc.HasExited) {
                if ($r.Gate.Limit -le 0 -or $seconds -le $r.Gate.Limit) { continue }
                Stop-ProcessTree $r.Proc
                $note = "over $($r.Gate.Limit) s, ended"
            }
            $r.Proc.WaitForExit()
            $code = if ($note) { 1 } else { $r.Proc.ExitCode }
            [pscustomobject]@{ Name = $r.Gate.Name; Code = $code; Seconds = $seconds; Log = $r.Log; Note = $note }
            $running.Remove($id)
        }
        Start-Sleep -Milliseconds 100
    }
}

$results = New-Object System.Collections.Generic.List[object]
$started = Get-Date
foreach ($result in @(Invoke-Gates $gates $Throttle)) { $results.Add($result) }

# A check in parts uses every processor, so these run alone, after all other gates.
foreach ($listing in $parted) {
    $asked = @(Invoke-Gates @($listing) 1)[0]
    $names = @()
    if ($asked.Code -eq 0) { $names = @(Get-Content $asked.Log | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }
    if ($names.Count -eq 0) { $results.Add($asked); continue }
    foreach ($part in $names) {
        $gate = New-Gate "$($listing.Name)-$part" @($listing.Args[0], '--full', '--part', $part) $limit
        foreach ($result in @(Invoke-Gates @($gate) 1)) { $results.Add($result) }
    }
}

$failed = 0
foreach ($r in $results | Sort-Object Name) {
    $ok = $r.Code -eq 0
    if (-not $ok) { $failed++ }
    $color = if ($ok) { 'Green' } else { 'Red' }
    $detail = if ($ok) { '' } elseif ($r.Note) { "$($r.Note): $($r.Log)" } else { $r.Log }
    Write-Host ("{0,-4} {1,-24} {2,6:N1}s  {3}" -f $(if ($ok) { 'ok' } else { 'FAIL' }), $r.Name, $r.Seconds, $detail) -ForegroundColor $color
}
Write-Host ("{0} gates, {1} failed, {2:N0}s wall clock, logs in {3}" -f $results.Count, $failed, ((Get-Date) - $started).TotalSeconds, $logDir)
if ($failed -gt 0) { exit 1 }
exit 0
