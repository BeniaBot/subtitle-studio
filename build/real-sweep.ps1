# real-sweep.ps1 - כל מסלולי המדיה של התוכנה על קבצים אמיתיים מהמחשב, והבדיקה
# של **מה שיצא**, לא רק ״לא קרס״.
#
# הבדיקות האחרות רצות על test.mp4 אחד שנוצר במעבדה. כאן: MKV עם opus, ‏MOV עם
# PCM של 24 ביט, ‏AVI ישן, ‏WMA, ‏WAV ב-ADPCM, ‏MP3 עם תמונת עטיפה. העבודות נבנות
# **בחלונות עצמם** (ExportVideoDlg/ToolRunDlg.BuildJob, ובחיתוך CutPlan כמו שהחלון בונה), כך שנבדקת הפקודה
# שהתוכנה באמת מריצה - ושום חלון לא נפתח מול המשתמש.
#
#   real-sweep.ps1 -List files.txt [-Tools] [-Out dir] [-Ffmpeg path]
# ‏-Tools מריץ גם את כל כלי המדיה על כל קובץ (איטי). הפלט: שורה לכל בדיקה,
# ‏OK או BAD עם הסבר, וקבצים ב-D:\Claude\_ss-sweep (ליד המאגר, לא ב-C: סבב אחד הגיע ל-9GB). מקור לא נכתב לעולם.
param([Parameter(Mandatory = $true)][string]$List, [switch]$Tools, [string]$Out = '', [string]$Ffmpeg = '', [string]$Match = '')
# ‏-Match ״המרת|GIF״ (1.12.2026): רק הכלים שהשם שלהם מתאים, בלי שאר השלבים (פס קול, צריבה, חיתוך) - לבדיקה ממוקדת של כלי אחד
$ErrorActionPreference = 'Stop'
$env:SUBSTUDIO_TEST = '1'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'dist\Subtext.exe')))
$ST = [Reflection.BindingFlags]'NonPublic,Public,Static'
$IN = [Reflection.BindingFlags]'NonPublic,Public,Instance'
function TY($n) { return $asm.GetType("SubtitleStudio.$n") }
function NewOf($n, $argv) { return [Activator]::CreateInstance((TY $n), $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, $argv, $null) }
function Pack { $a = New-Object object[] $args.Count; for ($i = 0; $i -lt $args.Count; $i++) { $a[$i] = $args[$i] }; return ,$a }
function Pk { $a = New-Object object[] $args.Count; for ($i = 0; $i -lt $args.Count; $i++) { $v = $args[$i]; if ($null -ne $v) { $v = $v.psobject.BaseObject }; $a[$i] = $v }; return ,$a }
function CutSecs($spec) {
    $T = TY 'CutSection'; $l = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($T)); $id = 1
    foreach ($x in $spec) { $c = [Activator]::CreateInstance($T); $c.Id = $id++; $c.A = [long]$x[0]; $c.B = [long]$x[1]; $c.Keep = [bool]$x[2]; [void]$l.Add($c) }
    return ,$l
}
(TY 'Theme').GetField('Scale', $ST).SetValue($null, [float]1.25)
[void](TY 'Runtime').GetMethod('Prepare', $ST).Invoke($null, @())
# ‏-Ffmpeg: מנוע אחר מזה שבתוכנה - כדי להשוות מנוע ישן לחדש על אותם קבצים, באותה בנייה (8.10: ‏9.0.1 מול 9.0.2)
if ($Ffmpeg) { (TY 'Ff').GetField('_exe', $ST).SetValue($null, $Ffmpeg); Write-Host ('engine: ' + $Ffmpeg) }
$ffexe = (TY 'Ff').GetProperty('Exe', $ST).GetValue($null, $null)
if (-not $Out) { $Out = Join-Path (Split-Path $root -Parent) '_ss-sweep' }
New-Item -ItemType Directory -Force $Out | Out-Null

$script:ok = 0; $script:bad = 0
$results = New-Object Collections.ArrayList
function Rep($file, $what, $good, $detail) {
    if ($good) { $script:ok++ } else { $script:bad++ }
    $tag = if ($good) { 'OK ' } else { 'BAD' }
    Write-Host ('  {0} {1,-28} {2}' -f $tag, $what, $detail) -ForegroundColor $(if ($good) { 'Gray' } else { 'Red' })
    [void]$results.Add([pscustomobject]@{ File = $file; What = $what; Ok = [bool]$good; Detail = $detail })
}

function Probe($p) { return (TY 'Ff').GetMethod('ProbeFile', $ST).Invoke($null, @([string]$p)) }
function RunJob($job, [int]$timeoutSec = 900) {
    # ‏[void]: קריאה שמחזירה null פולטת null לצינור, והפונקציה החזירה מערך - שנקרא כשגיאה
    [void](TY 'Ff').GetMethod('RunJob', $ST).Invoke($null, (Pack $job))
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while (-not $job.Done) { Start-Sleep -Milliseconds 200; if ($sw.Elapsed.TotalSeconds -gt $timeoutSec) { $job.Cancel(); Start-Sleep 1; return 'timeout' } }
    if ($job.Succeeded) { return '' }
    $log = $job.Log.ToString(); $lines = @($log -split "`n" | Where-Object { $_.Trim() } | Select-Object -Last 3)
    return ($lines -join ' | ')
}
function Streams($mi, $type) { return @($mi.Streams | Where-Object { $_.Type -eq $type }) }
function Near([double]$a, [double]$b, [double]$tol) { return [Math]::Abs($a - $b) -le $tol }

