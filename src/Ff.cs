using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SubtitleStudio
{
    internal class MediaStream
    {
        public int Index;
        public string Type = "";        // video / audio / subtitle
        public string Codec = "";
        public string CodecLong = "";
        public string Language = "";
        public string Title = "";
        public int Width, Height;
        public double Fps;
        /// <summary>תמונה: ״yuv420p״, ״yuv420p10le״... ריק = לא ידוע.</summary>
        public string PixFmt = "";
        public int Channels;
        /// <summary>קול שהמפענח לא מסמן את סידור הערוצים שלו (״1 channels״ במקום ״mono״ - ‏Speex, ‏TTA). ‏AAC ו-FLAC
        /// מסרבים לקודד אותו (״Unsupported channel layout״), ו-<see cref="Burn.LayoutArgs"/> מוסיף ‏-ac.</summary>
        public bool NoLayout;
        public int SampleRate;          // קול: הרץ. ‏0 = לא ידוע
        public long BitRate;
        public bool Default;
        /// <summary>תמונת עטיפה (``attached pic``), לא וידאו.</summary>
        public bool AttachedPic;
        public int Rotation;

        public bool IsTextSubtitle
        {
            get
            {
                string c = Codec.ToLowerInvariant();
                return c == "subrip" || c == "srt" || c == "ass" || c == "ssa" || c == "webvtt" || c == "mov_text" || c == "text";
            }
        }

        public bool IsImageSubtitle
        {
            get
            {
                string c = Codec.ToLowerInvariant();
                return c == "hdmv_pgs_subtitle" || c == "dvd_subtitle" || c == "dvb_subtitle" || c == "xsub";
            }
        }

        public string Describe()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("#").Append(Index).Append("  ");
            if (Type == "video") sb.Append(Lang.T("וידאו"));
            else if (Type == "audio") sb.Append(Lang.T("אודיו"));
            else if (Type == "subtitle") sb.Append(Lang.T("כתוביות"));
            else sb.Append(Type);
            sb.Append(" · ").Append(Codec);
            if (Width > 0) sb.Append(" · ").Append(Width).Append("×").Append(Height);
            if (Channels == 1) sb.Append(Lang.T(" · מונו"));
            else if (Channels == 2) sb.Append(Lang.T(" · סטריאו"));
            else if (Channels > 2) sb.Append(" · ").Append(Channels).Append(Lang.T(" ערוצים"));
            string lang = (Language ?? "").ToLowerInvariant();
            if (lang.Length > 0 && lang != "und") sb.Append(" · ").Append(LangName(Language));
            if (!string.IsNullOrEmpty(Title)) sb.Append(" · ").Append(Title);
            if (Default) sb.Append(Lang.T(" · ברירת מחדל"));
            return sb.ToString();
        }

        public static string LangName(string code)
        {
            switch ((code ?? "").ToLowerInvariant())
            {
                case "heb": case "he": return Lang.T("עברית");
                case "eng": case "en": return Lang.T("אנגלית");
                case "ara": case "ar": return Lang.T("ערבית");
                case "rus": case "ru": return Lang.T("רוסית");
                case "fre": case "fra": case "fr": return Lang.T("צרפתית");
                case "spa": case "es": return Lang.T("ספרדית");
                case "ger": case "deu": case "de": return Lang.T("גרמנית");
                case "yid": case "yi": return Lang.T("יידיש");
                case "und": case "": return Lang.T("לא מוגדר");
                default: return code;
            }
        }
    }

    internal class MediaInfo
    {
        public string Path = "";
        public double DurationSec;
        public long SizeBytes;
        public string FormatName = "";
        public List<MediaStream> Streams = new List<MediaStream>();
        public bool HasVideo, HasAudio;
        public int Width, Height;
        public double Fps = 25;
        public long DurationMs { get { return (long)(DurationSec * 1000); } }

        public MediaStream FirstVideo()
        {
            foreach (MediaStream s in Streams) if (s.Type == "video" && s.Codec != "mjpeg" && s.Codec != "png") return s;
            // **וידאו של תמונות JPEG** (MJPEG - מצלמות ישנות, AVI ו-MOV; 0.8.48). ‏mjpeg ו-png נחשבו תמיד לתמונת עטיפה, וסרטון כזה נפתח כקובץ קול.
            // שלושה תנאים יחד: לא מסומן כעטיפה, יש לו קצב פריימים (לעטיפה אין, גם כשאינה מסומנת - WMA), והקובץ בסיומת של וידאו
            if (FileTypes.Is(FileTypes.Video, Path))
                foreach (MediaStream s in Streams)
                    if (s.Type == "video" && !s.AttachedPic && s.Fps > 0 && s.Fps <= 240) return s;
            return null;
        }
        public MediaStream FirstAudio()
        {
            foreach (MediaStream s in Streams) if (s.Type == "audio") return s;
            return null;
        }
        public List<MediaStream> Subtitles()
        {
            List<MediaStream> r = new List<MediaStream>();
            foreach (MediaStream s in Streams) if (s.Type == "subtitle") r.Add(s);
            return r;
        }
        public string Summary()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Tc.Length(DurationMs));
            if (Width > 0) sb.Append("  ·  ").Append(Width).Append("×").Append(Height);
            // ‏Fps הוא 25 גם כשאין תמונה: עד 0.8.48 קובץ קול הוצג עם ״25 fps״
            if (Fps > 0 && Width > 0) sb.Append("  ·  ").Append(Fps.ToString("0.##")).Append(" fps");
            sb.Append("  ·  ").Append(FormatSize(SizeBytes));
            return Theme.Ltr(sb.ToString());
        }
        public static string FormatSize(long b)
        {
            if (b <= 0) return "—";
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double v = b; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(v < 10 ? "0.0" : "0") + " " + u[i];
        }
    }

    /// <summary>עבודה ארוכה של ffmpeg עם התקדמות וביטול.</summary>
    internal class FfJob
    {
        public string Args;
        /// <summary>עבודה מרובת שלבים (למשל קידוד דו-מעברי). גובר על Args.</summary>
        public string[] Steps;
        public string[] StepNames;
        /// <summary>**כמה קבצים בבת אחת** (״המרת פורמט״, 1.12.2026): האורך של כל שלב (בשבילו ההתקדמות; null - <see cref="TotalMs"/> לכולם),
        /// ו<see cref="KeepGoing"/> - שלב שנכשל לא עוצר את הבאים; בסוף <see cref="SavedNote"/> אומר כמה הצליחו ומה לא.</summary>
        public long[] StepTotalMs;
        public bool KeepGoing;
        public readonly List<int> FailedSteps = new List<int>();
        public string WorkDir;
        public long TotalMs;
        public string Title = Lang.T("מעבד...");
        public volatile bool Cancelled;
        public Process Proc;
        public StringBuilder Log = new StringBuilder();
        public Action<double, string> OnProgress;   // 0..1, שורת מצב
        public Action<bool, string> OnDone;         // הצלחה, הודעה
        /// <summary>כל שורה שהמנוע כותב, ברגע שהיא נכתבת. לעבודות שהתוצאה
        /// שלהן היא היומן עצמו (למשל איתור חיתוכים) - ‏Log נחתך ב-400KB.</summary>
        public Action<string> OnLine;
        /// <summary>נקבעים לפני OnDone. מאפשרים לחכות לעבודה בלי קולבק -
        /// כלי הבדיקה ב-PowerShell לא יכולים לקבל קריאה מתהליכון אחר.</summary>
        public volatile bool Done, Succeeded;
        public string OutputPath;
        /// <summary>מה לכתוב בסוף במקום ״נשמר: שם · גודל״ של OutputPath - כשנשמרו כמה קבצים.</summary>
        public string SavedNote;

        public void Cancel()
        {
            Cancelled = true;
            try { if (Proc != null && !Proc.HasExited) Proc.Kill(); }
            catch { }
        }
    }

    internal static class Ff
    {
        private static string _exe, _probe;
        public static string LastError = "";

        public static string Exe
        {
            get { if (_exe == null) Locate(); return _exe; }
        }
        public static string Probe
        {
            get { if (_probe == null) Locate(); return _probe; }
        }
        public static bool Available { get { return Exe != null && File.Exists(Exe); } }

        /// <summary>האם המנוע שאנחנו מריצים הוא זה שפרסנו מתוך ה-EXE.
        /// כשהפריסה נכשלת (דיסק מלא, אנטי-וירוס) Locate נופל אחורה למנוע
        /// שמותקן במחשב, ואז אי אפשר להניח שום דבר על היכולות שלו.</summary>
        public static bool IsOwnEngine
        {
            get
            {
                string mine = Runtime.FfmpegPath;
                return !string.IsNullOrEmpty(mine) &&
                       string.Equals(mine, Exe, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static int _canBurnRtl = -1;

        /// <summary>האם המנוע יודע לצרוב עברית. בלי libass אין צריבה בכלל,
        /// ובלי fribidi העברית יוצאת הפוכה - וזה נראה כמו באג בתוכנה שלנו.
        /// המנוע שלנו נבנה עם שניהם; רק מנוע זר צריך בדיקה.</summary>
        public static bool CanBurnHebrew
        {
            get
            {
                if (IsOwnEngine) return true;
                if (_canBurnRtl >= 0) return _canBurnRtl == 1;
                _canBurnRtl = 0;
                try
                {
                    string exe = Exe;
                    if (string.IsNullOrEmpty(exe)) return false;
                    string so, se;
                    RunSync(exe, "-hide_banner -version", out so, out se, null);
                    string cfg = so + se;
                    if (cfg.IndexOf("enable-libass", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        cfg.IndexOf("enable-libfribidi", StringComparison.OrdinalIgnoreCase) >= 0)
                        _canBurnRtl = 1;
                }
                catch { }
                return _canBurnRtl == 1;
            }
        }

        private static void Locate()
        {
            // מנוע שנפרס מתוך ה-EXE
            if (!string.IsNullOrEmpty(Runtime.FfmpegPath) && File.Exists(Runtime.FfmpegPath))
                _exe = Runtime.FfmpegPath;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new string[]
            {
                Path.Combine(baseDir, "ffmpeg.exe"),
                Path.Combine(Path.Combine(baseDir, "tools"), "ffmpeg.exe"),
                Path.Combine(Path.Combine(baseDir, "ffmpeg"), "ffmpeg.exe"),
                Path.Combine(Path.Combine(Path.Combine(baseDir, "ffmpeg"), "bin"), "ffmpeg.exe"),
            };
            if (_exe == null)
                foreach (string c in candidates)
                    if (File.Exists(c)) { _exe = c; break; }
            if (_exe == null)
            {
                string p = Environment.GetEnvironmentVariable("PATH");
                if (p != null)
                    foreach (string dir in p.Split(';'))
                    {
                        try
                        {
                            string c = Path.Combine(dir.Trim(), "ffmpeg.exe");
                            if (File.Exists(c)) { _exe = c; break; }
                        }
                        catch { }
                    }
            }
            if (_exe != null)
            {
                string pr = Path.Combine(Path.GetDirectoryName(_exe), "ffprobe.exe");
                _probe = File.Exists(pr) ? pr : null;
            }
        }

        private static ProcessStartInfo Psi(string exe, string args, string workDir)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            if (!string.IsNullOrEmpty(workDir)) psi.WorkingDirectory = workDir;
            return psi;
        }

        /// <summary>הרצה סינכרונית פשוטה. מחזיר את קוד היציאה, ומחזיר החוצה stdout+stderr.</summary>
        public static int RunSync(string exe, string args, out string stdout, out string stderr, string workDir)
        {
            stdout = ""; stderr = "";
            try
            {
                using (Process p = new Process())
                {
                    p.StartInfo = Psi(exe, args, workDir);
                    StringBuilder so = new StringBuilder(), se = new StringBuilder();
                    p.OutputDataReceived += delegate (object s, DataReceivedEventArgs e) { if (e.Data != null) so.AppendLine(e.Data); };
                    p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs e) { if (e.Data != null) se.AppendLine(e.Data); };
                    p.Start();
                    ChildJob.Add(p);
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    p.WaitForExit();
                    stdout = so.ToString();
                    stderr = se.ToString();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                stderr = ex.Message;
                return -1;
            }
        }

        // ---------- ffprobe ----------
        private static readonly Regex RxFlat = new Regex(@"^(?<k>[^=]+)=(?<v>.*)$");

        public static MediaInfo ProbeFile(string path)
        {
            MediaInfo mi = new MediaInfo();
            mi.Path = path;
            try { mi.SizeBytes = new FileInfo(path).Length; }
            catch { }

            string so, se;
            if (Probe != null)
            {
                string args = "-v quiet -print_format flat=s=. -show_format -show_streams \"" + path + "\"";
                RunSync(Probe, args, out so, out se, null);
                ParseFlat(so, mi);
            }
            if (mi.Streams.Count == 0)
            {
                // גיבוי: ניתוח הפלט של ffmpeg עצמו
                RunSync(Exe, "-hide_banner -i \"" + path + "\"", out so, out se, null);
                ParseFfmpegInfo(se, mi);
            }

            MediaStream v = mi.FirstVideo();
            if (v != null)
            {
                mi.HasVideo = true;
                int rot = ((v.Rotation % 360) + 360) % 360;
                if (rot == 90 || rot == 270) { mi.Width = v.Height; mi.Height = v.Width; }
                else { mi.Width = v.Width; mi.Height = v.Height; }
                if (v.Fps > 0) mi.Fps = v.Fps;
            }
            mi.HasAudio = mi.FirstAudio() != null;
            return mi;
        }

        private static void ParseFlat(string text, MediaInfo mi)
        {
            Dictionary<int, MediaStream> map = new Dictionary<int, MediaStream>();
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                Match m = RxFlat.Match(raw.Trim());
                if (!m.Success) continue;
                string k = m.Groups["k"].Value;
                string v = m.Groups["v"].Value.Trim();
                if (v.StartsWith("\"") && v.EndsWith("\"") && v.Length >= 2) v = v.Substring(1, v.Length - 2);
                if (v == "unknown" || v == "N/A") v = "";

                if (k.StartsWith("format."))
                {
                    string f = k.Substring(7);
                    if (f == "duration") mi.DurationSec = D(v);
                    else if (f == "format_name") mi.FormatName = v;
                    else if (f == "size" && mi.SizeBytes == 0) mi.SizeBytes = (long)D(v);
                }
                else if (k.StartsWith("streams.stream."))
                {
                    string rest = k.Substring("streams.stream.".Length);
                    int dot = rest.IndexOf('.');
                    if (dot <= 0) continue;
                    int idx;
                    if (!int.TryParse(rest.Substring(0, dot), out idx)) continue;
                    string f = rest.Substring(dot + 1);
                    MediaStream st;
                    if (!map.TryGetValue(idx, out st)) { st = new MediaStream(); st.Index = idx; map[idx] = st; }
                    if (f.EndsWith(".rotation")) { st.Rotation = (int)D(v); continue; }
                    switch (f)
                    {
                        case "index": st.Index = (int)D(v); break;
                        case "codec_type": st.Type = v; break;
                        case "codec_name": st.Codec = v; break;
                        case "codec_long_name": st.CodecLong = v; break;
                        case "width": st.Width = (int)D(v); break;
                        case "height": st.Height = (int)D(v); break;
                        case "channels": st.Channels = (int)D(v); break;
                        case "sample_rate": st.SampleRate = (int)D(v); break;
                        case "bit_rate": st.BitRate = (long)D(v); break;
                        case "tags.language": st.Language = v; break;
                        case "tags.title": st.Title = v; break;
                        case "tags.LANGUAGE": if (st.Language == "") st.Language = v; break;
                        case "tags.TITLE": if (st.Title == "") st.Title = v; break;
                        case "disposition.default": st.Default = v == "1"; break;
                        case "disposition.attached_pic": st.AttachedPic = v == "1"; break;
                        case "tags.rotate": st.Rotation = (int)D(v); break;
                        case "avg_frame_rate":
                        case "r_frame_rate":
                            if (st.Fps <= 0 && v.Contains("/"))
                            {
                                string[] p = v.Split('/');
                                double a = D(p[0]), b = D(p[1]);
                                if (b > 0) st.Fps = a / b;
                            }
                            break;
                    }
                }
            }
            List<int> keys = new List<int>(map.Keys);
            keys.Sort();
            foreach (int k2 in keys) mi.Streams.Add(map[k2]);
        }

        private static readonly Regex RxStreamLine = new Regex(
            @"^Stream #\d+:(?<idx>\d+)(?:\[[^\]]*\])?(?:\((?<lang>[A-Za-z]{2,3})\))?:\s*(?<type>Video|Audio|Subtitle|Data|Attachment):\s*(?<codec>[A-Za-z0-9_]+)(?<tail>.*)$",
            RegexOptions.Compiled);

        /// <summary>ניתוח הפלט של "ffmpeg -i". זה המקור העיקרי למידע - ffprobe אינו נדרש.</summary>
        private static void ParseFfmpegInfo(string stderr, MediaInfo mi)
        {
            if (string.IsNullOrEmpty(stderr)) return;
            MediaStream cur = null;
            bool inSideData = false;

            foreach (string raw in stderr.Replace("\r\n", "\n").Split('\n'))
            {
                string t = raw.Trim();
                if (t.Length == 0) continue;

                if (t.StartsWith("Input #"))
                {
                    cur = null;
                    int comma = t.IndexOf(',');
                    if (comma > 0)
                    {
                        int from = t.IndexOf(", from ");
                        string fmt = from > comma ? t.Substring(comma + 1, from - comma - 1) : t.Substring(comma + 1);
                        mi.FormatName = fmt.Trim();
                    }
                    continue;
                }

                if (t.StartsWith("Duration:"))
                {
                    cur = null;
                    Match d = Regex.Match(t, @"Duration:\s*(\d+:\d+:\d+\.\d+)");
                    if (d.Success) mi.DurationSec = Tc.Parse(d.Groups[1].Value) / 1000.0;
                    continue;
                }

                Match m = RxStreamLine.Match(t);
                if (m.Success)
                {
                    inSideData = false;
                    cur = new MediaStream();
                    cur.Index = int.Parse(m.Groups["idx"].Value);
                    cur.Language = m.Groups["lang"].Success ? m.Groups["lang"].Value : "";
                    cur.Type = m.Groups["type"].Value.ToLowerInvariant();
                    cur.Codec = m.Groups["codec"].Value;
                    string tail = m.Groups["tail"].Value;

                    Match sz = Regex.Match(tail, @"(?<!\d)(\d{2,5})x(\d{2,5})(?!\d)");
                    if (sz.Success)
                    {
                        cur.Width = int.Parse(sz.Groups[1].Value);
                        cur.Height = int.Parse(sz.Groups[2].Value);
                    }
                    Match fps = Regex.Match(tail, @"([\d.]+)\s*fps");
                    if (fps.Success) cur.Fps = D(fps.Groups[1].Value);
                    if (cur.Type == "video")
                    {
                        Match pf = Regex.Match(tail, @"\b(yuvj?\d{3}p\w*|yuva\d{3}p\w*|nv12|nv21|p010\w*|rgb\w+|bgr\w+|gray\w*|pal8)\b");
                        if (pf.Success) cur.PixFmt = pf.Groups[1].Value;
                    }
                    Match br = Regex.Match(tail, @"(\d+)\s*kb/s");
                    if (br.Success) cur.BitRate = (long)(D(br.Groups[1].Value) * 1000);
                    if (cur.Type == "audio")
                    {
                        Match hz = Regex.Match(tail, @"(\d+)\s*Hz");
                        if (hz.Success) cur.SampleRate = (int)D(hz.Groups[1].Value);
                        if (tail.Contains("mono")) cur.Channels = 1;
                        else if (tail.Contains("stereo")) cur.Channels = 2;
                        else if (tail.Contains("5.1")) cur.Channels = 6;
                        else if (tail.Contains("7.1")) cur.Channels = 8;
                        else if (tail.Contains("quad")) cur.Channels = 4;
                        else
                        {
                            Match ch = Regex.Match(tail, @"(\d+)\s*channels");
                            if (ch.Success) { cur.Channels = (int)D(ch.Groups[1].Value); cur.NoLayout = true; }
                        }
                    }
                    cur.Default = tail.Contains("(default)");
                    cur.AttachedPic = tail.Contains("(attached pic)");
                    mi.Streams.Add(cur);
                    continue;
                }

                if (cur == null) continue;
                if (t.StartsWith("Side data")) { inSideData = true; continue; }

                if (inSideData && t.StartsWith("displaymatrix"))
                {
                    Match rot = Regex.Match(t, @"rotation of\s*(-?[\d.]+)");
                    if (rot.Success) cur.Rotation = (int)Math.Round(D(rot.Groups[1].Value));
                    continue;
                }

                int colon = t.IndexOf(':');
                if (colon > 0)
                {
                    string key = t.Substring(0, colon).Trim().ToLowerInvariant();
                    string val = t.Substring(colon + 1).Trim();
                    if (key == "title") cur.Title = val;
                    else if (key == "language" && cur.Language.Length == 0) cur.Language = val;
                    else if (key == "rotate") cur.Rotation = (int)D(val);
                }
            }
        }

        private static double D(string s)
        {
            double v;
            if (double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out v)) return v;
            return 0;
        }

        // ---------- הרצת עבודה עם התקדמות ----------
        public static void RunJob(FfJob job)
        {
            string[] steps = job.Steps != null && job.Steps.Length > 0 ? job.Steps : new string[] { job.Args };
            Thread t = new Thread(delegate ()
            {
                bool ok = true;
                string msg = "";
                for (int step = 0; step < steps.Length && (ok || job.KeepGoing) && !job.Cancelled; step++)
                {
                    if (job.StepTotalMs != null && job.StepTotalMs.Length > step) job.TotalMs = job.StepTotalMs[step];
                    int stepIndex = step;
                    int stepCount = steps.Length;
                    Action<double, string> outer = job.OnProgress;
                    Action<double, string> inner = null;
                    if (outer != null)
                        inner = delegate (double prog, string status)
                        {
                            double all = (stepIndex + Math.Max(0, Math.Min(1, prog))) / stepCount;
                            string label = stepCount > 1
                                ? (job.StepNames != null && job.StepNames.Length > stepIndex
                                    ? job.StepNames[stepIndex] + "  ·  " + status
                                    : Lang.F("שלב {0} מתוך {1}  ·  {2}", (stepIndex + 1), stepCount, status))
                                : status;
                            outer(all, label);
                        };
                    string stepMsg;
                    bool stepOk = RunOne(job, steps[step], inner, out stepMsg);
                    if (!stepOk && !job.Cancelled) { job.FailedSteps.Add(step); msg = stepMsg; }
                    ok = job.KeepGoing ? true : stepOk;
                }
                if (job.KeepGoing && !job.Cancelled)
                {
                    int good = steps.Length - job.FailedSteps.Count;
                    ok = good > 0;
                    if (job.FailedSteps.Count > 0 && good > 0)
                    {
                        List<string> bad = new List<string>();
                        foreach (int i in job.FailedSteps) bad.Add(job.StepNames != null && i < job.StepNames.Length ? job.StepNames[i] : (i + 1).ToString(CultureInfo.InvariantCulture));
                        job.SavedNote = Lang.F("נשמרו {0} מתוך {1} קבצים. לא הצליח: {2}", good, steps.Length, string.Join(", ", bad.ToArray()));
                    }
                }
                job.Succeeded = ok && !job.Cancelled;
                job.Done = true;
                if (job.OnDone != null) job.OnDone(ok && !job.Cancelled, job.Cancelled ? Lang.T("בוטל") : msg);
            });
            t.IsBackground = true;
            t.Start();
        }

        private static bool RunOne(FfJob job, string args, Action<double, string> onProgress, out string msg)
        {
            bool ok = false;
            msg = "";
            {
                try
                {
                    using (Process p = new Process())
                    {
                        p.StartInfo = Psi(Exe, "-hide_banner -nostdin -y " + args, job.WorkDir);
                        job.Proc = p;
                        p.Start();
                        ChildJob.Add(p);
                        Thread errT = new Thread(delegate ()
                        {
                            try
                            {
                                string line;
                                while ((line = p.StandardError.ReadLine()) != null)
                                {
                                    lock (job.Log) { job.Log.AppendLine(line); if (job.Log.Length > 400000) job.Log.Remove(0, 200000); }
                                    if (job.OnLine != null) job.OnLine(line);
                                    Match m = Regex.Match(line, @"time=(\d+:\d+:\d+\.\d+)");
                                    if (m.Success && onProgress != null)
                                    {
                                        long ms = Tc.Parse(m.Groups[1].Value);
                                        double prog = job.TotalMs > 0 ? Math.Min(0.999, ms / (double)job.TotalMs) : 0;
                                        string status = Tc.Short(ms) + (job.TotalMs > 0 ? Lang.F(" מתוך {0}", Tc.Short(job.TotalMs)) : "");
                                        // **כמה זמן נשאר** (1.11) במקום ״(מהירות ×1.5)״ - מספר שרק מי שמכיר ffmpeg מבין: מה שנשאר מהסרט
                                        // חלקי המהירות. בלי אורך ידוע - המהירות כמו קודם
                                        Match sp = Regex.Match(line, @"speed=\s*([\d.]+)x");
                                        double spd;
                                        if (sp.Success && job.TotalMs > 0 && double.TryParse(sp.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out spd) && spd > 0.01)
                                            status += Tc.Left((job.TotalMs - ms) / 1000.0 / spd);
                                        else if (sp.Success) status += Lang.F("   (מהירות ×{0})", sp.Groups[1].Value);
                                        onProgress(prog, status);
                                    }
                                }
                            }
                            catch { }
                        });
                        errT.IsBackground = true;
                        errT.Start();
                        p.StandardOutput.ReadToEnd();
                        p.WaitForExit();
                        errT.Join(1500);
                        ok = p.ExitCode == 0 && !job.Cancelled;
                        if (!ok)
                        {
                            msg = job.Cancelled ? Lang.T("בוטל") : LastLines(job.Log.ToString(), 6);
                        }
                    }
                }
                catch (Exception ex)
                {
                    ok = false;
                    msg = ErrorText.Of(ex);
                    lock (job.Log) job.Log.AppendLine("[" + ex.GetType().Name + "] " + ex.Message);
                }
            }
            return ok;
        }

        public static string LastLines(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string[] lines = s.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            List<string> keep = new List<string>();
            for (int i = lines.Length - 1; i >= 0 && keep.Count < n; i--)
            {
                string l = lines[i].Trim();
                if (l.Length == 0) continue;
                keep.Insert(0, l);
            }
            return string.Join("\n", keep.ToArray());
        }

        public static string Q(string path) { return "\"" + path + "\""; }

        /// <summary>מאתר את פריים המפתח האחרון לפני זמן נתון (לחיתוך מהיר בלי קידוד).</summary>
        public static long NearestKeyframeBefore(string path, long ms)
        {
            if (ms <= 0) return 0;
            try
            {
                double from = Math.Max(0, (ms - 30000) / 1000.0);
                double to = ms / 1000.0 + 0.05;
                string args = "-hide_banner -nostdin -v info -copyts " +
                              "-ss " + from.ToString("0.###", CultureInfo.InvariantCulture) +
                              " -to " + to.ToString("0.###", CultureInfo.InvariantCulture) +
                              " -i " + Q(path) +
                              " -an -sn -vf \"select=eq(pict_type\\,I),showinfo\" -f null -";
                string so, se;
                RunSync(Exe, args, out so, out se, null);
                long best = -1;
                foreach (Match m in Regex.Matches(se, @"pts_time:([\d.]+)"))
                {
                    double v;
                    if (!double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out v)) continue;
                    long k = (long)Math.Round(v * 1000);
                    if (k <= ms + 20 && k > best) best = k;
                }
                return best;
            }
            catch { return -1; }
        }

        /// <summary>תיקיית עבודה זמנית קצרה באנגלית - מונעת בעיות בנתיבים עם עברית.</summary>
        public static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "SubStudio");
            try { if (!Directory.Exists(d)) Directory.CreateDirectory(d); }
            catch { }
            return d;
        }

        public static void CleanTemp()
        {
            try
            {
                string d = TempDir();
                foreach (string f in Directory.GetFiles(d))
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        if ((DateTime.Now - fi.LastWriteTime).TotalHours > 6) fi.Delete();
                    }
                    catch { }
                }
            }
            catch { }
            SweepInstallers();
        }

        /// <summary>מנקה את מה שהעדכון וההסרה משאירים ישירות ב-%TEMP%.
        ///
        /// הדרך המקורית לנקות אותם הייתה MoveFileEx עם מחיקה־באתחול, אבל היא
        /// דורשת הרשאות מנהל וההתקנה שלנו היא ברמת המשתמש - כלומר הקריאה
        /// נכשלה תמיד בשקט, וכל עדכון השאיר עוד 40 מגה ב-%TEMP% לנצח.</summary>
        private static void SweepInstallers()
        {
            string[] masks = new string[]
            {
                "Subtext-Setup-*.exe",          // המתקין שירד בעדכון
                "Subtext-*.exe",                // הקובץ הנייד שירד בעדכון
                "Subtext-app-*.gz",             // העדכון הקטן (0.8.8), אם משהו נקטע באמצע
                "SubtitleStudio-Setup-*.exe",   // ומה שנשאר מהשם הישן
                "SubtitleStudio-*.exe",
                "substudio-uninstall-*.exe",    // עותק ההסרה שמוחק את עצמו
                "SubStudio-update-*.cmd"
            };
            string exe = "";
            try { exe = System.Reflection.Assembly.GetEntryAssembly().Location; }
            catch { }

            // העותק הישן שהעדכון הזיז הצידה, אחרי שהגרסה החדשה כבר רצה. **הישנה עוד רצה ממנו** רגע אחרי שהחדשה
            // עלתה - ובעדכון הקטן (המנוע כבר פרוס) החדשה עולה מהר, והמחיקה הראשונה עלולה להיכשל. אז שוב ברקע, עד חצי דקה;
            // אחרת 29 מגה נשארים עד ההפעלה הבאה
            string oldExe = exe.Length > 0 ? exe + ".old" : "";
            if (oldExe.Length > 0 && File.Exists(oldExe))
            {
                System.Threading.Thread t = new System.Threading.Thread(delegate ()
                {
                    for (int i = 0; i < 30; i++)
                    {
                        try
                        {
                            if (!File.Exists(oldExe)) return;
                            File.Delete(oldExe);
                            return;
                        }
                        catch { }
                        System.Threading.Thread.Sleep(1000);
                    }
                });
                t.IsBackground = true;
                t.Start();
            }

            try
            {
                string tmp = Path.GetTempPath();
                foreach (string mask in masks)
                    foreach (string f in Directory.GetFiles(tmp, mask))
                    {
                        try
                        {
                            // אף פעם לא נוגעים בקובץ שאנחנו עצמנו רצים ממנו
                            if (exe.Length > 0 && string.Equals(f, exe, StringComparison.OrdinalIgnoreCase)) continue;
                            FileInfo fi = new FileInfo(f);
                            if ((DateTime.Now - fi.LastWriteTime).TotalHours > 6) fi.Delete();
                        }
                        catch { }
                    }
            }
            catch { }
        }
    }
}
