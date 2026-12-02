# test-gif.ps1 - ״יצירת GIF״ (1.12.2026): המקודד (GifEncoder), היצירה מקובץ (GifMaker), והחלון (GifDlg) - בלי להציג אותו.
# המקודד על פריימים שנבנים כאן: קובץ תקין, פריימים זהים מתאחדים, עד 256 צבעים - בדיוק. היצירה על קבצים שנוצרים כאן במנוע
# (רגיל, עומד, מסובב, קול בלבד): מידות, מספר פריימים, קטע, ביטול, קובץ שלא קיים, תיקייה בעברית. החלון: יצירה, שלושת הגדלים
# ברקע, מעבר בין גדלים, שמירה (וגם ״לשמור כשיהיה מוכן״), ניקוי הזמניים, קטע ארוך מדקה, קובץ קול, ואנגלית.
# צפוי: 64 בדיקות (42, ועוד 18 של העריכה - מהירות, כיוון, חיתוך, כתוביות; 1.12.2026; ועוד 4 של הקטע בחלון - 2.12.2026).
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
$work = Join-Path $env:TEMP ('ss-gif-' + [guid]::NewGuid().ToString('N').Substring(0, 6))
New-Item -ItemType Directory $work -Force | Out-Null

function Ffm([string]$a) { $p = Start-Process -FilePath $ff -ArgumentList ('-hide_banner -nostdin -v error -y ' + $a) -NoNewWindow -Wait -PassThru; return $p.ExitCode }
# פענוח של גיף לפריימים (rgb24), בקצב קבוע - כמו שצופה רואה
function Decode([string]$gif, [int]$fps) {
    $psi = New-Object Diagnostics.ProcessStartInfo $ff, ('-hide_banner -nostdin -v error -i "' + $gif + '" -vf fps=' + $fps + ' -f rawvideo -pix_fmt rgb24 pipe:1')
    $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
    $p = [Diagnostics.Process]::Start($psi); $ms = New-Object IO.MemoryStream; $p.StandardOutput.BaseStream.CopyTo($ms); $p.WaitForExit()
    return ,$ms.ToArray()
}
function Probe([string]$path) { return (T 'Ff').GetMethod('ProbeFile', $ST).Invoke($null, @([string]$path)) }
function Opts { return [Activator]::CreateInstance((T 'GifOptions')) }
function Make($in, [long]$from, [long]$dur, [int]$box, [int]$fps, $out, $cancel) {
    return (T 'GifMaker').GetMethod('Make', $ST).Invoke($null, @([string]$in, $from, $dur, $box, $fps, [string]$out, $cancel, $null, (Opts)))
}

