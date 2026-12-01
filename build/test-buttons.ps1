# כל כפתור בכל חלון: התוכן ממורכז, לא נחתך, ולא נוגע בקצה.
#
# **למה:** בנימין שם לב ש״יש מעט שגיאות UI ששרדו מגרסאות מוקדמות, בעיקר דברים
# לא סימטריים או לא ממורכזים בתוך הכפתור שלהם״. אף בדיקה לא ראתה את זה:
# test-layout בודקת שפקדים לא חופפים ולא גולשים, לא איפה התוכן **בתוך** פקד.
# הסקירה הראשונה מצאה 151 כפתורים, ובהם:
# - ״ביטול״ בכל חלון: 94 פיקסלים משמאל לטקסט מול 15 מימין (Btn הצמיד הכול לימין).
# - ״מהסרט״: קיבל רוחב של אייקון, שמר מקום לטקסט, והאייקון צויר חצי מחוץ לכפתור.
# - כרטיסים עם שורת הסבר: הגוש גבוה ב-10 פיקסלים.
#
# **איך:** כל כפתור מצויר לבד לתמונה. הרקע הוא הצבע הנפוץ בפנים, וכל פיקסל שרחוק
# ממנו הוא ״דיו״. משווים את השוליים משני הצדדים.
#
# **מה מיושר לימין בכוונה** ולא נבדק לאופק: כרטיס עם שורת הסבר (רשימת הכלים),
# שורת קישור (Kind=Tool), כפתור תפריט, דגימת צבע, ו-AlignRight.
#
# **סובלנות:** 8 פיקסלים ב-125% לרוחב. אייקון מצויר בתוך ריבוע עם שוליים משלו
# (חץ צר, למשל), ואות כמו ״ק״ יורדת מתחת לשורה - זה לא באג.
# צפוי: 10 בדיקות.
#
# ‏-Lang en: אותן בדיקות בממשק אנגלי (0.8.1). האנגלית ארוכה מהעברית, ו״טקסט
# נכנס לכפתור״ הוא בדיוק מה שנשבר בה.
param([string]$Lang = 'he', [double]$Scale = 0)
$ErrorActionPreference = 'Stop'
$env:SUBSTUDIO_TEST = '1'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class InkBox {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    // מחזיר {שמאל, ימין, עליון, תחתון} של הדיו בתוך השוליים, או null אם אין
    public static int[] Measure(Bitmap b, int m) { return Measure(b, m, false); }
    // cornerBg: הרקע הוא הפיקסל בפינה הפנימית ולא הצבע הנפוץ - בכפתור שכולו דגימת צבע (מספר הקטע בחלון
    // החיתוך) הדגימה תופסת יותר מחצי, והרקע שמשני צדיה נמדד כ״דיו שנוגע בקצה״
    public static int[] Measure(Bitmap b, int m, bool cornerBg) {
        int w = b.Width, h = b.Height;
        BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int[] px = new int[w * h];
        for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(d.Scan0, y * d.Stride), px, y * w, w);
        b.UnlockBits(d);
        var hist = new System.Collections.Generic.Dictionary<int, int>();
        for (int y = m; y < h - m; y += 2) for (int x = m; x < w - m; x += 2) { int k = px[y * w + x]; int c; hist.TryGetValue(k, out c); hist[k] = c + 1; }
        int bg = 0, best = -1;
        foreach (var kv in hist) if (kv.Value > best) { best = kv.Value; bg = kv.Key; }
        if (cornerBg) bg = px[m * w + m];
        int L = w, R = -1, T = h, B = -1;
        for (int y = m; y < h - m; y++) for (int x = m; x < w - m; x++) {
            int p = px[y * w + x];
            int dd = Math.Abs(((p >> 16) & 255) - ((bg >> 16) & 255)) + Math.Abs(((p >> 8) & 255) - ((bg >> 8) & 255)) +
                     Math.Abs((p & 255) - (bg & 255)) + Math.Abs(((p >> 24) & 255) - ((bg >> 24) & 255));
            if (dd > 90) { if (x < L) L = x; if (x > R) R = x; if (y < T) T = y; if (y > B) B = y; }
        }
        return R < 0 ? null : new int[] { L, w - 1 - R, T, h - 1 - B };
    }
}
'@
[void][InkBox]::SetProcessDPIAware()
$root = Split-Path $PSScriptRoot -Parent
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'dist\Subtext.exe')))
$ST = [Reflection.BindingFlags]'NonPublic,Public,Static'
$IN = [Reflection.BindingFlags]'NonPublic,Public,Instance'
function TY($n) { return $asm.GetType("SubtitleStudio.$n") }
function NewOf($n, $argv) { return [Activator]::CreateInstance((TY $n), $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, $argv, $null) }
$pass = 0; $fail = 0
function Check($n, $ok, $d) { if ($ok) { $script:pass++; Write-Host "  ok    $n   $d" } else { $script:fail++; Write-Host "  FAIL  $n   $d" -ForegroundColor Red } }

