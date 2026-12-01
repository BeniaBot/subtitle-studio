using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace SubtitleStudio
{
    /// <summary>מקובץ וידאו לגיף: ffmpeg מקטין ומוציא פריימים (PPM בצינור - הגודל בכותרת של כל פריים, אז לא צריך לנחש
    /// סיבוב או יחס), והמקודד שלנו כותב.</summary>
    /// <summary>
    /// מה עושים לקטע לפני שהוא נהיה גיף (1.12.2026, בנימין: ״כתוביות בתוך גיף - אופציונלי אך לא כברירת מחדל. מהירות, היפוך ובומרנג וחיתוך
    /// מסגרת - יש סיבה לא להכניס? בלי לסבך על ה-UX״). ברירת המחדל - כלום: הקטע כמו שהוא, בלי כתוביות.
    /// </summary>
    internal sealed class GifEdit
    {
        /// <summary>פי כמה מהר (0.5, 1, 1.5, 2).</summary>
        public double Speed = 1;
        /// <summary>0 - רגיל, 1 - מהסוף להתחלה, 2 - בומרנג (קדימה ואחורה).</summary>
        public int Direction;
        /// <summary>החלק של התמונה, יחסי (0-1) בתמונה כמו שהיא מוצגת (אחרי הסיבוב שבקובץ). ריק - כולה.</summary>
        public RectangleF Crop = RectangleF.Empty;
        /// <summary>קובץ ASS בשם קצר בתיקייה <see cref="SubsDir"/> (כמו בצריבה - נתיב מלא שובר את המסנן), או null.</summary>
        public string SubsFile, SubsDir;

        public GifEdit Clone() { return (GifEdit)MemberwiseClone(); }

        /// <summary>כמה ייצא, בשניות, מקטע של <paramref name="sec"/>.</summary>
        public double OutSec(double sec)
        {
            double s = sec / (Speed > 0 ? Speed : 1);
            return Direction == 2 ? s * 2 : s;
        }

        /// <summary>מסנן החיתוך של ffmpeg - בזוגיים (‏yuv420p ו-rgb24 אחרי הקטנה), או ריק.</summary>
        public string CropFilter()
        {
            if (Crop.IsEmpty || (Crop.Width >= 0.999f && Crop.Height >= 0.999f)) return "";
            Func<float, string> f = delegate (float v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); };
            return "crop=trunc(iw*" + f(Crop.Width) + "/2)*2:trunc(ih*" + f(Crop.Height) + "/2)*2:trunc(iw*" + f(Crop.X) + "):trunc(ih*" + f(Crop.Y) + ")";
        }
    }

    internal static class GifMaker
    {
        public sealed class Result
        {
            public bool Ok, Cancelled;
            public string Error = "";
            public int Width, Height, Frames;
            public long Bytes;
        }

        /// <summary>השרשרת של ffmpeg: קטע (בתוך השרשרת - ‎-t אחרי הקלט נתן גיף ריק מ-TS, נמדד), קצב, והקטנה לתוך ריבוע
        /// בלי להגדיל.</summary>
        public static string Args(string input, long fromMs, long durMs, int box, int fps)
        {
            return ArgsCore(input, fromMs, durMs, box, fps, null);
        }

        /// <summary>עם <see cref="GifEdit"/>: חיתוך המסגרת, ואחריו הכתוביות (במידות של מה שנחתך - <see cref="GifDlg"/> כותב את ה-ASS
        /// בגודל הזה, כדי שהכתובית תהיה בתוך הגיף ולא תיחתך ולא תימתח), ואז המהירות - אחרי הכתוביות, שבזמני הקטע המקורי. ההיפוך -
        /// לא כאן אלא בסדר הפריימים (<see cref="Make"/>): ‏reverse של ffmpeg מחזיק את כל הקטע בזיכרון.</summary>
        public static string ArgsFor(string input, long fromMs, long durMs, int box, int fps, GifEdit e)
        {
            return ArgsCore(input, fromMs, durMs, box, fps, e);
        }

        private static string ArgsCore(string input, long fromMs, long durMs, int box, int fps, GifEdit e)
        {
            string cut = durMs > 0 ? "trim=duration=" + Tc.Ff(durMs) + ",setpts=PTS-STARTPTS," : "";
            string mid = "";
            if (e != null)
            {
                string crop = e.CropFilter();
                if (crop.Length > 0) mid += crop + ",";
                if (!string.IsNullOrEmpty(e.SubsFile)) mid += "subtitles=" + e.SubsFile + ",";
                if (Math.Abs(e.Speed - 1) > 0.001) mid += "setpts=PTS/" + e.Speed.ToString("0.###", CultureInfo.InvariantCulture) + ",";
            }
            return "-hide_banner -nostdin -v error " + (fromMs > 0 ? "-ss " + Tc.Ff(fromMs) + " " : "") + "-i " + Ff.Q(input) +
                   " -an -sn -dn -vf \"" + cut + mid + "fps=" + fps + ",scale='min(" + box + ",iw)':'min(" + box + ",ih)':force_original_aspect_ratio=decrease:flags=lanczos,format=rgb24\"" +
                   " -f image2pipe -vcodec ppm pipe:1";
        }

        /// <summary>עובד עד הסוף (או עד ביטול). ‏<paramref name="progress"/> - חלק מ-1, לפי הפריימים שצפויים.</summary>
        public static Result Make(string input, long fromMs, long durMs, int box, int fps, string outPath,
                                  Func<bool> cancel, Action<double> progress, GifOptions options)
        {
            return MakeWith(input, fromMs, durMs, box, fps, outPath, cancel, progress, options, null);
        }

        /// <summary><see cref="Make"/> עם <see cref="GifEdit"/> (null - כמו בלי). **הפוך ובומרנג:** הפריימים נשמרים בקובץ זמני
        /// (<see cref="FrameStore"/>) ונקראים בסדר שצריך - הזיכרון לא גדל עם האורך, כמו בשאר הגיף.</summary>
        public static Result MakeWith(string input, long fromMs, long durMs, int box, int fps, string outPath,
                                      Func<bool> cancel, Action<double> progress, GifOptions options, GifEdit edit)
        {
            Result res = new Result();
            double speed = edit != null && edit.Speed > 0 ? edit.Speed : 1;
            int dir = edit != null ? edit.Direction : 0;
            double frames = Math.Max(1, durMs / 1000.0 / speed * fps);
            // בהפוך ובבומרנג - קריאה ואז כתיבה: שני שלבים בפס אחד
            double expected = dir == 0 ? frames : dir == 1 ? frames * 2 : frames * 3;
            StringBuilder err = new StringBuilder();
            ProcessStartInfo psi = new ProcessStartInfo(Ff.Exe, ArgsCore(input, fromMs, durMs, box, fps, edit));
            if (edit != null && !string.IsNullOrEmpty(edit.SubsFile) && !string.IsNullOrEmpty(edit.SubsDir)) psi.WorkingDirectory = edit.SubsDir;
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            psi.StandardErrorEncoding = Encoding.UTF8;
            bool done = false;
            try
            {
                using (Process p = new Process())
                using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
                {
                    p.StartInfo = psi;
                    p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs e) { if (e.Data != null && err.Length < 4000) lock (err) err.AppendLine(e.Data); };
                    p.Start();
                    ChildJob.Add(p);
                    p.BeginErrorReadLine();
                    try
                    {
                        Stream s = p.StandardOutput.BaseStream;
                        GifEncoder enc = null;
                        FrameStore store = null;
                        byte[] frame = null;
                        int w, h, read = 0;
                        try
                        {
                            while (ReadPpmHeader(s, out w, out h))
                            {
                                if (cancel != null && cancel()) { res.Cancelled = true; break; }
                                if (frame == null)
                                {
                                    res.Width = w; res.Height = h;
                                    frame = new byte[w * h * 3];
                                    if (dir == 0) enc = new GifEncoder(fs, w, h, fps, options);
                                    else store = new FrameStore(Path.Combine(Ff.TempDir(), "gif-frames-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".raw"), frame.Length);
                                }
                                else if (w != res.Width || h != res.Height) { res.Error = "frame size changed"; break; }
                                if (!ReadFull(s, frame)) break;
                                read++;
                                if (enc != null) { enc.Add(frame); res.Frames++; }
                                else store.Add(frame);
                                if (progress != null) progress(Math.Min(0.99, read / expected));
                            }
                            if (store != null && !res.Cancelled && res.Error.Length == 0 && store.Count > 0)
                            {
                                // עכשיו בסדר שצריך: הפוך - מהסוף; בומרנג - קדימה ואז אחורה, בלי לחזור על הקצוות (הם היו עומדים פעמיים)
                                enc = new GifEncoder(fs, res.Width, res.Height, fps, options);
                                int n = store.Count, done2 = 0;
                                System.Collections.Generic.List<int> order = new System.Collections.Generic.List<int>(n * 2);
                                if (dir == 1) for (int i = n - 1; i >= 0; i--) order.Add(i);
                                else
                                {
                                    for (int i = 0; i < n; i++) order.Add(i);
                                    for (int i = n - 2; i >= 1; i--) order.Add(i);
                                }
                                double total = read + order.Count;
                                foreach (int i in order)
                                {
                                    if (cancel != null && cancel()) { res.Cancelled = true; break; }
                                    store.Read(i, frame);
                                    enc.Add(frame);
                                    res.Frames++;
                                    done2++;
                                    if (progress != null) progress(Math.Min(0.99, (read + done2) / total));
                                }
                            }
                        }
                        finally { if (store != null) store.Dispose(); }
                        if (!res.Cancelled && res.Error.Length == 0 && enc != null)
                        {
                            enc.Finish();
                            done = true;
                        }
                    }
                    finally
                    {
                        try { if (!p.HasExited) p.Kill(); } catch { }
                        try { p.WaitForExit(3000); } catch { }
                    }
                    if (done) res.Bytes = fs.Length;
                }
            }
            catch (Exception ex) { res.Error = ex.Message; done = false; }
            if (!done)
            {
                try { File.Delete(outPath); } catch { }
                if (!res.Cancelled && res.Error.Length == 0)
                    lock (err) res.Error = res.Frames == 0 ? (err.Length > 0 ? err.ToString().Trim() : "no frames") : err.ToString().Trim();
                return res;
            }
            res.Ok = true;
            if (progress != null) progress(1);
            return res;
        }

        static int ReadByte(Stream s) { return s.ReadByte(); }

        /// <summary>פריימים בקובץ זמני, כדי לקרוא אותם בכל סדר (הפוך, בומרנג) בלי להחזיק את כולם בזיכרון. ״זמני״ לווינדוס
        /// (FILE_ATTRIBUTE_TEMPORARY): נשאר במטמון כשיש זיכרון, ונכתב לדיסק רק כשאין; נמחק כשנסגר.</summary>
        internal sealed class FrameStore : IDisposable
        {
            private readonly FileStream _fs;
            private readonly int _size;
            public int Count;

            public FrameStore(string path, int frameBytes)
            {
                _size = frameBytes;
                _fs = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);
                try { File.SetAttributes(path, FileAttributes.Temporary); }
                catch { }
            }

            public void Add(byte[] frame)
            {
                _fs.Seek((long)Count * _size, SeekOrigin.Begin);
                _fs.Write(frame, 0, _size);
                Count++;
            }

            public void Read(int i, byte[] into)
            {
                _fs.Seek((long)i * _size, SeekOrigin.Begin);
                int got = 0;
                while (got < _size)
                {
                    int r = _fs.Read(into, got, _size - got);
                    if (r <= 0) throw new EndOfStreamException();
                    got += r;
                }
            }

            public void Dispose() { _fs.Dispose(); }
        }

        /// <summary>‏P6 &lt;רוחב&gt; &lt;גובה&gt; 255 ותו רווח אחד. false בסוף הזרם.</summary>
        internal static bool ReadPpmHeader(Stream s, out int w, out int h)
        {
            w = h = 0;
            int a = ReadByte(s);
            if (a < 0) return false;
            int b = ReadByte(s);
            if (a != 'P' || b != '6') throw new InvalidDataException("not a PPM frame");
            int[] v = new int[3];
            for (int k = 0; k < 3; k++)
            {
                int c = ReadByte(s);
                while (c == ' ' || c == '\n' || c == '\r' || c == '\t' || c == '#')
                {
                    if (c == '#') while (c >= 0 && c != '\n') c = ReadByte(s);
                    c = ReadByte(s);
                }
                int n = 0;
                while (c >= '0' && c <= '9') { n = n * 10 + (c - '0'); c = ReadByte(s); }
                if (c < 0) return false;
                v[k] = n;
                // אחרי המספר האחרון - בדיוק תו רווח אחד, ואז הנתונים
            }
            w = v[0]; h = v[1];
            if (w <= 0 || h <= 0 || w > 8192 || h > 8192 || v[2] != 255) throw new InvalidDataException("bad PPM header");
            return true;
        }

        internal static bool ReadFull(Stream s, byte[] buf)
        {
            int got = 0;
            while (got < buf.Length)
            {
                int r = s.Read(buf, got, buf.Length - got);
                if (r <= 0) return false;
                got += r;
            }
            return true;
        }
    }
}