# ================= המקודד =================
Write-Host 'המקודד'
$W = 64; $H = 48
function Frame([int]$seed, [int]$colors) {
    $b = New-Object byte[] ($W * $H * 3)
    for ($y = 0; $y -lt $H; $y++) { for ($x = 0; $x -lt $W; $x++) {
        $i = ($y * $W + $x) * 3
        if ($colors -gt 0) { $c = [int](([Math]::Floor($x / 4) + [Math]::Floor($y / 4) * 3 + $seed) % $colors); $b[$i] = [byte](($c * 37) % 256); $b[$i + 1] = [byte](($c * 91) % 256); $b[$i + 2] = [byte](($c * 53 + $seed) % 256) }
        else { $b[$i] = [byte](($x * 4 + $seed * 7) % 256); $b[$i + 1] = [byte](($y * 5 + $x * 2) % 256); $b[$i + 2] = [byte](($x * $y + $seed * 13) % 256) }
    } }
    return ,$b
}
$encT = T 'GifEncoder'
function Encode($frames, [int]$fps, [string]$path) {
    $fs = [IO.File]::Create($path)
    $e = [Activator]::CreateInstance($encT, @($fs, $W, $H, $fps, (Opts)))
    foreach ($f in $frames) { $e.Add($f) }
    $e.Finish(); $fs.Close()
    return $e
}
# 1. שלושה פריימים שונים, ואחרי השני - שני העתקים: שלושה נכתבים, וחמישה נראים
$f1 = Frame 1 0; $f2 = Frame 2 0; $f3 = Frame 3 0
$g1 = Join-Path $work 'enc1.gif'
$e1 = Encode @($f1, $f2, $f2, $f2, $f3) 10 $g1
Check 'פריימים זהים מתאחדים לאחד (עם זמן ארוך יותר)' ($e1.Written -eq 3) ('נכתבו ' + $e1.Written)
$d1 = Decode $g1 10
Check 'ffmpeg פותח את הגיף - וחמישה פריימים בעשר לשנייה' ($d1.Length -eq 5 * $W * $H * 3) ('' + ($d1.Length / ($W * $H * 3)))
$hdr = [IO.File]::ReadAllBytes($g1)
Check 'GIF89a, לולאה אינסופית, ומסתיים ב-0x3B' ([Text.Encoding]::ASCII.GetString($hdr, 0, 6) -eq 'GIF89a' -and [Text.Encoding]::ASCII.GetString($hdr, 16, 11) -eq 'NETSCAPE2.0' -and $hdr[$hdr.Length - 1] -eq 0x3B) ''
# 2. עד 256 צבעים - הצבעים המדויקים, בלי פיזור: מה שיוצא זהה בבייט למה שנכנס
$c1 = Frame 1 120; $c2 = Frame 5 120
$g2 = Join-Path $work 'enc2.gif'
[void](Encode @($c1, $c2) 10 $g2)
$d2 = Decode $g2 10
$same = $d2.Length -eq 2 * $W * $H * 3
if ($same) { for ($i = 0; $i -lt $c1.Length; $i++) { if ($d2[$i] -ne $c1[$i] -or $d2[$c1.Length + $i] -ne $c2[$i]) { $same = $false; break } } }
Check 'עד 256 צבעים: כל פיקסל בדיוק כמו במקור' $same ''
# 3. הרבה צבעים (תבנית סינתטית חדה, עם קפיצות של 0←255 - קשה יותר מכל תמונה אמיתית): קרוב למקור
$err = 0; for ($i = 0; $i -lt $f1.Length; $i++) { $err += [Math]::Abs([int]$d1[$i] - [int]$f1[$i]) }
$mae = $err / $f1.Length
Check 'הרבה צבעים: השגיאה הממוצעת קטנה' ($mae -lt 12) ('{0:N2}' -f $mae)
# 4. פריים אחד בלבד, ובלי אף פריים - קובץ שלם
$g3 = Join-Path $work 'enc3.gif'
$e3 = Encode (,$f1) 10 $g3
Check 'פריים אחד' ($e3.Written -eq 1 -and (Decode $g3 10).Length -eq $W * $H * 3) ''

# ================= היצירה מקובץ =================
Write-Host 'היצירה מקובץ'
$clip = Join-Path $work 'clip.mp4'; $portrait = Join-Path $work 'portrait.mp4'; $rot = Join-Path $work 'rot.mp4'; $mp3 = Join-Path $work 'tone.mp3'; $long = Join-Path $work 'long.mp4'
[void](Ffm ('-f lavfi -i testsrc2=size=640x360:rate=25:duration=4 -pix_fmt yuv420p -c:v libx264 -preset ultrafast "' + $clip + '"'))
[void](Ffm ('-f lavfi -i testsrc2=size=360x640:rate=25:duration=2 -pix_fmt yuv420p -c:v libx264 -preset ultrafast "' + $portrait + '"'))
$flat = Join-Path $work 'flat.mp4'
[void](Ffm ('-f lavfi -i testsrc2=size=640x360:rate=25:duration=2 -pix_fmt yuv420p -c:v libx264 -preset ultrafast "' + $flat + '"'))
[void](Ffm ('-display_rotation:v:0 90 -i "' + $flat + '" -c copy "' + $rot + '"'))
[void](Ffm ('-f lavfi -i sine=frequency=440:duration=3 -c:a libmp3lame "' + $mp3 + '"'))
[void](Ffm ('-f lavfi -i testsrc2=size=320x180:rate=10:duration=70 -pix_fmt yuv420p -c:v libx264 -preset ultrafast "' + $long + '"'))
Check 'קובצי הבדיקה נוצרו' ((Test-Path $clip) -and (Test-Path $portrait) -and (Test-Path $rot) -and (Test-Path $mp3) -and (Test-Path $long)) ''