# the scale of THIS screen (Binyamin's: 125%). Until 18.11 it was always 1.25 - on the clean test machine (100%) that measured
# the fonts at 96 DPI and the layout at 120, a mix no real user has, and three buttons "failed"; at its own 1.0 all 14 pass.
# -Scale forces another one.
if ($Scale -le 0) { $g0 = [Drawing.Graphics]::FromHwnd([IntPtr]::Zero); $Scale = [Math]::Round($g0.DpiX / 96.0, 2); $g0.Dispose() }
(TY 'Theme').GetField('Scale', $ST).SetValue($null, [float]$scale)
[void](TY 'Lang').GetMethod('Set', $ST).Invoke($null, @([string]$Lang))

# כל המדידות כאן הן של טקסט מצויר. בלי הגופן המוטמע הכול נמדד ב-Segoe UI,
# שרחב ממנו, והבדיקה מדווחת על כפתורים צרים שבתוכנה האמיתית תקינים. זה קרה:
# test-run.ps1 בנה עד 0.8.1 קובץ בלי הגופנים ודרס את dist.
$fontReady = (TY 'Fonts').GetProperty('Ready', $ST).GetValue($null, $null)
Check 'הגופן המוטמע נטען (אחרת כל מדידה כאן היא של גופן אחר)' $fontReady ((TY 'Fonts').GetField('FaceRegular', $ST).GetValue($null))
if (-not $fontReady) { Write-Host "`n$pass passed, $fail failed"; exit 1 }
function S([double]$v) { return [int][Math]::Round($v * $scale) }

# ---- חומרים ----
$doc = NewOf 'Doc' @()
$dcues = (TY 'Doc').GetField('Cues', $IN).GetValue($doc)
foreach ($c in @(@(1000,4000,'שלום לכולם'), @(5500,9000,'This is a test line'))) { $dcues.Add((NewOf 'Cue' @([int64]$c[0], [int64]$c[1], [string]$c[2]))) }
$style = NewOf 'SubStyle' @()
$media = Join-Path $env:TEMP 'ss-gallery\test.mp4'
if (-not (Test-Path $media)) { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'make-testmedia.ps1') | Out-Null }
[void](TY 'Runtime').GetMethod('Prepare', $ST).Invoke($null, @())
$mi = (TY 'Ff').GetMethod('ProbeFile', $ST).Invoke($null, @([string]$media))
$main = [Activator]::CreateInstance((TY 'MainForm'))
function ToolNamed($like) {
    $all = (TY 'MediaTools').GetMethod('All', $ST).Invoke($null, @())
    foreach ($x in $all) { if ((TY 'MediaTool').GetField('Name', $IN).GetValue($x) -like $like) { return $x } }
    return $all[0]
}
$rel = [Activator]::CreateInstance((TY 'Updater+Release')); $rel.Version = '0.9.9'; $rel.Notes = 'x'
$sum = (TY 'Changelog').GetMethod('Build', $ST).Invoke($null, @([string][IO.File]::ReadAllText((Join-Path $root 'changelog.json'), [Text.Encoding]::UTF8), [string]'0.1.0', [string]'0.7.0'))

