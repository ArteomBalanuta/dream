<#
.SYNOPSIS
  Runs the acceptance tests of the given requirements, C# and Python.

.DESCRIPTION
  tools\dev\acceptance.ps1 <id>... [-Python <exe>] [-WaitMinutes 10] [-List] [-Root <folder>]

  An id is R and three digits. A test belongs to an id when it names it:
    C#      [AcceptanceFact("R012")] or [AcceptanceTheory("R012")] below dream.Tests\Acceptance
    Python  REQUIREMENTS = ("R012",) in tools\ui-assets\tests\acceptance\**\accept_*.py

  -Python       the interpreter of the Python tests; default .venv\Scripts\python.exe, else python
  -WaitMinutes  how long to wait for another testhost to end before C# tests run (none is ever stopped)
  -List         name the tests of the ids and run nothing
  -Root         take the tests of this folder instead of the repository's

  The C# tests are built without restore, so the project has to be restored already.

  Exit codes:
    0  every id has a test, and all of them ran and passed
    1  a test is red, or an id has no test (named)
    2  no id, or one that is not R and three digits
    3  another testhost still runs after the wait
    4  the build failed, a test was skipped, or fewer tests ran than were found
#>
# Without PositionalBinding off, "-Python <exe> R012 R013" would hand an id to -WaitMinutes.
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$Ids,
    [string]$Python,
    [int]$WaitMinutes = 10,
    [switch]$List,
    [string]$Root
)

$ErrorActionPreference = 'Stop'

function Read-Text($path) { [System.IO.File]::ReadAllText($path) }

# The C# tests that name one of the ids, found in the sources: a test the build or the filter loses is then missed.
function Find-CSharpTest($folder, [string[]]$wanted, $problems) {
    if (-not (Test-Path -LiteralPath $folder)) { return }
    $attribute = '(?m)^[ \t]*\[\s*(?:[\w.]+\.)?Acceptance(?:Fact|Theory)(?:Attribute)?\b\s*(?:\(\s*(?<ids>(?:"[^"\r\n]*"\s*,?\s*)*))?'
    foreach ($file in Get-ChildItem -LiteralPath $folder -Recurse -File -Filter '*.cs' | Sort-Object FullName) {
        $text = Read-Text $file.FullName
        foreach ($found in [regex]::Matches($text, $attribute)) {
            $named = @([regex]::Matches($found.Groups['ids'].Value, '"([^"]*)"') | ForEach-Object { $_.Groups[1].Value })
            if ($named.Count -eq 0) {
                $problems.Add("$($file.Name): an acceptance attribute without a literal id")
                continue
            }
            $mine = @($named | Where-Object { $wanted -ccontains $_ })
            if ($mine.Count -eq 0) { continue }

            $before = $text.Substring(0, $found.Index)
            # The class around the test is indented less than its attribute; a nested one above it is not.
            $indent = [regex]::Match($found.Value, '^[ \t]*').Length
            $type = [regex]::Matches($before, '(?m)^(?<indent>[ \t]*)(?<mods>(?:(?:public|internal|sealed|abstract|static|partial|file)\s+)*)(?:record\s+)?class\s+(?<name>\w+)') |
                Where-Object { $_.Groups['indent'].Length -lt $indent } |
                Select-Object -Last 1
            $method = [regex]::Match($text.Substring($found.Index), '\bpublic\s+(?:(?:static|async|unsafe|new|override|virtual)\s+)*[\w.<>\[\],?]+\s+(?<name>\w+)\s*(?:<[^>\r\n]*>)?\(')
            if (-not $type -or -not $method.Success) {
                $problems.Add("$($file.Name): no public test method found after an acceptance attribute")
                continue
            }
            $space = [regex]::Match($text, '(?m)^[ \t]*namespace\s+([\w.]+)').Groups[1].Value
            [pscustomobject]@{
                Ids      = $mine
                Space    = $space
                Class    = $type.Groups['name'].Value
                Abstract = $type.Groups['mods'].Value -match '\babstract\b'
                Method   = $method.Groups['name'].Value
            }
        }
    }
}