$o1 = Join-Path $work 'make1.gif'
$r = Make $clip 0 4000 320 10 $o1 $null
Check 'קטע שלם, קטן: הצליח' ($r.Ok) $r.Error
Check 'בתוך ריבוע של 320, ביחס של המקור' ($r.Width -eq 320 -and $r.Height -eq 180) ('' + $r.Width + 'x' + $r.Height)
Check 'ארבעים פריימים לארבע שניות בעשר לשנייה' ([Math]::Abs($r.Frames - 40) -le 1) ('' + $r.Frames)
Check 'הגודל שדווח הוא גודל הקובץ' ($r.Bytes -eq (Get-Item $o1).Length -and $r.Bytes -gt 1000) ('' + $r.Bytes)
$dd = Decode $o1 10
Check 'ffmpeg פותח - וארבע שניות' ([Math]::Abs($dd.Length / (320 * 180 * 3) - 40) -le 1) ('' + ($dd.Length / (320 * 180 * 3)))
$o2 = Join-Path $work 'make2.gif'
$r = Make $clip 1000 2000 480 12 $o2 $null
Check 'קטע של שתי שניות מתוך הקובץ' ($r.Ok -and [Math]::Abs($r.Frames - 24) -le 1) ('' + $r.Frames)
Check 'לא מגדיל: 480 על קובץ של 640 - בתוך 480' ($r.Width -eq 480 -and $r.Height -eq 270) ('' + $r.Width + 'x' + $r.Height)
$r = Make $portrait 0 2000 480 12 (Join-Path $work 'p.gif') $null
Check 'וידאו עומד: הגובה 480, הרוחב קטן ממנו' ($r.Ok -and $r.Height -eq 480 -and $r.Width -lt $r.Height) ('' + $r.Width + 'x' + $r.Height)
$r = Make $rot 0 2000 480 12 (Join-Path $work 'r.gif') $null
Check 'וידאו מסובב (תג סיבוב): יוצא עומד, כמו בנגן' ($r.Ok -and $r.Height -gt $r.Width) ('' + $r.Width + 'x' + $r.Height)
$hebDir = Join-Path $work 'תיקייה בעברית'; New-Item -ItemType Directory $hebDir -Force | Out-Null
$o3 = Join-Path $hebDir 'גיף.gif'
$r = Make $clip 0 1000 320 10 $o3 $null
Check 'שמירה לתיקייה ולשם בעברית' ($r.Ok -and (Test-Path -LiteralPath $o3)) $r.Error
# ביטול אחרי כמה פריימים: אין קובץ חצי-גמור
$script:n = 0
$cancel = [Func[bool]] { $script:n++; return $script:n -gt 5 }
$o4 = Join-Path $work 'cancel.gif'
$r = Make $clip 0 4000 640 15 $o4 $cancel
Check 'ביטול באמצע: מדווח כביטול, והקובץ נמחק' ($r.Cancelled -and -not $r.Ok -and -not (Test-Path $o4)) ''
$r = Make (Join-Path $work 'nope.mp4') 0 2000 320 10 (Join-Path $work 'nope.gif') $null
Check 'קובץ שלא קיים: נכשל עם הודעה, בלי קובץ' (-not $r.Ok -and $r.Error.Length -gt 0 -and -not (Test-Path (Join-Path $work 'nope.gif'))) $r.Error

# ================= החלון =================
Write-Host 'החלון'
$gt = T 'GifDlg'
function Pump([scriptblock]$until, [int]$ms) {
    $end = [DateTime]::Now.AddMilliseconds($ms)
    while ([DateTime]::Now -lt $end) { [Windows.Forms.Application]::DoEvents(); if (& $until) { return $true }; Start-Sleep -Milliseconds 30 }
    return $false
}
# בפסיק: מערך שחוזר מפונקציה נפרש לעותק חדש - והבדיקות חיכו לשינוי בעותק שלא משתנה (קרה)

function F($d, $name) { $v = $gt.GetField($name, $IN).GetValue($d); if ($v -is [Array]) { return ,$v }; return $v }
# internal - PowerShell לא רואה אותם ישירות על האובייקט

function Title($d) { return [string](T 'Dlg').GetProperty('TitleText', $IN).GetValue($d, $null) }

function Sub($d) { return [string](T 'Dlg').GetProperty('SubtitleText', $IN).GetValue($d, $null) }