$forms = @(
    @{ n = 'ImportText';  make = { NewOf 'ImportTextDlg' @([int64]0, $true) } },
    @{ n = 'Transcribe';  make = { NewOf 'TranscribeDlg' @($mi, [int]3) } },
    @{ n = 'TranscribeAcc'; make = { $f = (TY 'LocalStt').GetField('ModelId', $ST); $f.SetValue($null, [string]'stt-he-accurate'); $d = NewOf 'TranscribeDlg' @($mi, [int]3); $f.SetValue($null, [string]'stt-he-fast'); $d } },
    @{ n = 'Sync';        make = { NewOf 'SyncDlg' @($doc, [int64]7900, (NewOf 'SyncState' @())) } },
    @{ n = 'Sync2';       make = { $s = NewOf 'SyncDlg' @($doc, [int64]7900, (NewOf 'SyncState' @())); [void]$s.GetType().GetMethod('MarkNow', [Reflection.BindingFlags]'NonPublic,Public,Instance').Invoke($s, @()); $s } },
    @{ n = 'Fps';         make = { NewOf 'FpsDlg' @($doc) } },
    @{ n = 'Shift';       make = { NewOf 'ShiftDlg' @($doc, [int64]5000) } },
    @{ n = 'Replace';     make = { NewOf 'ReplaceDlg' @($doc) } },
    @{ n = 'Find';        make = { NewOf 'FindDlg' @([string]'שלום', [int]3) } },
    @{ n = 'Style';       make = { NewOf 'StyleDlg' @($style, $null) } },
    @{ n = 'Help';        make = { NewOf 'HelpDlg' @() } },
    @{ n = 'About';       make = { NewOf 'AboutDlg' @() } },
    @{ n = 'Settings';    make = { NewOf 'SettingsDlg' @($main) } },
    @{ n = 'Dictionary';  make = { NewOf 'DictDlg' @() } },
    @{ n = 'AiPerms';     make = { NewOf 'AiPermsDlg' @() } },
    @{ n = 'AiSetup';     make = { NewOf 'AiSetupDlg' @() } },
    @{ n = 'GroqSetup';   make = { NewOf 'GroqSetupDlg' @() } },
    @{ n = 'SpellSetup';  make = { NewOf 'SpellSetupDlg' @() } },
    @{ n = 'LocalSetup';  make = { NewOf 'LocalSetupDlg' @() } },
    @{ n = 'Storage';     make = { NewOf 'StorageDlg' @() } },
    @{ n = 'Models';      make = { NewOf 'ModelsDlg' @() } },
    @{ n = 'PackSetup';   make = { (TY 'MachineInfo').GetField('FakeTotalMB', $ST).SetValue($null, [long]8192); (TY 'MachineInfo').GetField('FakeFreeMB', $ST).SetValue($null, [long]2500); NewOf 'PackSetupDlg' @((TY 'ModelCatalog').GetMethod('ById', $ST).Invoke($null, @([string]'mt-translategemma-4b'))); (TY 'MachineInfo').GetField('FakeTotalMB', $ST).SetValue($null, [long]-1); (TY 'MachineInfo').GetField('FakeFreeMB', $ST).SetValue($null, [long]-1) } },
    @{ n = 'TranscribeNet'; make = { (TY 'Stt').GetField('ProviderId', $ST).SetValue($null, 'gemini'); NewOf 'TranscribeDlg' @($mi, [int]3); (TY 'Stt').GetField('ProviderId', $ST).SetValue($null, '') } },
    @{ n = 'AiTranslate'; make = { NewOf 'AiTranslateDlg' @($doc) } },
    @{ n = 'Update';      make = { NewOf 'UpdateDlg' @($rel, $sum) } },
    @{ n = 'Trim';        make = { NewOf 'CutDlg' @($null, $mi, $doc, $null, $null) } },
    @{ n = 'Zones';       make = { NewOf 'ZonesDlg' @($null, $mi, $null) } },
    @{ n = 'Zones2';      make = { $z = NewOf 'ZonesDlg' @($null, $mi, $null); $am = $z.GetType().GetMethod('AddZone', $IN); [void]$am.Invoke($z, @([Drawing.RectangleF]::new(0.1, 0.1, 0.3, 0.3))); [void]$am.Invoke($z, @([Drawing.RectangleF]::new(0.55, 0.5, 0.3, 0.35))); $z } },
    @{ n = 'Extract';     make = { NewOf 'ExtractSubsDlg' @($null, $mi) } },
    @{ n = 'Tools';       make = { NewOf 'ToolsDlg' @($null, $mi, [int64]-1, [int64]-1, [int64]0) } },
    @{ n = 'Export';      make = { NewOf 'ExportVideoDlg' @($null, $doc, $mi, $style, [int64]-1, [int64]-1) } },
    # חלונות עבודה: מתחילים רק ב-Shown, ומחוץ למסך אין Shown - שום דבר לא נשלח
    @{ n = 'AiRun';       make = { NewOf 'AiRunDlg' @($dcues, [string]'English', [string]'') } },
    @{ n = 'TrRun';       make = { NewOf 'TranscribeRunDlg' @([string]$media, [int64]40000, [string]'') } },
    @{ n = 'Download';    make = { $d = NewOf 'DownloadDlg' @([string]'Subtext 0.9.9'); $d.Note = [string](TY 'Lang').GetMethod('T', $ST, $null, [Type[]]@([string]), $null).Invoke($null, @([string]'רק התוכנה - מנוע העיבוד כבר אצלכם')); $d.SetProgress(0.4, [int64]15000000, [int64]38000000); $d } },
    @{ n = 'Chat';        make = { $ch = NewOf 'AiChatForm' @($main); [void]$ch.GetType().GetMethod('Greet', $IN).Invoke($ch, @()); $ch } },
    @{ n = 'Main-1500';   make = { $main.Size = New-Object Drawing.Size 1500, 950; $main } },
    @{ n = 'Main-1000';   make = { $main.Size = New-Object Drawing.Size 1000, 700; $main } }
)
# החלון של **כל** כלי, עם טווח מסומן. עד 0.8.1 נבדק רק ״התאמה לגודל״, ונבחר לפי תבנית
# בעברית - באנגלית היא לא התאימה ונבדק הכלי הראשון במקומו. ‏$f של הלולאה נראה בבלוק.
$allTools = @((TY 'MediaTools').GetMethod('All', $ST).Invoke($null, @()))
for ($k = 0; $k -lt $allTools.Count; $k++) {
    $forms += @{ n = ('Tool' + ($k + 1).ToString('00')); idx = $k; make = { (TY 'ToolsDlg').GetMethod('Open', $ST).Invoke($null, @($null, $allTools[$f.idx], $mi, [int64]1000, [int64]6000, [int64]0)) } }   # החלון שהכלי פותח (הגיף - GifDlg, 1.12.2026)
}

