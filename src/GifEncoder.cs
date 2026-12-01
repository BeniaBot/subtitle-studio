using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SubtitleStudio
{
    /// <summary>
    /// מקודד GIF משלנו (1.12.2026). ffmpeg רק מקטין ומחלץ פריימים; הצבעים, הפיזור והדחיסה - כאן.
    /// **השילוב** (docs/EXPERIMENTS.md סעיף 6): מ-GifX (https://github.com/Xnet2/gifx, ‏MIT, ‏Copyright (c) 2026 xnet2) - לוח צבעים
    /// **לכל פריים**, רק מהפיקסלים שהשתנו (Wu + שיפור k-means; הצבעים המדויקים כשיש עד 255), ופיקסל שכמעט לא השתנה נשאר שקוף.
    /// משלנו - תמונה חלקה: פיזור Floyd-Steinberg חלש (40% ולא 85%), סף נמוך יותר בכהה (שם העין רואה הפרש קטן - בלי זה נשארו
    /// ״כתמים״ בים כהה ובעשן), ועדכון בבלוקים של 4×4 (בלי נקודות ישנות בודדות). עד 0.8.48 - ‏palettegen של ffmpeg עם לוח אחד
    /// לכל הגיף: צבע שמופיע רק בחלק מהזמן אבד (אור כתום יצא לבן, עור אפרפר), ו-645MB זיכרון לחצי דקה ב-640.
    /// הפריימים מקודדים במקביל, במנות; הזיכרון קבוע ולא תלוי באורך.
    /// </summary>
    internal sealed class GifOptions
    {
        public int Colors = 256;
        public double Strength = 0.3;  // עוצמת הפיזור (0 = בלי)
        public int Threshold = 3;      // פיקסל ששונה עד כאן ממה שמצויר - נשאר שקוף
        public bool Dark = true;       // סף נמוך יותר באזורים כהים
        public int Block = 0;          // בבלוק שמשהו בו השתנה - מעדכנים כל מה שזז מעל BlockLow (0 = לפי פיקסל)
        public int BlockLow = 1;
        /// <summary>פיקסל שהצבע שכבר על המסך קרוב למקור לפחות כמו הצבע החדש - לא מצויר מחדש. בלי זה, בקיר אפור חלק
        /// הלוח החדש של הפריים צייר כתם ירקרק מנוקד מעל אפור נכון (נמצא בעין, הגדלה פי 6).</summary>
        public bool Keep = true;
    }

    internal sealed class GifEncoder
    {
        sealed class Frame
        {
            public int X, Y, W, H, Delay, Bits, TIndex = -1;
            public bool First, Skip;
            public byte[] Table, Lzw, Rgb, Mask, Idx, Pal;
        }

        readonly Stream _out;
        readonly int _w, _h, _fps, _workers;
        readonly GifOptions _o;
        readonly byte[] _last;
        byte[] _shown;      // מה שבאמת מצויר עכשיו (הצבעים מהלוחות), בשביל Keep
        readonly List<Frame> _batch = new List<Frame>();
        Frame _pending;     // מקודד ולא נכתב: פריים זהה שיבוא אחריו מאריך אותו
        int _index;
        bool _header;

        public int Written { get; private set; }

        public GifEncoder(Stream output, int width, int height, int fps, GifOptions options)
        {
            _out = output; _w = width; _h = height; _fps = Math.Max(1, fps); _o = options ?? new GifOptions();
            _last = new byte[width * height * 3];
            _workers = Math.Max(1, Math.Min(8, Environment.ProcessorCount - 1));
        }

        internal static int Rnd(double v) { return (int)Math.Floor(v + 0.5); }

        int DelayOf(int i) { return Math.Max(2, Rnd((i + 1) * 100.0 / _fps) - Rnd(i * 100.0 / _fps)); }

        /// <summary>פריים אחד, rgb24 בגודל W×H. אפשר להשתמש שוב במערך אחרי הקריאה.</summary>
        public void Add(byte[] rgb)
        {
            int i = _index++;
            Frame fr = _index == 1 ? Full(rgb, i) : Changed(rgb, i);
            if (fr == null) return;
            _batch.Add(fr);
            if (_batch.Count >= _workers * 2) Flush(false);
        }

        public void Finish()
        {
            Flush(true);
            if (!_header) WriteHeader();
            _out.WriteByte(0x3B);
            _out.Flush();
        }

        Frame Full(byte[] rgb, int i)
        {
            int n = _w * _h * 3;
            Buffer.BlockCopy(rgb, 0, _last, 0, n);
            byte[] copy = new byte[n];
            Buffer.BlockCopy(rgb, 0, copy, 0, n);
            return new Frame { X = 0, Y = 0, W = _w, H = _h, Delay = DelayOf(i), Rgb = copy, First = true };
        }

        Frame Changed(byte[] rgb, int i)
        {
            int W = _w, H = _h, P = W * H, T = _o.Threshold;
            byte[] changed = new byte[P], dd = new byte[P];
            for (int p = 0; p < P; p++)
            {
                int o = p * 3;
                int d = Math.Max(Math.Abs(rgb[o] - _last[o]), Math.Max(Math.Abs(rgb[o + 1] - _last[o + 1]), Math.Abs(rgb[o + 2] - _last[o + 2])));
                dd[p] = (byte)Math.Min(255, d);
                int t = T;
                if (_o.Dark)
                {
                    int L = Math.Max((2 * rgb[o] + 5 * rgb[o + 1] + rgb[o + 2]) >> 3, (2 * _last[o] + 5 * _last[o + 1] + _last[o + 2]) >> 3);
                    t = Math.Max(1, Math.Min(T, T * (L + 16) / 112));
                }
                if (d > t) changed[p] = 1;
            }
            if (_o.Block > 1)
            {
                int B = _o.Block;
                for (int by = 0; by < H; by += B)
                    for (int bx = 0; bx < W; bx += B)
                    {
                        int ey = Math.Min(H, by + B), ex = Math.Min(W, bx + B);
                        bool any = false;
                        for (int y = by; y < ey && !any; y++)
                            for (int x = bx; x < ex; x++) if (changed[y * W + x] != 0) { any = true; break; }
                        if (!any) continue;
                        for (int y = by; y < ey; y++)
                            for (int x = bx; x < ex; x++) { int p = y * W + x; if (dd[p] > _o.BlockLow) changed[p] = 1; }
                    }
            }
            int x0 = W, y0 = H, x1 = -1, y1 = -1;
            for (int y = 0, p = 0; y < H; y++)
                for (int x = 0; x < W; x++, p++)
                    if (changed[p] != 0)
                    {
                        if (x < x0) x0 = x; if (x > x1) x1 = x;
                        if (y < y0) y0 = y; if (y > y1) y1 = y;
                    }
            if (x1 < 0)
            {
                // זהה למה שמצויר: מאריכים את הקודם
                Frame prev = _batch.Count > 0 ? _batch[_batch.Count - 1] : _pending;
                if (prev != null) prev.Delay += DelayOf(i);
                return null;
            }
            int w = x1 - x0 + 1, h = y1 - y0 + 1;
            byte[] sub = new byte[w * h * 3], m = new byte[w * h];
            bool all = true;
            for (int y = 0; y < h; y++)
            {
                int rowP = (y + y0) * W + x0;
                Buffer.BlockCopy(rgb, rowP * 3, sub, y * w * 3, w * 3);
                for (int x = 0; x < w; x++)
                {
                    int p = rowP + x;
                    if (changed[p] != 0)
                    {
                        m[y * w + x] = 1;
                        int o = p * 3;
                        _last[o] = rgb[o]; _last[o + 1] = rgb[o + 1]; _last[o + 2] = rgb[o + 2];
                    }
                    else all = false;
                }
            }
            return new Frame { X = x0, Y = y0, W = w, H = h, Delay = DelayOf(i), Rgb = sub, Mask = all ? null : m };
        }

        void Flush(bool final)
        {
            if (_batch.Count > 0)
            {
                Frame[] jobs = _batch.ToArray();
                _batch.Clear();
                // 1. צבעים ומיפוי - כל פריים לבד, במקביל
                Each(jobs, Quantize);
                // 2. מה שכבר על המסך - לפי הסדר (כל פריים משנה את המסך של הבא)
                foreach (Frame f in jobs) KeepShown(f);
                // 3. דחיסה - שוב במקביל
                Each(jobs, delegate (Frame f) { if (!f.Skip) f.Lzw = GifQuant.Lzw(f.Idx, Math.Max(2, f.Bits)); f.Idx = null; });
                // הכול חוץ מהאחרון - פריים זהה שיבוא אחריו עוד יאריך אותו
                foreach (Frame f in jobs)
                {
                    // כל הפיקסלים נשארו כמו שהם - בלי פריים, רק זמן
                    if (f.Skip) { if (_pending != null) _pending.Delay += f.Delay; continue; }
                    if (_pending != null) Write(_pending);
                    _pending = f;
                }
            }
            if (final && _pending != null) { Write(_pending); _pending = null; }
        }

        void Each(Frame[] jobs, Action<Frame> work)
        {
            if (_workers > 1 && jobs.Length > 1)
                Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = _workers }, delegate (int k) { work(jobs[k]); });
            else
                foreach (Frame f in jobs) work(f);
        }

        [ThreadStatic] static short[] _cache;

        void Quantize(Frame fr)
        {
            // מקום לשקוף: בפריים עם מסכה, וגם בכל פריים אחרי הראשון כש-Keep דולק (שם פיקסלים יכולים להפוך לשקופים)
            bool transparent = fr.Mask != null || (_o.Keep && !fr.First);
            GifQuant.Pal pal = GifQuant.BuildPalette(fr.Rgb, fr.Mask, transparent ? _o.Colors - 1 : _o.Colors);
            if (transparent) fr.TIndex = pal.N;
            int count = pal.N + (transparent ? 1 : 0);
            int bits = 1;
            while ((1 << bits) < count) bits++;
            fr.Bits = bits;
            fr.Table = new byte[3 << bits];
            Buffer.BlockCopy(pal.Rgb, 0, fr.Table, 0, pal.N * 3);
            fr.Pal = pal.Rgb;
            if (_cache == null) _cache = new short[1 << 21];
            fr.Idx = GifQuant.MapPixels(fr.Rgb, fr.W, fr.H, fr.Mask, pal, fr.TIndex, _o.Strength, _cache);
        }

        void KeepShown(Frame fr)
        {
            if (!_o.Keep) { fr.Rgb = null; fr.Mask = null; fr.Pal = null; return; }
            if (_shown == null) _shown = new byte[_w * _h * 3];
            byte[] idx = fr.Idx, pal = fr.Pal, src = fr.Rgb;
            int drawn = 0;
            for (int y = 0; y < fr.H; y++)
                for (int x = 0; x < fr.W; x++)
                {
                    int p = y * fr.W + x, c = idx[p];
                    if (c == fr.TIndex) continue;
                    int o = p * 3, s = ((fr.Y + y) * _w + fr.X + x) * 3, q = c * 3;
                    if (!fr.First)
                    {
                        int dOld = GifQuant.Dist(src[o], src[o + 1], src[o + 2], _shown[s], _shown[s + 1], _shown[s + 2]);
                        int dNew = GifQuant.Dist(src[o], src[o + 1], src[o + 2], pal[q], pal[q + 1], pal[q + 2]);
                        if (dOld <= dNew) { idx[p] = (byte)fr.TIndex; continue; }
                    }
                    _shown[s] = pal[q]; _shown[s + 1] = pal[q + 1]; _shown[s + 2] = pal[q + 2];
                    drawn++;
                }
            if (drawn == 0) fr.Skip = true;
            fr.Rgb = null; fr.Mask = null; fr.Pal = null;
        }

        void WriteHeader()
        {
            _header = true;
            Put(0x47, 0x49, 0x46, 0x38, 0x39, 0x61);                   // GIF89a
            Put(Lo(_w), Hi(_w), Lo(_h), Hi(_h), 0x70, 0, 0);            // בלי לוח כללי - לכל פריים לוח משלו
            Put(0x21, 0xFF, 0x0B, 0x4E, 0x45, 0x54, 0x53, 0x43, 0x41, 0x50, 0x45, 0x32, 0x2E, 0x30, 0x03, 0x01, 0, 0, 0x00); // לולאה אינסופית
        }

        void Write(Frame f)
        {
            if (!_header) WriteHeader();
            bool hasT = f.TIndex >= 0;
            f.Delay = Math.Min(65535, f.Delay);
            // לא לנקות: הפריים הבא מצויר מעל, והשקוף משאיר את מה שהיה
            Put(0x21, 0xF9, 0x04, (byte)((1 << 2) | (hasT ? 1 : 0)), Lo(f.Delay), Hi(f.Delay), (byte)(hasT ? f.TIndex : 0), 0x00);
            Put(0x2C, Lo(f.X), Hi(f.X), Lo(f.Y), Hi(f.Y), Lo(f.W), Hi(f.W), Lo(f.H), Hi(f.H), (byte)(0x80 | ((f.Bits - 1) & 7)));
            _out.Write(f.Table, 0, f.Table.Length);
            _out.Write(f.Lzw, 0, f.Lzw.Length);
            f.Table = null; f.Lzw = null;
            Written++;
        }

        void Put(params byte[] b) { _out.Write(b, 0, b.Length); }
        static byte Lo(int v) { return (byte)(v & 255); }
        static byte Hi(int v) { return (byte)((v >> 8) & 255); }
    }

    /// <summary>הצבעים, הפיזור וה-LZW. מ-GifX (‏encoder.js, ‏MIT), אחד לאחד, חוץ מהפיזור (רק Floyd-Steinberg) ומטמון הצבע הקרוב
    /// שעובר בין הפריימים של אותו חוט.</summary>
    internal static class GifQuant
    {
        internal sealed class Pal { public byte[] Rgb; public int N; }

        const int SIZE = 33, SZ3 = SIZE * SIZE * SIZE;

        static int Rnd(double v) { return GifEncoder.Rnd(v); }

        // מרחק ״redmean״ - קרוב לעין יותר מאוקלידי
        internal static int Dist(int r, int g, int b, int pr, int pg, int pb)
        {
            int rm = (r + pr) >> 1, dr = r - pr, dg = g - pg, db = b - pb;
            return (512 + rm) * dr * dr + 1024 * dg * dg + (767 - rm) * db * db;
        }

        static int Nearest(byte[] pal, int n, int r, int g, int b)
        {
            int best = 0, bd = int.MaxValue;
            for (int i = 0, j = 0; i < n; i++, j += 3)
            {
                int pr = pal[j], pg = pal[j + 1], pb = pal[j + 2];
                int rm = (r + pr) >> 1, dr = r - pr, dg = g - pg, db = b - pb;
                int d = (512 + rm) * dr * dr + 1024 * dg * dg + (767 - rm) * db * db;
                if (d < bd) { bd = d; best = i; if (d == 0) break; }
            }
            return best;
        }

        static Pal ExactColors(byte[] rgb, byte[] mask, int limit)
        {
            Dictionary<int, bool> seen = new Dictionary<int, bool>();
            List<int> order = new List<int>();
            int len = rgb.Length / 3;
            for (int p = 0; p < len; p++)
            {
                if (mask != null && mask[p] == 0) continue;
                int o = p * 3;
                int key = (rgb[o] << 16) | (rgb[o + 1] << 8) | rgb[o + 2];
                if (!seen.ContainsKey(key))
                {
                    if (seen.Count >= limit) return null;
                    seen[key] = true; order.Add(key);
                }
            }
            int n = Math.Max(1, order.Count);
            byte[] pal = new byte[n * 3];
            for (int i = 0; i < order.Count; i++)
            {
                pal[i * 3] = (byte)((order[i] >> 16) & 255); pal[i * 3 + 1] = (byte)((order[i] >> 8) & 255); pal[i * 3 + 2] = (byte)(order[i] & 255);
            }
            return new Pal { Rgb = pal, N = n };
        }

        sealed class Box { public int R0, G0, B0, R1, G1, B1, Vol; }
        sealed class Bins { public int N; public float[] R, G, B, W; }

        static int Ix(int r, int g, int b) { return (r * SIZE + g) * SIZE + b; }

        sealed class Wu
        {
            public double[] Wt = new double[SZ3], Mr = new double[SZ3], Mg = new double[SZ3], Mb = new double[SZ3], M2 = new double[SZ3];

            public double Vol(Box c, double[] m)
            {
                return m[Ix(c.R1, c.G1, c.B1)] - m[Ix(c.R1, c.G1, c.B0)] - m[Ix(c.R1, c.G0, c.B1)] + m[Ix(c.R1, c.G0, c.B0)]
                     - m[Ix(c.R0, c.G1, c.B1)] + m[Ix(c.R0, c.G1, c.B0)] + m[Ix(c.R0, c.G0, c.B1)] - m[Ix(c.R0, c.G0, c.B0)];
            }
            double Bottom(Box c, int d, double[] m)
            {
                if (d == 0) return -m[Ix(c.R0, c.G1, c.B1)] + m[Ix(c.R0, c.G1, c.B0)] + m[Ix(c.R0, c.G0, c.B1)] - m[Ix(c.R0, c.G0, c.B0)];
                if (d == 1) return -m[Ix(c.R1, c.G0, c.B1)] + m[Ix(c.R1, c.G0, c.B0)] + m[Ix(c.R0, c.G0, c.B1)] - m[Ix(c.R0, c.G0, c.B0)];
                return -m[Ix(c.R1, c.G1, c.B0)] + m[Ix(c.R1, c.G0, c.B0)] + m[Ix(c.R0, c.G1, c.B0)] - m[Ix(c.R0, c.G0, c.B0)];
            }
            double Top(Box c, int d, int pos, double[] m)
            {
                if (d == 0) return m[Ix(pos, c.G1, c.B1)] - m[Ix(pos, c.G1, c.B0)] - m[Ix(pos, c.G0, c.B1)] + m[Ix(pos, c.G0, c.B0)];
                if (d == 1) return m[Ix(c.R1, pos, c.B1)] - m[Ix(c.R1, pos, c.B0)] - m[Ix(c.R0, pos, c.B1)] + m[Ix(c.R0, pos, c.B0)];
                return m[Ix(c.R1, c.G1, pos)] - m[Ix(c.R1, c.G0, pos)] - m[Ix(c.R0, c.G1, pos)] + m[Ix(c.R0, c.G0, pos)];
            }
            public double Variance(Box c)
            {
                double dr = Vol(c, Mr), dg = Vol(c, Mg), db = Vol(c, Mb);
                return Vol(c, M2) - (dr * dr + dg * dg + db * db) / Vol(c, Wt);
            }
            double Maximize(Box c, int d, int first, int last, double wR, double wG, double wB, double wW, out int cut)
            {
                double bR = Bottom(c, d, Mr), bG = Bottom(c, d, Mg), bB = Bottom(c, d, Mb), bW = Bottom(c, d, Wt);
                double max = 0; cut = -1;
                for (int i = first; i < last; i++)
                {
                    double hR = bR + Top(c, d, i, Mr), hG = bG + Top(c, d, i, Mg), hB = bB + Top(c, d, i, Mb), hW = bW + Top(c, d, i, Wt);
                    if (hW == 0) continue;
                    double t = (hR * hR + hG * hG + hB * hB) / hW;
                    hR = wR - hR; hG = wG - hG; hB = wB - hB; hW = wW - hW;
                    if (hW == 0) continue;
                    t += (hR * hR + hG * hG + hB * hB) / hW;
                    if (t > max) { max = t; cut = i; }
                }
                return max;
            }
            public bool Cut(Box s1, Box s2)
            {
                double wR = Vol(s1, Mr), wG = Vol(s1, Mg), wB = Vol(s1, Mb), wW = Vol(s1, Wt);
                int cutr, cutg, cutb;
                double maxr = Maximize(s1, 0, s1.R0 + 1, s1.R1, wR, wG, wB, wW, out cutr);
                double maxg = Maximize(s1, 1, s1.G0 + 1, s1.G1, wR, wG, wB, wW, out cutg);
                double maxb = Maximize(s1, 2, s1.B0 + 1, s1.B1, wR, wG, wB, wW, out cutb);
                int d;
                if (maxr >= maxg && maxr >= maxb) { d = 0; if (cutr < 0) return false; }
                else if (maxg >= maxr && maxg >= maxb) d = 1;
                else d = 2;
                s2.R1 = s1.R1; s2.G1 = s1.G1; s2.B1 = s1.B1;
                if (d == 0) { s2.R0 = s1.R1 = cutr; s2.G0 = s1.G0; s2.B0 = s1.B0; }
                else if (d == 1) { s2.G0 = s1.G1 = cutg; s2.R0 = s1.R0; s2.B0 = s1.B0; }
                else { s2.B0 = s1.B1 = cutb; s2.R0 = s1.R0; s2.G0 = s1.G0; }
                s1.Vol = (s1.R1 - s1.R0) * (s1.G1 - s1.G0) * (s1.B1 - s1.B0);
                s2.Vol = (s2.R1 - s2.R0) * (s2.G1 - s2.G0) * (s2.B1 - s2.B0);
                return true;
            }
        }

        static Pal WuQuantize(byte[] rgb, byte[] mask, int maxColors, out Bins bins)
        {
            Wu q = new Wu();
            double[] wt = q.Wt, mr = q.Mr, mg = q.Mg, mb = q.Mb, m2 = q.M2;
            int len = rgb.Length / 3;
            long total = 0;
            for (int p = 0; p < len; p++)
            {
                if (mask != null && mask[p] == 0) continue;
                int o = p * 3, r = rgb[o], g = rgb[o + 1], b = rgb[o + 2];
                int k = (((r >> 3) + 1) * SIZE + ((g >> 3) + 1)) * SIZE + ((b >> 3) + 1);
                wt[k]++; mr[k] += r; mg[k] += g; mb[k] += b; m2[k] += r * r + g * g + b * b;
                total++;
            }
            bins = null;
            if (total == 0) return new Pal { Rgb = new byte[3], N = 1 };

            int nb = 0;
            for (int k = 0; k < SZ3; k++) if (wt[k] != 0) nb++;
            bins = new Bins { N = nb, R = new float[nb], G = new float[nb], B = new float[nb], W = new float[nb] };
            for (int k = 0, j = 0; k < SZ3; k++)
            {
                double w = wt[k];
                if (w == 0) continue;
                bins.R[j] = (float)(mr[k] / w); bins.G[j] = (float)(mg[k] / w); bins.B[j] = (float)(mb[k] / w); bins.W[j] = (float)w; j++;
            }

            double[] aw = new double[SIZE], ar = new double[SIZE], ag = new double[SIZE], ab = new double[SIZE], a2 = new double[SIZE];
            for (int r = 1; r < SIZE; r++)
            {
                Array.Clear(aw, 0, SIZE); Array.Clear(ar, 0, SIZE); Array.Clear(ag, 0, SIZE); Array.Clear(ab, 0, SIZE); Array.Clear(a2, 0, SIZE);
                for (int g = 1; g < SIZE; g++)
                {
                    double lw = 0, lr = 0, lg = 0, lb = 0, l2 = 0;
                    for (int b = 1; b < SIZE; b++)
                    {
                        int i1 = (r * SIZE + g) * SIZE + b;
                        lw += wt[i1]; lr += mr[i1]; lg += mg[i1]; lb += mb[i1]; l2 += m2[i1];
                        aw[b] += lw; ar[b] += lr; ag[b] += lg; ab[b] += lb; a2[b] += l2;
                        int i2 = i1 - SIZE * SIZE;
                        wt[i1] = wt[i2] + aw[b]; mr[i1] = mr[i2] + ar[b]; mg[i1] = mg[i2] + ag[b];
                        mb[i1] = mb[i2] + ab[b]; m2[i1] = m2[i2] + a2[b];
                    }
                }
            }

            Box[] cubes = new Box[maxColors];
            cubes[0] = new Box { R1 = 32, G1 = 32, B1 = 32, Vol = 32 * 32 * 32 };
            double[] vv = new double[maxColors];
            int K = maxColors, next = 0;
            for (int i = 1; i < K; i++)
            {
                cubes[i] = new Box();
                if (q.Cut(cubes[next], cubes[i]))
                {
                    vv[next] = cubes[next].Vol > 1 ? q.Variance(cubes[next]) : 0;
                    vv[i] = cubes[i].Vol > 1 ? q.Variance(cubes[i]) : 0;
                }
                else { vv[next] = 0; i--; }
                next = 0;
                double t = vv[0];
                for (int k = 1; k <= i; k++) if (vv[k] > t) { t = vv[k]; next = k; }
                if (t <= 0) { K = i + 1; break; }
            }

            List<byte> tmp = new List<byte>();
            for (int k = 0; k < K; k++)
            {
                Box c = cubes[k];
                double w = q.Vol(c, wt);
                if (w > 0) { tmp.Add((byte)Rnd(q.Vol(c, mr) / w)); tmp.Add((byte)Rnd(q.Vol(c, mg) / w)); tmp.Add((byte)Rnd(q.Vol(c, mb) / w)); }
            }
            return new Pal { Rgb = tmp.ToArray(), N = tmp.Count / 3 };
        }

        static void Refine(Pal pal, Bins bins, int iterations)
        {
            if (bins == null || pal.N < 2) return;
            byte[] p = pal.Rgb; int n = pal.N;
            double[] sum = new double[n * 4];
            for (int it = 0; it < iterations; it++)
            {
                Array.Clear(sum, 0, sum.Length);
                for (int j = 0; j < bins.N; j++)
                {
                    float r = bins.R[j], g = bins.G[j], b = bins.B[j], w = bins.W[j];
                    int i = Nearest(p, n, Rnd(r), Rnd(g), Rnd(b)) * 4;
                    sum[i] += r * w; sum[i + 1] += g * w; sum[i + 2] += b * w; sum[i + 3] += w;
                }
                int moved = 0;
                for (int i = 0; i < n; i++)
                {
                    double w = sum[i * 4 + 3];
                    if (w == 0) continue;
                    int r = Rnd(sum[i * 4] / w), g = Rnd(sum[i * 4 + 1] / w), b = Rnd(sum[i * 4 + 2] / w);
                    moved += Math.Abs(r - p[i * 3]) + Math.Abs(g - p[i * 3 + 1]) + Math.Abs(b - p[i * 3 + 2]);
                    p[i * 3] = (byte)r; p[i * 3 + 1] = (byte)g; p[i * 3 + 2] = (byte)b;
                }
                if (moved == 0) break;
            }
        }

        public static Pal BuildPalette(byte[] rgb, byte[] mask, int maxColors)
        {
            maxColors = Math.Max(1, Math.Min(256, maxColors));
            Pal exact = ExactColors(rgb, mask, maxColors);
            if (exact != null) return exact;
            Bins bins;
            Pal q = WuQuantize(rgb, mask, maxColors, out bins);
            Refine(q, bins, 6);
            return q;
        }

        static int Clamp(double v) { return v < 0 ? 0 : v > 255 ? 255 : Rnd(v); }

        /// <summary>לכל פיקסל - מספר הצבע. Floyd-Steinberg בעוצמה <paramref name="strength"/>, בנחש (שורה הלוך ושורה חזור).
        /// <paramref name="cache"/> - 2^21 תאים (7 סיביות לערוץ), מתמלא כאן מחדש.</summary>
        public static byte[] MapPixels(byte[] rgb, int w, int h, byte[] mask, Pal pal, int tIndex, double strength, short[] cache)
        {
            byte[] outp = new byte[w * h];
            byte[] P = pal.Rgb; int n = pal.N;
            for (int i = 0; i < cache.Length; i++) cache[i] = -1;
            int W3 = (w + 4) * 3;
            float[] e0 = new float[W3], e1 = new float[W3];
            for (int y = 0; y < h; y++)
            {
                bool rev = (y & 1) == 1;
                for (int xi = 0; xi < w; xi++)
                {
                    int x = rev ? w - 1 - xi : xi;
                    int p = y * w + x;
                    if (mask != null && mask[p] == 0) { outp[p] = (byte)tIndex; continue; }
                    int o = p * 3, ei = (x + 2) * 3;
                    int r = Clamp(rgb[o] + e0[ei]), g = Clamp(rgb[o + 1] + e0[ei + 1]), b = Clamp(rgb[o + 2] + e0[ei + 2]);
                    int k = ((r >> 1) << 14) | ((g >> 1) << 7) | (b >> 1);
                    int c = cache[k];
                    if (c < 0) { c = Nearest(P, n, r, g, b); cache[k] = (short)c; }
                    outp[p] = (byte)c;
                    if (strength <= 0) continue;
                    double er = (r - P[c * 3]) * strength, eg = (g - P[c * 3 + 1]) * strength, eb = (b - P[c * 3 + 2]) * strength;
                    if (er == 0 && eg == 0 && eb == 0) continue;
                    int dx = rev ? -1 : 1;
                    int a = (x + dx + 2) * 3, bl = (x - dx + 2) * 3, bm = (x + 2) * 3, br = (x + dx + 2) * 3;
                    e0[a] += (float)(er * 7 / 16); e0[a + 1] += (float)(eg * 7 / 16); e0[a + 2] += (float)(eb * 7 / 16);
                    e1[bl] += (float)(er * 3 / 16); e1[bl + 1] += (float)(eg * 3 / 16); e1[bl + 2] += (float)(eb * 3 / 16);
                    e1[bm] += (float)(er * 5 / 16); e1[bm + 1] += (float)(eg * 5 / 16); e1[bm + 2] += (float)(eb * 5 / 16);
                    e1[br] += (float)(er / 16); e1[br + 1] += (float)(eg / 16); e1[br + 2] += (float)(eb / 16);
                }
                float[] t = e0; e0 = e1; e1 = t; Array.Clear(e1, 0, e1.Length);
            }
            return outp;
        }

        // LZW קלאסי (compress של יוניקס), לתתי-בלוקים של GIF
        public static byte[] Lzw(byte[] pixels, int minCodeSize)
        {
            const int BITS = 12, HSIZE = 5003, MAXMAX = 1 << BITS;
            int[] htab = new int[HSIZE], codetab = new int[HSIZE];
            MemoryStream buf = new MemoryStream(Math.Max(1024, pixels.Length >> 1));

            int initBits = minCodeSize + 1;
            int clearCode = 1 << minCodeSize, eofCode = clearCode + 1;
            int nBits = initBits, maxcode = (1 << nBits) - 1;
            int freeEnt = clearCode + 2; bool clearFlg = false;
            uint curAccum = 0; int curBits = 0;

            Action<int> output = delegate (int code)
            {
                curAccum &= (uint)((1L << curBits) - 1);
                if (curBits > 0) curAccum |= (uint)code << curBits; else curAccum = (uint)code;
                curBits += nBits;
                while (curBits >= 8) { buf.WriteByte((byte)(curAccum & 0xff)); curAccum >>= 8; curBits -= 8; }
                if (freeEnt > maxcode || clearFlg)
                {
                    if (clearFlg) { nBits = initBits; maxcode = (1 << nBits) - 1; clearFlg = false; }
                    else { nBits++; maxcode = nBits == BITS ? MAXMAX : (1 << nBits) - 1; }
                }
                if (code == eofCode)
                    while (curBits > 0) { buf.WriteByte((byte)(curAccum & 0xff)); curAccum >>= 8; curBits -= 8; }
            };

            for (int k = 0; k < HSIZE; k++) htab[k] = -1;
            output(clearCode);
            int len = pixels.Length;
            int ent = len > 0 ? pixels[0] : 0;
            const int hshift = 4;
            for (int p = 1; p < len; p++)
            {
                int c = pixels[p];
                int fcode = (c << BITS) + ent;
                int i = (c << hshift) ^ ent;
                if (htab[i] == fcode) { ent = codetab[i]; continue; }
                bool found = false;
                if (htab[i] >= 0)
                {
                    int disp = i == 0 ? 1 : HSIZE - i;
                    do
                    {
                        i -= disp;
                        if (i < 0) i += HSIZE;
                        if (htab[i] == fcode) { ent = codetab[i]; found = true; break; }
                    } while (htab[i] >= 0);
                }
                if (found) continue;
                output(ent);
                ent = c;
                if (freeEnt < MAXMAX) { codetab[i] = freeEnt++; htab[i] = fcode; }
                else
                {
                    for (int k = 0; k < HSIZE; k++) htab[k] = -1;
                    freeEnt = clearCode + 2;
                    clearFlg = true;
                    output(clearCode);
                }
            }
            output(ent);
            output(eofCode);

            byte[] data = buf.ToArray();
            int blen = data.Length;
            byte[] res = new byte[1 + blen + (blen + 254) / 255 + 1];
            int q = 0;
            res[q++] = (byte)minCodeSize;
            for (int s = 0; s < blen; s += 255)
            {
                int n = Math.Min(255, blen - s);
                res[q++] = (byte)n;
                Buffer.BlockCopy(data, s, res, q, n);
                q += n;
            }
            res[q] = 0;
            return res;
        }
    }
}
