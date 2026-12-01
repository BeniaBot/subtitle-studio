# צילום של כל חלון בתוכנה, **מחוץ למסך** - בלי לפתוח שום דבר מול המשתמש ובלי
# לגנוב את המיקוד. בשביל הסבב החזותי: לפני/אחרי, שתי ערכות, שתי שפות.
#
#   shots.ps1                    כל החלונות, ערכה כהה, עברית
#   shots.ps1 -Light -Lang en    ערכה בהירה, אנגלית
#   shots.ps1 -Only Export,Main  רק אלה
#
# הפלט: %TEMP%\ss-shots\<ערכה>-<שפה>\<שם>.png
# **החלון הראשי לא כאן:** מחוץ למסך ובלי Show הוא לא מסדר את עצמו (DoLayout לא
# מספיק). בשבילו test-real-open.ps1 (עם סרט) או test-run.ps1 (מסך הפתיחה).
# ‏dialog-gallery.ps1 הישן מציג כל חלון על המסך (Show) ולוקח את המיקוד. לא להשתמש בו
# כשבנימין ליד המחשב.
param([string[]]$Only = @(), [switch]$Light, [string]$Lang = 'he', [double]$Scale = 1.25, [switch]$Tools)

$ErrorActionPreference = 'Stop'
$env:SUBSTUDIO_TEST = '1'
# עם -File רשימה מופרדת בפסיקים מגיעה כמחרוזת אחת, ואף שם לא התאים (קרה)
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ -ne '' })
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System.Runtime.InteropServices;
public static class ShotDpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }
'@
[void][ShotDpi]::SetProcessDPIAware()

$root = Split-Path $PSScriptRoot -Parent
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'dist\Subtext.exe')))
$ST = [Reflection.BindingFlags]'NonPublic,Public,Static'
$IN = [Reflection.BindingFlags]'NonPublic,Public,Instance'
function TY($n) { return $asm.GetType("SubtitleStudio.$n") }
function NewOf($n, $argv) { return [Activator]::CreateInstance((TY $n), $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, $argv, $null) }

(TY 'Theme').GetField('Scale', $ST).SetValue($null, [float]$Scale)
(TY 'Theme').GetField('Dark', $ST).SetValue($null, (-not $Light))
[void](TY 'Lang').GetMethod('Set', $ST).Invoke($null, @([string]$Lang))
if (-not (TY 'Fonts').GetProperty('Ready', $ST).GetValue($null, $null)) { throw 'the embedded font did not load - is dist\Subtext.exe a build.cmd build?' }

$dest = Join-Path $env:TEMP ('ss-shots\' + $(if ($Light) { 'light' } else { 'dark' }) + '-' + $Lang)
New-Item -ItemType Directory -Force $dest | Out-Null

# ---- חומרים ----
$doc = NewOf 'Doc' @()
$dcues = (TY 'Doc').GetField('Cues', $IN).GetValue($doc)
foreach ($c in @(@(1000, 4000, 'שלום לכולם, וברוכים הבאים'), @(5500, 9000, 'This is a test line'))) { $dcues.Add((NewOf 'Cue' @([int64]$c[0], [int64]$c[1], [string]$c[2]))) }
$style = NewOf 'SubStyle' @()
$media = Join-Path $env:TEMP 'ss-gallery\test.mp4'
if (-not (Test-Path $media)) { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'make-testmedia.ps1') | Out-Null }
# קובץ אחר, למשל קובץ קול: SHOT_MEDIA=נתיב, עם -Tools או -Only Tools,FitSize,Export (0.8.48)
if ($env:SHOT_MEDIA) { $media = $env:SHOT_MEDIA }
[void](TY 'Runtime').GetMethod('Prepare', $ST).Invoke($null, @())
$mi = (TY 'Ff').GetMethod('ProbeFile', $ST).Invoke($null, @([string]$media))
# לפי השם המלא בעברית, דרך התרגום. עם תבנית עברית הצילום באנגלית לא מצא את הכלי
# ונפל לכלי הראשון (״החלפת הפסקול״ צולם בשם FitSize)
function ToolNamed($he) {
    $want = [string](TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null).Invoke($null, @([string]$he))
    $all = (TY 'MediaTools').GetMethod('All', $ST).Invoke($null, @())
    foreach ($x in $all) { if ((TY 'MediaTool').GetField('Name', $IN).GetValue($x) -eq $want) { return $x } }
    throw "no tool named $he"
}
$rel = [Activator]::CreateInstance((TY 'Updater+Release')); $rel.Version = '0.9.9'; $rel.Notes = 'x'
$sum = (TY 'Changelog').GetMethod('Build', $ST).Invoke($null, @([string][IO.File]::ReadAllText((Join-Path $root 'changelog.json'), [Text.Encoding]::UTF8), [string]$(if ($env:SHOT_FROM) { $env:SHOT_FROM } else { '0.1.0' }), [string]$(if ($env:SHOT_TO) { $env:SHOT_TO } else { '0.7.0' })))