$btnT = TY 'Btn'
$comboT = TY 'Combo'
# תיבת בחירה בלי פריטים או בלי בחירה - ״מתי״ של הטשטוש יצאה כך ב-0.8.32, ושום בדיקה לא שמה לב
$emptyCombo = New-Object Collections.ArrayList
$createCtl = [Windows.Forms.Control].GetMethod('CreateControl', $IN, $null, [Type[]]@([bool]), $null)
$getState = [Windows.Forms.Control].GetMethod('GetState', $IN, $null, [Type[]]@([int]), $null)
function Walk($c) { foreach ($k in $c.Controls) { $k; Walk $k } }
# נראות פנימית: Visible מחזיר false כל עוד החלון לא הוצג (STATE_VISIBLE = 0x2)
function Shown($c, $top) { $p = $c; while ($p -ne $null -and $p -ne $top) { if (-not $getState.Invoke($p, @([int]2))) { return $false }; $p = $p.Parent }; return $true }

$all = New-Object Collections.ArrayList
# טקסט של שורה אחת שנחתך ב״...״, בכל חלון חוץ מהראשי (שם שורה ארוכה ברשימה נחתכת בכוונה)
$clipped = New-Object Collections.ArrayList
$themeT = TY 'Theme'
foreach ($f in $forms) {
    $form = & $f.make
    $form.StartPosition = 'Manual'; $form.Location = New-Object Drawing.Point -6000, 0
    [void]$form.Handle
    [void]$createCtl.Invoke($form, @($true))
    $form.PerformLayout()
    if ($f.n -notlike 'Main*') {
        $log = New-Object 'System.Collections.Generic.List[string]'
        $themeT.GetField('ClipLog', $ST).SetValue($null, $log)
        # ועברית שצוירה משמאל לימין (Theme.BidiLog, ״LTR״; ה-״MIX״ הוא ניחוש - רק ב-shots)
        $bidi = New-Object 'System.Collections.Generic.List[string]'
        $themeT.GetField('BidiLog', $ST).SetValue($null, $bidi)
        $whole = New-Object Drawing.Bitmap $form.Width, $form.Height
        $form.DrawToBitmap($whole, (New-Object Drawing.Rectangle 0, 0, $form.Width, $form.Height))
        $whole.Dispose()
        $themeT.GetField('ClipLog', $ST).SetValue($null, $null)
        $themeT.GetField('BidiLog', $ST).SetValue($null, $null)
        foreach ($x in $log) { [void]$clipped.Add(($f.n + ': ' + $x)) }
        foreach ($x in $bidi) { if ($x.StartsWith('LTR ')) { [void]$clipped.Add(($f.n + ': ' + $x)) } }
    }
    foreach ($c in (Walk $form)) {
        if ($comboT.IsInstanceOfType($c) -and (Shown $c $form) -and ($c.Items.Count -eq 0 -or $c.SelectedIndex -lt 0)) { [void]$emptyCombo.Add(("{0}: תיבה ב-{1},{2} - {3} פריטים, נבחר {4}" -f $f.n, $c.Left, $c.Top, $c.Items.Count, $c.SelectedIndex)) }
        if (-not $btnT.IsInstanceOfType($c)) { continue }
        if (-not (Shown $c $form) -or $c.Width -lt 8 -or $c.Height -lt 8) { continue }
        $bmp = New-Object Drawing.Bitmap $c.Width, $c.Height
        $c.DrawToBitmap($bmp, (New-Object Drawing.Rectangle 0, 0, $c.Width, $c.Height))
        $m = S 4
        $ink = [InkBox]::Measure($bmp, $m, ((-not $c.Swatch.IsEmpty) -and -not $c.Text))
        $bmp.Dispose()
        if ($ink -eq $null) { continue }
        $hasText = (-not $c.IconOnly) -and $c.Text
        $label = if ($c.Text) { $c.Text } else { '(' + $c.Icon + ')' }
        # כמה מקום יש לטקסט, באותו חשבון ש-Btn מצייר
        $avail = $c.Width - 2 * $(if ($c.PadX -ge 0) { $c.PadX } else { S 12 })
        if ($c.Icon -ne 'None') { $avail -= $c.IconSize + (S 8) }
        if ($c.Menu) { $avail -= S 16 }
        if (-not $c.Swatch.IsEmpty) { $avail -= (S 22) + (S 8) }
        if ($c.Radio) { $avail -= (S 18) + (S 10) }
        $font = if ($c.Sub) { (TY 'Theme').GetProperty('UiBold', $ST).GetValue($null, $null) } else { $c.Font }
        # שורת ההסבר בכרטיס: עד 0.8.1 רק הכותרת נמדדה, ובאנגלית ההסבר של ״צריבה בתמונה״ נחתך
        $sw = if ($c.Sub) { [Windows.Forms.TextRenderer]::MeasureText($c.Sub, (TY 'Theme').GetProperty('Small', $ST).GetValue($null, $null), (New-Object Drawing.Size 100000, 1000), [Windows.Forms.TextFormatFlags]'NoPadding,NoPrefix').Width } else { 0 }
        $tw = if ($hasText) { [Windows.Forms.TextRenderer]::MeasureText($c.Text, $font, (New-Object Drawing.Size 100000, 1000), [Windows.Forms.TextFormatFlags]'NoPadding,NoPrefix').Width } else { 0 }
        [void]$all.Add([pscustomobject]@{
            Where = $f.n; Label = $label; W = $c.Width; H = $c.Height
            Centered = $hasText -and -not $c.Sub -and -not $c.Menu -and [string]$c.Kind -ne 'Tool' -and -not $c.AlignRight -and $c.Swatch.IsEmpty
            IconOnly = -not $hasText; Card = [bool]$c.Sub
            L = $ink[0]; R = $ink[1]; T = $ink[2]; B = $ink[3]; M = $m
            TextW = $tw; SubW = $sw; Avail = $avail; HasText = [bool]$hasText
            # כפתור מלא בצורת עיגול או גלולה (הניגון): הרקע עצמו מגיע עד הקצה
            Round = ($c.Radius * 2 -ge $c.Height - 2) -and ([string]$c.Kind -eq 'Primary')
        })
    }
    if ($f.n -notlike 'Main*') { $form.Dispose() }
}