# לפי שם ומספר פרמטרים (Start יש בשתי צורות)
function Call($d, $name, $a) { $m = @($gt.GetMethods($IN) | Where-Object { $_.Name -eq $name -and $_.GetParameters().Count -eq @($a).Count })[0]; return $m.Invoke($d, $a) }
$mi = Probe $clip
$d = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mi, [long]500, [long]3500), $null)
[void]$d.Handle
Check 'כותרת: ״יצירת GIF״, והקטע מתחתיה' ((Title $d) -eq 'יצירת GIF' -and (Sub $d) -match '3\D{0,3} שניות') (Sub $d)
Check 'קטע של שלוש שניות - לא חסום' ($null -eq $gt.GetProperty('Blocked', $IN).GetValue($d, $null)) ''
[void](Call $d 'Start' @([int]1))
$made = F $d '_made'; $res = F $d '_res'
$okReady = Pump { $null -ne $made[1] } 60000
Check 'הבינוני מוכן' $okReady ''
$stats = (F $d '_stats').Text
Check 'שורת הפרטים: מידות, קצב, משקל, לולאה' ($stats -match '480' -and $stats -match '270' -and $stats -match '12' -and $stats -match 'MB|KB' -and $stats -match 'לולאה') $stats
Check 'התצוגה מנגנת את הגיף (לא ״מכין״)' (-not (F $d '_view').Busy) ''
$all = Pump { $null -ne $res[0] -and $null -ne $res[2] } 90000
Check 'הקטן והגדול נוצרו ברקע - ולכל אחד משקל אמיתי' ($all -and $res[0].Ok -and $res[2].Ok -and $res[0].Bytes -lt $res[1].Bytes -and $res[1].Bytes -lt $res[2].Bytes) ('' + $res[0].Bytes + ' < ' + $res[1].Bytes + ' < ' + $res[2].Bytes)
$sizes = F $d '_sizes'
Check 'ליד כל גודל - המשקל שלו' (($sizes | Where-Object { $_.Sub -match 'MB|KB' }).Count -eq 3) (($sizes | ForEach-Object { $_.Sub }) -join ' | ')
[void](Call $d 'Pick' @([int]0))
Check 'מעבר לקטן - מיד, בלי ליצור מחדש' (-not (F $d '_view').Busy -and (F $d '_sel') -eq 0 -and $sizes[0].Checked -and -not $sizes[1].Checked) ''
$save1 = Join-Path $work 'saved-small.gif'
(F $d '_out').Text = $save1
$ok = Call $d 'OnOk' @()
Check 'שמירה: הקובץ נשמר, זהה למה שהוצג' ((Test-Path $save1) -and (Get-Item $save1).Length -eq $res[0].Bytes) ''
Check 'החלון נשאר פתוח, ואומר שנשמר' (-not $ok -and (F $d '_note').Text -match 'נשמר') (F $d '_note').Text
Check 'אחרי שמירה: ״סגירה״ ו״פתיחת התיקייה״, בלי ״ביטול״' ((F $d '_ok').Text -eq 'סגירה' -and $null -ne (F $d '_folder') -and -not [bool](T 'Dlg').GetMethod('SelfVisible', $ST).Invoke($null, @((T 'Dlg').GetProperty('CancelButton', $IN -bor [Reflection.BindingFlags]::DeclaredOnly).GetValue($d, $null)))) ''
$tmps = @($made | Where-Object { $_ })
Check 'שלושה קבצים זמניים קיימים לפני הסגירה' ($tmps.Count -eq 3 -and @($tmps | Where-Object { Test-Path $_ }).Count -eq 3) ''
$d.Close(); $d.Dispose()
Check 'אחרי הסגירה: הזמניים נמחקו' (@($tmps | Where-Object { Test-Path $_ }).Count -eq 0) ''

# ״שמירה״ לפני שמוכן: נשמר לבד כשמוכן
$d = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mi, [long]0, [long]2000), $null)
[void]$d.Handle
[void](Call $d 'Start' @([int]1))
$save2 = Join-Path $work 'saved-later.gif'
(F $d '_out').Text = $save2
$ok = Call $d 'OnOk' @()
Check '״שמירה״ באמצע היצירה: מחכה, ואומר שיישמר' (-not $ok -and (F $d '_note').Text -match 'יישמר') (F $d '_note').Text
$later = Pump { Test-Path $save2 } 60000
Check '...ונשמר כשמוכן' ($later -and (F $d '_saved')) ''
$d.Close(); $d.Dispose()
# שם בלי סיומת - מקבל .gif
$d = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mi, [long]0, [long]1000), $null)
[void]$d.Handle; [void](Call $d 'Start' @([int]1)); [void](Pump { $null -ne (F $d '_made')[1] } 60000)
(F $d '_out').Text = (Join-Path $work 'noext')
[void](Call $d 'OnOk' @())
Check 'שם בלי סיומת - נשמר כ-.gif' (Test-Path (Join-Path $work 'noext.gif')) ''
$d.Close(); $d.Dispose()

