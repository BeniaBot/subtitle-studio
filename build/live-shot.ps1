# live-shot.ps1 - חלון **מוצג באמת** (לא DrawToBitmap), מחוץ למסך ובלי לקחת מיקוד, לתמונה. 2.12.2026.
# למה: shots.ps1 (DrawToBitmap) לא מצייר טקסט של תיבת ווינדוס (TextBox) - שדה הנתיב ושדות הזמן נראים ריקים. כאן רואים אותם.
#   live-shot.ps1 -Form Convert|ConvertAudio|Shrink|Gif [-Media f] [-Lang en]
# הפלט: %TEMP%\ss-live\<Form>-<lang>.png
# איך: CreateControl(true) ואז ShowWindow(SW_SHOWNOACTIVATE) ב--4000 (לא Show - הוא לוקח מיקוד מהמשתמש), ו-PrintWindow **בדגל 0**:
# בדגל 2 (PW_RENDERFULLCONTENT) חלק מהפקדים יצאו שחורים (CLAUDE.md סעיף 3, מלכודת 10). גם כך - לפעמים פקדים שחורים: להריץ שוב.
# החלון לא מגיע ל-Shown, אז מה שמתחיל שם (יצירת הגיף) לא רץ - רואים את הפריסה והטקסטים, לא את התוצאה.
param([Parameter(Mandatory = $true)][ValidateSet('Convert', 'ConvertAudio', 'Shrink', 'Gif')][string]$Form,
      [string]$Media = 'D:\Claude\_ss-sweep\media\clip.mp4', [string]$Lang = 'he')
$ErrorActionPreference = 'Stop'; $env:SUBSTUDIO_TEST = '1'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class LiveShotW {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
}
'@
[void][LiveShotW]::SetProcessDPIAware()
$root = Split-Path $PSScriptRoot -Parent
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'dist\Subtext.exe')))
$ST = [Reflection.BindingFlags]'NonPublic,Public,Static'; $IN = [Reflection.BindingFlags]'NonPublic,Public,Instance'
function T($n) { $asm.GetType("SubtitleStudio.$n") }
function NewOf($n, $argv) { [Activator]::CreateInstance((T $n), $IN -bor [Reflection.BindingFlags]::CreateInstance, $null, $argv, $null) }
(T 'Theme').GetField('Scale', $ST).SetValue($null, [float]1.25)
[void](T 'Lang').GetMethod('Set', $ST).Invoke($null, @([string]$Lang))
[void](T 'Runtime').GetMethod('Prepare', $ST).Invoke($null, @())
$mi = (T 'Ff').GetMethod('ProbeFile', $ST).Invoke($null, @([string]$Media))
$f = switch ($Form) {
    'Convert'      { NewOf 'ConvertDlg' @($null, $mi, [long]-1, [long]-1, [int]-1) }
    'ConvertAudio' { NewOf 'ConvertDlg' @($null, $mi, [long]10000, [long]16000, [int]1) }
    'Shrink'       { $sh = $null; foreach ($t in (T 'MediaTools').GetMethod('All', $ST).Invoke($null, @())) { if ($t.Modes) { $sh = $t } }; NewOf 'ToolRunDlg' @($null, $sh, $mi, [long]-1, [long]-1, [long]0, [int]1) }
    'Gif'          { NewOf 'GifDlg' @($null, $mi, [long]10000, [long]15000) }
}
function Pump($ms) { $e = [DateTime]::Now.AddMilliseconds($ms); while ([DateTime]::Now -lt $e) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 } }
$f.StartPosition = 'Manual'; $f.Location = New-Object Drawing.Point -4000, 0; $f.ShowInTaskbar = $false
[void]$f.Handle
[void][Windows.Forms.Control].GetMethod('CreateControl', $IN, $null, [Type[]]@([bool]), $null).Invoke($f, @($true))
[void][LiveShotW]::ShowWindow($f.Handle, 4); Pump 900
foreach ($dx in 1..4) { $f.Location = New-Object Drawing.Point (-4000 + $dx * 3), 0; Pump 250 }
$f.Refresh(); Pump 300
$out = Join-Path $env:TEMP 'ss-live'; New-Item -ItemType Directory -Force $out | Out-Null
$b = New-Object Drawing.Bitmap $f.Width, $f.Height
$g = [Drawing.Graphics]::FromImage($b); $dc = $g.GetHdc(); [void][LiveShotW]::PrintWindow($f.Handle, $dc, 0); $g.ReleaseHdc($dc); $g.Dispose()
$file = Join-Path $out ($Form + '-' + $Lang + '.png')
$b.Save($file); $b.Dispose(); $f.Close(); $f.Dispose()
"-> $file"
