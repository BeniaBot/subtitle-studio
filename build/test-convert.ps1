# test-convert.ps1 - ״המרת פורמט״ וסידור הכלים (1.12.2026). בנימין: ״אין שם המרה נורמלית מ-MP4 ל-MP3, וכן הלאה, כל מיני פורמטים נוספים״;
# ״יש כפילות בין המרה לבין חילוץ הפסקול״; ״הקטנה לגודל מבוקש... הכנה לשליחה בוואטסאפ... דחיסה... אפשר להכניס בהגדרות של האחד״; ״להעביר
# כמה דברים מ'כלים נוספים' ל'כלים': המרה וגיף״.
# הפקודות (ConvertPlan) על קבצים שנוצרים כאן; המרות אמיתיות לכל סוג (הקודק, האורך, הערוצים, העטיפה); החלון (ConvertDlg) בלי להציג אותו;
# השמות הישנים; ״הקטנת הקובץ״ - שלוש דרכים בחלון אחד, אותה פקודה כמו הכלי לבד; התפריט ״כלים״ ו״כלים נוספים״; ואנגלית.
# צפוי: 61 בדיקות (52, ועוד 9 של כמה קבצים בבת אחת - 2.12.2026).
$ErrorActionPreference = 'Stop'
$env:SUBSTUDIO_TEST = '1'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'dist\Subtext.exe')))
$ST = [Reflection.BindingFlags]'NonPublic,Public,Static'
$IN = [Reflection.BindingFlags]'NonPublic,Public,Instance'
function T($n) { return $asm.GetType("SubtitleStudio.$n") }
$pass = 0; $fail = 0
function Check($n, $ok, $d) { if ($ok) { $script:pass++; Write-Host "  ok    $n   $d" } else { $script:fail++; Write-Host "  FAIL  $n   $d" -ForegroundColor Red } }
[void](T 'Runtime').GetMethod('Prepare', $ST).Invoke($null, @())
[void](T 'Lang').GetMethod('Set', $ST).Invoke($null, @([string]'he'))
$ff = [string](T 'Ff').GetProperty('Exe', $ST).GetValue($null, $null)
$work = Join-Path $env:TEMP ('ss-conv-' + [guid]::NewGuid().ToString('N').Substring(0, 6))
New-Item -ItemType Directory $work -Force | Out-Null
function Ffm([string]$a) { $p = Start-Process -FilePath $ff -ArgumentList ('-hide_banner -nostdin -v error -y ' + $a) -NoNewWindow -Wait -PassThru; return $p.ExitCode }
function NewT($n, $a) { $a = @($a); $b = New-Object object[] $a.Count; for ($i = 0; $i -lt $a.Count; $i++) { $v = $a[$i]; if ($null -ne $v) { $v = $v.psobject.BaseObject }; $b[$i] = $v }; return [Activator]::CreateInstance((T $n), $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, $b, $null) }
function Probe([string]$path) { return (T 'Ff').GetMethod('ProbeFile', $ST).Invoke($null, @([string]$path)) }
function Streams($mi, $type) { return @($mi.Streams | Where-Object { $_.Type -eq $type }) }
$cp = T 'ConvertPlan'
function Plan($name, $a) { $a = @($a); $m = @($cp.GetMethods($ST) | Where-Object { $_.Name -eq $name -and $_.GetParameters().Count -eq $a.Count })[0]; $b = New-Object object[] $a.Count; for ($i = 0; $i -lt $a.Count; $i++) { $v = $a[$i]; if ($null -ne $v) { $v = $v.psobject.BaseObject }; $b[$i] = $v }; return $m.Invoke($null, $b) }
function Run([string]$args2) {
    $job = [Activator]::CreateInstance((T 'FfJob')); $job.Args = $args2
    $psi = New-Object Diagnostics.ProcessStartInfo $ff, ('-hide_banner -nostdin -v error -y ' + $args2)
    $psi.UseShellExecute = $false; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
    $p = [Diagnostics.Process]::Start($psi); $e = $p.StandardError.ReadToEnd(); $p.WaitForExit()
    return $(if ($p.ExitCode -eq 0) { '' } else { $e.Trim() })
}