# יותר מדקה. **2.12.2026 - הקטע נבחר בחלון עצמו:** וידאו ארוך בלי סימון נפתח על חמש שניות מהמקום של הנגן (עד אז - חסום, ״סמנו על הציר״)
$mil = Probe $long
$d = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mil, [long]-1, [long]-1), $null)
[void]$d.Handle
Check 'וידאו של 70 שניות בלי קטע: נפתח על חמש שניות (מהנגן; בבדיקה - מההתחלה), לא חסום' ($null -eq $gt.GetProperty('Blocked', $IN).GetValue($d, $null) -and (F $d '_from') -eq 0 -and (F $d '_dur') -eq 5000) ('' + (F $d '_from') + ' / ' + (F $d '_dur'))
Check '...והקטע בשדות ובפס: 00:00.0 עד 00:05.0' ((F $d '_fromF').Text -eq '00:00.0' -and (F $d '_toF').Text -eq '00:05.0' -and (F $d '_bar').End -eq 5000 -and (F $d '_bar').Duration -eq $mil.DurationMs) ((F $d '_fromF').Text + ' - ' + (F $d '_toF').Text)
# מאריכים בפס לשנייה 62: חסום, וההסבר אומר לקצר בפס
[void](Call $d 'ApplyRange' @([long]0, [long]62000))
$bl = $gt.GetProperty('Blocked', $IN).GetValue($d, $null)
Check 'הקטע הוארך ל-62 שניות: חסום, ״שמירה״ כבויה, וההסבר בתצוגה אומר לקצר בפס' ($bl -match 'בפס' -and $bl -match 'דקה' -and $bl -notmatch 'חצי דקה' -and -not (F $d '_ok').Enabled -and (F $d '_view').Message -eq $bl -and (F $d '_bar').Enabled) $bl
# הקלדה בשדה: אחרי רגע בלי הקלדה - הקטע החדש, והגיף נוצר מחדש
(F $d '_toF').Text = '00:03.0'
$typed = Pump { (F $d '_dur') -eq 3000 } 4000
Check 'הקלדה של סוף בשדה (00:03.0): אחרי רגע - קטע של 3 שניות, לא חסום, ונוצר מחדש' ($typed -and $null -eq $gt.GetProperty('Blocked', $IN).GetValue($d, $null) -and (F $d '_working') -eq 1) ('' + (F $d '_dur'))
$ready3 = Pump { $null -ne (F $d '_made')[1] } 60000
Check '...והגיף של 3 שניות: 36 פריימים (12 לשנייה)' ($ready3 -and [Math]::Abs((F $d '_res')[1].Frames - 36) -le 1) ('' + (F $d '_res')[1].Frames)
(F $d '_fromF').Text = '00:'
Check 'ערך חלקי בשדה (״00:״ באמצע הקלדה) - לא משנה כלום' ((F $d '_bar').Start -eq 0 -and (F $d '_dur') -eq 3000) ''
$d.Close(); $d.Dispose()
$d = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mil, [long]1000, [long]61500), $null)
Check 'קטע מסומן של 60.5 שניות: חסום' ($null -ne $gt.GetProperty('Blocked', $IN).GetValue($d, $null)) ''
$d.Dispose()
$d = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mil, [long]1000, [long]61000), $null)
Check 'קטע של דקה בדיוק: מותר, עם אזהרה על משקל' ($null -eq $gt.GetProperty('Blocked', $IN).GetValue($d, $null) -and (F $d '_note').Text -match '15') (F $d '_note').Text
$d.Dispose()
# קובץ קול
$mia = Probe $mp3
$d = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mia, [long]-1, [long]-1), $null)
Check 'קובץ קול: חסום, ואומר שאין תמונה' ($gt.GetProperty('Blocked', $IN).GetValue($d, $null) -match 'קול') ''
$d.Dispose()