function MainWith([int]$w, [int]$h, [bool]$withMedia)
{
    $m = [Activator]::CreateInstance((TY 'MainForm'))
    $m.Size = New-Object Drawing.Size $w, $h
    if ($withMedia)
    {
        [void](TY 'MainForm').GetMethod('OpenMedia', $IN).Invoke($m, @([string]$media))
        $mdoc = (TY 'MainForm').GetField('_doc', $IN).GetValue($m)
        $mc = (TY 'Doc').GetField('Cues', $IN).GetValue($mdoc)
        foreach ($c in @(@(800, 2600, 'ברוכים הבאים לשיעור'), @(2900, 5200, 'היום נלמד על כתוביות'), @(5600, 8400, 'Subtitles in English, too'))) { $mc.Add((NewOf 'Cue' @([int64]$c[0], [int64]$c[1], [string]$c[2]))) }
    }
    return $m
}

# חלון התקדמות באמצע עבודה (62%). העבודה עצמה לא רצה: היא מתחילה ב-Load,
# ו-Load לא קורה מחוץ למסך.
function ProgressSample
{
    $job = [Activator]::CreateInstance((TY 'FfJob'))
    # טקסטים אמיתיים, דרך התרגום: עם עברית קבועה הצילום באנגלית הראה חלון עברי
    $ltp = (TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null); $lfp = (TY 'Lang').GetMethod('F', $ST)
    $pd = NewOf 'ProgressDlg' @([string]$ltp.Invoke($null, @('התאמה לגודל קובץ מבוקש')), $job)
    foreach ($f in @('_prog', '_shown')) { (TY 'ProgressDlg').GetField($f, $IN).SetValue($pd, [double]0.62) }
    (TY 'ProgressDlg').GetField('_phase', $IN).SetValue($pd, [float]0.55)
    (TY 'ProgressDlg').GetField('_status', $IN).SetValue($pd, [string]$lfp.Invoke($null, @([string]'שלב {0} מתוך {1}  ·  {2}', [object[]]@('2', '2', [string]$ltp.Invoke($null, @('שמירה בגודל המבוקש'))))))
    return $pd
}
# תפריט קופץ לדוגמה, עם פריט בריחוף - כמו תפריט ״כתוביות״
function MenuSample
{
    $mt = TY 'MenuItem'
    $mk = $mt.GetMethod('Make', $ST)
    # דרך התרגום, כמו בתוכנה: עם טקסט קבוע הצילום באנגלית הראה תפריט עברי
    $lt = (TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null)
    function L($s) { return [string]$lt.Invoke($null, @([string]$s)) }
    $list = [Activator]::CreateInstance([System.Collections.Generic.List`1].MakeGenericType($mt))
    # פריטים אמיתיים מתפריט הכתוביות (MainForm.SubtitleMenuItems), עם כותרת קטע
    $list.Add($mt.GetMethod('Group', $ST).Invoke($null, @((L 'קובץ'))))
    $list.Add($mk.Invoke($null, @((L 'פרויקט חדש'), (L 'סוגר את הקובץ והכתוביות וחוזר למסך הפתיחה (Ctrl+N)'), [Enum]::Parse((TY 'Ico'), 'Plus'), $null)))
    $list.Add($mk.Invoke($null, @((L 'שמירת הפרויקט'), (L 'קובץ המקור, הכתוביות והעיצוב יחד - כדי להמשיך אחר כך'), [Enum]::Parse((TY 'Ico'), 'Save'), $null)))
    $list.Add($mt.GetMethod('Sep', $ST).Invoke($null, @()))
    $list.Add($mk.Invoke($null, @((L 'חיפוש בכתוביות'), (L 'לקפוץ לכתובית שמכילה מילה (Ctrl+F)'), [Enum]::Parse((TY 'Ico'), 'Search'), $null)))
    $list.Add($mk.Invoke($null, @((L 'תרגום אוטומטי עם AI'), (L 'בוחרים שפה והכתוביות מתורגמות במקום - התזמונים נשמרים'), [Enum]::Parse((TY 'Ico'), 'Sparkles'), $null)))
    $pm = [Activator]::CreateInstance((TY 'PopupMenu'), $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($list, [int]350), $null)
    (TY 'PopupMenu').GetField('_hover', $IN).SetValue($pm, 1)
    return $pm
}

# ״יצירת GIF״ (1.12.2026): החלון מתחיל ליצור רק ב-Shown, ומחוץ למסך אין Shown - כאן יוצרים ביד (GifMaker, אותו קוד) וממלאים את
# המצב שרוצים לראות: ready (מוכן, ולצד כל גודל המשקל), busy (באמצע, 42%), saved (אחרי שמירה), long (קטע של יותר מדקה)
function GifSample([string]$state)
{
    $gt = TY 'GifDlg'
    $a = [int64]1000; $b = [int64]$(if ($state -eq 'long') { 76000 } else { 6000 })
    if ($state -ne 'long' -and $mi.DurationMs -lt $b) { $b = [int64]$mi.DurationMs }
    # ״edited״ (1.12.2026): פי 2, בומרנג, ריבוע, וכתוביות בתוך הגיף; ״crop״ - מצב החיתוך על התמונה
    $d = NewOf 'GifDlg' @($null, $mi, $a, $b, $dcues, $style)
    if ($state -eq 'long') { return $d }
    $edit = $gt.GetProperty('Edit', $IN).GetValue($d)
    if ($state -eq 'edited')
    {
        $edit.Speed = [double]2; $edit.Direction = 2
        $edit.Crop = $gt.GetMethod('CenterCrop', $ST).Invoke($null, @($mi, [float]1))
        $gt.GetField('_subsOn', $IN).SetValue($d, $true)
        [void]$gt.GetMethod('PrepareSubs', $IN).Invoke($d, @())
        [void]$gt.GetMethod('RefreshOpts', $IN).Invoke($d, @())
    }
    $view = $gt.GetField('_view', $IN).GetValue($d)
    $fit = $gt.GetMethod('Fit', $ST).Invoke($null, @($mi, [int]480))
    $view.Poster = (TY 'FrameGrabber').GetMethod('Grab', $ST, $null, [Type[]]@([string], [long], [int], [int]), $null).Invoke($null, @([string]$media, [long]$(if ($a -gt 0) { $a } else { 0 }), [int]($fit.Width -band -2), [int]($fit.Height -band -2)))
    if ($state -eq 'busy')
    {
        $view.Busy = $true; $view.Progress = 0.42
        $view.Status = [string](TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null).Invoke($null, @('מכין את ה-GIF…'))
        return $d
    }
    $res = $gt.GetField('_res', $IN).GetValue($d); $made = $gt.GetField('_made', $IN).GetValue($d)
    $boxes = $gt.GetField('Boxes', $ST).GetValue($null); $rates = $gt.GetField('Rates', $ST).GetValue($null)
    $from = [long]$(if ($a -gt 0) { $a } else { 0 }); $dur = [long]$(if ($b -gt $a -and $a -ge 0) { $b - $a } else { $mi.DurationMs })
    for ($k = 0; $k -lt 3; $k++)
    {
        $p = Join-Path $env:TEMP ("ss-shot-gif-$k.gif")
        $r = (TY 'GifMaker').GetMethod('MakeWith', $ST).Invoke($null, @([string]$media, $from, $dur, [int]$boxes[$k], [int]$rates[$k], [string]$p, $null, $null, [Activator]::CreateInstance((TY 'GifOptions')), $edit))
        $res[$k] = $r; if ($r.Ok) { $made[$k] = $p }
    }
    [void]$gt.GetMethod('ShowSize', $IN).Invoke($d, @([int]1))
    [void]$gt.GetMethod('Refresh3', $IN).Invoke($d, @())
    if ($state -eq 'edited') { $gt.GetField('_view', $IN).GetValue($d).Crop = $edit.Crop; [void]$gt.GetMethod('UpdateNote', $IN).Invoke($d, @()) }
    if ($state -eq 'crop') { [void]$gt.GetMethod('BeginCrop', $IN).Invoke($d, @([float]1)) }
    if ($state -eq 'saved')
    {
        $gt.GetField('_out', $IN).GetValue($d).Text = (Join-Path $env:TEMP 'ss-shot-saved.gif')
        [void]$gt.GetMethod('Save', $IN).Invoke($d, @())
    }
    return $d
}

$forms = @(
    @{ n = 'Gif';         make = { GifSample 'ready' } },
    @{ n = 'GifBusy';     make = { GifSample 'busy' } },
    @{ n = 'GifSaved';    make = { GifSample 'saved' } },
    @{ n = 'GifLong';     make = { GifSample 'long' } },
    @{ n = 'GifEdited';   make = { GifSample 'edited' } },
    @{ n = 'GifCrop';     make = { GifSample 'crop' } },
    @{ n = 'Settings';   make = { NewOf 'SettingsDlg' @((MainWith 1200 800 $false)) } },
    @{ n = 'Dictionary';  make = { NewOf 'DictDlg' @() } },
    @{ n = 'AiPerms';     make = { NewOf 'AiPermsDlg' @() } },
    @{ n = 'About';       make = { NewOf 'AboutDlg' @() } },
    @{ n = 'Export';      make = { NewOf 'ExportVideoDlg' @($null, $doc, $mi, $style, [int64]-1, [int64]-1) } },
    @{ n = 'Tools';       make = { NewOf 'ToolsDlg' @($null, $mi, [int64]-1, [int64]-1, [int64]0) } },
    # ״הקטנת הקובץ״ (1.12.2026): שלוש דרכים בחלון אחד - כל אחת בצילום משלה; ״FitSize״ - כמו שנפתח בשם הישן
    @{ n = 'FitSize';     make = { (TY 'ToolsDlg').GetMethod('Open', $ST).Invoke($null, @($null, (ToolNamed 'התאמה לגודל קובץ מבוקש'), $mi, [int64]-1, [int64]-1, [int64]0)) } },
    @{ n = 'Shrink0';     make = { (TY 'ToolsDlg').GetMethod('OpenAt', $ST).Invoke($null, @($null, (ToolNamed 'הקטנת הקובץ'), $mi, [int64]-1, [int64]-1, [int64]0, [int]0)) } },
    @{ n = 'Shrink2';     make = { (TY 'ToolsDlg').GetMethod('OpenAt', $ST).Invoke($null, @($null, (ToolNamed 'הקטנת הקובץ'), $mi, [int64]-1, [int64]-1, [int64]0, [int]2)) } },
    # ״המרת פורמט״: וידאו, ורק הקול עם קטע מסומן
    @{ n = 'Convert';     make = { NewOf 'ConvertDlg' @($null, $mi, [int64]-1, [int64]-1, [int]-1) } },
    @{ n = 'ConvertAudio'; make = { NewOf 'ConvertDlg' @($null, $mi, [int64]1000, [int64]6000, [int]1) } },
    # כמה קבצים (2.12.2026): הקובץ הפתוח ועוד שלושה מתיקיית הדוגמאות - וידאו בלי קול (יידלג ב״רק הקול״), ושני קובצי קול
    @{ n = 'ConvertMany'; make = { $cd = NewOf 'ConvertDlg' @($null, $mi, [int64]-1, [int64]-1, [int]1); $gd = Split-Path $media -Parent; [void]$cd.GetType().GetMethod('AddFiles', $IN).Invoke($cd, @(,[string[]]@((Join-Path $gd 'silent.mp4'), (Join-Path $gd 'tiny-0.3s.mp3'), (Join-Path $gd 'tiny-0.3s.wav')))); $cd } },
    # תפריט ״כלים״ האמיתי (MainForm.VideoMenuItems) עם קובץ - בלי OpenMedia: הנגן שלו נשאר חי ותקע את הצילום
    @{ n = 'ToolsMenu';   make = { $mm = MainWith 1200 800 $false; (TY 'MainForm').GetField('_mi', $IN).SetValue($mm, $mi); $its = (TY 'MainForm').GetMethod('VideoMenuItems', $IN).Invoke($mm, @()); [Activator]::CreateInstance((TY 'PopupMenu'), $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, @($its, [int]350), $null) } },
    @{ n = 'Trim';        make = { NewOf 'CutDlg' @($null, $mi, $doc, $null, $null) } },
    @{ n = 'Zones';       make = { NewOf 'ZonesDlg' @($null, $mi, $null) } },
    @{ n = 'Zones2';      make = { $z = NewOf 'ZonesDlg' @($null, $mi, $null); $am = $z.GetType().GetMethod('AddZone', $IN); [void]$am.Invoke($z, @([Drawing.RectangleF]::new(0.1, 0.1, 0.3, 0.3))); [void]$am.Invoke($z, @([Drawing.RectangleF]::new(0.55, 0.5, 0.3, 0.35))); $z } },
    @{ n = 'Sync';        make = { NewOf 'SyncDlg' @($doc, [int64]7900, (NewOf 'SyncState' @())) } },
    @{ n = 'Sync2';       make = { $s = NewOf 'SyncDlg' @($doc, [int64]7900, (NewOf 'SyncState' @())); [void]$s.GetType().GetMethod('MarkNow', $IN).Invoke($s, @()); $s } },
    @{ n = 'Shift';       make = { NewOf 'ShiftDlg' @($doc, [int64]5000) } },
    @{ n = 'Style';       make = { NewOf 'StyleDlg' @($style, $null) } },
    @{ n = 'Find';        make = { NewOf 'FindDlg' @([string]'שלום', [int]3) } },
    @{ n = 'Replace';     make = { NewOf 'ReplaceDlg' @($doc) } },
    @{ n = 'ImportText';  make = { NewOf 'ImportTextDlg' @([int64]0, $true) } },
    # ‏0.8.9: עם טקסט אמיתי - כותרת ופסקה ארוכה - כדי לראות את שורת התצוגה המקדימה שאומרת מה קרה
    @{ n = 'ImportFull';  make = { $d = NewOf 'ImportTextDlg' @([int64]0, $true, [int64]600000); $d.SetText([string](TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null).Invoke($null, @('למה צריך כתוביות?')) + "`r`n" + 'יש אנשים שלא שומעים טוב, יש מי שצופה בסרטון בלי קול, ויש מי שפשוט מבין יותר טוב כשהוא גם קורא. לכן כמעט כל סרטון מקצועי היום מגיע עם כתוביות.'); $d } },
    @{ n = 'Speed';       make = { $p = NewOf 'SpeedPicker' @(); $p.Value = 1.25; $sc = (TY 'Theme').GetMethod('S', $ST); NewOf 'PopupPanel' @($p, [int]($p.PrefWidth + $sc.Invoke($null, @([double]24))), [int]((TY 'SpeedPicker').GetProperty('NeedHeight', $ST).GetValue($null, $null) + $sc.Invoke($null, @([double]24)))) } },
    @{ n = 'Transcribe';  make = { NewOf 'TranscribeDlg' @($mi, [int]3) } },
    @{ n = 'TranscribeAcc'; make = { $f = (TY 'LocalStt').GetField('ModelId', $ST); $f.SetValue($null, [string]'stt-he-accurate'); $d = NewOf 'TranscribeDlg' @($mi, [int]3); $f.SetValue($null, [string]'stt-he-fast'); $d } },
    @{ n = 'Extract';     make = { NewOf 'ExtractSubsDlg' @($null, $mi) } },
    @{ n = 'Help';        make = { NewOf 'HelpDlg' @() } },
    @{ n = 'AiSetup';     make = { NewOf 'AiSetupDlg' @() } },
    @{ n = 'GroqSetup';   make = { NewOf 'GroqSetupDlg' @() } },
    @{ n = 'SpellSetup';  make = { NewOf 'SpellSetupDlg' @() } },
    @{ n = 'LocalSetup';  make = { NewOf 'LocalSetupDlg' @() } },
    @{ n = 'Storage';     make = { NewOf 'StorageDlg' @() } },
    @{ n = 'Models';      make = { NewOf 'ModelsDlg' @() } },
    @{ n = 'PackSetup';   make = { (TY 'MachineInfo').GetField('FakeTotalMB', $ST).SetValue($null, [long]8192); (TY 'MachineInfo').GetField('FakeFreeMB', $ST).SetValue($null, [long]2500); NewOf 'PackSetupDlg' @((TY 'ModelCatalog').GetMethod('ById', $ST).Invoke($null, @([string]'mt-translategemma-4b'))); (TY 'MachineInfo').GetField('FakeTotalMB', $ST).SetValue($null, [long]-1); (TY 'MachineInfo').GetField('FakeFreeMB', $ST).SetValue($null, [long]-1) } },
    @{ n = 'PackSetupMt'; make = { NewOf 'PackSetupDlg' @((TY 'ModelCatalog').GetMethod('ById', $ST).Invoke($null, @([string]'mt-en-he-quick'))) } },
    @{ n = 'PackSetupStt'; make = { NewOf 'PackSetupDlg' @((TY 'ModelCatalog').GetMethod('ById', $ST).Invoke($null, @([string]'stt-he-accurate'))) } },
    @{ n = 'TranscribeNet'; make = { (TY 'Stt').GetField('ProviderId', $ST).SetValue($null, 'gemini'); NewOf 'TranscribeDlg' @($mi, [int]3); (TY 'Stt').GetField('ProviderId', $ST).SetValue($null, '') } },
    @{ n = 'AiTranslate'; make = { NewOf 'AiTranslateDlg' @($doc) } },
    @{ n = 'AiTranslateLocal'; make = { $edoc = NewOf 'Doc' @(); $ec = (TY 'Doc').GetField('Cues', $IN).GetValue($edoc); foreach ($c in @(@(1000, 4000, 'I always loved the Vivobook, and you know it.'), @(5500, 9000, 'It is the best laptop that I have.'))) { $ec.Add((NewOf 'Cue' @([int64]$c[0], [int64]$c[1], [string]$c[2]))) }; (TY 'LocalTranslator').GetField('ProviderId', $ST).SetValue($null, 'local'); NewOf 'AiTranslateDlg' @($edoc); (TY 'LocalTranslator').GetField('ProviderId', $ST).SetValue($null, '') } },
    @{ n = 'Update';      make = { NewOf 'UpdateDlg' @($rel, $sum) } },
    @{ n = 'Fps';         make = { NewOf 'FpsDlg' @($doc) } },
    @{ n = 'Menu';        make = { MenuSample } },
    @{ n = 'Progress';    make = { ProgressSample } },
    @{ n = 'Splash';      make = { $sp = NewOf 'SplashForm' @(); foreach ($f in @('_p', '_shown')) { (TY 'SplashForm').GetField($f, $IN).SetValue($sp, [double]0.63) }; (TY 'SplashForm').GetField('_phase', $IN).SetValue($sp, [float]0.4); $sp } },
    # חלונות עבודה: מתחילים לעבוד רק ב-Shown, ומחוץ למסך אין Shown - שום דבר לא נשלח
    @{ n = 'AiRun';       make = { NewOf 'AiRunDlg' @($dcues, [string]'English', [string]'') } },
    @{ n = 'TrRun';       make = { NewOf 'TranscribeRunDlg' @([string]$media, [int64]40000, [string]'') } },
    @{ n = 'Download';    make = { $d = NewOf 'DownloadDlg' @([string]'Subtext 0.9.9'); $d.Note = [string](TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null).Invoke($null, @([string]'רק התוכנה - מנוע העיבוד כבר אצלכם')); $d.SetProgress(0.4, [int64]15000000, [int64]38000000); $d } },
    @{ n = 'Chat';        make = { $ch = NewOf 'AiChatForm' @((MainWith 1200 800 $false)); [void]$ch.GetType().GetMethod('Greet', $IN).Invoke($ch, @()); $ch } },
    @{ n = 'ChatWork';    make = { $ch = NewOf 'AiChatForm' @((MainWith 1200 800 $false)); $v = $ch.GetType().GetField('_view', $IN).GetValue($ch); $vt = $v.GetType(); $lt = (TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null); $lf = (TY 'Lang').GetMethod('F', $ST); [void]$vt.GetMethod('AddUser').Invoke($v, @([string]$lt.Invoke($null, @('תוסיף בסוף כתובית ״תודה שצפיתם״ ואז תזיז הכול חצי שנייה')))); [void]$vt.GetMethod('AddAction').Invoke($v, @([string]$lf.Invoke($null, @([string]'נוספה כתובית ב-{0}', [object[]]@('00:09.2'))), $true)); [void]$vt.GetMethod('AddAction').Invoke($v, @([string]$lf.Invoke($null, @([string]'הוזזו {0} כתוביות: {1} שניות מאוחר יותר', [object[]]@('5', '0.5'))), $true)); [void]$vt.GetMethod('AddBot').Invoke($v, @([string]$lt.Invoke($null, @('הוספתי את הכתובית בסוף, והזזתי את כל חמש הכתוביות חצי שנייה קדימה.')))); [void]$vt.GetMethod('AddUser').Invoke($v, @([string]$lt.Invoke($null, @('תראה לי את הקטע עם דף הגמרא')))); $vt.GetProperty('Thinking').SetValue($v, $true); $vt.GetProperty('Status').SetValue($v, [string](($lf.Invoke($null, @([string]'מסתכל על {0} תמונות מהסרט', [object[]]@('38')))) + '...')); $ch } },
    # הודעות קוליות (0.8.14): המילים שנשמעו בבועה, ואחת שעוד מתמללים
    @{ n = 'ChatVoice';   make = { $ch = NewOf 'AiChatForm' @((MainWith 1200 800 $false)); $v = $ch.GetType().GetField('_view', $IN).GetValue($ch); $vt = $v.GetType(); $lt = (TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null); [void]$vt.GetMethod('AddBot').Invoke($v, @([string]$lt.Invoke($null, @('שלום. אפשר לבקש ממני דברים במילים רגילות - ואני אעשה אותם בתוכנה.')))); [void]$vt.GetMethod('AddVoice').Invoke($v, @([string]$lt.Invoke($null, @('תגדיל את הכתוביות ותשים אותן למעלה')))); [void]$vt.GetMethod('AddAction').Invoke($v, @([string]$lt.Invoke($null, @('העיצוב עודכן')), $true)); [void]$vt.GetMethod('AddBot').Invoke($v, @([string]$lt.Invoke($null, @('הגדלתי את הכתוביות והעברתי אותן לראש התמונה.')))); [void]$vt.GetMethod('AddVoice').Invoke($v, @([string]'…')); $vt.GetProperty('Thinking').SetValue($v, $true); $vt.GetProperty('Status').SetValue($v, [string]$lt.Invoke($null, @('שומע מה אמרת...'))); $ch } },
    # בזמן הקלטה: הפס של הקול, הזמן, ביטול ושליחה
    @{ n = 'ChatRec';     make = { $ch = NewOf 'AiChatForm' @((MainWith 1200 800 $false)); [void]$ch.GetType().GetMethod('Greet', $IN).Invoke($ch, @()); $ct = $ch.GetType(); $ct.GetField('_rec', $IN).SetValue($ch, (NewOf 'MicRecorder' @())); $ct.GetField('_recStart', $IN).SetValue($ch, [DateTime]::Now.AddSeconds(-7)); $lv = $ct.GetField('_levels', $IN).GetValue($ch); for ($q = 0; $q -lt 160; $q++) { $lv.Add([float]([Math]::Abs([Math]::Sin($q * 0.37) * [Math]::Sin($q * 0.11)) * 0.7)) }; [void]$ct.GetMethod('RecLook', $IN).Invoke($ch, @($true)); $ch } }
)
# ‏-Tools: החלון של כל אחד מהכלים (עם טווח מסומן, לכלים שמשתמשים בו). ‏$f הוא המשתנה של
# הלולאה שמריצה את make, ולכן הבלוק רואה אותו
if ($Tools) {
    $allTools = @((TY 'MediaTools').GetMethod('All', $ST).Invoke($null, @()))
    for ($k = 0; $k -lt $allTools.Count; $k++) {
        if ((TY 'ToolsDlg').GetMethod('Unfit', $ST).Invoke($null, @($allTools[$k], $mi))) { continue }      # בקובץ קול - רק מה שעובד עליו
        $forms += @{ n = ('Tool' + ($k + 1).ToString('00')); idx = $k; make = { (TY 'ToolsDlg').GetMethod('Open', $ST).Invoke($null, @($null, $allTools[$f.idx], $mi, [int64]1000, [int64]6000, [int64]0)) } }
    }
}

$createCtl = [Windows.Forms.Control].GetMethod('CreateControl', $IN, $null, [Type[]]@([bool]), $null)
foreach ($f in $forms)
{
    if ($Only.Count -gt 0 -and -not ($Only -contains $f.n)) { continue }
    try
    {
        $form = & $f.make
        $form.StartPosition = 'Manual'
        $form.Location = New-Object Drawing.Point -12000, 0
        [void]$form.Handle
        [void]$createCtl.Invoke($form, @($true))
        $form.PerformLayout()
        # החלון הראשי מסדר את עצמו ב-DoLayout, שנקרא רק כשהחלון מוצג. Show היה
        # לוקח את המיקוד גם מחוץ למסך, אז קוראים לו ישירות.
        $dl = $form.GetType().GetMethod('DoLayout', $IN)
        if ($dl -ne $null) { [void]$dl.Invoke($form, @()) }
        # פס הקול והפריים מגיעים ברקע
        $until = [DateTime]::Now.AddMilliseconds($(if ($f.n -like 'Main*') { 2500 } else { 150 }))
        while ([DateTime]::Now -lt $until) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 }
        $cs = $form.ClientSize
        $bmp = New-Object Drawing.Bitmap $cs.Width, $cs.Height
        # רק אזור הלקוח: המסגרת ש-DrawToBitmap מצייר היא הקלאסית, לא הכהה של ווינדוס 11
        $full = New-Object Drawing.Bitmap $form.Width, $form.Height
        # טקסט שנחתך ב״...״ נרשם בזמן הציור (Theme.ClipLog) ומודפס ליד שם החלון
        $clipLog = New-Object 'System.Collections.Generic.List[string]'
        (TY 'Theme').GetField('ClipLog', $ST).SetValue($null, $clipLog)
        # ועברית שצוירה משמאל לימין (Theme.BidiLog)
        $bidiLog = New-Object 'System.Collections.Generic.List[string]'
        (TY 'Theme').GetField('BidiLog', $ST).SetValue($null, $bidiLog)
        $form.DrawToBitmap($full, (New-Object Drawing.Rectangle 0, 0, $form.Width, $form.Height))
        $pt = $form.PointToScreen((New-Object Drawing.Point 0, 0))
        $ox = $pt.X - $form.Left; $oy = $pt.Y - $form.Top
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.DrawImage($full, (New-Object Drawing.Rectangle 0, 0, $cs.Width, $cs.Height), (New-Object Drawing.Rectangle $ox, $oy, $cs.Width, $cs.Height), [Drawing.GraphicsUnit]::Pixel)
        $g.Dispose(); $full.Dispose()
        $bmp.Save((Join-Path $dest ($f.n + '.png')), [Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        (TY 'Theme').GetField('ClipLog', $ST).SetValue($null, $null)
        (TY 'Theme').GetField('BidiLog', $ST).SetValue($null, $null)
        Write-Host ('  {0,-12} {1}x{2}' -f $f.n, $cs.Width, $cs.Height)
        foreach ($cl in $clipLog) { Write-Host ('      ... ' + $cl) -ForegroundColor Yellow }
        foreach ($cl in $bidiLog) { Write-Host ('      ' + $cl) -ForegroundColor Magenta }
        $form.Dispose()
    }
    catch
    {
        $m = $_.Exception.Message
        if ($_.Exception.InnerException) { $m = $_.Exception.InnerException.Message }
        Write-Host ('  {0,-12} FAILED: {1}' -f $f.n, $m) -ForegroundColor Red
    }
}
Write-Host ('-> ' + $dest)