# ================= קבצים =================
Write-Host 'קבצים'
$src = @{}
$src.mp4 = Join-Path $work 'h264.mp4'; [void](Ffm ('-f lavfi -i testsrc2=size=640x360:rate=25:duration=3 -f lavfi -i sine=frequency=440:duration=3 -shortest -pix_fmt yuv420p -c:v libx264 -preset ultrafast -c:a aac -b:a 128k "' + $src.mp4 + '"'))
$src.mkv = Join-Path $work 'h264.mkv'; [void](Ffm ('-i "' + $src.mp4 + '" -c copy "' + $src.mkv + '"'))
$src.webm = Join-Path $work 'vp9.webm'; [void](Ffm ('-f lavfi -i testsrc2=size=320x180:rate=25:duration=2 -f lavfi -i sine=frequency=330:duration=2 -shortest -c:v libvpx-vp9 -deadline realtime -cpu-used 8 -c:a libopus "' + $src.webm + '"'))
$src.surround = Join-Path $work 'surround.mp4'; [void](Ffm ('-f lavfi -i testsrc2=size=320x180:rate=25:duration=2 -f lavfi -i "sine=frequency=440:duration=2" -filter_complex "[1:a]pan=5.1|c0=c0|c1=c0|c2=c0|c3=c0|c4=c0|c5=c0[a]" -map 0:v -map "[a]" -pix_fmt yuv420p -c:v libx264 -preset ultrafast -c:a aac "' + $src.surround + '"'))
$src.silent = Join-Path $work 'silent.mp4'; [void](Ffm ('-f lavfi -i testsrc2=size=320x180:rate=25:duration=2 -pix_fmt yuv420p -c:v libx264 -preset ultrafast "' + $src.silent + '"'))
$src.mp3 = Join-Path $work 'tone.mp3'; [void](Ffm ('-f lavfi -i sine=frequency=440:duration=4 -c:a libmp3lame -b:a 192k "' + $src.mp3 + '"'))
$cover = Join-Path $work 'cover.png'; [void](Ffm ('-f lavfi -i color=c=red:s=64x64 -frames:v 1 "' + $cover + '"'))
$src.cover = Join-Path $work 'cover.mp3'; [void](Ffm ('-i "' + $src.mp3 + '" -i "' + $cover + '" -map 0:a -map 1:v -c:a copy -c:v png -disposition:v:0 attached_pic "' + $src.cover + '"'))
$src.wav = Join-Path $work 'tone.wav'; [void](Ffm ('-f lavfi -i sine=frequency=440:duration=4 -ac 2 -c:a pcm_s16le "' + $src.wav + '"'))
$missing = @($src.Values | Where-Object { -not (Test-Path $_) })
Check 'קובצי הבדיקה נוצרו' ($missing.Count -eq 0) ($missing -join ', ')
$mi = @{}; foreach ($k in @($src.Keys)) { $mi[$k] = Probe $src[$k] }

# ================= הפקודות =================
Write-Host 'הפקודות'
Check 'העתקה אפשרית: H.264+AAC - ל-MP4, ‏MOV ו-MKV; לא ל-WEBM, ‏AVI, ‏WMV' ((Plan 'CanCopy' @($mi.mkv, '.mp4')) -and (Plan 'CanCopy' @($mi.mkv, '.mov')) -and (Plan 'CanCopy' @($mi.mp4, '.mkv')) -and -not (Plan 'CanCopy' @($mi.mp4, '.webm')) -and -not (Plan 'CanCopy' @($mi.mp4, '.avi')) -and -not (Plan 'CanCopy' @($mi.mp4, '.wmv'))) ''
Check 'VP9 עם Opus: ל-WEBM ול-MKV כן, ל-MOV לא' ((Plan 'CanCopy' @($mi.webm, '.webm')) -and (Plan 'CanCopy' @($mi.webm, '.mkv')) -and -not (Plan 'CanCopy' @($mi.webm, '.mov'))) ''
Check 'MKV של H.264+AAC ל-MP4: העתקה כברירת מחדל (עד 1.12.2026 - קידוד מחדש של כל הסרטון)' (Plan 'CopyByDefault' @($mi.mkv, '.mp4')) ''
Check 'MP3 ״כמו המקור״ מקידוד אחר: מעט מעל המקור, בטבלה (128 ← 160, ‏96 ← 128, ‏1411 ← 320)' ((Plan 'Mp3Best' @([int]128)) -eq 160 -and (Plan 'Mp3Best' @([int]96)) -eq 128 -and (Plan 'Mp3Best' @([int]1411)) -eq 320) ''
$c51 = Plan 'AudioCodec' @($mi.surround, '.mp3', [int]0, $false); $c51m = Plan 'AudioCodec' @($mi.surround, '.m4a', [int]2, $false)
Check '5.1 ל-MP3: שני ערוצים (5.1 ל-MP3 נכשל); ל-M4A בקידוד - נשאר 5.1' ($c51 -match '-ac 2' -and $c51m -match '-ac 6') ($c51 + ' | ' + $c51m)
$sp = Plan 'AudioCodec' @($mi.mp3, '.opus', [int]4, $false)
Check '״לדיבור בלבד״: מונו ובקצב נמוך' ($sp -match '-ac 1' -and $sp -match '32k') $sp
Check 'העתקה של קול: MP3 ל-MP3 ו-AAC ל-M4A כן; OGG עם קטע - לא (חיתוך בהעתקה לא מדויק)' ((Plan 'AudioCopies' @($mi.mp3, '.mp3', [int]0, $false)) -and (Plan 'AudioCopies' @($mi.mp4, '.m4a', [int]0, $true)) -and -not (Plan 'AudioCopies' @($mi.webm, '.ogg', [int]0, $true)) -and (Plan 'AudioCopies' @($mi.webm, '.ogg', [int]0, $false))) ''
$a1 = Plan 'Audio' @($mi.mp4, '.mp3', [int]0, [long]1000, [long]2500, (Join-Path $work 'x.mp3'))
Check 'קול מסרטון, עם קטע: לפני הקלט ובאורך הקטע, הערוץ הראשון, בלי תמונה' ($a1 -match '^-ss 1 ' -and $a1 -match '-t 1\.5 ' -and $a1 -match '-map 0:a:0' -and $a1 -match '-sn') $a1