Check 'כל תיבת בחירה גלויה - עם פריטים ועם בחירה' ($emptyCombo.Count -eq 0) ("`n     " + ($emptyCombo -join "`n     "))

function Report($list, $fmt) { if ($list.Count -eq 0) { return '' }; return "`n     " + (($list | Select-Object -First 12 | ForEach-Object { & $fmt $_ }) -join "`n     ") }

$seen = @($all | Select-Object -ExpandProperty Where -Unique); $none = @($forms | Where-Object { -not $_.nobtn -and $seen -notcontains $_.n } | ForEach-Object { $_.n })
Check 'נמצאו כפתורים בכל החלונות' ($all.Count -ge 140 -and $none.Count -eq 0) ("כפתורים: " + $all.Count + $(if ($none.Count) { "  בלי: " + ($none -join ', ') } else { '' }))

$bad = @($all | Where-Object { $_.Centered -and [Math]::Abs($_.L - $_.R) -gt (S 6) })
Check 'כפתור עם טקסט: התוכן ממורכז לרוחב' ($bad.Count -eq 0) (Report $bad { param($x) "{0}: «{1}» שמאל {2} ימין {3}" -f $x.Where, $x.Label, $x.L, $x.R })

$bad = @($all | Where-Object { $_.IconOnly -and [Math]::Abs($_.L - $_.R) -gt (S 3) })
Check 'כפתור אייקון: האייקון ממורכז' ($bad.Count -eq 0) (Report $bad { param($x) "{0}: {1} שמאל {2} ימין {3}" -f $x.Where, $x.Label, $x.L, $x.R })