# הכלי ברשימה פותח את החלון החדש; כלי אחר - את הכללי
$tools = (T 'MediaTools').GetMethod('All', $ST).Invoke($null, @())
$gifTool = $null; $other = $null
foreach ($t in $tools) { if ($t.Name -eq 'יצירת GIF מהקטע המסומן') { $gifTool = $t } elseif ($null -eq $other -and $null -eq $t.OwnDialog) { $other = $t } }
$open = (T 'ToolsDlg').GetMethod('Open', $ST)
$w1 = $open.Invoke($null, @($null, $gifTool, $mi, [long]0, [long]2000, [long]0)); $w2 = $open.Invoke($null, @($null, $other, $mi, [long]0, [long]2000, [long]0))
Check 'ברשימת הכלים: הגיף נפתח בחלון החדש, ושאר הכלים בכללי' ($w1.GetType().Name -eq 'GifDlg' -and $w2.GetType().Name -eq 'ToolRunDlg') ($w1.GetType().Name + ' / ' + $w2.GetType().Name)
$w1.Dispose(); $w2.Dispose()

# ================= עריכה (1.12.2026): מהירות, כיוון, חיתוך, כתוביות =================
Write-Host 'עריכה'
function Edit([double]$speed, [int]$dir, $crop) {
    $e = [Activator]::CreateInstance((T 'GifEdit')); $e.Speed = $speed; $e.Direction = $dir
    if ($null -ne $crop) { $e.Crop = $crop }
    return $e
}
function MakeE($in, [long]$from, [long]$dur, [int]$box, [int]$fps, $out, $e) {
    return (T 'GifMaker').GetMethod('MakeWith', $ST).Invoke($null, @([string]$in, $from, $dur, $box, $fps, [string]$out, $null, $null, (Opts), $e))
}
$eN = Join-Path $work 'e-normal.gif'; $rN = MakeE $clip 0 2000 320 10 $eN (Edit 1 0 $null)
$r2 = MakeE $clip 0 2000 320 10 (Join-Path $work 'e-fast.gif') (Edit 2 0 $null)
$rH = MakeE $clip 0 2000 320 10 (Join-Path $work 'e-half.gif') (Edit 0.5 0 $null)
Check 'מהירות: פי 2 - חצי מהפריימים, חצי מהירות - פי שניים' ($rN.Ok -and $r2.Ok -and $rH.Ok -and [Math]::Abs($r2.Frames - 10) -le 1 -and [Math]::Abs($rH.Frames - 40) -le 2) ('' + $rN.Frames + ' / ' + $r2.Frames + ' / ' + $rH.Frames)
$eR = Join-Path $work 'e-rev.gif'; $rR = MakeE $clip 0 2000 320 10 $eR (Edit 1 1 $null)
$dN = Decode $eN 10; $dR = Decode $eR 10; $fsz = 320 * 180 * 3
function FrameDiff($a, [int]$ia, $b, [int]$ib) { $s = 0; for ($i = 0; $i -lt $fsz; $i += 7) { $s += [Math]::Abs([int]$a[$ia * $fsz + $i] - [int]$b[$ib * $fsz + $i]) }; return $s / ($fsz / 7) }
$nF = [int]($dN.Length / $fsz)
Check 'הפוך: הפריים הראשון הוא האחרון של הרגיל, ולהפך' ($rR.Ok -and $rR.Frames -eq $rN.Frames -and (FrameDiff $dR 0 $dN ($nF - 1)) -lt 4 -and (FrameDiff $dR ($nF - 1) $dN 0) -lt 4 -and (FrameDiff $dR 0 $dN 0) -gt 5) ('{0:N1} / {1:N1} / {2:N1}' -f (FrameDiff $dR 0 $dN ($nF - 1)), (FrameDiff $dR ($nF - 1) $dN 0), (FrameDiff $dR 0 $dN 0))
$rB = MakeE $clip 0 2000 320 10 (Join-Path $work 'e-boom.gif') (Edit 1 2 $null)
Check 'בומרנג: קדימה ואחורה בלי לחזור על הקצוות (2n-2)' ($rB.Ok -and $rB.Frames -eq 2 * $rN.Frames - 2) ('' + $rB.Frames + ' מול ' + $rN.Frames)
$tmpRaw = @(Get-ChildItem (T 'Ff').GetMethod('TempDir', $ST).Invoke($null, @()) -Filter 'gif-frames-*' -ErrorAction SilentlyContinue)
Check 'הפוך ובומרנג: קובץ הפריימים הזמני נמחק' ($tmpRaw.Count -eq 0) ('' + $tmpRaw.Count)
$sq = $gt.GetMethod('CenterCrop', $ST).Invoke($null, @($mi, [float]1))
Check 'ריבוע באמצע של 640x360: רוחב 0.5625, כל הגובה, ממורכז' ([Math]::Abs($sq.Width - 0.5625) -lt 0.001 -and [Math]::Abs($sq.Height - 1) -lt 0.001 -and [Math]::Abs($sq.X - 0.21875) -lt 0.001) ('' + $sq)
$rS = MakeE $clip 0 1000 480 10 (Join-Path $work 'e-sq.gif') (Edit 1 0 $sq)
$fc = $gt.GetMethod('FitCrop', $ST).Invoke($null, @($mi, [int]480, $sq))
Check 'חיתוך לריבוע: הגיף ריבוע, והחלון מראה את אותן מידות' ($rS.Ok -and $rS.Width -eq $rS.Height -and $rS.Width -eq $fc.Width -and $rS.Height -eq $fc.Height) ('' + $rS.Width + 'x' + $rS.Height + ' / ' + $fc.Width + 'x' + $fc.Height)
$nc = $gt.GetMethod('NormalCrop', $ST)
Check 'מסגרת כמעט מלאה = בלי חיתוך; קטנה מדי - לפחות 8%' (($nc.Invoke($null, @([Drawing.RectangleF]::new(0, 0, 0.998, 1)))).IsEmpty -and ($nc.Invoke($null, @([Drawing.RectangleF]::new(0.5, 0.5, 0.01, 0.01)))).Width -ge 0.079) ''
# כתוביות: צרובות בתחתית, ולמעלה - אותה תמונה
$cueT = T 'Cue'
$cl = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($cueT))
$cl.Add([Activator]::CreateInstance($cueT, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @([int64]0, [int64]4000, [string]'כתובית בתוך הגיף'), $null))
$assArgs = [object[]]@($cl, [Activator]::CreateInstance((T 'SubStyle')), [int]640, [int]360, [long]0, $null)
$eS = Edit 1 0 $null; $eS.SubsFile = (T 'Burn').GetMethod('WriteTempAss', $ST).Invoke($null, $assArgs); $eS.SubsDir = $assArgs[5]
$gS = Join-Path $work 'e-subs.gif'; $rSub = MakeE $clip 0 2000 320 10 $gS $eS
$dS = Decode $gS 10
$bot = 0; $top = 0; $row = 320 * 3
for ($y = 0; $y -lt 180; $y++) { for ($x = 0; $x -lt $row; $x += 3) { $i = $y * $row + $x; $v = [Math]::Abs([int]$dS[$i] - [int]$dN[$i]); if ($y -ge 135) { $bot += $v } elseif ($y -lt 90) { $top += $v } } }
Check 'כתוביות: בתחתית הגיף יש טקסט, למעלה - כמו בלי' ($rSub.Ok -and $bot -gt 5 * $top -and $bot -gt 20000) ('תחתית ' + $bot + ', למעלה ' + $top)