# ================= המרות אמיתיות =================
Write-Host 'המרות'
function Conv($name, $m, [bool]$audio, [string]$ext, [int]$q, [bool]$copy, [long]$a, [long]$b) {
    $o = Join-Path $work ($name + $ext)
    $cmd = if ($audio) { Plan 'Audio' @($m, $ext, $q, $a, $b, $o) } else { Plan 'Video' @($m, $ext, $copy, $o) }
    $err = Run $cmd
    $mo = if (-not $err -and (Test-Path $o)) { Probe $o } else { $null }
    return @{ Err = $err; Mo = $mo; Path = $o }
}
function VCodec($r) { if ($r.Mo) { $v = Streams $r.Mo 'video'; if ($v.Count) { return $v[0].Codec } }; return '' }
function ACodec($r) { if ($r.Mo) { $a = Streams $r.Mo 'audio'; if ($a.Count) { return $a[0].Codec } }; return '' }
$r = Conv 'mkv2mp4' $mi.mkv $false '.mp4' 0 $true -1 -1
Check 'MKV ← MP4 מהיר: אותה תמונה ואותו קול, באותו אורך' (-not $r.Err -and (VCodec $r) -eq 'h264' -and (ACodec $r) -eq 'aac' -and [Math]::Abs($r.Mo.DurationSec - 3) -lt 0.3) ($r.Err + ' ' + (VCodec $r) + '/' + (ACodec $r))
$r = Conv 'mp42webm' $mi.mp4 $false '.webm' 0 $false -1 -1
Check 'MP4 ← WEBM: ‏VP9 ו-Opus' (-not $r.Err -and (VCodec $r) -eq 'vp9' -and (ACodec $r) -eq 'opus') ($r.Err + ' ' + (VCodec $r) + '/' + (ACodec $r))
$r = Conv 'mp42avi' $mi.mp4 $false '.avi' 0 $false -1 -1
Check 'MP4 ← AVI: ‏MPEG-4 (Xvid) ו-MP3 - לנגנים ישנים' (-not $r.Err -and (VCodec $r) -eq 'mpeg4' -and (ACodec $r) -eq 'mp3') ($r.Err + ' ' + (VCodec $r) + '/' + (ACodec $r))
$r = Conv 'mp42wmv' $mi.mp4 $false '.wmv' 0 $false -1 -1
Check 'MP4 ← WMV: ‏WMV2 ו-WMA' (-not $r.Err -and (VCodec $r) -eq 'wmv2' -and (ACodec $r) -eq 'wmav2') ($r.Err + ' ' + (VCodec $r) + '/' + (ACodec $r))
$r = Conv 'mp42mov' $mi.mp4 $false '.mov' 0 $true -1 -1
Check 'MP4 ← MOV מהיר' (-not $r.Err -and (VCodec $r) -eq 'h264' -and [Math]::Abs($r.Mo.DurationSec - 3) -lt 0.3) $r.Err
$r = Conv 'webm2mp4' $mi.webm $false '.mp4' 0 $false -1 -1
Check 'WEBM ← MP4 מלא: ‏H.264 ו-AAC' (-not $r.Err -and (VCodec $r) -eq 'h264' -and (ACodec $r) -eq 'aac') ($r.Err + ' ' + (VCodec $r) + '/' + (ACodec $r))
$r = Conv 'silent2avi' $mi.silent $false '.avi' 0 $false -1 -1
Check 'וידאו בלי קול ← AVI: עובד, בלי ערוץ קול' (-not $r.Err -and (VCodec $r) -eq 'mpeg4' -and (ACodec $r) -eq '') $r.Err
$r = Conv 'mp42mp3' $mi.mp4 $true '.mp3' 0 $false -1 -1
Check 'MP4 ← MP3 (הבקשה של בנימין): קול בלבד, MP3, כל האורך' (-not $r.Err -and (ACodec $r) -eq 'mp3' -and -not $r.Mo.HasVideo -and [Math]::Abs($r.Mo.DurationSec - 3) -lt 0.2) ($r.Err + ' ' + $r.Mo.DurationSec)
$r = Conv 'mp42mp3cut' $mi.mp4 $true '.mp3' 3 $false 500 2000
Check '...ועם קטע: באורך הקטע, ובקצב שנבחר (128)' (-not $r.Err -and [Math]::Abs($r.Mo.DurationSec - 1.5) -lt 0.15 -and (Streams $r.Mo 'audio')[0].BitRate -le 140000) ('' + $r.Mo.DurationSec + ' ' + (Streams $r.Mo 'audio')[0].BitRate)
$r = Conv 'mp42m4a' $mi.mp4 $true '.m4a' 0 $false -1 -1
Check 'MP4 ← M4A ״כמו המקור״: הקול מועתק (AAC)' (-not $r.Err -and (ACodec $r) -eq 'aac' -and -not $r.Mo.HasVideo) $r.Err
$r = Conv 'surround2mp3' $mi.surround $true '.mp3' 0 $false -1 -1
Check '5.1 ← MP3: עובד, בסטריאו' (-not $r.Err -and (Streams $r.Mo 'audio')[0].Channels -eq 2) $r.Err
foreach ($e in '.wav', '.flac', '.ogg', '.opus') {
    $r = Conv ('mp32' + $e.TrimStart('.')) $mi.mp3 $true $e 0 $false -1 -1
    $want = @{ '.wav' = 'pcm_s16le'; '.flac' = 'flac'; '.ogg' = 'vorbis'; '.opus' = 'opus' }[$e]
    Check ('MP3 ← ' + $e.TrimStart('.').ToUpper() + ': ' + $want + ', באותו אורך') (-not $r.Err -and (ACodec $r) -eq $want -and [Math]::Abs($r.Mo.DurationSec - 4) -lt 0.2) ($r.Err + ' ' + (ACodec $r))
}
$r = Conv 'cover2m4a' $mi.cover $true '.m4a' 0 $false -1 -1
Check 'MP3 עם עטיפה ← M4A: העטיפה עוברת, והקובץ נשאר קובץ קול' (-not $r.Err -and (ACodec $r) -eq 'aac' -and (Streams $r.Mo 'video').Count -eq 1 -and -not $r.Mo.HasVideo) ($r.Err + ' v' + (Streams $r.Mo 'video').Count)
$r = Conv 'wav2mp3speech' $mi.wav $true '.mp3' 4 $false -1 -1
Check 'WAV ← MP3 לדיבור: מונו' (-not $r.Err -and (Streams $r.Mo 'audio')[0].Channels -eq 1) $r.Err

