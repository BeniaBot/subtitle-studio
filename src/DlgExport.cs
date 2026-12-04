using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace SubtitleStudio
{
    /// <summary>הגדרות הקידוד. ברירת המחדל בכל מקום היא איכות מקסימלית -
    /// חוץ מפעולות שכל מטרתן הקטנת נפח.</summary>
    internal static class Q
    {
        public const string MaxVideo = "-c:v libx264 -crf 16 -preset slow -pix_fmt yuv420p";
        public const string GoodVideo = "-c:v libx264 -crf 20 -preset medium -pix_fmt yuv420p";
        public const string SmallVideo = "-c:v libx264 -crf 25 -preset veryfast -pix_fmt yuv420p";
        public const string MaxAudio = "-c:a aac -b:a 256k";
        public const string GoodAudio = "-c:a aac -b:a 192k";
    }

    internal static class Burn
    {
        /// <summary>תקרת קצב לצריבה, יחסית למקור: ״איכות מקסימלית״ עד פי 1.5 מהמקור,
        /// ״מאוזן״ עד גודל המקור, ״הכי קטן״ עד 0.7 ממנו. ריצפה לפי מספר הפיקסלים, כדי שמקור
        /// דחוס מאוד לא ייחנק. ריק = אין מספיק מידע על המקור, ואז בלי תקרה.
        /// **עד 0.8.2** הצריבה הייתה רק לפי איכות (crf 16), והיא משחזרת בנאמנות גם את רעש
        /// הדחיסה של המקור: סרט של 9 מגה יצא 24. בתקרה של פי 1.5 הוא יוצא 13, והטקסט
        /// בהגדלה לא נבדל (נבדק על סרטון אמיתי; דמיון למקור 0.993 מול 0.996).</summary>
        internal static string RateCap(MediaInfo mi, int quality)
        {
            double k = quality == 0 ? 1.5 : (quality == 1 ? 1.0 : 0.7);
            double bpp = quality == 0 ? 0.05 : (quality == 1 ? 0.035 : 0.025);
            return CapFor(mi, k, bpp, 0);
        }

        /// <summary>תקרת קצב: פי <paramref name="k"/> מקצב התמונה במקור, וריצפה של <paramref name="bpp"/> ביטים לפיקסל.
        /// ‏<paramref name="outShort"/>: הצלע הקצרה של התמונה שיוצאת (0 = כמו המקור) - בהקטנה התקרה יורדת עם מספר
        /// הפיקסלים. ריק = אין מספיק מידע על המקור, ואז בלי תקרה.</summary>
        internal static string CapFor(MediaInfo mi, double k, double bpp, int outShort)
        {
            if (mi == null || mi.Width <= 0 || mi.Height <= 0) return "";
            long src = SourceVideoBitrate(mi);
            if (src <= 0) return "";
            int s = ShortSide(mi);
            double r = outShort > 0 && s > outShort ? outShort / (double)s : 1.0;
            double fps = mi.Fps > 1 && mi.Fps <= 120 ? mi.Fps : 25;
            double cap = Math.Max(src * k * r * r, mi.Width * (double)mi.Height * r * r * fps * bpp);
            long kb = (long)Math.Ceiling(cap / 1000);
            return "-maxrate " + kb + "k -bufsize " + (kb * 2) + "k";
        }

        /// <summary>״איכות מקסימלית״ לכלי הווידאו ולחיתוך המדויק: crf 16, **אבל לא יותר מפי 1.5 מהמקור** - כמו בצריבה.
        /// עד 0.8.8 בלי תקרה, וסרטון רגיל מהרשת יצא פי 2-2.6 מהמקור (נמדד 8.10: 94 שניות, 9.4 מגה - 24.3, דמיון למקור
        /// 0.996; עם התקרה 12.8 מגה, 0.993. על AVI ישן בקצב גבוה התקרה לא משנה כלום).</summary>
        internal static string MaxVideoFor(MediaInfo mi, int outShort)
        {
            string cap = CapFor(mi, 1.5, 0.05, outShort);
            return cap.Length > 0 ? Q.MaxVideo + " " + cap : Q.MaxVideo;
        }

        /// <summary>קצב התמונה במקור. מ-ffmpeg אם הוא מדווח (MP4), ואחרת מגודל הקובץ
        /// פחות הקול (MKV ו-WEBM לא מדווחים קצב לכל ערוץ). ‏0 = לא ידוע.</summary>
        internal static long SourceVideoBitrate(MediaInfo mi)
        {
            MediaStream v = mi.FirstVideo();
            if (v == null) return 0;
            if (v.BitRate > 0) return v.BitRate;
            if (mi.SizeBytes <= 0 || mi.DurationSec < 1) return 0;
            long total = (long)(mi.SizeBytes * 8.0 / mi.DurationSec);
            long audio = 0;
            foreach (MediaStream s in mi.Streams)
                if (s.Type == "audio") audio += s.BitRate > 0 ? s.BitRate : 128000;
            long r = total - audio;
            return r > total / 4 ? r : 0;
        }

        /// <summary>כותב קובץ ASS זמני בשם קצר באנגלית (מונע בעיות נתיב ב-ffmpeg).</summary>
        public static string WriteTempAss(List<Cue> cues, SubStyle st, int vw, int vh, long shiftMs, out string dir)
        {
            dir = Ff.TempDir();
            string name = "burn_" + DateTime.Now.Ticks.ToString() + ".ass";
            string ass = Formats.ToAss(Shifted(cues, shiftMs), st, vw, vh);
            File.WriteAllBytes(Path.Combine(dir, name), new UTF8Encoding(true).GetBytes(ass));
            return name;
        }

        /// <summary>הכתוביות בזמני הקובץ שיוצא (צריבה של קטע מתחילה ב-<paramref name="shiftMs"/>).</summary>
        private static List<Cue> Shifted(List<Cue> cues, long shiftMs)
        {
            List<Cue> use = new List<Cue>();
            foreach (Cue c in cues)
            {
                Cue n = c.Clone();
                n.Start -= shiftMs;
                n.End -= shiftMs;
                if (n.End <= 0) continue;
                if (n.Start < 0) n.Start = 0;
                use.Add(n);
            }
            return use;
        }

        /// <summary>**הכתוביות לערוץ נפרד** (0.8.41): בזמני הקובץ שיוצא - קטע מתחיל ב-<paramref name="shiftMs"/> - ובתוך האורך שלו
        /// (<paramref name="lengthMs"/>; 0 = לא ידוע). בצריבה זה כבר היה (`Shifted`), אבל הערוץ הנפרד קיבל את הזמנים של הסרט המלא: קטע
        /// של 10-20 שניות יצא עם הכתובית של שנייה 12 בשנייה 12 (בקובץ של 10 שניות - אף פעם לא נראתה), וכתובית שאחרי הקטע הוסיפה
        /// לקובץ MKV עשרות שניות. גם בלי קטע: כתובית שנמשכת אחרי סוף הסרט האריכה MKV (סרט של 40 שניות יצא 43).</summary>
        internal static List<Cue> ForTrack(List<Cue> cues, long shiftMs, long lengthMs)
        {
            List<Cue> r = Shifted(cues, shiftMs);
            if (lengthMs <= 0) return r;
            List<Cue> keep = new List<Cue>(r.Count);
            foreach (Cue c in r)
            {
                if (c.Start >= lengthMs) continue;
                if (c.End > lengthMs) c.End = lengthMs;
                if (c.End > c.Start) keep.Add(c);
            }
            return keep;
        }

        /// <summary>הארגומנט של המסננים לצריבה: ``-vf "subtitles=..."``, ועם טשטוש אזור (`SubStyle.BlurGraph`) - השרשרת בקובץ ליד
        /// ה-ASS (``-/vf``; ‏ffmpeg 9 קורא ערך של אפשרות מקובץ), כי ״רק כשיש כתובית״ בסרט ארוך חורג משורת הפקודה.</summary>
        /// <param name="after">פילטר אחרי הכתוביות (״scale=-2:1080״ - הקטנה של 4K, 0.8.33), או ריק. **אחרי** ולא לפני: הכתוביות
        /// והטשטוש מחושבים במידות המקור (<paramref name="vw"/>, <paramref name="vh"/>), ומוקטנים יחד עם התמונה.</param>
        public static string VideoFilterArgs(List<Cue> cues, SubStyle st, int vw, int vh, long shiftMs, string assName, string dir, string after)
        {
            string tail = string.IsNullOrEmpty(after) ? "" : "," + after;
            string blur = st != null ? st.BlurGraph(vw, vh, Shifted(cues, shiftMs), shiftMs, dir, Path.GetFileNameWithoutExtension(assName)) : "";
            if (blur.Length == 0) return "-vf \"subtitles=" + assName + tail + "\" ";
            string vfName = Path.GetFileNameWithoutExtension(assName) + "_vf.txt";
            File.WriteAllText(Path.Combine(dir, vfName), blur + "subtitles=" + assName + tail, new UTF8Encoding(false));
            return "-/vf " + vfName + " ";
        }

        public static string WriteTempSubs(List<Cue> cues, SubFormat fmt, SubStyle st, int vw, int vh, out string dir)
        {
            dir = Ff.TempDir();
            string ext = fmt == SubFormat.Ass ? ".ass" : (fmt == SubFormat.Vtt ? ".vtt" : ".srt");
            string name = "mux_" + DateTime.Now.Ticks.ToString() + ext;

            // **הקובץ הזה נצרך בעיני נגן, לא בעיני המשתמש** - ולכן הוא
            // מקבל את עוגני ה-RTL כמו נתיב הצריבה. ‏ToAss עושה את זה לבד;
            // ‏ToSrt ו-ToVtt לא, כי הם גם משמשים לשמירת הקובץ של המשתמש,
            // ושם אסור לגעת. בלי זה נקודה בסוף משפט עברי הופיעה בערוץ
            // המוטמע בצד ימין: הנגן קובע כיוון פסקה LTR, וסימן פיסוק הוא
            // תו ניטרלי שהולך אחרי הפסקה ולא אחרי האותיות שלידו.
            List<Cue> render = cues;
            if (fmt != SubFormat.Ass)
            {
                render = new List<Cue>(cues.Count);
                for (int i = 0; i < cues.Count; i++)
                {
                    Cue c = cues[i].Clone();
                    c.Text = Formats.RtlFix(c.Text);
                    render.Add(c);
                }
            }
            string s = fmt == SubFormat.Ass ? Formats.ToAssForPlayers(cues, st, vw, vh)
                     : fmt == SubFormat.Vtt ? Formats.ToVtt(render) : Formats.ToSrt(render);
            File.WriteAllBytes(Path.Combine(dir, name), new UTF8Encoding(true).GetBytes(s));
            return name;
        }

        public static string AudioArgs(MediaInfo mi, string outPath)
        {
            return AudioArgs(mi, outPath, false);
        }

        /// <summary>הקול לקובץ שהתמונה שלו מקודדת מחדש.
        ///
        /// ‏<paramref name="seeking"/>: הפעולה קופצת לאמצע (חיתוך מדויק, צריבה של קטע).
        /// **אז אסור להעתיק:** העתקה מתחילה בנקודת המפתח שלפני, והקול יצא ארוך מהתמונה
        /// ולא מסונכרן איתה. נמדד על TS אמיתי (build\real-sweep.ps1): חיתוך של 4.1
        /// שניות יצא 9.5, עם קול שמתחיל שניות לפני התמונה.</summary>
        public static string AudioArgs(MediaInfo mi, string outPath, bool seeking)
        {
            string ext = Path.GetExtension(outPath).ToLowerInvariant();
            MediaStream a = mi != null ? mi.FirstAudio() : null;
            if (a == null) return "-an";
            string codec = a.Codec.ToLowerInvariant();
            if (ext == ".webm")
                return !seeking && (codec == "opus" || codec == "vorbis") ? "-c:a copy" : "-c:a libopus -b:a 128k";
            if (seeking) return "-c:a aac -b:a 192k";
            if (ext == ".mp4" || ext == ".mov" || ext == ".m4v")
                return (codec == "aac" || codec == "mp3") ? "-c:a copy" : "-c:a aac -b:a 192k";
            return "-c:a copy";
        }

        /// <summary>הקול לסרט שנוצר מקובץ קול (0.8.48). מעתיקים רק AAC, ו-MP3 שה-MP4 מקבל: ‏MP3 של 8kHz (טלפון) נכתב ריק, וקול בלי סידור
        /// ערוצים (Speex, ‏TTA) צריך ‎-ac (נמצא בסבב על 20 סוגי קול).</summary>
        internal static string MovieAudio(MediaInfo mi, string outPath, bool seeking)
        {
            MediaStream a = mi != null ? mi.FirstAudio() : null;
            if (a == null) return "-an";
            string codec = a.Codec.ToLowerInvariant();
            bool copy = !seeking && (codec == "aac" || (codec == "mp3" && a.SampleRate >= 16000));
            return copy ? "-c:a copy" : "-c:a aac -b:a 192k" + (a.SampleRate > 0 && a.SampleRate < 16000 ? " -ar 48000" : "") + LayoutArgs(mi);
        }

        /// <summary>האם אפשר לשים H.264 ו-AAC במיכל הזה. ‏WEBM, ‏OGG ו-MPEG-PS לא
        /// מקבלים אותם: חיתוך מדויק של קובץ WEBM נכשל עד 0.8.1 ב״הפעולה לא הצליחה״.</summary>
        public static bool TakesH264(string ext)
        {
            ext = (ext ?? "").ToLowerInvariant();
            return !(ext == ".webm" || ext == ".ogv" || ext == ".ogg" || ext == ".mpg" || ext == ".mpeg" ||
                     ext == ".vob" || ext == ".wmv" || ext == ".asf" || ext == ".rm" || ext == ".rmvb" || ext == ".mxf");
        }

        /// <summary>סיומת שמנוע הווידאו יודע לכתוב, לקובץ שנשמר מקובץ בסיומת <paramref name="ext"/>.
        ///
        /// **נמצא בסבב על 48 סוגי קבצים (9.10.2026):** ‏‎.divx‎ הוא AVI, אבל ffmpeg לא מכיר את השם - וכל כלי, וכל
        /// חיתוך, נכשל ב״Invalid argument״. ‏DTS נכתב רק במקודד ניסיוני (״Nothing was written״), ‏AMR ו-Speex הם קידוד
        /// טלפוני של 8kHz, ו-RealMedia אי אפשר לכתוב בכלל. אותו מיכל בשם אחר - הסיומת הרגילה שלו; מה שאי אפשר לכתוב -
        /// ‏M4A לקול ו-MKV לסרט (מקבל כל קידוד, גם כשהתמונה מועתקת).</summary>
        public static string WritableExt(string ext, bool audioOnly)
        {
            switch ((ext ?? "").ToLowerInvariant())
            {
                case ".divx": case ".xvid": return ".avi";
                case ".mod": case ".tod": case ".m2p": case ".mpe": case ".vro": return ".mpg";
                case ".trp": case ".tp": return ".ts";
                case ".qt": return ".mov";
                case ".weba": return ".webm";
                case ".m4r": return ".m4a";
                case ".spx": return ".opus";
                case ".dts": case ".amr": case ".awb": case ".3ga": return ".m4a";
                case ".rm": case ".rmvb": case ".ra": case ".ram": case ".dv": case ".amv": case ".mj2":
                case ".m2v": case ".h264": case ".264": case ".hevc": case ".265":
                    return audioOnly ? ".m4a" : ".mkv";
            }
            return ext;
        }

        /// <summary><see cref="WritableExt"/> על נתיב שלם.</summary>
        public static string WritablePath(string path, bool audioOnly)
        {
            if (string.IsNullOrEmpty(path)) return path;
            try
            {
                string e = Path.GetExtension(path);
                string w = WritableExt(e, audioOnly);
                return string.Equals(e, w, StringComparison.OrdinalIgnoreCase) ? path : Path.ChangeExtension(path, w);
            }
            catch { return path; }
        }

        /// <summary>דגלי קלט להעתקה (בלי קידוד). ב-AVI של DivX/Xvid יש מסגרות בלי חותמת
        /// זמן, ו-MKV מסרב להן: ״ערוץ נפרד״ מ-AVI ל-MKV נכשל עד 0.8.1 (נמצא בסבב על
        /// קבצים אמיתיים). ‏genpts משלים את החותמות. **וכך גם MPEG-PS** (‏.mpg של מצלמה ישנה): ״ערוץ נפרד״ נכשל ב-״Timestamps
        /// are unset״ עד 0.8.10 (הסבב על 48 סוגים; ‏VOB של DVD עבר גם בלי).</summary>
        public static string CopyInputFlags(MediaInfo mi)
        {
            try
            {
                switch (Path.GetExtension(mi != null ? mi.Path : "").ToLowerInvariant())
                {
                    case ".avi": case ".divx": case ".xvid":
                    case ".mpg": case ".mpeg": case ".vob": case ".m2p": case ".mpe": case ".mod": case ".tod": case ".vro":
                        return "-fflags +genpts ";
                }
            }
            catch { }
            return "";
        }

        /// <summary>‏-ac במספר הערוצים של המקור. בלי זה AAC ו-FLAC מסרבים לקול שהמפענח לא מסמן את סידור הערוצים שלו
        /// (״Unsupported channel layout״), וההמרה, ההיפוך והחיתוך של Speex ו-TTA נכשלו (הסבב על 48 סוגים). **תמיד, ולא רק
        /// כש-<see cref="MediaStream.NoLayout"/>:** ‏ffmpeg -i אומר ״mono״ על Speex - הסידור חסר רק בפענוח. בקובץ רגיל זה
        /// אותו מספר ערוצים, כלומר לא משנה כלום.</summary>
        public static string LayoutArgs(MediaInfo mi)
        {
            MediaStream a = mi != null ? mi.FirstAudio() : null;
            if (a == null || a.Channels <= 0 || a.Channels > 8) return "";
            return " -ac " + a.Channels.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>קול AAC לכלים שמטרתם קובץ קטן (״דחיסה״, ״וואטסאפ״): עד <paramref name="maxK"/>, **אבל לא כבד מהקול
        /// שבמקור** (ולא פחות מ-48k). עד 0.8.10 תמיד 128k, וסרטון דחוס עם קול דל יצא מ״דחיסה״ גדול מהמקור (הסבב על 48 סוגים).
        /// קצב לא ידוע (MKV, ‏OGG) - <paramref name="maxK"/>.</summary>
        public static string SmallAudio(MediaInfo mi, int maxK)
        {
            int src = SourceAudioKbps(mi);
            int k = src > 0 ? Math.Max(48, Math.Min(maxK, src)) : maxK;
            return "-c:a aac -b:a " + k.ToString(CultureInfo.InvariantCulture) + "k";
        }

        /// <summary><see cref="AudioFor(string)"/> לקול של <paramref name="mi"/>: ‏-ac (<see cref="LayoutArgs"/>), ו**קצב לא גבוה
        /// מהמקור** בקידוד עם אובדן. עד 0.8.11 תמיד 256k (AAC) / ‏192k (Opus, ‏WMA) / ‏MP3 בסביבות 190k: ניקוי רעש, עוצמה ואיזון
        /// על סרטון עם קול של 128k הגדילו אותו ב-12% (docs/EXPERIMENTS.md) - הקול לא יכול להשתפר מעבר למקור. וקובץ MP3 של 320k
        /// יצא מכלי ״רק הקול״ ב-128k (ברירת המחדל של המקודד). קצב לא ידוע (MKV, ‏WEBM) - כמו קודם.</summary>
        public static string AudioFor(string outPath, MediaInfo mi)
        {
            return AudioCodec(outPath, mi) + LayoutArgs(mi);
        }

        /// <summary><see cref="AudioFor(string, MediaInfo)"/> בלי ‏-ac (למי שמוסיף אותו בעצמו).</summary>
        public static string AudioCodec(string outPath, MediaInfo mi)
        {
            string basic = AudioFor(outPath);
            int src = SourceAudioKbps(mi);
            if (src > 0)
            {
                if (basic == Q.MaxAudio) basic = "-c:a aac -b:a " + Kbps(src, 16, 96, 256);
                else if (basic.StartsWith("-c:a libopus")) basic = "-c:a libopus -b:a " + Kbps(src, 16, 64, 192);
                else if (basic.StartsWith("-c:a wmav2")) basic = "-c:a wmav2 -b:a " + Kbps(src, 16, 96, 192);
                else if (basic.StartsWith("-c:a libmp3lame")) basic = "-c:a libmp3lame -b:a " + Mp3Kbps(src);
            }
            return basic;
        }

        /// <summary>קצב הקול של המקור (k), או 0. **בקובץ קול - גם מהגודל, והנמוך מהשניים:** ‏Vorbis מדווח קצב ״נומינלי״ גבוה מהאמת
        /// (128 בקובץ של 96), ו-Opus לא מדווח בכלל - ובלי זה ״איזון עוצמה״ על Opus יצא פי 3 מהמקור ועל OGG פי 1.2 (נמדד 11.10).
        /// תמונת עטיפה רק מגדילה את החישוב מהגודל, ולכן המינימום. בסרטון - רק מה שמדווח.</summary>
        internal static int SourceAudioKbps(MediaInfo mi)
        {
            MediaStream a = mi != null ? mi.FirstAudio() : null;
            if (a == null) return 0;
            int src = a.BitRate > 0 ? (int)Math.Round(a.BitRate / 1000.0) : 0;
            if (mi.FirstVideo() == null && mi.SizeBytes > 0 && mi.DurationSec >= 1)
            {
                int bySize = (int)Math.Round(mi.SizeBytes * 8.0 / mi.DurationSec / 1000.0);
                src = src > 0 ? Math.Min(src, bySize) : bySize;
            }
            return src;
        }

        /// <summary>הקצב של המקור, מעוגל **לקרוב** בשלבים של <paramref name="step"/>, בין <paramref name="lo"/> ל-<paramref name="hi"/>.
        /// לא כלפי מעלה: 129 בשלבים של 32 נהיה 160, ו-M4A יצא גדול ב-24% (נמדד).</summary>
        private static string Kbps(int src, int step, int lo, int hi)
        {
            int k = (int)Math.Round(src / (double)step) * step;
            return Math.Max(lo, Math.Min(hi, k)).ToString(CultureInfo.InvariantCulture) + "k";
        }

        /// <summary>‏MP3 מקבל רק קצבים מהטבלה: הקרוב למקור (96-320).</summary>
        private static string Mp3Kbps(int src)
        {
            int[] ok = { 96, 112, 128, 160, 192, 224, 256, 320 };
            int best = ok[0];
            foreach (int k in ok) if (Math.Abs(k - src) < Math.Abs(best - src)) best = k;
            return best.ToString(CultureInfo.InvariantCulture) + "k";
        }

        /// <summary>קידוד הקול לקובץ שהתמונה בו מועתקת: Opus ל-WEBM (שלא מקבל AAC),
        /// AAC לכל השאר. עד 0.8.1 כלי הקול על קובץ WEBM כתבו AAC ל-WEBM ונכשלו.</summary>
        public static string AudioFor(string outPath)
        {
            string ext = "";
            try { ext = Path.GetExtension(outPath).ToLowerInvariant(); }
            catch { }
            switch (ext)
            {
                case ".webm": case ".ogv": case ".ogg": case ".opus": return "-c:a libopus -b:a 192k";
                // ‏‎.oga‎ הוא בדרך כלל FLAC בתוך Ogg - נשאר בלי אובדן
                case ".oga": return "-c:a flac";
                // קובץ קול: הקודק של המיכל. עד 0.8.1 ״היפוך״ על MP3 כתב AAC לתוך ‎.mp3 ונכשל, ועד 0.8.9 גם על AIFF,
                // ‏AU, ‏CAF, ‏AC3 ו-EAC3 (הסבב על 48 סוגים, 9.10)
                case ".mp3": return "-c:a libmp3lame -q:a 2";
                case ".wav": return "-c:a pcm_s16le";
                case ".wma": case ".wmv": case ".asf": return "-c:a wmav2 -b:a 192k";
                case ".flac": return "-c:a flac";
                case ".aif": case ".aiff": case ".aifc": case ".au": return "-c:a pcm_s16be";
                case ".caf": return "-c:a pcm_s16le";
                case ".wv": return "-c:a wavpack";
                case ".tta": return "-c:a tta";
                // ‏AC3 בוחר קצב לפי מספר הערוצים (גם 5.1); ‏MP2 - ‏160k מותר בכל קצב דגימה ובמונו
                case ".ac3": return "-c:a ac3";
                case ".eac3": return "-c:a eac3";
                case ".mp2": case ".m2a": case ".mpa": return "-c:a mp2 -b:a 160k";
                // ‏MPEG-PS (תקליטור DVD, מצלמה ישנה) לא מקבל AAC
                case ".mpg": case ".mpeg": case ".vob": return "-c:a ac3 -ar 48000";
                // ‏MXF מקבל רק PCM ב-48kHz
                case ".mxf": return "-c:a pcm_s16le -ar 48000";
                default: return Q.MaxAudio;
            }
        }

        /// <summary>האם התמונה עומדת (סרטון טלפון). ‏MediaInfo כבר מחזיק את המידות
        /// **אחרי** הסיבוב שבקובץ (Ff.ProbeFile), אז אין לסובב שוב.</summary>
        public static bool Portrait(MediaInfo mi)
        {
            return mi != null && mi.Width > 0 && mi.Height > mi.Width;
        }

        /// <summary>הצלע הקצרה של התמונה - זה מה ש״720p״ אומר גם בסרטון עומד.</summary>
        public static int ShortSide(MediaInfo mi)
        {
            if (mi == null || mi.Width <= 0 || mi.Height <= 0) return 0;
            return Math.Min(mi.Width, mi.Height);
        }

        /// <summary>פילטר שמקטין את הצלע הקצרה ל-<paramref name="side"/>, **ולעולם לא
        /// מגדיל**. ריק כשאין מה להקטין. עד 0.8.1 ״720p״ קבע את הגובה: סרטון עומד של
        /// 584×1280 ירד ל-328×720, וסרטון של 208×360 הוגדל ל-416×720 - קובץ כבד, בלי איכות.</summary>
        public static string ScaleShort(MediaInfo mi, int side)
        {
            int s = ShortSide(mi);
            if (side <= 0 || (s > 0 && s <= side)) return "";
            side -= side % 2;
            return Portrait(mi) ? "scale=" + side + ":-2" : "scale=-2:" + side;
        }

        /// <summary>נתיב לקובץ שמקודד מחדש ל-H.264: אותו שם, ו-MP4 כשהמיכל המקורי לא מתאים.</summary>
        public static string ReencodePath(string path)
        {
            try
            {
                // מיכל שאי אפשר לכתוב: ממילא מקודדים מחדש, אז MP4 (לא ה-MKV של העתקה)
                string e = Path.GetExtension(path);
                string w = WritableExt(e, false);
                if (w == ".mkv" && !string.Equals(e, ".mkv", StringComparison.OrdinalIgnoreCase)) w = ".mp4";
                if (!TakesH264(w)) w = ".mp4";
                return string.Equals(e, w, StringComparison.OrdinalIgnoreCase) ? path : Path.ChangeExtension(path, w);
            }
            catch { return path; }
        }
    }

    /// <summary>הטמעת כתוביות בווידאו: צריבה בתמונה או ערוץ נפרד.</summary>
    internal class ExportVideoDlg : Dlg
    {
        private readonly MainForm _main;
        private readonly Doc _doc;
        private readonly MediaInfo _mi;
        private readonly SubStyle _style;
        private Btn _modeBurn, _modeSoft;
        private bool _burn = true;
        private Field _out;
        private Combo _quality, _lang;
        private Toggle _rangeOnly, _keepExisting, _defaultTrack, _down;
        /// <summary>יש קטע מסומן על הציר - המתג ״רק הקטע המסומן״ קיים.</summary>
        private bool _hasRange;
        private Lbl _note, _qualityLabel;
        private long _inMs, _outMs;
        /// <summary>המקור גדול מ-1080p (‏4K, ‏1440p) - יש מה להקטין.</summary>
        private readonly bool _big;
        /// <summary>**קובץ קול** (0.8.48): אין תמונה לצרוב עליה. עד אז הכפתור הירוק היה פעיל על MP3 עם כתוביות, והצריבה נכשלה. עכשיו
        /// נוצר סרט: הקול, רקע (כהה, תמונת העטיפה או תמונה מהמחשב) והכתוביות עליו, ב-16:9 - כמו בתצוגה המקדימה.</summary>
        private readonly bool _audio;
        private Combo _bg;
        private Field _bgFile;
        /// <summary>מספר האפשרות ״תמונת העטיפה״ (‎-1 = אין עטיפה) ו״תמונה מהמחשב״.</summary>
        private int _bgCover = -1, _bgPick = -1;
        internal const int AudioW = 1920, AudioH = 1080;

        /// <summary>**להקטין ל-1080p** (0.8.33): צריבה של 4K ארוכה פי כמה מאורך הסרט (נמדד ב-0.8.1: פי 5.7). נמדד על 15 שניות 4K
        /// בהגדרות ״איכות מקסימלית״: 53 שניות ו-97 מגה מול 15 שניות ו-17 מגה. כבוי כברירת מחדל - לא משנים רזולוציה בלי שביקשו.</summary>
        internal bool Down1080 { get { return _burn && _big && _down.Checked; } }

        public ExportVideoDlg(MainForm main, Doc doc, MediaInfo mi, SubStyle style, long inMs, long outMs)
            : base(MediaTools.AudioOnly(mi) ? Lang.T("יצירת וידאו מקובץ הקול")
                   : doc != null && doc.Cues.Count == 0 ? Lang.T("יצירת וידאו עם טשטוש") : Lang.T("הטמעת הכתוביות בווידאו"), Ico.Flame, 560)
        {
            _main = main; _doc = doc; _mi = mi; _style = style;
            _inMs = inMs; _outMs = outMs;
            // **רק טשטוש, בלי כתוביות** (0.8.44) - החלון לא מדבר על כתוביות: בלי ״0 כתוביות״, ובלי הבחירה בין צריבה לערוץ נפרד (אין מה
            // לשים בערוץ; הטשטוש תמיד נצרב). בנימין: ״למה לכפתור קוראים 'יצירת סרט עם כתוביות'? הרי יש עוד פעולות כמו צנזור״ - ומשתמש
            // שלח צילום של החלון הזה עם ״הטמעת הכתוביות בסרט · 0 כתוביות״
            _audio = MediaTools.AudioOnly(mi);
            bool blurOnly = doc.Cues.Count == 0;
            Subtitle = blurOnly ? (mi != null ? mi.Summary() : "")
                : (doc.Cues.Count == 1 ? Lang.T("כתובית אחת") : Lang.F("{0} כתוביות", doc.Cues.Count)) + " · " + (mi != null ? mi.Summary() : "");

            if (!blurOnly && !_audio) Section(Lang.T("איך להטמיע?"));
            _modeBurn = new Btn();
            _modeBurn.Text = Lang.T("צריבה בתמונה");
            _modeBurn.Sub = Lang.T("הכתוביות הופכות לחלק מהפיקסלים · עובד בכל נגן ובכל טלפון");
            _modeBurn.Icon = Ico.Flame;
            _modeBurn.Kind = BtnKind.Subtle;
            _modeBurn.Radio = true;
            _modeBurn.Checkable = false;
            _modeBurn.Checked = true;
            _modeBurn.Click += delegate { SetMode(true); };
            if (!blurOnly && !_audio) Row(_modeBurn, 56, 8);

            _modeSoft = new Btn();
            _modeSoft.Text = Lang.T("ערוץ כתוביות נפרד");
            _modeSoft.Sub = Lang.T("אפשר לכבות/להחליף בנגן · בלי פגיעה באיכות, מהיר מאוד");
            _modeSoft.Icon = Ico.Layers;
            _modeSoft.Kind = BtnKind.Subtle;
            _modeSoft.Radio = true;
            _modeSoft.Click += delegate { SetMode(false); };
            if (!blurOnly && !_audio) Row(_modeSoft, 56, 16);

            if (_audio)
            {
                Section(Lang.T("מה יוצג מאחורי הכתוביות"));
                _bg = new Combo();
                _bg.Items.Add(Lang.T("רקע כהה"));
                foreach (MediaStream st in mi.Streams)
                    if (st.Type == "video") { _bgCover = _bg.Items.Count; _bg.Items.Add(Lang.T("תמונת העטיפה של הקובץ")); break; }
                _bgPick = _bg.Items.Count;
                _bg.Items.Add(Lang.T("תמונה מהמחשב"));
                _bg.SelectedIndex = _bgCover >= 0 ? _bgCover : 0;
                _bg.SelectedIndexChanged += delegate { ShowBgFile(); };
                Row(_bg, 32, 8);
                _bgFile = FilePicker(Lang.T("בחרו תמונה"), "", Lang.T("תמונות") + "|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif|" + Lang.T("כל הקבצים") + "|*.*", false);
            }

            Section(Lang.T("קובץ היעד"));
            string sug = SuggestPath(true);
            _out = FilePicker(Lang.T("נתיב קובץ היעד"), sug, Lang.T("וידאו MP4|*.mp4|Matroska MKV|*.mkv|כל הקבצים|*.*"), true);

            _qualityLabel = new Lbl();
            if (!_audio) _qualityLabel = Section(Lang.T("איכות"));
            _quality = new Combo();
            _quality.Items.AddRange(new object[]
            {
                Lang.T("איכות מקסימלית - מומלץ"),
                Lang.T("מאוזן (קובץ קטן יותר)"),
                Lang.T("הכי קטן (איכות סבירה)")
            });
            _quality.SelectedIndex = 0;
            if (!_audio) Row(_quality, 32, 12);

            _big = !_audio && mi != null && Burn.ScaleShort(mi, 1080).Length > 0;
            _down = new Toggle();
            _down.Text = Lang.T("להקטין ל-1080p - מהיר פי 3 בערך, וקובץ קטן בהרבה");
            _down.Visible = _big;
            if (_big) Row(_down, 26, 8);

            _lang = new Combo();
            _lang.Items.AddRange(new object[] { Lang.T("עברית"), Lang.T("אנגלית"), Lang.T("ערבית"), Lang.T("רוסית"), Lang.T("לא מוגדר") });
            _lang.SelectedIndex = 0;
            _lang.Visible = false;
            Row(_lang, 32, 8);

            _rangeOnly = new Toggle();
            _rangeOnly.Text = Lang.F("רק הקטע המסומן על הציר ({0} – {1})", Tc.Short(inMs), Tc.Short(outMs));
            _hasRange = inMs >= 0 && outMs > inMs;
            _rangeOnly.Visible = _hasRange;
            if (_hasRange) Row(_rangeOnly, 26, 8);

            _keepExisting = new Toggle();
            _keepExisting.Text = Lang.T("לשמור גם ערוצי כתוביות שכבר קיימים בקובץ");
            _keepExisting.Visible = false;
            Row(_keepExisting, 26, 8);

            _defaultTrack = new Toggle();
            _defaultTrack.Text = Lang.T("לסמן כערוץ ברירת המחדל");
            _defaultTrack.Checked = true;
            _defaultTrack.Visible = false;
            Row(_defaultTrack, 26, 10);

            _note = Hint("");
            Row(_note, 34, 4);
            UpdateNote();

            Buttons(blurOnly || _audio ? Lang.T("יצירת הווידאו") : Lang.T("התחלת ההטמעה"), Ico.Flame, Lang.T("ביטול"));
            SetMode(true);
            ShowBgFile();
        }

        /// <summary>שדה התמונה - רק כשבחרו ״תמונה מהמחשב״.</summary>
        private void ShowBgFile()
        {
            if (!_audio) return;
            ShowPicker(_bgFile, _bg.SelectedIndex == _bgPick);
            Restack();
        }

        private string SuggestPath(bool burn)
        {
            try
            {
                string dir = Path.GetDirectoryName(_mi.Path);
                string name = Path.GetFileNameWithoutExtension(_mi.Path);
                string ext = burn ? ".mp4" : Path.GetExtension(_mi.Path);
                if (!burn && ext.ToLowerInvariant() != ".mp4" && ext.ToLowerInvariant() != ".mkv") ext = ".mkv";
                return Path.Combine(dir, name + (burn && !_audio ? Lang.T(" - עם כתוביות צרובות") : Lang.T(" - עם כתוביות")) + ext);
            }
            catch { return ""; }
        }

        private void SetMode(bool burn)
        {
            _burn = burn;
            _modeBurn.Checked = burn;
            _modeSoft.Checked = !burn;
            _modeBurn.Tint = Theme.Accent;
            _modeSoft.Tint = Theme.Accent;
            if (!_audio) _quality.Visible = burn;
            _down.Visible = burn && _big;
            _lang.Visible = !burn;
            _qualityLabel.Text = burn ? Lang.T("איכות") : Lang.T("שפת הכתוביות");
            _qualityLabel.Invalidate();
            _keepExisting.Visible = !burn;
            _defaultTrack.Visible = !burn;
            _out.Text = SuggestPath(burn);
            UpdateNote();
            Restack();
            Invalidate();
        }

        private void UpdateNote()
        {
            _note.Color = Theme.TextFaint;
            if (_audio) { _note.Text = Lang.T("נוצר קובץ וידאו חדש: הקול של הקובץ, והכתוביות על הרקע שבחרתם. עובד בכל מקום, כולל וואטסאפ ויוטיוב."); _note.Invalidate(); return; }
            // **ערוץ נפרד לא מסתיר כלום** (23.10): הטשטוש ואזורי הצנזורה נעשים רק בצריבה. עד כאן הערוץ הנפרד יצא בשקט בלי הטשטוש -
            // ומי שבחר את הדרך המהירה בסרט עם פנים לטשטש קיבל אותן גלויות
            if (!_burn && _style != null && (_style.Zones.Count > 0 || _style.BlurOn))
            {
                _note.Text = Lang.T("שימו לב: הטשטוש ואזורי הצנזורה לא נכנסים לערוץ נפרד - רק לצריבה. כדי שיוסתרו בווידאו, בוחרים ״צריבה בתמונה״.");
                _note.Color = Theme.Warn;
            }
            else if (_burn)
            {
                _note.Text = _quality.SelectedIndex == 0
                    ? Lang.T("הווידאו נשמר מחדש באיכות מקסימלית - זה לוקח זמן, והתוצאה עובדת בכל מקום, כולל וואטסאפ ויוטיוב.")
                    : Lang.T("הווידאו נשמר מחדש - זה לוקח זמן (בערך כאורך הווידאו), אבל התוצאה עובדת בכל מקום.");
                // **מה עוד ייצרב** (4.12.2026): ב״ערוץ נפרד״ יש אזהרה שהטשטוש לא נכנס, ובצריבה החלון לא הזכיר אותו בכלל
                int zones = _style == null ? 0 : _style.Zones.Count + (_style.BlurOn ? 1 : 0);
                if (zones > 0 && _doc != null && _doc.Cues.Count > 0)
                    _note.Text = (zones == 1 ? Lang.T("גם אזור הטשטוש ייצרב בווידאו.") : Lang.F("גם {0} אזורי הטשטוש ייצרבו בווידאו.", zones)) + " " + _note.Text;
            }
            else
                _note.Text = Lang.T("מהיר מאוד (שניות): הקובץ נשאר באותה איכות והכתוביות נוספות כערוץ. שימו לב שלא כל נגן מציג ערוץ כתוביות.");
            _note.Invalidate();
        }

        protected override bool OnOk()
        {
            // **צנזורה בלי כתוביות** (0.8.34, 2כט): סרט שרק מטשטשים בו אזורים - צורבים גם כשהרשימה ריקה
            bool zonesOnly = _burn && _style != null && _style.Zones.Count > 0;
            if (_doc.Cues.Count == 0 && !zonesOnly) { Ui.Error(this, Lang.T("אין כתוביות"), Lang.T("אין מה להטמיע - הרשימה ריקה.")); return false; }
            if (_out.Text.Trim().Length == 0) { Ui.Error(this, Lang.T("חסר קובץ יעד"), Lang.T("בחרו לאן לשמור את הקובץ.")); return false; }
            if (_audio && _bg.SelectedIndex == _bgPick && (_bgFile.Text.Trim().Length == 0 || !File.Exists(_bgFile.Text.Trim())))
            { Ui.Error(this, Lang.T("חסרה תמונה"), Lang.T("בחרו תמונה לרקע, או רקע אחר.")); return false; }
            string outPath = FinalPath(_out.Text.Trim());
            try
            {
                if (string.Equals(Path.GetFullPath(outPath), Path.GetFullPath(_mi.Path), StringComparison.OrdinalIgnoreCase))
                { Ui.Error(this, Lang.T("אותו קובץ"), Lang.T("אי אפשר לכתוב על קובץ המקור. בחרו שם אחר.")); return false; }
            }
            catch { }
            // העוזר לחץ (0.8.15): שם פנוי, בלי לדרוס קובץ קיים
            if (AiUi.Driving) outPath = CutDlg.FreeName(outPath);
            else if (File.Exists(outPath) && !Ui.Confirm(this, Lang.T("הקובץ קיים"), Lang.T("כבר קיים קובץ בשם הזה. להחליף אותו?"), Lang.T("להחליף"), Lang.T("ביטול")))
                return false;

            // מנוע זר (הפריסה שלנו נכשלה) בלי libass/fribidi יוציא עברית
            // הפוכה או קובץ ריק - ועדיף להגיד את זה מראש מאשר לתת למשתמש
            // לחכות חצי שעה לקידוד ולגלות ג'יבריש.
            if (_burn && !Ff.CanBurnHebrew)
            {
                Ui.Error(this, Lang.T("המנוע במחשב לא תומך בצריבה"),
                    Lang.T("התוכנה משתמשת כרגע במנוע ffmpeg שמותקן במחשב, והוא נבנה בלי התמיכה\r\nבכתוביות ובעברית - הצריבה תצא הפוכה או ריקה.\r\n\r\nאפשר לבחור \"ערוץ כתוביות נפרד\" במקום, או לפתוח את התוכנה מחדש\r\nכדי שתפרוס את המנוע שלה (״על התוכנה״ מראה איזה מנוע פעיל)."));
                return false;
            }
            FfJob job = BuildJob(outPath);
            ProgressDlg.Run(_main, job.Title, job);
            return true;
        }

        /// <summary>השם שבאמת ייכתב. צריבה מקודדת ל-H.264, ולכן WEBM הופך ל-MP4. ערוץ
        /// נפרד מעתיק את התמונה כמו שהיא, ו-VP8 (או קודק אחר ש-MP4 לא מקבל) הולך ל-MKV -
        /// עד 0.8.1 ״ערוץ נפרד״ לתוך MP4 מקובץ VP8 נכשל בהודעה סתומה.</summary>
        internal string FinalPath(string outPath)
        {
            if (string.IsNullOrEmpty(outPath)) return outPath;
            // מקובץ קול: סרט, גם אם הוקלדה סיומת של קול
            if (_audio)
            {
                try { string e = Path.GetExtension(outPath).ToLowerInvariant(); return e == ".mkv" || e == ".mov" || e == ".m4v" ? outPath : Path.ChangeExtension(outPath, ".mp4"); }
                catch { return outPath; }
            }
            if (_burn) return Burn.ReencodePath(outPath);
            try
            {
                string ext = Path.GetExtension(outPath).ToLowerInvariant();
                MediaStream v = _mi != null ? _mi.FirstVideo() : null;
                string vc = v != null ? v.Codec.ToLowerInvariant() : "";
                bool mp4ok = vc == "" || vc == "h264" || vc == "hevc" || vc == "mpeg4" || vc == "av1" || vc == "vp9";
                if ((ext == ".mp4" || ext == ".m4v" || ext == ".mov") && !mp4ok) return Path.ChangeExtension(outPath, ".mkv");
            }
            catch { }
            return outPath;
        }

        /// <summary>העבודה עצמה, בלי להריץ אותה. **בשביל בדיקות על קבצים אמיתיים**
        /// (build\real-sweep.ps1): הן קוראות לזה, מריצות ובודקות את הקובץ שיצא -
        /// כלומר את הפקודה שהתוכנה באמת בונה, ולא העתק שלה בתוך הבדיקה.</summary>
        internal FfJob BuildJob(string outPath)
        {
            outPath = FinalPath(outPath);
            // לא `_rangeOnly.Visible`: לפני שהחלון מוצג ווינדוס עונה ״לא גלוי״ על כל פקד שבו (בדיקות, ו-AiUi)
            bool ranged = _hasRange && _rangeOnly.Checked;
            long a = ranged ? _inMs : 0;
            long b = ranged ? _outMs : 0;

            FfJob job = new FfJob();
            job.OutputPath = outPath;
            job.TotalMs = ranged ? (b - a) : _mi.DurationMs;

            List<Cue> cues = new List<Cue>(_doc.Cues);
            cues.Sort(delegate (Cue x, Cue y) { return x.Start.CompareTo(y.Start); });

            if (_audio)
            {
                string dir;
                string ass = Burn.WriteTempAss(cues, _style, AudioW, AudioH, a, out dir);
                string pic = _bg.SelectedIndex == _bgPick ? _bgFile.Text.Trim() : _bg.SelectedIndex == _bgCover ? _mi.Path : "";
                StringBuilder sb = new StringBuilder();
                string size = AudioW + "x" + AudioH;
                // הצבע של אזור התצוגה (VideoPreview)
                if (pic.Length == 0) sb.Append("-f lavfi -i color=c=0x12141A:s=").Append(size).Append(":r=25 ");
                else sb.Append("-i ").Append(Ff.Q(pic)).Append(" ");
                if (ranged) sb.Append("-ss ").Append(Tc.Ff(a)).Append(" ");
                sb.Append("-i ").Append(Ff.Q(_mi.Path)).Append(" ");
                // תמונה: מוקטנת לתוך המסגרת, פעם אחת, ואותו פריים חוזר (loop) - בלי לפענח אותה 25 פעם בשנייה
                string vf = pic.Length == 0 ? "" :
                    "[0:v:0]scale=" + AudioW + ":" + AudioH + ":force_original_aspect_ratio=decrease,pad=" + AudioW + ":" + AudioH +
                    ":(ow-iw)/2:(oh-ih)/2:color=0x12141A,setsar=1,format=yuv420p,trim=end_frame=1,loop=loop=-1:size=1:start=0,setpts=N/25/TB,fps=25,";
                sb.Append("-filter_complex \"").Append(pic.Length == 0 ? "[0:v]" : vf).Append("subtitles=").Append(ass).Append("[v]\" -map \"[v]\" -map 1:a:0 ");
                sb.Append("-c:v libx264 -preset veryfast -crf 20 -tune stillimage -pix_fmt yuv420p -r 25 ");
                // האורך. קול מועתק - ``shortest`` מדויק, ולא האורך המדווח (ב-AAC גולמי הוא ניחוש, ושנייה מהסוף נחתכה). קול מקודד - ``shortest`` לבד
                // עובר ב-1.3 שניות (המקודדים רצים במקביל; נמדד על FLAC), ולכן גם האורך המדווח
                string au = Burn.MovieAudio(_mi, outPath, ranged);
                long len = ranged ? b - a : au.StartsWith("-c:a copy") ? 0 : _mi.DurationMs;
                sb.Append(au).Append(len > 0 ? " -t " + Tc.Ff(len) : "").Append(" -shortest ");
                if (Path.GetExtension(outPath).ToLowerInvariant() == ".mp4") sb.Append("-movflags +faststart ");
                sb.Append(Ff.Q(outPath));
                job.Args = sb.ToString();
                job.WorkDir = dir;
                job.Title = Lang.T("יוצר וידאו מקובץ הקול");
            }
            else if (_burn)
            {
                string dir;
                _style.ZoneTailMs = SubStyle.TailFor(_mi.Fps);
                string ass = Burn.WriteTempAss(cues, _style, _mi.Width, _mi.Height, a, out dir);
                string video;
                switch (_quality.SelectedIndex)
                {
                    case 1: video = Q.GoodVideo; break;
                    case 2: video = Q.SmallVideo; break;
                    default: video = Q.MaxVideo; break;
                }
                StringBuilder sb = new StringBuilder();
                // קפיצה לפני הקלט ואורך אחריו - לא -to לפני הקלט (ראו ToolCtx.RangeIn)
                if (ranged) sb.Append("-ss ").Append(Tc.Ff(a)).Append(" ");
                sb.Append("-i ").Append(Ff.Q(_mi.Path)).Append(" ");
                if (ranged) sb.Append("-t ").Append(Tc.Ff(b - a)).Append(" ");
                sb.Append(Burn.VideoFilterArgs(cues, _style, _mi.Width, _mi.Height, a, ass, dir, Down1080 ? Burn.ScaleShort(_mi, 1080) : ""));
                sb.Append(video).Append(" ");
                string cap = Burn.RateCap(_mi, _quality.SelectedIndex);
                if (cap.Length > 0) sb.Append(cap).Append(" ");
                sb.Append(Burn.AudioArgs(_mi, outPath, ranged)).Append(" ");
                if (Path.GetExtension(outPath).ToLowerInvariant() == ".mp4") sb.Append("-movflags +faststart ");
                sb.Append(Ff.Q(outPath));
                job.Args = sb.ToString();
                job.WorkDir = dir;
                job.Title = cues.Count == 0 ? Lang.T("צורב את הטשטוש בווידאו") : Lang.T("צורב כתוביות בווידאו");
            }
            else
            {
                string ext = Path.GetExtension(outPath).ToLowerInvariant();
                SubFormat sf = ext == ".mkv" ? SubFormat.Ass : SubFormat.Srt;
                string codec = ext == ".mkv" ? "ass" : (ext == ".webm" ? "webvtt" : "mov_text");
                string dir;
                // הזזה לפי תחילת הקטע - **גם ב-MKV**, שבו ההעתקה מתחילה בפריים המפתח שלפני הקטע: ffmpeg מזיז את כל הערוצים יחד, גם את
                // הכתוביות (נמדד: מפתח כל 5 שניות, קטע 7-12 - הקובץ מ-5, והכתובית של תחילת הקטע בשנייה 2 שלו). הזזה לפי פריים המפתח נוסתה
                // ואיחרה את הכתוביות בשתי שניות
                string subFile = Burn.WriteTempSubs(Burn.ForTrack(cues, a, ranged ? b - a : _mi.DurationMs), sf, _style, _mi.Width, _mi.Height, out dir);
                string lang = "heb";
                switch (_lang.SelectedIndex)
                {
                    case 1: lang = "eng"; break;
                    case 2: lang = "ara"; break;
                    case 3: lang = "rus"; break;
                    case 4: lang = "und"; break;
                }
                StringBuilder sb = new StringBuilder();
                sb.Append(Burn.CopyInputFlags(_mi));
                if (ranged) sb.Append("-ss ").Append(Tc.Ff(a)).Append(" -to ").Append(Tc.Ff(b)).Append(" ");
                sb.Append("-i ").Append(Ff.Q(_mi.Path)).Append(" -i ").Append(Ff.Q(subFile)).Append(" ");
                // ‏**הערוץ שלנו אחרון**, ולכן המספר שלו בין ערוצי הכתוביות בפלט הוא כמה ערוצים ישנים
                // נשארו. עד 0.8.5 השפה, השם ו״ברירת מחדל״ נכתבו תמיד על ערוץ 0 - כלומר על הישן, והחדש
                // יצא בלי שם ובלי סימון. וכל ערוץ ישן קודד מחדש לפורמט שלנו: ערוץ תמונה (PGS/DVD)
                // הפיל את כל הפעולה.
                int ours = 0;
                StringBuilder olds = new StringBuilder();
                if (_keepExisting.Checked)
                {
                    sb.Append("-map 0 ");
                    List<MediaStream> subs = _mi.Subtitles();
                    for (int k = 0; k < subs.Count; k++)
                    {
                        if (subs[k].IsImageSubtitle && ext != ".mkv") { sb.Append("-map -0:s:").Append(k).Append(" "); continue; }
                        // טקסט עובר לפורמט של המיכל (mov_text לא נכנס ל-MKV, ‏subrip לא ל-MP4); תמונה - כמו שהיא
                        if (!subs[k].IsImageSubtitle) olds.Append("-c:s:").Append(ours).Append(" ").Append(codec).Append(" ");
                        ours++;
                    }
                    sb.Append("-map 1 ");
                }
                else sb.Append("-map 0:v -map 0:a? -map 1 ");
                string me = ours.ToString(CultureInfo.InvariantCulture);
                sb.Append("-c copy ").Append(olds).Append("-c:s:").Append(me).Append(" ").Append(codec).Append(" ");
                sb.Append("-metadata:s:s:").Append(me).Append(" language=").Append(lang).Append(" ");
                sb.Append("-metadata:s:s:").Append(me).Append(" title=\"").Append(_lang.Text).Append("\" ");
                // **קודם מנקים את הדגל מכל ערוצי הכתוביות, ורק אז
                // מסמנים את שלנו.** ‏ffmpeg מעתיק דיספוזיציות מהקלט,
                // ולכן קובץ שכבר היה בו ערוץ ברירת-מחדל יצא עם שניים -
                // והנגן בוחר את הראשון, כלומר את הישן. זו הסיבה שהמתג
                // הזה נראה כאילו הוא לא עושה כלום.
                if (_defaultTrack.Checked)
                    sb.Append("-disposition:s 0 -disposition:s:").Append(me).Append(" default ");
                sb.Append(Ff.Q(outPath));
                job.Args = sb.ToString();
                job.WorkDir = dir;
                job.Title = Lang.T("מוסיף ערוץ כתוביות");
            }
            return job;
        }
    }
}