# החלון: כרטיסי העריכה
$dE = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mi, [long]0, [long]2000, $cl, [Activator]::CreateInstance((T 'SubStyle'))), $null)
[void]$dE.Handle
$opts = F $dE '_opts'
Check 'ארבעה כרטיסים: מהירות, כיוון, חיתוך, כתוביות - רגיל, וכתוביות כבויות' ($opts.Count -eq 4 -and $opts[0].Sub -eq 'רגילה' -and $opts[1].Sub -eq 'רגיל' -and $opts[2].Sub -eq 'כל התמונה' -and $opts[3].Sub -eq 'בלי' -and -not ($opts | Where-Object { $_.Checked })) (($opts | ForEach-Object { $_.Sub }) -join ' | ')
$noCues = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mi, [long]0, [long]2000), $null)
Check 'בלי כתוביות בקטע: הכרטיס כבוי ואומר ״אין בקטע״' (-not (F $noCues '_opts')[3].Enabled -and (F $noCues '_opts')[3].Sub -eq 'אין בקטע') ''
$noCues.Dispose()
[void](Call $dE 'Start' @([int]1)); [void](Pump { $null -ne (F $dE '_made')[1] } 60000)
$g0 = F $dE '_gen'
[void](Call $dE 'SetSpeed' @([double]2))
Check 'שינוי מהירות: מה שנוצר נזרק ונוצר מחדש, והכרטיס מודגש' ($null -eq (F $dE '_made')[1] -and (F $dE '_gen') -gt $g0 -and $opts[0].Checked -and $opts[0].Sub -eq 'פי 2') ''
[void](Call $dE 'SetSubs' @($true))
$assFile = (F $dE '_edit').SubsFile; $assDir = (F $dE '_edit').SubsDir
Check 'כתוביות: ASS זמני במידות התמונה, והכרטיס ״בתוך הגיף״' ($assFile -and (Test-Path (Join-Path $assDir $assFile)) -and $opts[3].Sub -eq 'בתוך הגיף' -and (Get-Content -Encoding UTF8 (Join-Path $assDir $assFile)) -match 'PlayResY: 360') $assFile
$ready2 = Pump { $null -ne (F $dE '_made')[1] } 60000
Check '...והגיף החדש מוכן: חצי מהפריימים' ($ready2 -and [Math]::Abs((F $dE '_res')[1].Frames - 12) -le 1) ('' + (F $dE '_res')[1].Frames)
# מצב חיתוך: מסגרת בתצוגה, Enter מחיל
$vw = F $dE '_view'
if ($null -eq $vw.Poster) { $vw.Poster = New-Object Drawing.Bitmap 640, 360 }
[void](Call $dE 'BeginCrop' @([float]1))
Check 'חיתוך: מצב מסגרת בתצוגה, ו״שמירה״ כבויה בינתיים' ($vw.Cropping -and -not (F $dE '_ok').Enabled -and [Math]::Abs($vw.Crop.Width - 0.5625) -lt 0.001) ''
[void](Call $dE 'EndCrop' @($true))
Check '...״סיום״: הגיף נחתך לריבוע, והגדלים במידות החדשות' (-not $vw.Cropping -and -not (F $dE '_edit').Crop.IsEmpty -and (F $dE '_sizes')[0].Sub -match '320 × 320') (F $dE '_sizes')[0].Sub
[void](Call $dE 'SetSubs' @($false))
Check 'כתוביות כבויות שוב: ה-ASS הזמני נמחק' (-not (Test-Path (Join-Path $assDir $assFile)) -and $null -eq (F $dE '_edit').SubsFile) ''
$dE.Close(); $dE.Dispose()
# קטע של דקה, חצי מהירות ובומרנג = ארבע דקות: חסום; וחוזר כשמבטלים
$dL = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mil, [long]1000, [long]61000), $null)
[void]$dL.Handle
$eL = F $dL '_edit'; $eL.Speed = 0.5; $eL.Direction = 2
[void](Call $dL 'UpdateNote' @())
$blL = $gt.GetProperty('Blocked', $IN).GetValue($dL, $null)
Check 'דקה, חצי מהירות ובומרנג: חסום, ואומר מה לשנות' ($blL -match 'בומרנג' -and -not (F $dL '_ok').Enabled -and -not (F $dL '_sizes')[1].Enabled -and (F $dL '_opts')[0].Enabled) $blL
$eL.Speed = 1; $eL.Direction = 0
[void](Call $dL 'UpdateNote' @())
Check '...וכשמחזירים לרגיל - הכפתורים חוזרים' ((F $dL '_ok').Enabled -and (F $dL '_sizes')[1].Enabled) ''
$dL.Dispose()

# אנגלית
[void](T 'Lang').GetMethod('Set', $ST).Invoke($null, @([string]'en'))
$d = [Activator]::CreateInstance($gt, $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($null, $mi, [long]500, [long]3500), $null)
# בלי שדה הנתיב: תיקיית משתמש עם שם בעברית היא נתון, לא טקסט של הממשק - כך נכשל ב-test-all, שם TEMP בשמו המלא
$hebLeft = @(($d.Controls | Where-Object { $_.GetType().Name -ne 'Field' } | ForEach-Object { $_.Text }) + (Title $d) + (Sub $d) + (($sizes = F $d '_sizes') | ForEach-Object { $_.Sub }) + ((F $d '_opts') | ForEach-Object { $_.Sub }) | Where-Object { $_ -match '[֐-׿]' })
Check 'באנגלית: אין טקסט עברי בחלון' ($hebLeft.Count -eq 0 -and (Title $d) -eq 'Make a GIF') ($hebLeft -join ' | ')
$d.Dispose()
[void](T 'Lang').GetMethod('Set', $ST).Invoke($null, @([string]'he'))

Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
Write-Host ''
Write-Host ("{0} passed, {1} failed" -f $pass, $fail)
if ($fail -gt 0) { exit 1 }