# ================= החלון =================
Write-Host 'החלון'
$ct = T 'ConvertDlg'
function NewConv($m, [long]$a, [long]$b, [int]$mode) { $d = NewT 'ConvertDlg' @($null, $m, $a, $b, $mode); [void]$d.Handle; return $d }
function F($d, $name) { $v = $d.GetType().GetField($name, $IN).GetValue($d); if ($v -is [Array]) { return ,$v }; return $v }
function P($d, $name) { return $d.GetType().GetProperty($name, $IN).GetValue($d, $null) }
function Vis($c) { return [bool](T 'Dlg').GetMethod('SelfVisible', $ST).Invoke($null, @($c)) }
$d = NewConv $mi.mp4 -1 -1 -1
$kinds = F $d '_kinds'; $fmts = F $d '_fmts'
Check 'וידאו: שתי שאלות - ״וידאו״ או ״רק הקול״, ושישה פורמטים' ($kinds[0].Checked -and -not $kinds[1].Checked -and (($fmts | ForEach-Object { $_.Text }) -join ',') -eq 'MP4,MKV,WEBM,MOV,AVI,WMV') (($fmts | ForEach-Object { $_.Text }) -join ',')
Check 'MP4 שנפתח בכל מקום ← MP4: ״מהיר״ נבחר, והשם עם ״ - מומר״' ((P $d 'Copy') -and (F $d '_out').Text -match ' - מומר\.mp4$') (F $d '_out').Text
[void]$ct.GetMethod('Pick', $IN).Invoke($d, @($false, [int]2))
Check 'WEBM מ-H.264: אין העתקה - בלי שאלת איכות, וההסבר אומר שלוקח זמן' (-not (Vis (F $d '_qual')) -and -not (P $d 'Copy') -and (F $d '_hint').Text -match 'WEBM') (F $d '_hint').Text
[void]$ct.GetMethod('Pick', $IN).Invoke($d, @($true, [int]0))
Check '״רק הקול״: שישה פורמטי קול, השם בלי תוספת (h264.mp3), ואיכות לבחירה' ((($fmts | ForEach-Object { $_.Text }) -join ',') -eq 'MP3,M4A,WAV,FLAC,OGG,OPUS' -and (F $d '_out').Text -match '\\h264\.mp3$' -and (Vis (F $d '_qual')) -and (F $d '_qual').Items.Count -eq 5) (F $d '_out').Text
Check '...ואומר בערך כמה ישקול' ((F $d '_hint').Text -match 'בערך' -and (F $d '_hint').Text -match 'MB|KB') (F $d '_hint').Text
[void]$ct.GetMethod('Pick', $IN).Invoke($d, @($true, [int]2))
Check 'WAV: בלי שאלת איכות' (-not (Vis (F $d '_qual'))) ''
Check 'בלי קטע מסומן - אין מתג ״רק הקטע״' (-not (Vis (F $d '_range'))) ''
$d.Dispose()
$d = NewConv $mi.mp4 500 2000 1
Check 'נפתח בשם ״חילוץ הפסקול״ (דרך 1): על ״רק הקול״, והקטע המסומן דלוק' ((P $d 'AudioKind') -and (P $d 'RangeOn') -and (Vis (F $d '_range')) -and (F $d '_out').Text -match ' - קטע\.mp3$') (F $d '_out').Text
$job = $ct.GetMethod('BuildJob', $IN).Invoke($d, @([string](Join-Path $work 'job.mp3')))
Check '...והעבודה: הקטע בלבד, באורך שלו' ($job.Args -match '^-ss 0\.5 ' -and $job.TotalMs -eq 1500) $job.Args
$d.Dispose()
$d = NewConv $mi.mp3 -1 -1 -1
Check 'קובץ קול: בלי שאלת ״וידאו או קול״, ונפתח על M4A (לא על ״הקובץ כבר MP3״)' ($null -eq (F $d '_kinds')[0] -and (P $d 'Ext') -eq '.m4a' -and $null -eq (P $d 'Blocked')) (P $d 'Ext')
[void]$ct.GetMethod('Pick', $IN).Invoke($d, @($true, [int]0))
Check 'MP3 ← MP3 ״כמו המקור״: חסום ואומר מה כן' ((P $d 'Blocked') -match 'כבר.{0,2}MP3' -and -not (F $d '_ok').Enabled) (P $d 'Blocked')
(F $d '_qual').SelectedIndex = 3
Check '...ובאיכות נמוכה יותר - מותר (הקטנה)' ($null -eq (P $d 'Blocked') -and (F $d '_ok').Enabled) ''
$d.Dispose()
$d = NewConv $mi.silent -1 -1 -1
Check 'וידאו בלי קול: ״רק הקול״ כבוי, ואומר למה' (-not (F $d '_kinds')[1].Enabled -and (F $d '_kinds')[1].Sub -match 'אין קול') (F $d '_kinds')[1].Sub
$d.Dispose()