function Find-PythonTest($folder, [string[]]$wanted, $problems) {
    if (-not (Test-Path -LiteralPath $folder)) { return }
    foreach ($file in Get-ChildItem -LiteralPath $folder -Recurse -File -Filter 'accept_*.py' | Sort-Object FullName) {
        $line = [regex]::Match((Read-Text $file.FullName), '(?m)^REQUIREMENTS\s*=\s*\((?<ids>(?:#[^\r\n]*|[^)#])*)\)')
        if (-not $line.Success) {
            $problems.Add("$($file.Name): no line REQUIREMENTS = (`"R000`",)")
            continue
        }
        $body = $line.Groups['ids'].Value -replace '#[^\r\n]*', ''
        $named = @([regex]::Matches($body, '["'']([^"'']*)["'']') | ForEach-Object { $_.Groups[1].Value })
        $mine = @($named | Where-Object { $wanted -ccontains $_ })
        if ($mine.Count -gt 0) { [pscustomobject]@{ Ids = $mine; Path = $file.FullName } }
    }
}

# The processes of running test hosts. A build made without OS=Windows_NT in the environment has no testhost.exe,
# and its suite runs as dotnet.exe testhost.dll, which only the command line shows.
function Get-TestHostId {
    @(Get-Process -Name 'testhost*' -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    @(Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe'" |
            Where-Object { $_.CommandLine -match '[\\/]testhost(\.x86)?\.dll' } |
            ForEach-Object { $_.ProcessId })
}

# True once no testhost runs. It only ever waits: the other suite is someone else's.
function Wait-ForTestHost([datetime]$deadline) {
    $told = $false
    while ($true) {
        $running = @(Get-TestHostId)
        if ($running.Count -eq 0) { return $true }
        $ids = $running -join ', '
        if ((Get-Date) -ge $deadline) {
            Write-Host "acceptance: another testhost still runs (process $ids); no test was started"
            return $false
        }
        if (-not $told) { Write-Host "acceptance: waiting for another testhost (process $ids) to end"; $told = $true }
        Start-Sleep -Seconds 3
    }
}

# Native output on stderr must not stop the script, and only the exit code says how the program ended.
function Invoke-Program($program, [string[]]$arguments) {
    $ErrorActionPreference = 'Continue'
    & $program @arguments 2>&1 | ForEach-Object { $line = "$_"; Write-Host $line; $line }
    $script:programExit = $LASTEXITCODE
}

function Find-DotNet {
    $command = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    # A shell with a fixed PATH still finds the installed one.
    $installed = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    if (Test-Path -LiteralPath $installed) { return $installed }
    return $null
}

function Invoke-CSharpTest($repo, $tests, [string[]]$wanted, [datetime]$deadline, $red, $incomplete) {
    $dotnet = Find-DotNet
    if (-not $dotnet) { $incomplete.Add('dotnet was not found, so no C# test ran'); return }
    $env:PATH = "$env:PATH;$(Split-Path $dotnet)"

    $project = Join-Path $repo 'dream.Tests\dream.Tests.csproj'
    # Without node reuse and the shared compiler no build process stays behind.
    $null = Invoke-Program $dotnet @('build', $project, '--no-restore', '-v', 'minimal', '-clp:ErrorsOnly;Summary',
        '-nodeReuse:false', '-p:UseSharedCompilation=false')
    if ($script:programExit -ne 0) { $incomplete.Add("the build failed (exit $script:programExit), so no C# test ran"); return }

    # The build takes a while, in which another suite may have started.
    if (-not (Wait-ForTestHost $deadline)) { $script:busy = $true; return }

    $results = Join-Path $repo 'artifacts\acceptance'
    New-Item -ItemType Directory -Force -Path $results | Out-Null
    $trx = "acceptance-$(Get-Date -Format 'yyyyMMdd-HHmmss')-$PID.trx"
    $filter = ($wanted | ForEach-Object { "Requirement=$_" }) -join '|'
    $null = Invoke-Program $dotnet @('test', $project, '--no-build', '--filter', $filter, '--logger', "trx;LogFileName=$trx",
        '--results-directory', $results, '--blame-hang-timeout', '8m', '--blame-hang-dump-type', 'none')
    $exit = $script:programExit

    $path = Join-Path $results $trx
    if (-not (Test-Path -LiteralPath $path)) { $incomplete.Add("dotnet test wrote no result (exit $exit)"); return }
    [xml]$report = Read-Text $path
    $definitions = @{}
    foreach ($unit in $report.TestRun.TestDefinitions.UnitTest) { $definitions[$unit.id] = $unit.TestMethod }

    $ran = New-Object System.Collections.Generic.List[object]
    $failures = 0
    foreach ($result in $report.TestRun.Results.UnitTestResult) {
        if (-not $result) { continue }
        $method = $definitions[$result.testId]
        $class = ($method.className -split ',')[0]
        $name = (($method.name -split '\(')[0] -split '\.')[-1]
        if ($result.outcome -eq 'Passed') { $ran.Add([pscustomobject]@{ Class = $class; Method = $name }) }
        elseif ($result.outcome -eq 'Failed') { $failures++; $red.Add("$class.$name failed") }
        else {
            $incomplete.Add("$class.$name was skipped")
            $ran.Add([pscustomobject]@{ Class = $class; Method = $name })
        }
    }

    foreach ($test in $tests) {
        $seen = @($ran | Where-Object {
                $_.Method -ceq $test.Method -and
                ($test.Abstract -or (($_.Class -split '[.+]')[-1] -ceq $test.Class -and $_.Class.StartsWith($test.Space)))
            })
        $isRed = @($red | Where-Object { $_.EndsWith(".$($test.Method) failed") }).Count -gt 0
        if ($seen.Count -eq 0 -and -not $isRed) { $incomplete.Add("$($test.Class).$($test.Method) was found but did not run") }
    }

    if ($exit -ne 0 -and $failures -eq 0) { $incomplete.Add("dotnet test ended with exit $exit without a red test") }
}

function Invoke-PythonTest($repo, $tests, $interpreter, $red, $incomplete) {
    if (-not (Get-Command $interpreter -CommandType Application -ErrorAction SilentlyContinue)) {
        $incomplete.Add("'$interpreter' does not start, so no Python test ran")
        return
    }
    $env:PYTHONPATH = Join-Path $repo 'tools\ui-assets\tests\acceptance'
    foreach ($test in $tests) {
        $relative = $test.Path.Substring($repo.Length).TrimStart('\')
        Write-Host "== $relative"
        Push-Location -LiteralPath $repo
        try { $output = @(Invoke-Program $interpreter @('-B', $test.Path)) }
        finally { Pop-Location }
        $exit = $script:programExit

        $report = $output | Where-Object { $_ -cmatch '^acceptance: ran (\d+), failed (\d+), skipped (\d+)$' } | Select-Object -Last 1
        if ($exit -eq 3) { $incomplete.Add("$relative was skipped") }
        elseif ($exit -ne 0) { $red.Add("$relative failed (exit $exit)") }
        elseif (-not $report -or $report -cnotmatch '^acceptance: ran [1-9]\d*, failed 0, skipped 0$') {
            $incomplete.Add("$relative ended without reporting a passed test")
        }
    }
}

function Invoke-Acceptance {
    $wanted = @($Ids | Where-Object { $null -ne $_ } | Select-Object -Unique)
    $bad = @($wanted | Where-Object { $_ -cnotmatch '^R[0-9]{3}\z' })
    if ($wanted.Count -eq 0 -or $bad.Count -gt 0) {
        if ($bad.Count -gt 0) { Write-Host "acceptance: not a requirement id: $($bad -join ', ')" }
        Write-Host 'usage: tools\dev\acceptance.ps1 <id>... [-Python <exe>] [-WaitMinutes 10] [-List] [-Root <folder>]   (id: R012)'
        return 2
    }

    $repo = if ($Root) { $Root } else { Join-Path $PSScriptRoot '..\..' }
    $repo = (Resolve-Path -LiteralPath $repo).ProviderPath.TrimEnd('\')
    $interpreter = $Python
    if (-not $interpreter) {
        $venv = Join-Path $repo '.venv\Scripts\python.exe'
        $interpreter = if (Test-Path -LiteralPath $venv) { $venv } else { 'python' }
    }

    $red = New-Object System.Collections.Generic.List[string]
    $incomplete = New-Object System.Collections.Generic.List[string]
    $csharp = @(Find-CSharpTest (Join-Path $repo 'dream.Tests\Acceptance') $wanted $incomplete)
    $pythons = @(Find-PythonTest (Join-Path $repo 'tools\ui-assets\tests\acceptance') $wanted $incomplete)
    $carried = @(@($csharp) + @($pythons) | ForEach-Object { $_.Ids })
    $missing = @($wanted | Where-Object { $carried -cnotcontains $_ })

    if ($List) {
        foreach ($test in $csharp) { Write-Host "$($test.Ids -join ',')  $($test.Space).$($test.Class).$($test.Method)" }
        foreach ($test in $pythons) { Write-Host "$($test.Ids -join ',')  $($test.Path.Substring($repo.Length).TrimStart('\'))" }
    }
    else {
        $env:DREAM_ACCEPTANCE = '1'
        if ($csharp.Count -gt 0) {
            # Only C# tests start a suite, so only they wait, and they wait before anything runs.
            $deadline = (Get-Date).AddMinutes([Math]::Max(0, $WaitMinutes))
            if (-not (Wait-ForTestHost $deadline)) { return 3 }
            $asked = @($csharp | ForEach-Object { $_.Ids } | Select-Object -Unique)
            Invoke-CSharpTest $repo $csharp $asked $deadline $red $incomplete
            if ($script:busy) { return 3 }
        }
        if ($pythons.Count -gt 0) { Invoke-PythonTest $repo $pythons $interpreter $red $incomplete }
    }

    foreach ($id in $missing) { Write-Host "acceptance: no test for $id" }
    foreach ($line in $red) { Write-Host "acceptance: $line" }
    foreach ($line in $incomplete) { Write-Host "acceptance: $line" }
    $code = if ($red.Count -gt 0 -or $missing.Count -gt 0) { 1 } elseif ($incomplete.Count -gt 0) { 4 } else { 0 }
    if (-not $List) { Write-Host "acceptance: $($wanted -join ' '): exit $code" }
    return $code
}

# The variables set for the tests must not stay in the shell that called the script.
$names = 'DREAM_ACCEPTANCE', 'PYTHONPATH', 'PATH', 'DOTNET_CLI_UI_LANGUAGE', 'MSBUILDDISABLENODEREUSE', 'DOTNET_CLI_USE_MSBUILD_SERVER', 'UseSharedCompilation'
$saved = @{}
foreach ($name in $names) { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
$code = 4
$script:busy = $false
try {
    $env:DOTNET_CLI_UI_LANGUAGE = 'en'
    $env:MSBUILDDISABLENODEREUSE = '1'
    $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
    $env:UseSharedCompilation = 'false'
    $code = Invoke-Acceptance
}
catch {
    # An error of the script itself never reads as success.
    Write-Host "acceptance: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
    $code = 4
}
finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
}
exit $code