$bad = @($all | Where-Object { ($_.IconOnly -or $_.Centered) -and [Math]::Abs($_.T - $_.B) -gt (S 5) })
Check 'כפתור: התוכן ממורכז לגובה' ($bad.Count -eq 0) (Report $bad { param($x) "{0}: «{1}» מעל {2} מתחת {3}" -f $x.Where, $x.Label, $x.T, $x.B })

$bad = @($all | Where-Object { $_.Card -and [Math]::Abs($_.T - $_.B) -gt (S 4) })
Check 'כרטיס עם שורת הסבר: שתי השורות ממורכזות לגובה' ($bad.Count -eq 0) (Report $bad { param($x) "{0}: «{1}» מעל {2} מתחת {3}" -f $x.Where, $x.Label, $x.T, $x.B })

# ״מהסרט״: תוכן שנוגע בשוליים הפנימיים = נחתך או יוצא מהכפתור
$bad = @($all | Where-Object { -not $_.Round -and ($_.L -le $_.M -or $_.R -le $_.M) })
Check 'שום תוכן לא נוגע בקצה הכפתור' ($bad.Count -eq 0) (Report $bad { param($x) "{0}: «{1}» {2}x{3} שמאל {4} ימין {5}" -f $x.Where, $x.Label, $x.W, $x.H, $x.L, $x.R })

$bad = @($all | Where-Object { $_.HasText -and $_.TextW -gt $_.Avail + 1 })
Check 'טקסט נכנס לכפתור שלו (בלי ״...״)' ($bad.Count -eq 0) (Report $bad { param($x) "{0}: «{1}» צריך {2} ויש {3}" -f $x.Where, $x.Label, $x.TextW, $x.Avail })

# נמצא בסבב של 0.8.1: שתי תוויות בעזרה (עברית), שורת משנה ב״קצב פריימים״ (אנגלית)
Check 'שום טקסט לא נחתך ב״...״ בשום חלון, ואין עברית משמאל לימין' ($clipped.Count -eq 0) ("`n     " + ($clipped -join "`n     "))

$bad = @($all | Where-Object { $_.Card -and $_.SubW -gt $_.Avail + 1 })
Check 'שורת ההסבר בכרטיס נכנסת (בלי ״...״)' ($bad.Count -eq 0) (Report $bad { param($x) "{0}: «{1}» צריך {2} ויש {3}" -f $x.Where, $x.Label, $x.SubW, $x.Avail })