# פריים מקובץ, מוקטן ל-320 ברוחב, לקובץ PNG
function Frame($path, [double]$sec, $png) {
    $so = ''; $se = ''
    # **לפי מספר הפריים מתחילת הסרטון, לא לפי זמן.** קפיצה לפני הקלט ב-TS נחתה 4 שניות אחרי (נמדד על b.ts), ואחרי הקלט -
    # פריים אחד הצידה (המקור מתחיל ב-1.48, הצרוב ב-0.04). בסרטון שהתמונה בו זזה כל פריים, ״diff top״ יצא 17-23 והצריבה
    # ״נכשלה״ - והיא הייתה תקינה (נבדק בעין, 0.8.11). מפענח מההתחלה; הצריבה נבדקת רק עד 400 שניות.
    $n = [int][Math]::Round($sec * 25)
    $args2 = '-hide_banner -y -i "' + $path + '" -vf "fps=25,select=eq(n\,' + $n + '),scale=320:-2" -frames:v 1 "' + $png + '"'
    $argv = New-Object object[] 5; $argv[0] = $ffexe; $argv[1] = $args2; [void](TY 'Ff').GetMethod('RunSync', $ST).Invoke($null, $argv)
    return (Test-Path $png)
}
# ממוצע ההפרש בין שני פריימים בשליש התחתון ובשליש העליון
function BottomDiff($pngA, $pngB) {
    $a = [Drawing.Bitmap]::FromFile($pngA); $b = [Drawing.Bitmap]::FromFile($pngB)
    try {
        $w = [Math]::Min($a.Width, $b.Width); $h = [Math]::Min($a.Height, $b.Height)
        $top = 0.0; $bot = 0.0; $nt = 0; $nb = 0
        for ($y = 0; $y -lt $h; $y += 2) { for ($x = 0; $x -lt $w; $x += 2) {
            $ca = $a.GetPixel($x, $y); $cb = $b.GetPixel($x, $y)
            $d = [Math]::Abs($ca.R - $cb.R) + [Math]::Abs($ca.G - $cb.G) + [Math]::Abs($ca.B - $cb.B)
            if ($y -gt $h * 0.62) { $bot += $d; $nb++ } elseif ($y -lt $h * 0.38) { $top += $d; $nt++ }
        } }
        return @(($top / [Math]::Max(1, $nt)), ($bot / [Math]::Max(1, $nb)))
    } finally { $a.Dispose(); $b.Dispose() }
}

$files = @([IO.File]::ReadAllLines($List, [Text.Encoding]::UTF8) | Where-Object { $_.Trim() -and -not $_.StartsWith('#') })
$extraAudio = $null; $extraVideo = $null
foreach ($f in $files) { $m = Probe $f; if (-not $extraAudio -and $m.HasAudio -and -not $m.HasVideo) { $extraAudio = $f }; if (-not $extraVideo -and $m.HasVideo -and $m.DurationSec -lt 120) { $extraVideo = $f } }

