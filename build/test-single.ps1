# test-single.ps1 - **עותק אחד של התוכנה** (0.8.51, `SingleInstance`) על ה-EXE האמיתי, מתיקייה נפרדת (לא dist ולא המותקנת).
# לא חבילה של test-all: מריץ את התוכנה בלי SUBSTUDIO_TEST (שם המנגנון כבוי), וחלון שלה עולה על המסך לכמה שניות. סבב לפני גרסה.
# בודק: פתיחה שנייה יוצאת; פתיחה עם קובץ - נפתח בראשון (ברשימת האחרונים - הכותרת תמיד ״Subtext״); ``--after`` מחכה בלי חלון
# ועולה כשהראשון יוצא; ואחריו - שוב עותק אחד; חלון ממוזער חוזר ועולה לחזית.
$ErrorActionPreference = 'Stop'
Remove-Item Env:SUBSTUDIO_TEST -ErrorAction SilentlyContinue
$dir = 'D:\Claude\_ss-single'
New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item 'D:\Claude\subtitle-studio\dist\Subtext.exe' "$dir\Subtext.exe" -Force
# שם חדש בכל ריצה: כך ״ראשון באחרונים״ מוכיח שהקובץ נפתח עכשיו, ולא בריצה קודמת
Get-ChildItem $dir -Filter 'סרטון בדיקה*.mp4' -ErrorAction SilentlyContinue | Remove-Item -Force
$media = "$dir\סרטון בדיקה " + (Get-Date -Format 'HHmmss') + ".mp4"
Copy-Item 'D:\Claude\_ss-sweep\media\clip.mp4' $media
$exe = "$dir\Subtext.exe"
function Mine { @(Get-Process Subtext -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) }
function WaitWin($p, $sec) { $end = (Get-Date).AddSeconds($sec); while ((Get-Date) -lt $end) { $p.Refresh(); if ($p.HasExited) { return $false }; if ($p.MainWindowHandle -ne 0) { return $true }; Start-Sleep -Milliseconds 200 }; return $false }
$fail = 0
function Check($ok, $what) { if ($ok) { Write-Host "  ok    $what" } else { Write-Host "  FAIL  $what"; $script:fail++ } }

foreach ($p in Mine) { $p.Kill() }
# 1. העותק הראשון
$a = Start-Process $exe -PassThru
Check (WaitWin $a 40) 'הראשון עלה עם חלון'
Start-Sleep 2
# 2. פתיחה שנייה בלי קובץ - יוצאת, ונשאר אחד
$b = Start-Process $exe -PassThru
$bExit = $b.WaitForExit(15000)
Check $bExit 'השני יצא תוך 15 שניות'
Start-Sleep 1
Check ((Mine).Count -eq 1) ("נשאר עותק אחד (" + (Mine).Count + ")")
# 3. פתיחה עם קובץ - הקובץ נפתח בראשון
$c = Start-Process $exe -ArgumentList ('"' + $media + '"') -PassThru
Check ($c.WaitForExit(15000)) 'השלישי (עם קובץ) יצא'
$ini = Join-Path $env:APPDATA 'SubtitleStudio\settings.ini'
$end = (Get-Date).AddSeconds(20); $first = ''
while ((Get-Date) -lt $end) { $first = (Get-Content $ini -Encoding UTF8 | Where-Object { $_ -like 'recent=*' } | Select-Object -First 1); if ($first -eq ('recent=' + $media)) { break }; Start-Sleep -Milliseconds 300 }
Check ($first -eq ('recent=' + $media)) ("הקובץ נפתח בחלון הראשון (ראשון באחרונים): " + $first)
Check ((Mine).Count -eq 1) 'עדיין עותק אחד'
# 4. הפעלה מחדש עם --after: מחכה שהראשון ייצא, ואז עולה
$d = Start-Process $exe -ArgumentList ('--after ' + $a.Id) -PassThru
Start-Sleep 3
$d.Refresh()
Check (-not $d.HasExited -and $d.MainWindowHandle -eq 0) 'הממתין חי ובלי חלון כל עוד הראשון פתוח'
[void]$a.CloseMainWindow()
Check ($a.WaitForExit(20000)) 'הראשון נסגר'
Check (WaitWin $d 40) 'הממתין עלה עם חלון אחרי שהראשון יצא'
# 5. ועכשיו הוא העותק היחיד: פתיחה נוספת מגיעה אליו
$e = Start-Process $exe -PassThru
Check ($e.WaitForExit(15000)) 'פתיחה נוספת אחרי ההפעלה מחדש יצאה'
Check ((Mine).Count -eq 1) 'עותק אחד אחרי ההפעלה מחדש'
foreach ($p in Mine) { [void]$p.CloseMainWindow(); if (-not $p.WaitForExit(15000)) { $p.Kill() } }

# 6. חלון ממוזער חוזר ועולה לחזית
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class SingleW { [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); }
'@
$m = Start-Process $exe -PassThru
[void](WaitWin $m 40); Start-Sleep 2
$h = $m.MainWindowHandle
[void][SingleW]::ShowWindow($h, 6); Start-Sleep 1
$n = Start-Process $exe -PassThru
[void]$n.WaitForExit(15000); Start-Sleep 2
Check (-not [SingleW]::IsIconic($h)) 'חלון ממוזער חזר כשפתחו שוב'
Check ([SingleW]::GetForegroundWindow() -eq $h) 'והוא בחזית'
foreach ($p in Mine) { [void]$p.CloseMainWindow(); if (-not $p.WaitForExit(15000)) { $p.Kill() } }
Write-Host ''
Write-Host ("failing: " + $fail)
exit $fail
