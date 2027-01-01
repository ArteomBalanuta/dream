# What capture.ps1 makes of the wear:, act: and crowd: steps. Apart from it, so that it is tested without
# starting the game.

# The log lines of the three steps. The space after the name keeps actorbox and actorclip out.
function Get-GearStepLines([string[]]$Lines) {
    return @($Lines | Where-Object { $_ -match '^\[hud-capture\] (wear|act|crowd) ' })
}

# The lines of the steps that were refused.
function Get-FailedGearLines([string[]]$Lines) {
    return @($Lines | Where-Object { $_ -match '^\[hud-capture\] (wear|act|crowd) failed: ' })
}

# 1 timeout or no PNG, else 3 a dev step failed (unless forgiven), else 4 a gear step failed, else 0.
function Get-CaptureExitCode([bool]$TimedOut, [int]$Pngs, [int]$DevFailed, [bool]$AllowDevErrors, [int]$GearFailed) {
    if ($TimedOut -or $Pngs -eq 0) { return 1 }
    if ($DevFailed -gt 0 -and -not $AllowDevErrors) { return 3 }
    if ($GearFailed -gt 0) { return 4 }
    return 0
}
