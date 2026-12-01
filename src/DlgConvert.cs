using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace SubtitleStudio
{
    /// <summary>
    /// ״המרת פורמט״ - הפקודות (1.12.2026). בנימין: ״אין שם המרה נורמלית מ-MP4 ל-MP3, וכן הלאה, כל מיני פורמטים נוספים״; ו״יש כפילות בין
    /// המרה לבין חילוץ הפסקול לאודיו״. עד אז ״המרת פורמט״ ידעה MP4, ‏MKV ו-״MP4 מהיר״ לווידאו, וחמישה פורמטים לקובץ קול; והקול מתוך
    /// וידאו - בכלי נפרד, בשלושה פורמטים בלי בחירת איכות. **בלי ממשק - כדי שהבדיקות והסבב על קבצים אמיתיים יבדקו בדיוק את מה שהחלון מריץ.**
    /// מ״וידאו-טו-אודיו״ (הגרסה המשופרת, D:\Claude\video2audio-forum): בחירת איכות לצד ״כמו המקור״, ‏MP3 בטבלת הקצבים הרגילה, והפורמטים ככפתורים.
    /// </summary>
    internal static class ConvertPlan
    {
        internal static readonly string[] VideoExts = { ".mp4", ".mkv", ".webm", ".mov", ".avi", ".wmv" };
        internal static readonly string[] AudioExts = { ".mp3", ".m4a", ".wav", ".flac", ".ogg", ".opus" };

        /// <summary>קבצים בלי אובדן - אין מה לבחור באיכות.</summary>
        internal static bool Lossless(string ext) { return ext == ".wav" || ext == ".flac"; }

        /// <summary>רמות האיכות של קול (k לשנייה), לפי הסדר ברשימה: [0] - ״כמו המקור״ (מחושב), גבוהה, רגילה, קטנה, לדיבור (מונו).
        /// ‏Opus יעיל בהרבה - הקצבים שלו נמוכים יותר לאותה איכות.</summary>
        internal static int[] Levels(string ext)
        {
            switch (ext)
            {
                case ".mp3": return new int[] { 0, 320, 192, 128, 64 };
                case ".opus": return new int[] { 0, 192, 128, 96, 32 };
                default: return new int[] { 0, 256, 192, 128, 64 };
            }
        }

        private static string VCodec(MediaInfo mi)
        {
            MediaStream v = mi != null ? mi.FirstVideo() : null;
            return v != null ? v.Codec.ToLowerInvariant() : "";
        }

        private static string ACodec(MediaInfo mi)
        {
            MediaStream a = mi != null ? mi.FirstAudio() : null;
            return a != null ? a.Codec.ToLowerInvariant() : "";
        }

        private static bool AllAudio(MediaInfo mi, params string[] ok)
        {
            if (mi == null) return false;
            foreach (MediaStream s in mi.Streams)
            {
                if (s.Type != "audio") continue;
                string c = s.Codec.ToLowerInvariant();
                bool hit = false;
                foreach (string o in ok) if (c == o || (o.EndsWith("*") && c.StartsWith(o.TrimEnd('*')))) hit = true;
                if (!hit) return false;
            }
            return true;
        }

        /// <summary>התמונה ‏H.264 של 8 ביט (4:2:0) וכל הקול AAC/MP3 - נפתח בכל מקום, וב-MP4 מועתק כמו שהוא. כמו
        /// <see cref="MediaTools.Mp4Ready"/>, בלי לשאול באיזה מיכל הוא עכשיו: ‏MKV כזה הופך ל-MP4 טוב בשניות (עד 1.12.2026 - קידוד מחדש).</summary>
        internal static bool Universal(MediaInfo mi)
        {
            MediaStream v = mi != null ? mi.FirstVideo() : null;
            if (v == null || v.Codec.ToLowerInvariant() != "h264") return false;
            if (v.PixFmt.Length > 0 && v.PixFmt != "yuv420p" && v.PixFmt != "yuvj420p") return false;
            return AllAudio(mi, "aac", "mp3");
        }

        /// <summary>אפשר להעתיק את התמונה ואת הקול למיכל הזה, בלי קידוד.</summary>
        internal static bool CanCopy(MediaInfo mi, string ext)
        {
            if (mi == null || !mi.HasVideo) return false;
            string v = VCodec(mi);
            if (v.StartsWith("rv")) return false;                       // RealMedia - אי אפשר להעתיק לשום מיכל (0.8.10)
            switch (ext)
            {
                case ".mp4": return MediaTools.Mp4Copyable(mi);
                case ".mov":
                    return (v == "h264" || v == "hevc" || v == "mpeg4" || v == "mjpeg" || v == "prores") &&
                           AllAudio(mi, "aac", "mp3", "alac", "ac3", "pcm_*");
                case ".mkv": return true;
                case ".webm": return (v == "vp8" || v == "vp9" || v == "av1") && AllAudio(mi, "opus", "vorbis");
                case ".avi": return (v == "mpeg4" || v == "msmpeg4v3" || v == "msmpeg4v2" || v == "mjpeg") && AllAudio(mi, "mp3", "ac3", "mp2", "pcm_*");
                default: return false;                                   // WMV - תמיד קידוד
            }
        }

        /// <summary>מה נבחר כשנכנסים לפורמט: העתקה כשהיא נותנת קובץ טוב, וקידוד מלא כשהיעד הוא בשביל תאימות (MP4 שלא נפתח בכל מקום,
        /// ‏AVI לנגן ישן).</summary>
        internal static bool CopyByDefault(MediaInfo mi, string ext)
        {
            if (!CanCopy(mi, ext)) return false;
            if (ext == ".mp4" || ext == ".mov") return Universal(mi);
            return true;
        }

        /// <summary>תקרת קצב לתמונה (k), כמו <see cref="Burn.MaxVideoFor"/>: פי 1.5 מהמקור, וריצפה של 0.05 ביט לפיקסל. ‏0 - לא ידוע.</summary>
        private static long CapKbps(MediaInfo mi)
        {
            if (mi == null || mi.Width <= 0 || mi.Height <= 0) return 0;
            long src = Burn.SourceVideoBitrate(mi);
            if (src <= 0) return 0;
            double fps = mi.Fps > 1 && mi.Fps <= 120 ? mi.Fps : 25;
            return (long)Math.Ceiling(Math.Max(src * 1.5, mi.Width * (double)mi.Height * fps * 0.05) / 1000);
        }

        /// <summary>ערוצי קול: ‏MP3, ‏Opus ו-WMA - עד שניים (5.1 ל-MP3 נכשל); בשאר - כמו במקור (<see cref="Burn.LayoutArgs"/>, בגלל Speex ו-TTA).</summary>
        private static string Channels(MediaInfo mi, string ext, bool mono)
        {
            if (mono) return " -ac 1";
            MediaStream a = mi != null ? mi.FirstAudio() : null;
            bool stereoOnly = ext == ".mp3" || ext == ".opus" || ext == ".wmv" || ext == ".avi" || ext == ".webm";
            if (stereoOnly && a != null && a.Channels > 2) return " -ac 2";
            return Burn.LayoutArgs(mi);
        }

        /// <summary>הקצב ש-MP3 ״כמו המקור״ מקבל מקידוד אחר: מעט מעל המקור (MP3 צריך יותר מ-AAC לאותה איכות), בטבלה של MP3, 128-320.</summary>
        internal static int Mp3Best(int src)
        {
            if (src <= 0) return 192;
            int[] ok = { 128, 160, 192, 224, 256, 320 };
            int want = (int)Math.Round(src * 1.25);
            foreach (int k in ok) if (k >= want) return k;
            return 320;
        }

        private static string K(int k) { return k.ToString(CultureInfo.InvariantCulture) + "k"; }

        /// <summary>רמת האיכות של Vorbis שהקצב הנומינלי שלה (44.1kHz סטריאו) הכי קרוב ל-<paramref name="kbps"/>: 0 ← 64, 4 ← 128, 6 ← 192, 8 ← 256.</summary>
        internal static int VorbisQ(int kbps)
        {
            int[] nominal = { 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 };
            int best = 0;
            for (int i = 0; i < nominal.Length; i++) if (Math.Abs(nominal[i] - kbps) < Math.Abs(nominal[best] - kbps)) best = i;
            return best;
        }

        private static int Near(int src, int step, int lo, int hi)
        {
            int k = (int)Math.Round(src / (double)step) * step;
            return Math.Max(lo, Math.Min(hi, k));
        }

        /// <summary>האם הקול יועתק כמו שהוא (מהיר, בלי שום שינוי). חיתוך של FLAC, ‏OGG ו-OPUS בהעתקה לא מדויק (CutPlan.AudioWay) - אז עם קטע מקודדים.</summary>
        internal static bool AudioCopies(MediaInfo mi, string ext, int q, bool range)
        {
            if (q != 0) return false;
            string c = ACodec(mi);
            switch (ext)
            {
                case ".mp3": return c == "mp3";
                case ".m4a": return c == "aac" || c == "alac";
                case ".wav": return c == "pcm_s16le";
                case ".ogg": return !range && (c == "vorbis" || c == "opus");
                case ".opus": return !range && c == "opus";
            }
            return false;
        }

        /// <summary>הקידוד של הקול לקובץ קול. ‏<paramref name="q"/> - מספר ברשימת האיכות (0 = כמו המקור).</summary>
        internal static string AudioCodec(MediaInfo mi, string ext, int q, bool range)
        {
            if (AudioCopies(mi, ext, q, range)) return "-c:a copy";
            int[] lv = Levels(ext);
            int k = q > 0 && q < lv.Length ? lv[q] : 0;
            bool mono = q == lv.Length - 1;
            string ch = Channels(mi, ext, mono);
            int src = Burn.SourceAudioKbps(mi);
            switch (ext)
            {
                case ".mp3": return "-c:a libmp3lame -b:a " + K(k > 0 ? k : Mp3Best(src)) + ch;
                case ".m4a": return "-c:a aac -b:a " + K(k > 0 ? k : (src > 0 ? Near(src, 16, 96, 256) : 256)) + ch;
                case ".wav": return "-c:a pcm_s16le" + ch;
                case ".flac": return "-c:a flac" + ch;
                // **איכות, לא קצב** (נמצא ב-test-audio, 1.12.2026): ‏libvorbis עם ‏-b:a על הקלטת טלפון (8kHz) לא כותב כלום - ״Nothing was written״
                case ".ogg": return "-c:a libvorbis -q:a " + VorbisQ(k > 0 ? k : (src > 0 ? Near(src, 16, 96, 256) : 192)).ToString(CultureInfo.InvariantCulture) + ch;
                case ".opus": return "-c:a libopus -b:a " + K(k > 0 ? k : (src > 0 ? Near(src, 16, 48, 192) : 128)) + ch;
            }
            return Burn.AudioFor("x" + ext, mi);
        }

        /// <summary>רק הקול: מסרטון (הערוץ הראשון, בלי תמונה) או מקובץ קול (עם העטיפה, כשהמיכל מחזיק אותה). קטע - לפני הקלט ובאורך
        /// שלו (‏RangeIn/RangeOut, כמו ״חילוץ הפסקול״ שהיה).</summary>
        internal static string Audio(MediaInfo mi, string ext, int q, long a, long b, string outPath)
        {
            bool range = a >= 0 && b > a;
            string rin = range ? "-ss " + Tc.Ff(a) + " " : "";
            string rout = range ? "-t " + Tc.Ff(b - a) + " " : "";
            string pick;
            if (mi != null && mi.HasVideo) pick = "-map 0:a:0 ";
            else
            {
                ToolCtx c = new ToolCtx();
                c.Mi = mi; c.Out = outPath;
                string cov = MediaTools.CoverArgs(c);
                pick = cov.Length > 0 ? cov : "-vn ";
            }
            return rin + "-i " + Ff.Q(mi.Path) + " " + rout + pick + "-sn -dn " + AudioCodec(mi, ext, q, range) + " " + Ff.Q(outPath);
        }

        /// <summary>וידאו: העתקה (מהיר, בלי לגעת באיכות) או קידוד מלא בצורה שנפתחת בכל מקום של הפורמט.</summary>
        internal static string Video(MediaInfo mi, string ext, bool copy, string outPath)
        {
            string inp = "-i " + Ff.Q(mi.Path) + " ";
            string o = Ff.Q(outPath);
            MediaStream a = mi.FirstAudio();
            if (copy && CanCopy(mi, ext))
            {
                string pre = Burn.CopyInputFlags(mi) + inp;
                switch (ext)
                {
                    case ".mp4": case ".mov":
                        return pre + MediaTools.CopyMaps(mi, true) + "-c copy " + MediaTools.CopySubCodecs(mi, true) + "-movflags +faststart " + o;
                    case ".mkv":
                        return pre + MediaTools.CopyMaps(mi, false) + "-c copy " + MediaTools.CopySubCodecs(mi, false) + o;
                    default:
                        return pre + "-map 0:v:0 -map 0:a? -c copy -sn " + o;
                }
            }
            switch (ext)
            {
                case ".mp4": case ".mov":
                    // כל ערוצי הקול וכתוביות הטקסט נשארים (0.8.11)
                    return inp + MediaTools.CopyMaps(mi, true) + Burn.MaxVideoFor(mi, 0) + " " + Burn.AudioFor(outPath, mi) + " " +
                           MediaTools.CopySubCodecs(mi, true) + "-movflags +faststart " + o;
                case ".mkv":
                    return inp + MediaTools.CopyMaps(mi, false) + Burn.MaxVideoFor(mi, 0) + " " + Burn.AudioFor(outPath, mi) + " -c:s copy -c:t copy " +
                           MediaTools.CopySubCodecs(mi, false) + o;
                case ".webm":
                {
                    // VP9 באיכות קבועה (crf 31), ובתקרה של פי 1.5 מהמקור - כמו MaxVideoFor. ‏row-mt ו-cpu-used 4: בלי זה VP9 איטי פי כמה
                    long cap = CapKbps(mi);
                    return inp + "-map 0:v:0 -map 0:a? -c:v libvpx-vp9 -crf 31 -b:v " + (cap > 0 ? cap + "k" : "0") +
                           " -row-mt 1 -deadline good -cpu-used 4 -pix_fmt yuv420p " +
                           (a != null ? "-c:a libopus -b:a " + K(Near(Burn.SourceAudioKbps(mi) > 0 ? Burn.SourceAudioKbps(mi) : 128, 16, 64, 192)) + Channels(mi, ext, false) + " " : "-an ") +
                           "-sn " + o;
                }
                case ".avi":
                    // ‏Xvid ו-MP3 - מה שנגן DVD וטלוויזיה עם USB פותחים. **q 5, לא 3** (נמדד 1.12.2026, 20 שניות משלושה קליפים): ב-3 הקובץ יצא פי
                    // 3.6-4.4 מ-MP4 של H.264, ב-5 - פי 2.7-2.8, והדמיון למקור כמעט זהה (SSIM ‏0.965 מול 0.969, ‏0.995 מול 0.998). קידוד ישן צריך יותר
                    return inp + "-map 0:v:0 -map 0:a:0? -c:v libxvid -q:v 5 -vtag XVID -pix_fmt yuv420p " +
                           (a != null ? "-c:a libmp3lame -b:a " + K(Mp3Best(Burn.SourceAudioKbps(mi))) + Channels(mi, ext, false) + " " : "-an ") +
                           "-sn " + o;
                case ".wmv":
                    // ‏q 6 (אותה מדידה): ב-3 פי 4.7-6.6 מהמקור, ב-6 - פי 2.9-3.8, ‏SSIM ‏0.984-0.994
                    return inp + "-map 0:v:0 -map 0:a:0? -c:v wmv2 -q:v 6 -pix_fmt yuv420p " +
                           (a != null ? "-c:a wmav2 -b:a " + K(Near(Burn.SourceAudioKbps(mi) > 0 ? Burn.SourceAudioKbps(mi) : 192, 16, 96, 192)) + Channels(mi, ext, false) + " " : "-an ") +
                           "-sn " + o;
            }
            return inp + Burn.MaxVideoFor(mi, 0) + " " + Burn.AudioFor(outPath, mi) + " " + o;
        }

        /// <summary>כמה ישקול הקול שיוצא (MB), בערך. ‏0 - לא ידוע.</summary>
        internal static double AudioMb(MediaInfo mi, string ext, int q, double sec)
        {
            if (mi == null || sec <= 0) return 0;
            MediaStream a = mi.FirstAudio();
            if (a == null) return 0;
            int kbps;
            int ch = a.Channels > 0 ? a.Channels : 2;
            int sr = a.SampleRate > 0 ? a.SampleRate : 48000;
            if (AudioCopies(mi, ext, q, false)) kbps = Burn.SourceAudioKbps(mi);
            else if (ext == ".wav") kbps = sr * ch * 16 / 1000;
            else if (ext == ".flac") kbps = sr * ch * 16 / 1000 * 55 / 100;     // FLAC - בערך חצי מ-WAV בדיבור ובמוזיקה
            else
            {
                string c = AudioCodec(mi, ext, q, false);
                int i = c.IndexOf("-b:a ", StringComparison.Ordinal);
                kbps = 0;
                if (i >= 0) int.TryParse(c.Substring(i + 5).Split('k')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out kbps);
                int j = c.IndexOf("-q:a ", StringComparison.Ordinal);
                if (j >= 0)
                {
                    int vq;
                    int[] nominal = { 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 };
                    if (int.TryParse(c.Substring(j + 5).Split(' ')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out vq) && vq >= 0 && vq < nominal.Length) kbps = nominal[vq];
                }
            }
            return kbps > 0 ? kbps * 1000.0 / 8 * sec / 1024 / 1024 : 0;
        }
    }

    /// <summary>
    /// ״המרת פורמט״ - החלון (1.12.2026). שתי שאלות במקום רשימה אחת ארוכה: **מה לשמור** (וידאו, או רק הקול - שני כרטיסים; בקובץ קול אין
    /// את השאלה) ו**לאיזה פורמט** (שישה כפתורים, ומתחתם במשפט אחד למה הוא טוב). איכות - רק כשיש מה לבחור; הקטע המסומן - רק לקול.
    /// **כמה קבצים בבת אחת** (בנימין: ״תוסיף תמיכה במספר קבצים במקביל בלי לסבך את המשתמש״; כמו ב״וידאו-טו-אודיו״): ״הוספת קבצים״ בשורת
    /// הכפתורים, או גרירה לחלון. מי שלא משתמש - לא רואה שום שינוי. עם יותר מקובץ אחד: שורה למעלה אומרת אילו (ו״רק הקובץ הפתוח״ מחזיר),
    /// ״קובץ היעד״ נהיה ״ליד כל קובץ / תיקייה״, שם תפוס מקבל מספר (לא דורסים), וקובץ שלא מתאים (בלי תמונה ל״וידאו״, כבר MP3) - מדלגים ואומרים.
    /// </summary>
    internal class ConvertDlg : Dlg
    {
        private readonly MainForm _main;
        private readonly MediaInfo _mi;
        private readonly long _a, _b;
        private bool _audio;
        private int _fmt;
        private readonly Btn[] _kinds = new Btn[2];
        private readonly Btn[] _fmts = new Btn[6];
        private readonly Lbl _fmtDesc, _qualSec, _hint;
        private readonly Combo _qual;
        private readonly Toggle _range;
        private readonly Field _out;
        private readonly Btn _ok;
        private bool _filling;
        // כמה קבצים: הראשון - הקובץ הפתוח
        private readonly List<MediaInfo> _files = new List<MediaInfo>();
        private readonly Lbl _filesLbl, _outSec, _destLbl;
        private readonly Btn _onlyOne, _destBtn;
        private Btn _addBtn;
        private string _batchDir;
        private readonly string _subtitle1;
        /// <summary>הפורמט האחרון שנבחר, לכל סוג - עד סוף ההפעלה (מי שממיר ל-MP3, ממיר ל-MP3 גם בקובץ הבא).</summary>
        private static int _lastVideo = -1, _lastAudio = -1;

        public ConvertDlg(MainForm main, MediaInfo mi, long a, long b, int mode)
            : base(Lang.T("המרת פורמט"), Ico.Refresh, 600)
        {
            _main = main; _mi = mi; _a = a; _b = b;
            bool video = mi != null && mi.HasVideo;
            _audio = !video || mode == 1;
            if (_audio && (mi == null || !mi.HasAudio) && video) _audio = false;
            Subtitle = _subtitle1 = mi != null ? Theme.FileName(Path.GetFileName(mi.Path)) + "  ·  " + Describe(mi) : "";
            if (mi != null) _files.Add(mi);

            // הקבצים (רק כשיש יותר מאחד): מי יומר, ו״רק הקובץ הפתוח״
            {
                int bw = Theme.S(150), bh = Theme.S(30);
                _filesLbl = Hint("");
                _filesLbl.Wrap = false;
                _filesLbl.Color = Theme.TextDim;
                _filesLbl.SetBounds(Pad + bw + Theme.S(10), Y + Theme.S(6), ContentW - bw - Theme.S(10), Theme.S(20));
                Controls.Add(_filesLbl);
                _onlyOne = new Btn();
                _onlyOne.Text = Lang.T("רק הקובץ הפתוח");
                _onlyOne.Icon = Ico.Close;
                _onlyOne.Kind = BtnKind.Ghost;
                _onlyOne.Font = Theme.Small;
                _onlyOne.SetBounds(Pad, Y, bw, bh);
                _onlyOne.Click += delegate { if (_files.Count > 1) { _files.RemoveRange(1, _files.Count - 1); RefreshFiles(); } };
                Controls.Add(_onlyOne);
                _filesLbl.Visible = false; _onlyOne.Visible = false;
                Y += bh + Theme.S(12);
            }

            if (video)
            {
                Section(Lang.T("מה לשמור"));
                string[] t = { Lang.T("וידאו"), Lang.T("רק הקול") };
                string[] sub = { Lang.T("התמונה והקול"), mi.HasAudio ? Lang.T("קובץ שמע - MP3, WAV ועוד") : Lang.T("אין קול בקובץ הזה") };
                Ico[] ic = { Ico.Film, Ico.Speaker };
                int gap = Theme.S(8), w = (ContentW - gap) / 2, h = Theme.S(56);
                for (int k = 0; k < 2; k++)
                {
                    int kk = k;
                    Btn s = new Btn();
                    s.Text = t[k]; s.Sub = sub[k]; s.Icon = ic[k];
                    s.Kind = BtnKind.Subtle; s.Radio = true; s.Font = Theme.UiBold;
                    s.SetBounds(Pad + ContentW - w - k * (w + gap), Y, w, h);
                    s.Click += delegate { if ((kk == 1) != _audio) { _audio = kk == 1; Fill(); } };
                    if (k == 1 && !mi.HasAudio) s.Enabled = false;
                    Controls.Add(s);
                    _kinds[k] = s;
                }
                Y += h + Theme.S(14);
            }

            Section(Lang.T("פורמט"));
            {
                int gap = Theme.S(6), w = (ContentW - gap * 5) / 6, h = Theme.S(40);
                for (int k = 0; k < 6; k++)
                {
                    int kk = k;
                    // בלי עיגול בחירה: בכפתור צר הוא דחק את ״MP4״ ל״M...״ (נמצא בצילום). הנבחר - מילוי בגוון ההדגשה
                    Btn s = new Btn();
                    s.Kind = BtnKind.Subtle; s.Font = Theme.UiBold;
                    s.SetBounds(Pad + ContentW - w - k * (w + gap), Y, w, h);
                    s.Click += delegate { if (kk != _fmt) { _fmt = kk; if (_audio) _lastAudio = kk; else _lastVideo = kk; FillFormat(); } };
                    Controls.Add(s);
                    _fmts[k] = s;
                }
                Y += h + Theme.S(8);
            }
            _fmtDesc = Hint("");
            _fmtDesc.Wrap = false;
            Row(_fmtDesc, 20, 12);

            _qualSec = Section(Lang.T("איכות"));
            _qual = new Combo();
            _qual.SelectedIndexChanged += delegate { if (!_filling) { UpdateOut(); UpdateHint(); } };
            Row(_qual, 32, 14);

            _range = new Toggle();
            bool has = a >= 0 && b > a;
            _range.Text = has ? Lang.F("רק הקטע המסומן: {0} – {1}", Tc.Short(a), Tc.Short(b)) : "";
            _range.Checked = has;
            _range.CheckedChanged += delegate { UpdateOut(); UpdateHint(); };
            Row(_range, 26, 12);

            _hint = Hint("");
            Row(_hint, 22, 14);

            _outSec = Section(Lang.T("קובץ היעד"));
            _out = FilePicker(Lang.T("נתיב קובץ היעד"), "", Lang.T("כל הקבצים|*.*"), true);
            // כמה קבצים: במקום שדה הנתיב - לאן (ליד כל קובץ, או תיקייה שבוחרים)
            {
                int bw = Theme.S(150), bh = Theme.S(34);
                _destLbl = Hint("");
                _destLbl.Wrap = false;
                _destLbl.SetBounds(Pad + bw + Theme.S(10), Y + Theme.S(6), ContentW - bw - Theme.S(10), Theme.S(20));
                Controls.Add(_destLbl);
                _destBtn = new Btn();
                _destBtn.Text = Lang.T("בחירת תיקייה");
                _destBtn.Icon = Ico.Folder;
                _destBtn.Kind = BtnKind.Subtle;
                _destBtn.Font = Theme.Small;
                _destBtn.SetBounds(Pad, Y, bw, bh);
                _destBtn.Click += delegate { PickFolder(); };
                Controls.Add(_destBtn);
                _destLbl.Visible = false; _destBtn.Visible = false;
                Y += bh + Theme.S(8);
            }

            _ok = Buttons(Lang.T("הפעלה"), Ico.Play, Lang.T("ביטול"));
            _addBtn = BottomButton(Lang.T("הוספת קבצים"), Ico.Plus, delegate { PickFiles(); });
            // גרירה של קבצים לחלון - גם על הפקדים שבו (גרירה לא עוברת מפקד להורה שלו)
            AllowDrop = true;
            DragEnter += OnDragEnter; DragDrop += OnDragDrop;
            foreach (Control c in Controls) { c.AllowDrop = true; c.DragEnter += OnDragEnter; c.DragDrop += OnDragDrop; }
            Fill();
        }

        // ---------- כמה קבצים ----------

        internal bool Batch { get { return _files.Count > 1; } }
        internal List<MediaInfo> Files { get { return _files; } }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            string[] paths = e.Data != null ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
            if (paths != null) AddFiles(paths);
        }

        private void PickFiles()
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Multiselect = true;
            d.Title = Lang.T("הוספת קבצים להמרה");
            d.Filter = Lang.T("קובצי וידאו וקול") + "|" + FileTypes.Pattern(FileTypes.Audio, FileTypes.Video) + "|" + Lang.T("כל הקבצים") + "|*.*";
            try { if (_mi != null) d.InitialDirectory = Path.GetDirectoryName(_mi.Path); }
            catch { }
            if (d.ShowDialog(this) == DialogResult.OK) AddFiles(d.FileNames);
        }

        /// <summary>מוסיף קבצים (בלי כפולים, ובלי מה שאינו וידאו או קול). מחזיר כמה נוספו.</summary>
        internal int AddFiles(IEnumerable<string> paths)
        {
            int added = 0, bad = 0;
            Cursor keep = Cursor;
            Cursor = Cursors.WaitCursor;
            try
            {
                foreach (string p in paths)
                {
                    if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                    bool dup = false;
                    foreach (MediaInfo f in _files)
                        if (string.Equals(Path.GetFullPath(f.Path), Path.GetFullPath(p), StringComparison.OrdinalIgnoreCase)) dup = true;
                    if (dup) continue;
                    MediaInfo m = null;
                    try { m = Ff.ProbeFile(p); }
                    catch { }
                    if (m == null || (!m.HasAudio && !m.HasVideo)) { bad++; continue; }
                    _files.Add(m);
                    added++;
                }
            }
            finally { Cursor = keep; }
            if (added > 0) RefreshFiles();
            if (bad > 0 && !AiUi.Driving && Environment.GetEnvironmentVariable("SUBSTUDIO_TEST") == null)
                Ui.Info(this, Lang.T("הוספת קבצים"), bad == 1 ? Lang.T("קובץ אחד לא נוסף: הוא לא וידאו ולא קול.") : Lang.F("{0} קבצים לא נוספו: הם לא וידאו ולא קול.", bad));
            return added;
        }

        private void PickFolder()
        {
            FolderBrowserDialog d = new FolderBrowserDialog();
            d.Description = Lang.T("לאן לשמור את הקבצים המומרים");
            try { d.SelectedPath = _batchDir ?? Path.GetDirectoryName(_mi.Path); }
            catch { }
            if (d.ShowDialog(this) == DialogResult.OK) { _batchDir = d.SelectedPath; RefreshFiles(); }
        }

        /// <summary>יותר מקובץ אחד (או חזרה לאחד): השורה למעלה, הכותרת, הכרטיסים, ומה שבמקום שדה הנתיב.</summary>
        private void RefreshFiles()
        {
            bool many = Batch;
            if (many)
            {
                List<string> names = new List<string>();
                for (int i = 0; i < _files.Count && i < 4; i++) names.Add(Path.GetFileName(_files[i].Path));
                string list = string.Join(", ", names.ToArray());
                if (_files.Count > 4) list += Lang.F(" ועוד {0}", _files.Count - 4);
                _filesLbl.Text = Lang.F("{0} קבצים: {1}", _files.Count, Theme.FileName(list));
                Subtitle = Lang.F("{0} קבצים", _files.Count);
                _destLbl.Text = _batchDir == null ? Lang.T("נשמרים ליד כל קובץ, באותו שם") : Lang.F("נשמרים בתיקייה: {0}", Theme.Ltr(_batchDir));
            }
            else
            {
                Subtitle = _subtitle1;
                _batchDir = null;
            }
            _filesLbl.Visible = many; _onlyOne.Visible = many;
            _destLbl.Visible = many; _destBtn.Visible = many;
            ShowPicker(_out, !many);
            _outSec.Text = many ? Lang.T("לאן לשמור") : Lang.T("קובץ היעד");
            _filesLbl.Invalidate(); _destLbl.Invalidate(); _outSec.Invalidate();
            // הכרטיסים: ״וידאו״ אם יש לפחות קובץ אחד עם תמונה, ״רק הקול״ - עם קול
            if (_kinds[0] != null)
            {
                bool anyV = false, anyA = false;
                foreach (MediaInfo f in _files) { if (f.HasVideo) anyV = true; if (f.HasAudio) anyA = true; }
                _kinds[0].Enabled = anyV;
                _kinds[1].Enabled = anyA;
                _kinds[1].Sub = anyA ? Lang.T("קובץ שמע - MP3, WAV ועוד") : Lang.T("אין קול בקובץ הזה");
                if (!anyA && _audio) _audio = false;
            }
            Invalidate();
            Fill();
        }

        /// <summary>קובץ ברשימה: יומר, או למה מדלגים עליו.</summary>
        internal sealed class Item { public MediaInfo Mi; public string Skip; }

        internal List<Item> Items()
        {
            List<Item> r = new List<Item>();
            foreach (MediaInfo f in _files)
            {
                Item it = new Item();
                it.Mi = f;
                string src = "";
                try { src = Path.GetExtension(f.Path).ToLowerInvariant(); }
                catch { }
                if (_audio && !f.HasAudio) it.Skip = Lang.T("אין בו קול");
                else if (!_audio && !f.HasVideo) it.Skip = Lang.T("אין בו תמונה");
                else if (_audio && !f.HasVideo && Ext == src && Quality == 0) it.Skip = Lang.F("כבר {0}", Theme.Ltr(Ext.TrimStart('.').ToUpperInvariant()));
                r.Add(it);
            }
            return r;
        }

        /// <summary>שם פנוי: לא קיים, ולא נבחר לקובץ אחר באותה עבודה (a.mp4 ו-a.mkv יוצאים a.mp3 ו-a (2).mp3).</summary>
        private static string FreeOut(string path, HashSet<string> used)
        {
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            string c = path;
            for (int n = 2; File.Exists(c) || used.Contains(c.ToLowerInvariant()); n++) c = Path.Combine(dir, name + " (" + n + ")" + ext);
            used.Add(c.ToLowerInvariant());
            return c;
        }

        private string OutFor(MediaInfo f)
        {
            string dir = _batchDir ?? Path.GetDirectoryName(f.Path);
            string src = Path.GetExtension(f.Path).ToLowerInvariant();
            return Path.Combine(dir, Path.GetFileNameWithoutExtension(f.Path) + (src == Ext ? Lang.T(" - מומר") : "") + Ext);
        }

        /// <summary>״MP4 · ‏H.264 · ‏AAC״ - מה יש בקובץ עכשיו.</summary>
        private static string Describe(MediaInfo mi)
        {
            string e = "";
            try { e = Path.GetExtension(mi.Path).TrimStart('.').ToUpperInvariant(); }
            catch { }
            List<string> parts = new List<string>();
            if (e.Length > 0) parts.Add(e);
            MediaStream v = mi.FirstVideo(), a = mi.FirstAudio();
            if (v != null && mi.HasVideo) parts.Add(CodecName(v.Codec));
            if (a != null) parts.Add(CodecName(a.Codec));
            return Theme.Ltr(string.Join(" · ", parts.ToArray()));
        }

        private static string CodecName(string c)
        {
            switch (c.ToLowerInvariant())
            {
                case "h264": return "H.264";
                case "hevc": return "H.265";
                case "mp3": return "MP3";
                case "aac": return "AAC";
                case "opus": return "Opus";
                case "vorbis": return "Vorbis";
                case "flac": return "FLAC";
                case "vp9": return "VP9";
                case "vp8": return "VP8";
                case "av1": return "AV1";
                default: return c.StartsWith("pcm_") ? "PCM" : c.ToUpperInvariant();
            }
        }

        private string[] Exts { get { return _audio ? ConvertPlan.AudioExts : ConvertPlan.VideoExts; } }
        internal string Ext { get { return Exts[_fmt]; } }
        internal bool AudioKind { get { return _audio; } }
        internal bool RangeOn { get { return _audio && _a >= 0 && _b > _a && _range.Checked && !Batch; } }

        private string SourceExt
        {
            get
            {
                try { return Path.GetExtension(_mi.Path).ToLowerInvariant(); }
                catch { return ""; }
            }
        }

        /// <summary>הסוג השתנה (או פתיחה): הפורמטים שלו, האחרון שנבחר בו או הראשון שאינו המקור.</summary>
        private void Fill()
        {
            if (_kinds[0] != null) for (int k = 0; k < 2; k++) { _kinds[k].Checked = (k == 1) == _audio; _kinds[k].Invalidate(); }
            int last = _audio ? _lastAudio : _lastVideo;
            if (last >= 0) _fmt = last;
            else
            {
                _fmt = 0;
                // קובץ MP3 נפתח על M4A, לא על ״הקובץ כבר MP3״
                if (_audio && _mi != null && !_mi.HasVideo && Exts[0] == SourceExt) _fmt = 1;
            }
            for (int k = 0; k < 6; k++) { _fmts[k].Text = Exts[k].TrimStart('.').ToUpperInvariant(); }
            FillFormat();
        }

        /// <summary>הפורמט השתנה: התיאור שלו, האיכות שאפשר לבחור, הקטע, שם הקובץ וההסבר.</summary>
        private void FillFormat()
        {
            for (int k = 0; k < 6; k++) { _fmts[k].Checked = k == _fmt; _fmts[k].Invalidate(); }
            _fmtDesc.Text = FormatDesc(Ext);
            _fmtDesc.Invalidate();

            _filling = true;
            _qual.Items.Clear();
            bool showQual;
            if (_audio)
            {
                showQual = !ConvertPlan.Lossless(Ext);
                if (showQual)
                {
                    int[] lv = ConvertPlan.Levels(Ext);
                    _qual.Items.Add(Lang.T("הכי טובה - כמו המקור"));
                    _qual.Items.Add(Lang.F("גבוהה · {0}", Kbps(lv[1])));
                    _qual.Items.Add(Lang.F("רגילה · {0}", Kbps(lv[2])));
                    _qual.Items.Add(Lang.F("קטנה · {0}", Kbps(lv[3])));
                    _qual.Items.Add(Lang.F("לדיבור בלבד · {0}, מונו", Kbps(lv[4])));
                    _qual.SelectedIndex = 0;
                }
            }
            else
            {
                showQual = false;
                foreach (MediaInfo f in _files) if (ConvertPlan.CanCopy(f, Ext)) showQual = true;
                if (showQual)
                {
                    _qual.Items.Add(Lang.T("מהיר - בלי לגעת באיכות"));
                    _qual.Items.Add(Lang.T("המרה מלאה - נפתח בכל מקום (לוקח זמן)"));
                    _qual.SelectedIndex = ConvertPlan.CopyByDefault(_mi, Ext) ? 0 : 1;
                }
            }
            _filling = false;
            _qualSec.Visible = showQual;
            _qual.Visible = showQual;
            _range.Visible = _audio && _a >= 0 && _b > _a && !Batch;
            UpdateOut();
            UpdateHint();
            Restack();
        }

        private static string Kbps(int k) { return Theme.Ltr(k.ToString(CultureInfo.InvariantCulture) + " kbps"); }

        internal static string FormatDesc(string ext)
        {
            switch (ext)
            {
                case ".mp4": return Lang.T("נפתח בכל מכשיר, בכל אתר וברשתות");
                case ".mkv": return Lang.T("שומר הכול - כמה ערוצי קול וכתוביות. לא כל טלפון פותח");
                case ".webm": return Lang.T("לאתרים ולדפדפנים - קטן, בקידוד פתוח");
                case ".mov": return Lang.T("לאייפון, למק ולתוכנות עריכה");
                case ".avi": return Lang.T("לנגנים ישנים ולטלוויזיה עם החסן נייד");
                case ".wmv": return Lang.T("למחשבים ישנים ולמצגות PowerPoint ישנות");
                case ".mp3": return Lang.T("נפתח בכל מכשיר ובכל נגן");
                case ".m4a": return Lang.T("איכות טובה בקובץ קטן - לאייפון ולמחשב");
                case ".wav": return Lang.T("בלי דחיסה - קובץ גדול, לעריכת קול");
                case ".flac": return Lang.T("בלי שום אובדן איכות, וקטן מ-WAV");
                case ".ogg": return Lang.T("קטן, בקידוד פתוח - לא כל נגן פותח");
                case ".opus": return Lang.T("הכי קטן לדיבור - לאתרים ולהודעות קוליות");
            }
            return "";
        }

        /// <summary>SelfVisible ולא Visible: לפני שהחלון מוצג Visible תמיד false (CLAUDE.md, 0.8.41) - הבדיקה תפסה את זה כאן.</summary>
        internal int Quality { get { return SelfVisible(_qual) && _qual.SelectedIndex >= 0 ? _qual.SelectedIndex : 0; } }

        /// <summary>וידאו: העתקה? (בלי רשימת איכות - כשאי אפשר להעתיק - קידוד מלא.)</summary>
        internal bool Copy { get { return !_audio && SelfVisible(_qual) && _qual.SelectedIndex == 0; } }

        private void UpdateOut()
        {
            if (_mi == null) return;
            try
            {
                string dir = Path.GetDirectoryName(_mi.Path);
                string name = Path.GetFileNameWithoutExtension(_mi.Path);
                string suffix = Ext == SourceExt ? Lang.T(" - מומר") : "";
                if (RangeOn) suffix += Lang.T(" - קטע");
                _out.Text = Path.Combine(dir, name + suffix + Ext);
            }
            catch { }
        }

        /// <summary>למה אי אפשר (או null).</summary>
        internal string Blocked
        {
            get
            {
                if (_mi == null) return Lang.T("לא פתוח קובץ.");
                if (Batch)
                {
                    string first = null;
                    foreach (Item it in Items()) { if (it.Skip == null) return null; if (first == null) first = it.Skip; }
                    return Lang.F("אין מה להמיר: {0}", first);
                }
                if (_audio && !_mi.HasAudio) return Lang.T("בקובץ הזה אין קול.");
                if (_audio && !_mi.HasVideo && Ext == SourceExt && Quality == 0)
                    return ConvertPlan.Lossless(Ext)
                        ? Lang.F("הקובץ כבר {0}.", Theme.Ltr(Ext.TrimStart('.').ToUpperInvariant()))
                        : Lang.F("הקובץ כבר {0}. כדי להקטין אותו - לבחור איכות נמוכה יותר, או ״הקטנת הקובץ״.", Theme.Ltr(Ext.TrimStart('.').ToUpperInvariant()));
                return null;
            }
        }

        private void UpdateHint()
        {
            string block = Blocked;
            _hint.Text = block ?? Explain();
            _hint.Color = block != null ? Theme.Warn : Theme.TextFaint;
            _hint.Invalidate();
            _ok.Enabled = block == null;
        }

        /// <summary>מה יקרה, במשפט: מהיר או לוקח זמן, ובקול - כמה ישקול.</summary>
        internal string Explain()
        {
            if (_mi == null) return "";
            if (Batch)
            {
                int run = 0, skip = 0;
                string why = null;
                double mb = 0;
                foreach (Item it in Items())
                {
                    if (it.Skip != null) { skip++; if (why == null) why = it.Skip; continue; }
                    run++;
                    if (_audio) mb += ConvertPlan.AudioMb(it.Mi, Ext, Quality, it.Mi.DurationSec);
                }
                string s = run == 1 ? Lang.T("יומר קובץ אחד") : Lang.F("יומרו {0} קבצים", run);
                // סימן כיוון אחרי המפריד: בלעדיו ״0.6 MB״ וה-2 שאחריו נדבקו לרצף אחד (נמצא בצילום; כמו בשורת הגיף)
                string sep = Lang.Rtl ? "  ·  \u200F" : "  ·  ";
                if (_audio && mb > 0) s += sep + Lang.F("ייצאו בערך {0}", FitInfo.Mb(mb));
                if (skip > 0) s += sep + (skip == 1 ? Lang.F("קובץ אחד יידלג ({0})", why) : Lang.F("{0} יידלגו ({1})", skip, why));
                return s;
            }
            if (_audio)
            {
                double sec = RangeOn ? (_b - _a) / 1000.0 : _mi.DurationSec;
                double mb = ConvertPlan.AudioMb(_mi, Ext, Quality, sec);
                string size = mb > 0 ? Lang.F("ייצא בערך {0}", FitInfo.Mb(mb)) : "";
                string how;
                if (ConvertPlan.AudioCopies(_mi, Ext, Quality, RangeOn)) how = Lang.T("תוך שניות, בלי שום שינוי: הקול מועתק כמו שהוא.");
                else if (ConvertPlan.Lossless(Ext))
                    how = MediaTools.Lossless(_mi) ? Lang.T("בלי שום אובדן איכות.") : Lang.T("הקובץ יהיה גדול, והאיכות לא תשתפר: הקול במקור כבר דחוס.");
                else
                {
                    int src = Burn.SourceAudioKbps(_mi);
                    int[] lv = ConvertPlan.Levels(Ext);
                    how = Quality > 0 && src > 0 && lv[Quality] > src * 1.15 && !MediaTools.Lossless(_mi)
                        ? Lang.T("גבוה מהקול שבמקור - הקובץ יגדל, והאיכות לא תשתפר.")
                        : Quality == 0 ? Lang.T("באיכות של המקור, כמה שהפורמט מאפשר.") : "";
                }
                return size.Length > 0 && how.Length > 0 ? size + "  ·  " + how : size + how;
            }
            if (Copy)
                return Ext == SourceExt
                    ? Lang.F("הקובץ כבר {0} - העתקה רק תסדר אותו מחדש, בלי שינוי באיכות.", Theme.Ltr(Ext.TrimStart('.').ToUpperInvariant()))
                    : Lang.T("תוך שניות, בלי שום שינוי באיכות: התמונה והקול מועתקים כמו שהם.");
            if (Ext == ".mp4" && ConvertPlan.Universal(_mi) && SourceExt == ".mp4")
                return Lang.T("הקובץ כבר MP4 שנפתח בכל מקום - המרה מלאה לא תשפר אותו, רק תיקח זמן. לעותק מהיר - ״מהיר״.");
            if (Ext == ".avi" || Ext == ".wmv")
                return Lang.T("קידוד ישן, בשביל נגנים ישנים: הקובץ יוצא גדול בערך פי שלושה מ-MP4 באותה איכות.");
            return Ext == ".webm"
                ? Lang.T("התמונה מקודדת מחדש - WEBM לוקח יותר זמן מהשאר.")
                : Lang.T("התמונה והקול מקודדים מחדש, באיכות הכי גבוהה. לוקח זמן.");
        }

        /// <summary>הפקודה, בלי להריץ (הבדיקות ו-real-sweep).</summary>
        internal FfJob BuildJob(string outPath)
        {
            if (Batch) return BuildBatch();
            FfJob job = new FfJob();
            job.Args = _audio
                ? ConvertPlan.Audio(_mi, Ext, Quality, RangeOn ? _a : -1, RangeOn ? _b : -1, outPath)
                : ConvertPlan.Video(_mi, Ext, Copy, outPath);
            job.OutputPath = outPath;
            job.TotalMs = RangeOn ? _b - _a : _mi.DurationMs;
            job.Title = Lang.T("המרת פורמט");
            return job;
        }

        /// <summary>כמה קבצים: שלב לכל קובץ (באורך שלו), וקובץ שנכשל לא עוצר את הבאים (<see cref="FfJob.KeepGoing"/>).</summary>
        private FfJob BuildBatch()
        {
            List<string> steps = new List<string>(), names = new List<string>();
            List<long> totals = new List<long>();
            HashSet<string> used = new HashSet<string>();
            string first = null;
            foreach (Item it in Items())
            {
                if (it.Skip != null) continue;
                string o = FreeOut(OutFor(it.Mi), used);
                if (first == null) first = o;
                steps.Add(_audio ? ConvertPlan.Audio(it.Mi, Ext, Quality, -1, -1, o) : ConvertPlan.Video(it.Mi, Ext, Copy, o));
                names.Add(Path.GetFileName(it.Mi.Path));
                totals.Add(it.Mi.DurationMs);
            }
            FfJob job = new FfJob();
            job.Steps = steps.ToArray();
            job.StepNames = names.ToArray();
            job.StepTotalMs = totals.ToArray();
            job.KeepGoing = true;
            job.TotalMs = totals.Count > 0 ? totals[0] : 0;
            job.OutputPath = first;
            job.Title = Lang.T("המרת פורמט");
            job.SavedNote = steps.Count == 1 ? Lang.T("נשמר קובץ אחד") : Lang.F("נשמרו {0} קבצים", steps.Count);
            return job;
        }

        /// <summary>לבדיקות: לבחור סוג ופורמט כמו בלחיצה.</summary>
        internal void Pick(bool audio, int fmt)
        {
            if (audio != _audio) { _audio = audio; Fill(); }
            _fmt = fmt;
            FillFormat();
        }

        protected override bool OnOk()
        {
            if (Blocked != null) return false;
            if (Batch)
            {
                try { if (_batchDir != null) Directory.CreateDirectory(_batchDir); }
                catch (Exception ex) { Ui.Error(this, Lang.T("אי אפשר לשמור שם"), ex.Message); return false; }
                ProgressDlg.Run(_main, Lang.T("המרת פורמט"), BuildBatch());
                return true;
            }
            string outPath = _out.Text.Trim();
            if (outPath.Length == 0) { Ui.Error(this, Lang.T("חסר קובץ יעד"), Lang.T("בחרו לאן לשמור.")); return false; }
            // סיומת שהוקלדה ביד - הסיומת של הפורמט שנבחר (הקידוד נקבע לפיו)
            try { if (!string.Equals(Path.GetExtension(outPath), Ext, StringComparison.OrdinalIgnoreCase)) outPath = Path.ChangeExtension(outPath, Ext); }
            catch { }
            try
            {
                if (string.Equals(Path.GetFullPath(outPath), Path.GetFullPath(_mi.Path), StringComparison.OrdinalIgnoreCase))
                { Ui.Error(this, Lang.T("אותו קובץ"), Lang.T("אי אפשר לכתוב על קובץ המקור.")); return false; }
            }
            catch { }
            if (AiUi.Driving) outPath = CutDlg.FreeName(outPath);
            else if (File.Exists(outPath) && !Ui.Confirm(this, Lang.T("הקובץ קיים"), Lang.T("להחליף את הקובץ הקיים?"), Lang.T("להחליף"), Lang.T("ביטול"))) return false;
            ProgressDlg.Run(_main, Lang.T("המרת פורמט"), BuildJob(outPath));
            return true;
        }
    }
}
