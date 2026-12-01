using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SubtitleStudio
{
    /// <summary>מקובץ וידאו לגיף: ffmpeg מקטין ומוציא פריימים (PPM בצינור - הגודל בכותרת של כל פריים, אז לא צריך לנחש
    /// סיבוב או יחס), והמקודד שלנו כותב.</summary>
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
            string cut = durMs > 0 ? "trim=duration=" + Tc.Ff(durMs) + ",setpts=PTS-STARTPTS," : "";
            return "-hide_banner -nostdin -v error " + (fromMs > 0 ? "-ss " + Tc.Ff(fromMs) + " " : "") + "-i " + Ff.Q(input) +
                   " -an -sn -dn -vf \"" + cut + "fps=" + fps + ",scale='min(" + box + ",iw)':'min(" + box + ",ih)':force_original_aspect_ratio=decrease:flags=lanczos,format=rgb24\"" +
                   " -f image2pipe -vcodec ppm pipe:1";
        }

        /// <summary>עובד עד הסוף (או עד ביטול). ‏<paramref name="progress"/> - חלק מ-1, לפי הפריימים שצפויים.</summary>
        public static Result Make(string input, long fromMs, long durMs, int box, int fps, string outPath,
                                  Func<bool> cancel, Action<double> progress, GifOptions options)
        {
            Result res = new Result();
            double expected = Math.Max(1, durMs / 1000.0 * fps);
            StringBuilder err = new StringBuilder();
            ProcessStartInfo psi = new ProcessStartInfo(Ff.Exe, Args(input, fromMs, durMs, box, fps));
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
                        byte[] frame = null;
                        int w, h;
                        while (ReadPpmHeader(s, out w, out h))
                        {
                            if (cancel != null && cancel()) { res.Cancelled = true; break; }
                            if (enc == null)
                            {
                                res.Width = w; res.Height = h;
                                enc = new GifEncoder(fs, w, h, fps, options);
                                frame = new byte[w * h * 3];
                            }
                            else if (w != res.Width || h != res.Height) { res.Error = "frame size changed"; break; }
                            if (!ReadFull(s, frame)) break;
                            enc.Add(frame);
                            res.Frames++;
                            if (progress != null) progress(Math.Min(0.99, res.Frames / expected));
                        }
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