# כפתור המהירות, בכל מהירות - לא רק ״1×״ שבמקרה נכנס. עד 0.7.2 ״1.25×״ הוצג ״1…״.
$mfT = TY 'MainForm'
$sp = $mfT.GetField('_speedBtn', $IN).GetValue($main)
# ‏0.8.9: כל מהירות מ-0.25 עד 4 (ברשת של 0.05) - גם הארוכות ביותר להצגה
$speeds = @(0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.85, 2, 2.35, 3.85, 4)
$spText = $mfT.GetMethod('SpeedText', $ST)
$cut = @()
foreach ($size in @(@(1500, 950), @(1000, 700))) {
    $main.Size = New-Object Drawing.Size $size[0], $size[1]; $main.PerformLayout()
    foreach ($v in $speeds) {
        $t = [string]$spText.Invoke($null, @([double]$v))
        if ($sp.IconOnly) { continue }
        $need = [Windows.Forms.TextRenderer]::MeasureText($t, $sp.Font, (New-Object Drawing.Size 100000, 1000), [Windows.Forms.TextFormatFlags]'NoPadding,NoPrefix').Width
        $have = $sp.Width - 2 * (S 12) - $sp.IconSize - (S 8) - (S 16)
        if ($need -gt $have + 1) { $cut += ("{0}x{1}: {2} צריך {3} ויש {4}" -f $size[0], $size[1], $t, $need, $have) }
    }
}
Check 'כפתור המהירות: כל מהירות נכנסת' ($cut.Count -eq 0) ("`n     " + ($cut -join "`n     "))

$n = @($all | Where-Object Centered).Count
Check 'רוב הכפתורים ממורכזים, והמיושרים לימין הם רשימות' ($n -ge 60) ("ממורכזים: $n, כרטיסים: " + @($all | Where-Object Card).Count + ", אייקון: " + @($all | Where-Object IconOnly).Count)

# יחידה בעברית ליד מספר בפס (״1 שנ׳״ בדהייה) - עד 0.8.34 צויר אות-אות משמאל לימין: ״'נש 1״. מודדים איפה יוצאת האות
$numM = (TY 'Theme').GetMethod('Num', $ST, $null, [Type[]]@([Drawing.Graphics], [string], [Drawing.Font], [Drawing.Color], [Drawing.RectangleF], [Drawing.StringAlignment]), $null)
$bigF = New-Object Drawing.Font 'Arial', 40
function InkCols([string]$s) {
    $b = New-Object Drawing.Bitmap 400, 80; $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::Black)
    $a = New-Object object[] 6; $a[0] = $g; $a[1] = $s; $a[2] = $bigF.psobject.BaseObject; $a[3] = [Drawing.Color]::White
    $a[4] = (New-Object Drawing.RectangleF 10, 5, 380, 70).psobject.BaseObject; $a[5] = [Drawing.StringAlignment]::Center
    [void]$numM.Invoke($null, $a); $g.Dispose()
    $xs = New-Object Collections.ArrayList
    for ($x = 0; $x -lt 400; $x++) { for ($y = 0; $y -lt 80; $y++) { if ($b.GetPixel($x, $y).R -gt 100) { [void]$xs.Add($x); break } } }
    $b.Dispose(); return ,$xs
}
$xsU = InkCols '1 א'; $xs1 = InkCols '1'; $xsA = InkCols 'א'
$wOne = $xs1[$xs1.Count - 1] - $xs1[0]; $wAlef = $xsA[$xsA.Count - 1] - $xsA[0]
$cutAt = 1; while ($cutAt -lt $xsU.Count -and $xsU[$cutAt] - $xsU[$cutAt - 1] -le 3) { $cutAt++ }
$leftW = $xsU[$cutAt - 1] - $xsU[0]
Check 'מספר עם יחידה בעברית (״1 שנ׳״) נקרא מימין לשמאל - האות משמאל למספר' ([Math]::Abs($leftW - $wAlef) -lt [Math]::Abs($leftW - $wOne)) ("left block $leftW, alef $wAlef, 1 $wOne")

$main.Dispose()
Write-Host ''
Write-Host ('{0} passed, {1} failed' -f $pass, $fail)
if ($fail -gt 0) { exit 1 }
