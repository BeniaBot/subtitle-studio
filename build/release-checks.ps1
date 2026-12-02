# ASCII only.  Release checks in ONE background process - nobody needs to watch it (saves tokens: waiting costs nothing).
#
#   Before publishing:   powershell -NoProfile -ExecutionPolicy Bypass -File build\release-checks.ps1 -Version 0.8.49 [-Sweep]
#   After publishing:    powershell -NoProfile -ExecutionPolicy Bypass -File build\release-checks.ps1 -Version 0.8.49 -After -From v0.8.48
#
# Run it from Claude with run_in_background and read only D:\Claude\_ss-release\<Version>\summary.txt at the end
# (one short line per step: "== name: exit N (minutes)" plus the last lines of its log). Full logs sit next to it.
#  - Before: build, installer, test-all, test-real-open, [real-sweep video + audio], readme-shots he+en, test-slim-update.
#    -Sweep only when code that builds ffmpeg commands for files changed (Ff, DlgTools, CutPlan, DlgExport args, Player).
#  - After: test-update (the live release) and test-upgrade-real from the previous tag.
# Traps it already avoids: cmd /c needs the FULL path of build.cmd; a helper named "PS" is the Get-Process alias.
# Never closes Binyamin's installed Subtext - only copies running from this repo's dist.
#  - Quick: build, installer, test-real-open and the gz check only - for a release whose packages already ran green on the same code
#    (Binyamin, 2.12.2026: "can we skip the checks this time?" - a UI-only change). Still run -After when published.
param([Parameter(Mandatory = $true)][string]$Version, [switch]$Sweep, [switch]$After, [string]$From = '', [switch]$Quick)
$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent $PSScriptRoot
$out = Join-Path 'D:\Claude\_ss-release' $Version
New-Item -ItemType Directory -Force $out | Out-Null
$sum = Join-Path $out ($(if ($After) { 'after.txt' } else { 'summary.txt' }))
Set-Content $sum ("start " + (Get-Date -Format 'HH:mm:ss')) -Encoding utf8

function Write-Note($s) { Add-Content $sum $s -Encoding utf8 }

function Invoke-Step($name, $exe, [string[]]$argv, $minutes) {
    $log = Join-Path $out ($name + '.log'); $err = Join-Path $out ($name + '.err')
    $t0 = Get-Date
    $p = Start-Process -FilePath $exe -ArgumentList $argv -WorkingDirectory $repo -NoNewWindow -PassThru `
        -RedirectStandardOutput $log -RedirectStandardError $err
    $null = $p.Handle
    if (-not $p.WaitForExit($minutes * 60000)) { try { $p.Kill() } catch {} ; $code = 'TIMEOUT' } else { $p.WaitForExit(); $code = $p.ExitCode }
    Write-Note ("== " + $name + ": exit " + $code + " (" + [math]::Round(((Get-Date) - $t0).TotalMinutes, 1) + " min)")
    $tail = @(Get-Content $log -Tail 12 -ErrorAction SilentlyContinue) + @(Get-Content $err -Tail 6 -ErrorAction SilentlyContinue)
    foreach ($l in $tail) { if ($l.Trim()) { Write-Note ("   " + $l) } }
    return $code
}

function Invoke-Suite($name, $script, [string[]]$more, $minutes) {
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $repo $script)) + $more
    return Invoke-Step $name 'powershell.exe' $a $minutes
}

function Stop-DistCopies {
    Get-Process Subtext -ErrorAction SilentlyContinue | Where-Object { $_.Path -like ($repo + '\dist\*') } | Stop-Process -Force
}

if ($After) {
    if ($From -eq '') { Write-Note 'STOP: -After needs -From vX.Y.Z (the previous release)'; exit 2 }
    Invoke-Suite 'update' 'build\test-update.ps1' @() 10 | Out-Null
    Invoke-Suite 'upgrade-real' 'build\test-upgrade-real.ps1' @('-From', $From) 30 | Out-Null
    Write-Note ("end " + (Get-Date -Format 'HH:mm:ss'))
    exit 0
}

Stop-DistCopies
$b = Invoke-Step 'build' 'cmd.exe' @('/c', (Join-Path $repo 'build.cmd')) 20
if ($b -ne 0) { Write-Note 'STOP: build failed'; exit 1 }
Invoke-Step 'installer' 'cmd.exe' @('/c', (Join-Path $repo 'build\make-installer.cmd')) 10 | Out-Null
Write-Note ("dist: " + ((Get-ChildItem (Join-Path $repo 'dist') | ForEach-Object { $_.Name + ' ' + $_.Length }) -join ' | '))

if (-not $Quick) { Invoke-Suite 'test-all' 'build\test-all.ps1' @() 120 | Out-Null }
Invoke-Suite 'real-open' 'build\test-real-open.ps1' @() 10 | Out-Null
Stop-DistCopies
if ($Sweep) {
    Invoke-Suite 'sweep-video' 'build\real-sweep.ps1' @('-List', 'D:\Claude\_ss-sweep\list.txt', '-Tools', '-Out', (Join-Path $out 'sweep-video')) 90 | Out-Null
    Invoke-Suite 'sweep-audio' 'build\real-sweep.ps1' @('-List', 'D:\Claude\_ss-sweep\list-audio.txt', '-Tools', '-Out', (Join-Path $out 'sweep-audio')) 60 | Out-Null
}
if (-not $Quick) {
    Invoke-Suite 'shots-he' 'build\readme-shots.ps1' @('-Out', (Join-Path $out 'readme')) 10 | Out-Null
    Invoke-Suite 'shots-en' 'build\readme-shots.ps1' @('-Lang', 'en', '-Out', (Join-Path $out 'readme')) 10 | Out-Null
    Stop-DistCopies
    Invoke-Suite 'slim-update' 'build\test-slim-update.ps1' @('-Rebuild') 60 | Out-Null
}

# the three release files must come from one build: the gz is the app part at the start of Subtext.exe
$gz = @(Get-ChildItem (Join-Path $repo 'dist') -Filter 'Subtext-app-update-*.gz')
if ($gz.Count -eq 1) {
    $ms = New-Object IO.MemoryStream
    $gs = New-Object IO.Compression.GZipStream([IO.File]::OpenRead($gz[0].FullName), [IO.Compression.CompressionMode]::Decompress)
    $gs.CopyTo($ms); $gs.Dispose()
    $app = $ms.ToArray(); $exe = [IO.File]::ReadAllBytes((Join-Path $repo 'dist\Subtext.exe'))
    $same = $exe.Length -gt $app.Length
    for ($i = 0; $same -and $i -lt $app.Length; $i++) { if ($app[$i] -ne $exe[$i]) { $same = $false } }
    Write-Note ("gz matches Subtext.exe: " + $same)
} else { Write-Note ("!! expected one update gz in dist, found " + $gz.Count) }
Get-ChildItem (Join-Path $repo 'dist') -File | ForEach-Object { Write-Note ("sha " + $_.Name + " " + (Get-FileHash $_.FullName -Algorithm SHA256).Hash) }
Write-Note ("end " + (Get-Date -Format 'HH:mm:ss'))