# ================= כמה קבצים בבת אחת (2.12.2026) =================
Write-Host 'כמה קבצים'
$txt = Join-Path $work 'notes.txt'; [IO.File]::WriteAllText($txt, 'not media')
$d = NewConv $mi.mp4 500 2000 1
$added = $ct.GetMethod('AddFiles', $IN).Invoke($d, @(,[string[]]@($src.mkv, $src.mp3, $src.silent, $src.mp4, $txt)))
Check 'הוספת קבצים: שלושה נוספו (הקובץ הפתוח פעם שנייה וקובץ טקסט - לא), והשורה למעלה אומרת אילו' ($added -eq 3 -and (P $d 'Batch') -and (P $d 'Files').Count -eq 4 -and (Vis (F $d '_filesLbl')) -and (F $d '_filesLbl').Text -match '4 קבצים') (F $d '_filesLbl').Text
Check 'כמה קבצים: בלי ״רק הקטע המסומן״, ובמקום שדה הנתיב - ״ליד כל קובץ״ ובחירת תיקייה' (-not (P $d 'RangeOn') -and -not (Vis (F $d '_range')) -and -not (Vis (F $d '_out')) -and (Vis (F $d '_destBtn')) -and (F $d '_destLbl').Text -match 'ליד כל קובץ') ''
[void]$ct.GetMethod('Pick', $IN).Invoke($d, @($true, [int]0))
$hintB = (F $d '_hint').Text
Check 'רק הקול ל-MP3: שניים יומרו, הווידאו בלי קול וה-MP3 יידלגו - ונאמר' ($hintB -match 'יומרו 2 קבצים' -and $hintB -match '2 יידלגו') $hintB
$jb = $ct.GetMethod('BuildJob', $IN).Invoke($d, @([string]''))
Check 'העבודה: שלב לכל קובץ, באורך שלו, וקובץ שנכשל לא עוצר' ($jb.Steps.Count -eq 2 -and $jb.KeepGoing -and $jb.StepTotalMs.Count -eq 2 -and $jb.StepNames[1] -eq 'h264.mkv') (($jb.StepNames) -join ', ')
Check 'שני קבצים באותו שם (h264.mp4, ‏h264.mkv): שני שמות, לא דורסים' ($jb.Steps[0] -match 'h264\.mp3"$' -and $jb.Steps[1] -match 'h264 \(2\)\.mp3"$') ''
$ffT = T 'Ff'; [void]$ffT.GetMethod('RunJob', $ST).Invoke($null, @($jb))
$end = [DateTime]::Now.AddSeconds(120); while (-not $jb.Done -and [DateTime]::Now -lt $end) { Start-Sleep -Milliseconds 200 }
Check '...ורץ: שני קובצי MP3, ו״נשמרו 2 קבצים״' ($jb.Succeeded -and (Test-Path (Join-Path $work 'h264.mp3')) -and (Test-Path (Join-Path $work 'h264 (2).mp3')) -and $jb.SavedNote -match '2') $jb.SavedNote
[void]$ct.GetMethod('Pick', $IN).Invoke($d, @($false, [int]0))
Check 'וידאו: קובץ הקול - ״אין בו תמונה״, יידלג' ((F $d '_hint').Text -match 'אין בו תמונה' -and ($ct.GetMethod('BuildJob', $IN).Invoke($d, @([string]''))).Steps.Count -eq 3) (F $d '_hint').Text
$ct.GetProperty('Files', $IN).GetValue($d, $null).RemoveRange(1, 3); [void]$ct.GetMethod('RefreshFiles', $IN).Invoke($d, @())
Check '״רק הקובץ הפתוח״: חזרה לקובץ אחד - שדה הנתיב והקטע חוזרים' (-not (P $d 'Batch') -and (Vis (F $d '_out')) -and -not (Vis (F $d '_filesLbl'))) ''
$d.Dispose()
# שלב שנכשל באמצע: השאר ממשיכים, וההודעה אומרת מה לא הצליח
$jk = [Activator]::CreateInstance((T 'FfJob'))
$okA = (Plan 'Audio' @($mi.mp3, '.wav', [int]0, [long]-1, [long]-1, (Join-Path $work 'k1.wav')))
$jk.Steps = [string[]]@($okA, ('-i "' + (Join-Path $work 'nope.mp4') + '" "' + (Join-Path $work 'k2.wav') + '"'), $okA.Replace('k1.wav', 'k3.wav'))
$jk.StepNames = [string[]]@('a.mp3', 'nope.mp4', 'c.mp3'); $jk.KeepGoing = $true; $jk.SavedNote = 'x'
[void]$ffT.GetMethod('RunJob', $ST).Invoke($null, @($jk))
$end = [DateTime]::Now.AddSeconds(60); while (-not $jk.Done -and [DateTime]::Now -lt $end) { Start-Sleep -Milliseconds 200 }
Check 'קובץ שנכשל באמצע: השאר נשמרו, ו״נשמרו 2 מתוך 3. לא הצליח: nope.mp4״' ($jk.Succeeded -and (Test-Path (Join-Path $work 'k3.wav')) -and $jk.SavedNote -match '2' -and $jk.SavedNote -match '3' -and $jk.SavedNote -match 'nope\.mp4') $jk.SavedNote