$n = 0
foreach ($f in $files) {
    $n++
    $name = [IO.Path]::GetFileName($f)
    Write-Host ''
    Write-Host ("[{0}/{1}] {2}" -f $n, $files.Count, $f) -ForegroundColor Cyan
    $tag = 'f' + $n
    try { $mi = Probe $f } catch { Rep $name 'probe' $false $_.Exception.InnerException.Message; continue }
    $dur = $mi.DurationSec
    $vid = $mi.FirstVideo() -ne $null
    Rep $name 'probe' ($dur -gt 0) ('{0:0.0}s video={1} audio={2} {3}x{4}' -f $dur, $vid, $mi.HasAudio, $mi.Width, $mi.Height)
    if ($dur -le 0) { continue }

    # ---- פס הקול ----
    if ($mi.HasAudio -and -not $Match) {
        $wf = NewOf 'Waveform' @()
        $wf.Build($f, [long]$mi.DurationMs)
        $sw = [Diagnostics.Stopwatch]::StartNew()
        while (-not $wf.Ready -and -not $wf.Failed -and $sw.Elapsed.TotalSeconds -lt 300) { Start-Sleep -Milliseconds 200 }
        $filled = 0; $last = 0
        for ($i = 0; $i -lt $wf.Peak.Length; $i++) { if ($wf.Peak[$i] -gt 6) { $filled++; $last = $i } }
        $lastSec = $last * 10 / 1000.0
        $cover = $filled / [Math]::Max(1, $wf.Peak.Length)
        Rep $name 'waveform' ($wf.Ready -and $cover -gt 0.05 -and $lastSec -gt $dur * 0.8) ('{0:0.0}s  ready={1} failed={2} sound in {3:P0} of buckets, last sound at {4:0.0}s of {5:0.0}s' -f $sw.Elapsed.TotalSeconds, $wf.Ready, $wf.Failed, $cover, $lastSec, $dur)
    }

    # ---- כתוביות לדוגמה: שלוש, ב-20%, 50% ו-80% ----
    $doc = NewOf 'Doc' @()
    $cues = (TY 'Doc').GetField('Cues', $IN).GetValue($doc)
    $texts = @('שלום, זו כתובית ראשונה', 'Second line in English', 'והשלישית: ״מירכאות״ ו-100%')
    $times = @(0.2, 0.5, 0.8) | ForEach-Object { [long]($dur * 1000 * $_) }
    for ($i = 0; $i -lt 3; $i++) { [void]$cues.Add((NewOf 'Cue' @([long]$times[$i], [long]($times[$i] + [Math]::Min(2500, $dur * 100)), [string]$texts[$i]))) }
    $style = NewOf 'SubStyle' @()

    # מעל 1080p הצריבה איטית פי 5 מהזמן האמיתי (נמדד: 804 שניות לקליפ 4K של 142) - לא בכל סבב
    $big = $mi.Width * $mi.Height -gt 2200000
    if ($vid -and $dur -le 400 -and -not $big -and -not $Match) {
        # ---- צריבה ----
        $dlg = NewOf 'ExportVideoDlg' @($null, $doc, $mi, $style, [long]-1, [long]-1)
        $o = Join-Path $Out ($tag + '-burn.mp4')
        $job = $dlg.GetType().GetMethod('BuildJob', $IN).Invoke($dlg, @([string]$o)); $dlg.Dispose(); $o = $job.OutputPath
        $sw = [Diagnostics.Stopwatch]::StartNew(); $err = RunJob $job
        if ($err) { Rep $name 'burn' $false $err }
        else {
            $mo = Probe $o
            $okDur = Near $mo.DurationSec $dur ([Math]::Max(0.6, $dur * 0.01))
            $okA = ($mo.HasAudio -eq $mi.HasAudio)
            # הכתובית באמת בתמונה: באמצע הכתובית השנייה השליש התחתון שונה מהמקור, והעליון לא.
            # באמצע באמת: עד 9.10 ״+800ms״, ובקובץ של 8 שניות הכתובית נגמרת בדיוק שם - ״אין כתובית״ בארבעה סוגים תקינים
            $t = ($times[1] + [Math]::Min(2500, $dur * 100) / 2) / 1000.0
            $pa = Join-Path $Out ($tag + '-src.png'); $pb = Join-Path $Out ($tag + '-out.png')
            $fa = Frame $f $t $pa; $fb = Frame $o $t $pb
            $d = if ($fa -and $fb) { BottomDiff $pa $pb } else { @(-1, -1) }
            # נבדק בעין (24.9): בקובץ 4K מוקטן ל-320 הכתובית תופסת מעט, וההפרש 4-8. הסף נמוך בהתאם.
            $okSub = $d[1] -gt 3 -and $d[1] -gt $d[0] * 2.5
            Rep $name 'burn' ($okDur -and $okA -and $okSub) ('{0:0}s  dur {1:0.00}/{2:0.00}  audio {3}  diff top {4:0.0} bottom {5:0.0}' -f $sw.Elapsed.TotalSeconds, $mo.DurationSec, $dur, $mo.HasAudio, $d[0], $d[1])
        }
    }

    if (-not $vid -and $mi.HasAudio -and $dur -le 400 -and -not $Match) {
        # ---- קובץ קול: סרט עם הכתוביות על רקע (0.8.48; עד אז הצריבה נכשלה) ----
        $dlg = NewOf 'ExportVideoDlg' @($null, $doc, $mi, $style, [long]-1, [long]-1)
        $cbg = $dlg.GetType().GetField('_bg', $IN).GetValue($dlg)
        for ($bi = 0; $bi -lt $cbg.Items.Count; $bi++) {
            $cbg.SelectedIndex = $bi
            if ($bi -eq $cbg.Items.Count - 1) { $dlg.GetType().GetField('_bgFile', $IN).GetValue($dlg).Text = (Join-Path (Split-Path $root -Parent) '_ss-sweep\media\cover.png') }
            $o = Join-Path $Out ($tag + '-movie' + $bi + '.mp4')
            $job = $dlg.GetType().GetMethod('BuildJob', $IN).Invoke($dlg, @([string]$o)); $o = $job.OutputPath
            $sw = [Diagnostics.Stopwatch]::StartNew(); $err = RunJob $job
            if ($err) { Rep $name ('movie ' + $bi) $false $err; continue }
            $mo = Probe $o
            # הכתובית בזמנה, ובלי כתובית לפניה
            $t = ($times[1] + [Math]::Min(2500, $dur * 100) / 2) / 1000.0
            $pa = Join-Path $Out ($tag + '-mv-a.png'); $pb = Join-Path $Out ($tag + '-mv-b.png')
            $fa = Frame $o ($times[1] / 1000.0 - [Math]::Min(0.5, $dur * 0.1)) $pa; $fb = Frame $o $t $pb
            $d = if ($fa -and $fb) { BottomDiff $pa $pb } else { @(-1, -1) }
            $good = (Near $mo.DurationSec $dur ([Math]::Max(0.6, $dur * 0.01))) -and $mo.HasAudio -and $mo.Width -eq 1920 -and $mo.Height -eq 1080 -and $d[1] -gt 1.5 -and $d[0] -lt 0.5
            Rep $name ('movie ' + $bi) $good ('{0:0}s  dur {1:0.00}/{2:0.00}  {3}x{4} audio {5}  diff top {6:0.0} bottom {7:0.0}  {8:N0} KB  "{9}"' -f $sw.Elapsed.TotalSeconds, $mo.DurationSec, $dur, $mo.Width, $mo.Height, $mo.HasAudio, $d[0], $d[1], ((Get-Item $o).Length / 1KB), $cbg.Text)
        }
        $dlg.Dispose()
    }

    if ($vid -and -not $Match) {
        # ---- ערוץ כתוביות נפרד, ל-MP4 ול-MKV ----
        foreach ($ext in '.mp4', '.mkv') {
            $dlg = NewOf 'ExportVideoDlg' @($null, $doc, $mi, $style, [long]-1, [long]-1)
            [void]$dlg.GetType().GetMethod('SetMode', $IN).Invoke($dlg, @($false))
            $o = Join-Path $Out ($tag + '-soft' + $ext)
            $job = $dlg.GetType().GetMethod('BuildJob', $IN).Invoke($dlg, @([string]$o)); $dlg.Dispose(); $o = $job.OutputPath
            $err = RunJob $job
            if ($err) { Rep $name ('soft ' + $ext) $false $err; continue }
            $mo = Probe $o
            $subs = Streams $mo 'subtitle'
            # מחלצים בחזרה ובודקים שהטקסט שרד, כולל העברית והמירכאות
            $srt = Join-Path $Out ($tag + '-back' + $ext + '.srt')
            $so = ''; $se = ''
            $argv = New-Object object[] 5; $argv[0] = $ffexe; $argv[1] = ('-hide_banner -y -i "' + $o + '" -map 0:s:0 "' + $srt + '"'); [void](TY 'Ff').GetMethod('RunSync', $ST).Invoke($null, $argv)
            $back = if (Test-Path $srt) { [IO.File]::ReadAllText($srt, [Text.Encoding]::UTF8) } else { '' }
            $allText = ($texts | Where-Object { $back.Contains($_) }).Count
            Rep $name ('soft ' + $ext) ($subs.Count -ge 1 -and $allText -eq 3 -and (Near $mo.DurationSec $dur 1.0)) ('subtitle streams {0} ({1})  texts back {2}/3  dur {3:0.00}/{4:0.00}' -f $subs.Count, (($subs | ForEach-Object { $_.Codec + ':' + $_.Language }) -join ','), $allText, $mo.DurationSec, $dur)
        }

    }

    # ---- חיתוך: חלון הקטעים. העבודה נבנית כמו ש-CutDlg.OnOk בונה אותה (CutPlan.Kept/FinalPath/BuildJob) ----
    # לשמור קטע (מהיר ומדויק), להסיר קטע, ושני קטעים לשמירה עם הסרה בתוך הראשון. קובץ קול - תמיד העתקה, באותו פורמט.
    if ($dur -le 400 -and -not $big -and -not $Match) {
        $D = [long]$mi.DurationMs
        $a = [long]($D * 0.3); $b = [long]($D * 0.3 + [Math]::Min(8000, $D / 4))
        $c0 = [long]($D * 0.6); $c1 = [long]($D * 0.6 + [Math]::Min(6000, $D / 5))
        $r0 = [long]($a + ($b - $a) / 4); $r1 = [long]($a + ($b - $a) / 2)
        $plans = @(
            @{ n = 'fast';  fast = $true;  spec = @(,@($a, $b, $true));                                 want = ($b - $a) },
            @{ n = 'exact'; fast = $false; spec = @(,@($a, $b, $true));                                 want = ($b - $a) },
            @{ n = 'cut';   fast = $false; spec = @(,@($a, $b, $false));                                want = ($D - ($b - $a)) },
            @{ n = 'multi'; fast = $false; spec = @(@($a, $b, $true), @($r0, $r1, $false), @($c0, $c1, $true)); want = (($b - $a) - ($r1 - $r0) + ($c1 - $c0)) })
        foreach ($pl in $plans) {
            if ($pl.n -eq 'exact' -and -not $vid) { continue }        # בקובץ קול אין מצב מדויק - תמיד העתקה
            $secs = CutSecs $pl.spec
            $kept = (TY 'CutPlan').GetMethod('Kept', $ST).Invoke($null, (Pk $secs $D))
            $items = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($kept.GetType()))
            [void]$items.Add($kept)
            $o = (TY 'CutPlan').GetMethod('FinalPath', $ST).Invoke($null, (Pk $mi ([string](Join-Path $Out ($tag + '-trim-' + $pl.n + [IO.Path]::GetExtension($f)))) ([bool]$pl.fast)))
            $outs = New-Object 'Collections.Generic.List[string]'; $outs.Add($o)
            $job = (TY 'CutPlan').GetMethod('BuildJob', $ST).Invoke($null, (Pk $mi $items $outs ([bool]$pl.fast)))
            $err = RunJob $job
            if ($err) { Rep $name ('trim ' + $pl.n) $false $err; continue }
            $mo = Probe $o
            $want = $pl.want / 1000.0
            # חיתוך מהיר מתחיל בפריים המפתח שלפני: עד כמה שניות יותר - זה מה שהחלון מזהיר עליו.
            # העתקה של קול: כל חיבור מוסיף פריים (MP3 - ‏26ms), ובקובץ ארוך התחילה מעוגלת לפריים
            $tol = if ($pl.fast -and $vid) { 10.0 } else { 0.6 }
            $okD = ($mo.DurationSec -ge $want - 0.6) -and ($mo.DurationSec -le $want + $tol)
            # העתקה - אותו פורמט (בשם שאפשר לכתוב: ‎.divx‎ הוא AVI); קידוד מחדש בכוונה (‏AMR, ‏DTS ל-M4A) - לא נדרש
            $copies = (TY 'CutPlan').GetMethod('Copies', $ST).Invoke($null, (Pk $mi ([bool]$pl.fast)))
            $wext = (TY 'Burn').GetMethod('WritableExt', $ST).Invoke($null, (Pk ([IO.Path]::GetExtension($f)) (-not $vid)))
            $sameFmt = $vid -or -not $copies -or ([IO.Path]::GetExtension($o) -eq $wext)
            Rep $name ('trim ' + $pl.n) ($okD -and $sameFmt -and (($mo.FirstVideo() -ne $null) -eq $vid) -and $mo.HasAudio -eq $mi.HasAudio) ('dur {0:0.00} want {1:0.00}  video {2} audio {3}  {4}' -f $mo.DurationSec, $want, ($mo.FirstVideo() -ne $null), $mo.HasAudio, [IO.Path]::GetFileName($o))
        }
    }

    # ---- כלי המדיה ----
    if ($Tools) {
        $all = (TY 'MediaTools').GetMethod('All', $ST).Invoke($null, @())
        $a = [long]($dur * 1000 * 0.3); $b = [long]($dur * 1000 * 0.3 + [Math]::Min(6000, $dur * 200))
        $ti = 0
        foreach ($tool in $all) {
            $ti++
            $tn = $tool.Name
            if ($tool.NeedsVideo -and -not $vid) { continue }
            if ($Match -and $tn -notmatch $Match) { continue }
            # כלי עם דרכים (״הקטנת הקובץ״) - הדרכים עצמן ברשימה, כל אחת נבדקת ככלי
            if ($null -ne $tool.Modes) { continue }
            # ״המרת פורמט״ - חלון משלו (1.12.2026): **כל פורמט** - וידאו (מהיר כשאפשר, והמרה מלאה) ורק הקול (כמו המקור, וקטן; בסרטון - על
            # הקטע המסומן), דרך BuildJob של החלון; ובודקים מה יצא: הקודק, האורך, הערוצים, ושקובץ קול לא נהיה ״סרט״
            if ($tn -eq (TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null).Invoke($null, @('המרת פורמט'))) {
                $cases = New-Object System.Collections.ArrayList
                if ($vid) { for ($fi = 0; $fi -lt 6; $fi++) { [void]$cases.Add(@($false, $fi, 0)); [void]$cases.Add(@($false, $fi, 1)) } }
                if ($mi.HasAudio) { for ($fi = 0; $fi -lt 6; $fi++) { [void]$cases.Add(@($true, $fi, 0)); [void]$cases.Add(@($true, $fi, 3)) } }
                $vExpect = @('h264', '', 'vp9', 'h264', 'mpeg4', 'wmv2'); $aExpect = @('mp3', 'aac|alac', 'pcm_s16le', 'flac', 'vorbis|opus', 'opus')
                $seen = @{}
                foreach ($cs in $cases) {
                    $cd = NewOf 'ConvertDlg' @($null, $mi, $a, $b, [int]-1)
                    [void]$cd.GetType().GetMethod('Pick', $IN).Invoke($cd, @([bool]$cs[0], [int]$cs[1]))
                    $q = $cd.GetType().GetField('_qual', $IN).GetValue($cd)
                    $qv = [Windows.Forms.Control].GetMethod('GetState', $IN)
                    $qOn = [bool]$qv.Invoke($q, @([int]2))
                    if (-not $cs[0] -and -not $qOn -and $cs[2] -eq 0) { $cd.Dispose(); continue }        # אי אפשר להעתיק - רק המרה מלאה
                    if ($qOn -and $q.Items.Count -gt $cs[2]) { $q.SelectedIndex = [int]$cs[2] }
                    $ext = [string]$cd.GetType().GetProperty('Ext', $IN).GetValue($cd, $null)
                    $copy = [bool]$cd.GetType().GetProperty('Copy', $IN).GetValue($cd, $null)
                    $key = "$($cs[0])$ext$copy$($cs[2])"; if ($seen[$key]) { $cd.Dispose(); continue }; $seen[$key] = 1
                    $label = 'convert ' + $(if ($cs[0]) { 'audio' } else { 'video' }) + ' ' + $ext + $(if ($cs[0]) { ' q' + $cs[2] } elseif ($copy) { ' copy' } else { ' full' })
                    $blocked = $cd.GetType().GetProperty('Blocked', $IN).GetValue($cd, $null)
                    if ($blocked) { Rep $name $label ((-not $vid) -and $blocked -match 'כבר') ('blocked: ' + $blocked); $cd.Dispose(); continue }
                    $ranged = [bool]$cd.GetType().GetProperty('RangeOn', $IN).GetValue($cd, $null)
                    $o = Join-Path $Out ($tag + '-conv-' + $(if ($cs[0]) { 'a' } else { 'v' }) + $cs[2] + $ext)
                    $job = $cd.GetType().GetMethod('BuildJob', $IN).Invoke($cd, @([string]$o)); $cd.Dispose()
                    $sw = [Diagnostics.Stopwatch]::StartNew(); $err = RunJob $job
                    if ($err) { Rep $name $label $false $err; continue }
                    if (-not (Test-Path $o) -or (Get-Item $o).Length -lt 100) { Rep $name $label $false 'no output'; continue }
                    $mo = Probe $o
                    $vs = @(Streams $mo 'video'); $as = @(Streams $mo 'audio')
                    $ratio = (Get-Item $o).Length / [double](Get-Item $f).Length
                    $want = if ($ranged) { ($b - $a) / 1000.0 } else { $dur }
                    $good = Near $mo.DurationSec $want ([Math]::Max(1.0, $want * 0.03))
                    $note = ('{0:0.0}s  dur {1:0.00} want {2:0.00}  v{3} a{4}  {5}  x{6:0.00}  {7}' -f $sw.Elapsed.TotalSeconds, $mo.DurationSec, $want, $vs.Count, $as.Count,
                             (($vs + $as | ForEach-Object { $_.Codec }) -join '/'), $ratio, [IO.Path]::GetFileName($o))
                    if (-not $good) { $note += '  !duration' }
                    if ($cs[0]) {
                        # רק הקול: בלי תמונה של ממש (עטיפה מותרת - תמונה אחת), והקודק של הפורמט
                        if ($mo.HasVideo) { $good = $false; $note += '  !has-video' }
                        if ($as.Count -lt 1 -or ($as[0].Codec -notmatch ('^(' + $aExpect[$cs[1]] + ')$') -and -not ($cs[2] -eq 0 -and $as[0].Codec -eq (Streams $mi 'audio')[0].Codec))) { $good = $false; $note += '  !codec' }
                        if ($cs[2] -eq 4 -and $as[0].Channels -ne 1) { $good = $false; $note += '  !not-mono' }
                    } else {
                        if ($vs.Count -lt 1) { $good = $false; $note += '  !no-video' }
                        elseif (-not $copy -and $vExpect[$cs[1]] -and $vs[0].Codec -ne $vExpect[$cs[1]]) { $good = $false; $note += '  !codec' }
                        elseif ($copy -and $vs[0].Codec -ne (Streams $mi 'video')[0].Codec) { $good = $false; $note += '  !copy-codec' }
                        if ($mi.HasAudio -and $as.Count -lt 1) { $good = $false; $note += '  !lost-audio' }
                        if ($vs.Count -ge 1 -and ($vs[0].Width -ne $mi.Width -or $vs[0].Height -ne $mi.Height)) { $note += ('  size {0}x{1}' -f $vs[0].Width, $vs[0].Height) }
                    }
                    Rep $name $label $good $note
                }
                continue
            }
            # ״יצירת GIF״ - חלון משלו (1.12.2026): כאן הקוד שהוא מריץ (GifMaker), בגודל הבינוני, על הקטע; ובודקים שנפתח בחזרה
            if ($null -ne $tool.OwnDialog) {
                $go = Join-Path $Out ($tag + '-tool' + $ti + '.gif')
                $gb = (TY 'GifDlg').GetField('Boxes', $ST).GetValue($null); $gr = (TY 'GifDlg').GetField('Rates', $ST).GetValue($null)
                $gsw = [Diagnostics.Stopwatch]::StartNew()
                $gres = (TY 'GifMaker').GetMethod('Make', $ST).Invoke($null, @([string]$f, [long]$a, [long]($b - $a), [int]$gb[1], [int]$gr[1], [string]$go, $null, $null, [Activator]::CreateInstance((TY 'GifOptions'))))
                $gwant = [Math]::Round(($b - $a) / 1000.0 * $gr[1])
                $gmo = if ($gres.Ok) { (TY 'Ff').GetMethod('ProbeFile', $ST).Invoke($null, @([string]$go)) } else { $null }
                Rep $name ('tool ' + $ti + ' ' + $tn) ($gres.Ok -and $gres.Width -le $gb[1] -and $gres.Height -le $gb[1] -and [Math]::Abs($gres.Frames - $gwant) -le [Math]::Max(2, $gwant * 0.1) -and $null -ne $gmo -and $gmo.HasVideo) ('{0}x{1} frames {2} want {3} {4:N1}s {5}' -f $gres.Width, $gres.Height, $gres.Frames, $gwant, $gsw.Elapsed.TotalSeconds, $gres.Error)
                continue
            }
            # קובץ קול: **כל האפשרויות** של תיבת הבחירה (המרה לכל פורמט, כל רמות הדחיסה), ו״התאמה לגודל״ בשלושה יעדים (0.8.48)
            $variants = @(-1)
            if (-not $vid) {
                if ($tn -match 'גודל קובץ') { $variants = @(1, 2, 3) }
                elseif ($tool.ParamKind -eq 2) { $d0 = NewOf 'ToolRunDlg' @($null, $tool, $mi, $a, $b, [long]($dur * 500)); $cb0 = $d0.GetType().GetField('_combo', $IN).GetValue($d0); if ($cb0) { $variants = @(0..($cb0.Items.Count - 1)) }; $d0.Dispose() }
            }
            foreach ($vr in $variants) {
            $dlg = NewOf 'ToolRunDlg' @($null, $tool, $mi, $a, $b, [long]($dur * 500))
            if (-not $vid -and $vr -ge 0 -and $tool.ParamKind -eq 2) { $cb1 = $dlg.GetType().GetField('_combo', $IN).GetValue($dlg); $cb1.SelectedIndex = $vr }
            if ($tool.ParamKind -eq 3) {
                $ff = $dlg.GetType().GetField('_fileField', $IN).GetValue($dlg)
                $other = if ($tn -match 'חיבור' -and $vid) { $extraVideo } else { $extraAudio }
                if (-not $other) { $dlg.Dispose(); continue }
                $ff.Text = $other
            }
            # ״התאמה לגודל״: יעד של חצי מהמקור (בצעדים של 5 מגה, לא פחות מ-5) - כדי שהכלי באמת יעבוד, ונבדוק שנכנס
            $slider0 = $dlg.GetType().GetField('_slider', $IN).GetValue($dlg)
            $srcMb = (Get-Item $f).Length / 1MB
            if ($tn -match 'גודל קובץ' -and $slider0 -and -not $vid) { $slider0.Value = [Math]::Round([Math]::Max($slider0.Min, $srcMb * @(0.0, 0.25, 0.5, 0.8)[$vr]), 2) }
            elseif ($tn -match 'גודל קובץ' -and $slider0) { $slider0.Value = [Math]::Max(5, [Math]::Floor($srcMb * 0.5 / 5) * 5) }
            # ״הפעלה״ כבויה (MediaTool.Block, 8.10): מותר רק כשבאמת אין מה לעשות - קובץ שכבר קטן מהיעד
            $blocked = $dlg.GetType().GetProperty('Blocked', $IN).GetValue($dlg, $null)
            if ($blocked) {
                # וכלי קול בסרט בלי קול (‏NeedsAudio, ‏0.8.10)
                $okBlock = ($tn -match 'גודל קובץ' -and $srcMb -le $slider0.Value) -or ($tn -match 'שינוי רזולוציה' -and [Math]::Min($mi.Width, $mi.Height) -le 360) -or ($tool.NeedsAudio -and -not $mi.HasAudio) -or
                    ($tn -match 'ערוץ שמע' -and (Streams $mi 'audio').Count -eq 1) -or (-not $vid -and $tn -match 'המרת פורמט|דחיסה|וואטסאפ|גודל קובץ' -and $blocked -match 'כבר')
                Rep $name ('tool ' + $ti + ' ' + $tn) $okBlock ('blocked: ' + $blocked); $dlg.Dispose(); continue
            }
            $sugg = $dlg.GetType().GetField('_out', $IN).GetValue($dlg).Text
            $o = Join-Path $Out ($tag + '-tool' + $ti + $(if ($vr -ge 0) { '-' + $vr } else { '' }) + [IO.Path]::GetExtension($sugg))
            $job = $dlg.GetType().GetMethod('BuildJob', $IN).Invoke($dlg, @([string]$o)); $o = $job.OutputPath
            $combo = $dlg.GetType().GetField('_combo', $IN).GetValue($dlg)
            $slider = $dlg.GetType().GetField('_slider', $IN).GetValue($dlg)
            $opt = if ($combo) { $combo.Text } else { '' }
            $val = if ($slider) { $slider.Value } else { 0 }
            $dlg.Dispose()
            $sw = [Diagnostics.Stopwatch]::StartNew(); $err = RunJob $job
            $label = ('tool ' + $ti + ' ' + $tn)
            if ($err) { Rep $name $label $false $err; continue }
            if (-not (Test-Path $o) -or (Get-Item $o).Length -lt 100) { Rep $name $label $false 'no output'; continue }
            $mo = Probe $o
            $vs = Streams $mo 'video'; $as = Streams $mo 'audio'
            $d2 = $mo.DurationSec
            $ratio = (Get-Item $o).Length / [double](Get-Item $f).Length
            $note = ('{0:0}s  {1}  dur {2:0.00}  v{3} a{4}  {5}x{6}  {7:N0} KB  x{10:0.00}  opt="{8}" val={9}' -f $sw.Elapsed.TotalSeconds, [IO.Path]::GetExtension($o), $d2, $vs.Count, $as.Count, $mo.Width, $mo.Height, ((Get-Item $o).Length / 1KB), $opt, $val, $ratio)
            $good = $true
            $rangeSec = ($b - $a) / 1000.0
            if ($tool.UseRange -and $tn -notmatch 'תמונה') { if (-not (Near $d2 $rangeSec ([Math]::Max(0.8, $rangeSec * 0.1)))) { $good = $false; $note += '  !range' } }
            elseif ($tn -match 'מהירות') { if (-not (Near $d2 ($dur / [Math]::Max(0.1, $val)) ([Math]::Max(1.0, $dur * 0.03)))) { $good = $false; $note += '  !speed-duration' } }
            elseif ($tn -match 'חיבור') { if ($d2 -lt $dur + 1) { $good = $false; $note += '  !join-too-short' } }
            elseif ($tn -match 'תמונה') {
                # התמונה עצמה, לא Probe: ffmpeg -i על PNG לא מחזיר מידות שהתוכנה קוראת, וזה נרשם ״!no-image״ בכל סבב עד 8.10 -
                # אזעקת שווא קבועה שמלמדת להתעלם מאדום
                $iw = 0; try { $img = [Drawing.Image]::FromFile($o); $iw = $img.Width; $ih = $img.Height; $img.Dispose() } catch { }
                if ($iw -ne $mi.Width) { $good = $false; $note += '  !no-image' } else { $note += ('  image ' + $iw + 'x' + $ih) }
            }
            elseif (-not (Near $d2 $dur ([Math]::Max(1.0, $dur * 0.02)))) { $good = $false; $note += '  !duration' }
            if ($tn -match 'חילוץ הפסקול' -and ($vs.Count -gt 0 -or $as.Count -eq 0)) { $good = $false; $note += '  !audio-only' }
            if ($tn -match 'הסרת הקול' -and $as.Count -gt 0) { $good = $false; $note += '  !still-has-audio' }
            if ($tn -match 'סיבוב' -and $opt -match '90' -and $mo.Width -ne $mi.Height) { $good = $false; $note += '  !not-rotated' }
            # ״שינוי רזולוציה״ מקטין באמת (8.10: על 720p החלון נפתח על 480p, ולא מקודד 720p לקובץ כבד פי 2.6)
            if ($tn -match 'שינוי רזולוציה') { $hWant = [int]([regex]::Match($opt, '\d{3,4}').Value); if ([Math]::Min($mo.Width, $mo.Height) -ne $hWant -or [Math]::Min($mo.Width, $mo.Height) -ge [Math]::Min($mi.Width, $mi.Height)) { $good = $false; $note += '  !height' } }
            if ($tn -match 'וואטסאפ|לשליחה' -and [Math]::Min($mo.Width, $mo.Height) -gt 720) { $good = $false; $note += '  !over-720' }
            # לא גדול מהמקור: ״דחיסה״ תמיד, ״וואטסאפ״ כשהמקור לא גדול מ-720p (עד 8.10 שניהם יצאו גדולים מסרטון רגיל מהרשת)
            if ($tn -match 'דחיסה' -and $ratio -ge 1) { $good = $false; $note += '  !not-smaller' }
            if ($vid -and $tn -match 'וואטסאפ|לשליחה' -and [Math]::Min($mi.Width, $mi.Height) -le 720 -and $ratio -gt 1) { $good = $false; $note += '  !bigger' }
            # ״שייכנס ל-X״ - בלי סובלנות: מי שצריך לעמוד במגבלה של מייל, 1% מעל זה כישלון
            if ($tn -match 'גודל קובץ' -and $val -gt 0 -and ((Get-Item $o).Length / 1MB) -gt $val) { $good = $false; $note += '  !over-target' }
            if ($tn -match 'ערוץ שמע' -and $as.Count -ne 1) { $good = $false; $note += '  !tracks' }
            if ($vid -and -not ($tn -match 'חילוץ הפסקול|תמונה') -and $vs.Count -eq 0 -and $o -notmatch '\.(mp3|wav|m4a)$') { $good = $false; $note += '  !lost-video' }
            # קובץ קול נשאר קול: בלי ערוץ תמונה (חוץ מעטיפה), והתוצאה לא ״סרט״
            if (-not $vid -and $mo.HasVideo) { $good = $false; $note += '  !became-video' }
            Rep $name $label $good $note
            }
        }
    }
}

# ---- כתוביות מוטמעות: שליפה ----
Write-Host ''
Write-Host '---- summary ----'
$csv = Join-Path $Out 'results.csv'
$results | Export-Csv -Encoding UTF8 -NoTypeInformation $csv
Write-Host ('{0} ok, {1} bad  ->  {2}' -f $script:ok, $script:bad, $csv)