# ================= הכלים: שמות ישנים, ״הקטנת הקובץ״, התפריט =================
Write-Host 'הכלים'
$tdT = T 'ToolsDlg'
$findM = $tdT.GetMethod('Find', $ST)
function FindT([string]$n) { $a = [object[]]@($n, $null); $t = $findM.Invoke($null, $a); return @($t, $a[1]) }
$f1 = FindT 'חילוץ הפסקול לקובץ אודיו'; $f2 = FindT 'הקטנה לגודל מבוקש'; $f3 = FindT 'התאמה לגודל קובץ מבוקש'
Check 'שמות ישנים: ״חילוץ הפסקול״ ← ״המרת פורמט״ על ״רק הקול״; ״הקטנה לגודל מבוקש״ ← ״הקטנת הקובץ״ על ״לגודל מבוקש״' ($f1[0].Name -eq 'המרת פורמט' -and $f1[1] -eq 1 -and $f2[0].Name -eq 'הקטנת הקובץ' -and $f2[1] -eq 1) ''
$w3 = $tdT.GetMethod('Open', $ST).Invoke($null, @($null, $f3[0], $mi.mp4, [long]-1, [long]-1, [long]0))
Check '״התאמה לגודל קובץ מבוקש״ (העוזר, מהרגל) נפתח ב״הקטנת הקובץ״, על ״לגודל מבוקש״' ($w3.GetType().Name -eq 'ToolRunDlg' -and (P $w3 'Mode') -eq 1 -and [string](T 'Dlg').GetProperty('TitleText', $IN).GetValue($w3, $null) -eq 'הקטנת הקובץ') ''
$w3.Dispose()
$all = @((T 'MediaTools').GetMethod('All', $ST).Invoke($null, @()))
$shrink = $all | Where-Object { $_.Name -eq 'הקטנת הקובץ' }
$rd = NewT 'ToolRunDlg' @($null, $shrink, $mi.mp4, [long]-1, [long]-1, [long]0, [int]0); [void]$rd.Handle
$mb = F $rd '_modeBtns'
Check '״הקטנת הקובץ״: שלושה כרטיסים - לפי איכות, לגודל מבוקש, לוואטסאפ' ($mb.Count -eq 3 -and $mb[0].Text -eq 'לפי איכות' -and $mb[1].Text -eq 'לגודל מבוקש' -and $mb[2].Text -eq 'לוואטסאפ' -and $mb[0].Checked) ''
$outQ = (F $rd '_out').Text
$jobQ = $rd.GetType().GetMethod('BuildJob', $IN).Invoke($rd, @([string](Join-Path $work 'q.mp4')))
$comp = $all | Where-Object { $_.Name -eq 'דחיסה - הקטנת נפח הקובץ' }
$solo = NewT 'ToolRunDlg' @($null, $comp, $mi.mp4, [long]-1, [long]-1, [long]0)
$jobS = $solo.GetType().GetMethod('BuildJob', $IN).Invoke($solo, @([string](Join-Path $work 'q.mp4'))); $solo.Dispose()
Check '״לפי איכות״ - בדיוק הפקודה של ״דחיסה״ שנמדדה (ושם החלון בכותרת העבודה)' ($jobQ.Args -eq $jobS.Args -and $jobQ.Title -eq 'הקטנת הקובץ') ''
[void]$rd.GetType().GetMethod('ShowMode', $IN).Invoke($rd, @([int]1))
Check '״לגודל מבוקש״: הפס והיעדים הנפוצים, בלי רשימת הרמות' ((Vis (F $rd '_slider')) -and $null -eq (F $rd '_combo') -and $mb[1].Checked -and -not $mb[0].Checked) ''
[void]$rd.GetType().GetMethod('ShowMode', $IN).Invoke($rd, @([int]2))
Check '״לוואטסאפ״: בלי פס ובלי רשימה, MP4, וההסבר על 720p' ($null -eq (F $rd '_slider') -and (F $rd '_out').Text -match ' - לוואטסאפ\.mp4$' -and (F $rd '_hintLbl').Text -match '720') (F $rd '_out').Text
$rd.Dispose()
$rd2 = NewT 'ToolRunDlg' @($null, $shrink, $mi.mp4, [long]-1, [long]-1, [long]0, [int]-1)
Check 'הדרך האחרונה נזכרת עד סוף ההפעלה' ((P $rd2 'Mode') -eq 2) ''
$rd2.Dispose()
$mp3shrink = NewT 'ToolRunDlg' @($null, $shrink, $mi.mp3, [long]-1, [long]-1, [long]0, [int]2)
Check 'קובץ קול, ״לוואטסאפ״: ‏MP3' ((F $mp3shrink '_out').Text -match '\.mp3$') (F $mp3shrink '_out').Text
$mp3shrink.Dispose()
# ״כלים נוספים״: בלי מה שעבר לתפריט, ובלי הדרכים
$td = NewT 'ToolsDlg' @($null, $mi.mp4, [long]-1, [long]-1, [long]0)
$names = New-Object Collections.ArrayList
function Walk($c) { foreach ($x in $c.Controls) { if ($x.GetType().Name -eq 'Btn' -and $x.Sub) { [void]$names.Add($x.Text) }; Walk $x } }
Walk $td
$gone = @('המרת פורמט', 'יצירת GIF מהקטע המסומן', 'הקטנת הקובץ', 'דחיסה - הקטנת נפח הקובץ', 'הכנה לשליחה בוואטסאפ', 'התאמה לגודל קובץ מבוקש', 'חילוץ הפסקול לקובץ אודיו') | Where-Object { $names -contains $_ }
Check '״כלים נוספים״: 14 כלים, בלי ההמרה, הגיף וכלי ההקטנה' ($names.Count -eq 14 -and $gone.Count -eq 0) ('' + $names.Count + ' ' + ($gone -join ','))
$td.Dispose()
# התפריט ״כלים״
$mf = [Activator]::CreateInstance((T 'MainForm'))
# בלי OpenMedia: הנגן שהוא מפעיל (ffmpeg) נשאר חי ומחזיק את הפלט של הבדיקה - היא נתקעה כך (1.12.2026). התפריט קורא רק את _mi
(T 'MainForm').GetField('_mi', $IN).SetValue($mf, $mi.mp4.psobject.BaseObject)
$items = @((T 'MainForm').GetMethod('VideoMenuItems', $IN).Invoke($mf, @()) | Where-Object { -not $_.Header -and -not $_.Separator } | ForEach-Object { $_.Text })
$want = @('חיתוך קטעים', 'טשטוש וצנזורה', 'הקטנת הקובץ', 'המרת פורמט', 'יצירת GIF', 'כלים נוספים', 'פרטי הקובץ')
Check 'התפריט ״כלים״: חיתוך, טשטוש, הקטנה, המרה, GIF - ואז כלים נוספים ופרטי הקובץ' (($items -join '|') -eq ($want -join '|')) ($items -join ' | ')
(T 'MainForm').GetField('_mi', $IN).SetValue($mf, $mi.mp3.psobject.BaseObject)
$gifIt = @((T 'MainForm').GetMethod('VideoMenuItems', $IN).Invoke($mf, @()) | Where-Object { $_.Text -eq 'יצירת GIF' })[0]
Check '...ובקובץ קול ״יצירת GIF״ כבוי' (-not $gifIt.Enabled) ''
$mf.Dispose()

# ================= אנגלית =================
[void](T 'Lang').GetMethod('Set', $ST).Invoke($null, @([string]'en'))
$d = NewConv $mi.mp4 500 2000 1
$heb = @(($d.Controls | Where-Object { $_.GetType().Name -ne 'Field' } | ForEach-Object { $_.Text; if ($_.GetType().Name -eq 'Btn') { $_.Sub } }) + [string](T 'Dlg').GetProperty('TitleText', $IN).GetValue($d, $null) + (F $d '_hint').Text | Where-Object { $_ -match '[֐-׿]' })
Check 'באנגלית: אין עברית בחלון ההמרה' ($heb.Count -eq 0 -and [string](T 'Dlg').GetProperty('TitleText', $IN).GetValue($d, $null) -eq 'Convert format') ($heb -join ' | ')
$d.Dispose()
$all = @((T 'MediaTools').GetMethod('All', $ST).Invoke($null, @()))
$shrink = $all | Where-Object { $_.Modes }
$rd = NewT 'ToolRunDlg' @($null, $shrink, $mi.mp4, [long]-1, [long]-1, [long]0, [int]0)
$heb = @(($rd.Controls | Where-Object { $_.GetType().Name -ne 'Field' } | ForEach-Object { $_.Text; if ($_.GetType().Name -eq 'Btn') { $_.Sub } }) | Where-Object { $_ -match '[֐-׿]' })
Check 'באנגלית: אין עברית ב״הקטנת הקובץ״' ($heb.Count -eq 0) ($heb -join ' | ')
$rd.Dispose()
[void](T 'Lang').GetMethod('Set', $ST).Invoke($null, @([string]'he'))

Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
Write-Host ''
Write-Host ("{0} passed, {1} failed" -f $pass, $fail)
if ($fail -gt 0) { exit 1 }
