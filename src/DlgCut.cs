using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SubtitleStudio
{
    /// <summary>הגל של חלון החיתוך: הקטעים בצבעים, וגרירה שיוצרת ומזיזה אותם.
    ///
    /// ‏**הגל מראה את התוצאה:** מה שיישאר בהיר, השאר מעומעם - כמו ב״חותך שמע״, רואים מה ייצא לפני
    /// השמירה. קטע להסרה - בפסים. לכל קצה קו בצבע הקטע ודגל עם המספר שלו. ציר הזמן תמיד משמאל לימין,
    /// גם בממשק עברי - כמו כל ציר של מדיה.</summary>
    internal class CutView : Control
    {
        public List<CutSection> Sections = new List<CutSection>();
        public Waveform Wave;
        public long Duration = 1;
        public long Playhead;
        public int ActiveId = -1;
        public long ViewStart;
        public double MsPerPx = 100;

        /// <summary>קטע חדש נגרר (התחלה, סוף) - החלון קובע את סוגו וצבעו.</summary>
        public event Action<long, long> CreateSection;
        /// <summary>קצה זז בגרירה.</summary>
        public event EventHandler Edited;
        /// <summary>לחיצה על הגל - לשם עובר הנגן.</summary>
        public event Action<long> SeekTo;
        /// <summary>לחיצה כפולה על הגל - מנגנים משם.</summary>
        public event Action<long> PlayFrom;
        /// <summary>מתחילים לגרור קו של קטע - החלון שומר מצב לביטול.</summary>
        public event EventHandler EditStarting;
        public event EventHandler ActiveChanged;
        public event EventHandler ViewChanged;

        private CutSection _dragSec;
        private bool _dragStart, _dragNew, _moved, _scrub;

        /// <summary>כמה רחוק צריך לגרור כדי שזה ייחשב קטע חדש, ולא לחיצה. **עד 0.8.10 - 4 פיקסלים**, ובעכבר רגיל לחיצה
        /// ״כדי לנגן מכאן״ יצרה קטע של חצי שנייה, והנגן לא זז (בנימין: ״איך אני מגדיר נגינה על מקום מסוים?״; נוסה 11.10).</summary>
        private int DragPx { get { return Theme.S(12); } }
        private const long MinNewMs = 250;
        private int _x0;
        private long _t0, _t1;

        public CutView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Cross;
        }

        private int RulerH { get { return Theme.S(18); } }
        public long ViewEnd { get { return ViewStart + (long)(MsPerPx * Width); } }
        public double MinMsPerPx { get { return 1.5; } }
        public double MaxMsPerPx { get { return Math.Max(MinMsPerPx, Duration / (double)Math.Max(1, Width)); } }

        public float X(long t) { return (float)((t - ViewStart) / MsPerPx); }
        public long T(int x) { return Math.Max(0, Math.Min(Duration, ViewStart + (long)(x * MsPerPx))); }

        public void SetView(long start, double msPerPx)
        {
            MsPerPx = Math.Max(MinMsPerPx, Math.Min(MaxMsPerPx, msPerPx));
            long max = Math.Max(0, Duration - (long)(MsPerPx * Width));
            ViewStart = Math.Max(0, Math.Min(max, start));
            Invalidate();
            if (ViewChanged != null) ViewChanged(this, EventArgs.Empty);
        }

        public void FitAll() { SetView(0, MaxMsPerPx); }

        public void ShowRange(long a, long b)
        {
            long w = Math.Max(1000, b - a);
            SetView(a - w / 12, w * 1.17 / Math.Max(1, Width));
        }

        public void ZoomAt(double factor, int x)
        {
            long t = T(x);
            double mpp = Math.Max(MinMsPerPx, Math.Min(MaxMsPerPx, MsPerPx * factor));
            SetView(t - (long)(x * mpp), mpp);
        }

        /// <summary>הנגן יצא מהתצוגה - הגל זז איתו.</summary>
        public void Follow(long t)
        {
            if (t > ViewEnd - MsPerPx * 20 || t < ViewStart) SetView(t - (long)(MsPerPx * 40), MsPerPx);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width > 0) SetView(ViewStart, MsPerPx);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int W = Width, H = Height, top = RulerH;
            using (SolidBrush b = new SolidBrush(Theme.WaveBack)) g.FillRectangle(b, 0, 0, W, H);
            using (SolidBrush b = new SolidBrush(Theme.Ruler)) g.FillRectangle(b, 0, 0, W, top);
            Theme.HLine(g, Theme.Border, 0, W, top - 1);
            DrawRuler(g, top);

            // הגל: מה שיישאר בהיר, מה שיוסר מעומעם
            float mid = top + (H - top) / 2f, half = (H - top) / 2f - Theme.S(3);
            Color on = Theme.WaveTop, off = Theme.Mix(Theme.WaveTop, Theme.WaveBack, 0.72f);
            using (SolidBrush bOn = new SolidBrush(on))
            using (SolidBrush bOff = new SolidBrush(off))
            {
                for (int x = 0; x < W; x++)
                {
                    long a = ViewStart + (long)(x * MsPerPx), z = ViewStart + (long)((x + 1) * MsPerPx);
                    if (a > Duration) break;
                    if (z <= a) z = a + 1;
                    int pk = Wave != null && Wave.Ready ? Wave.PeakAt(a, z) : 0;
                    float h = Math.Max(1f, pk / 255f * half);
                    g.FillRectangle(CutPlan.IsKept(Sections, (a + z) / 2) ? bOn : bOff, x, mid - h, 1, h * 2);
                }
            }

            // הקטעים
            for (int i = 0; i < Sections.Count; i++)
            {
                CutSection s = Sections[i];
                float x0 = X(s.A), x1 = X(s.B);
                if (x1 < -30 || x0 > W + 30) continue;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(s.Keep ? 40 : 56, s.Color)))
                    g.FillRectangle(b, x0, top, Math.Max(1, x1 - x0), H - top);
                if (!s.Keep)
                {
                    using (HatchBrush hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(90, s.Color), Color.Transparent))
                        g.FillRectangle(hb, x0, top, Math.Max(1, x1 - x0), H - top);
                }
                bool act = s.Id == ActiveId;
                int lw = act ? 3 : 2;
                Theme.VLine(g, s.Color, x0, top, H, lw);
                Theme.VLine(g, s.Color, x1, top, H, lw);
                // דגל עם מספר הקטע: בהתחלה פונה פנימה ימינה, בסוף - שמאלה
                int fw = Theme.S(17), fh = Theme.S(15);
                string n = (i + 1).ToString(CultureInfo.InvariantCulture);
                foreach (bool startEdge in new bool[] { true, false })
                {
                    float fx = startEdge ? x0 : x1 - fw;
                    RectangleF fr = new RectangleF(fx, top, fw, fh);
                    using (SolidBrush b = new SolidBrush(s.Color)) g.FillRectangle(b, fr);
                    Theme.Str(g, n, Theme.SmallBold, Color.White, fr, Theme.SfCenter);
                }
            }

            // הנגן
            float px = X(Playhead);
            if (px >= -2 && px <= W + 2)
            {
                Color pc = Theme.Dark ? Color.FromArgb(255, 236, 102, 102) : Color.FromArgb(255, 214, 51, 51);
                Theme.VLine(g, pc, px, 0, H, 2);
                using (SolidBrush b = new SolidBrush(pc))
                    g.FillPolygon(b, new PointF[] { new PointF(px - Theme.S(6), 0), new PointF(px + Theme.S(6), 0), new PointF(px, Theme.S(8)) });
            }

            // קטע שנגרר עכשיו
            if (_dragNew && _moved)
            {
                float a = X(Math.Min(_t0, _t1)), b2 = X(Math.Max(_t0, _t1));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(60, Theme.Text))) g.FillRectangle(b, a, top, Math.Max(1, b2 - a), H - top);
                TimeTag(g, (a + b2) / 2, CutDlg.Precise(Math.Min(_t0, _t1)) + " – " + CutDlg.Precise(Math.Max(_t0, _t1)));
            }
            // בזמן גרירה - הזמן המדויק של מה שזז, ליד הקו (בנימין: ״למה אני יכול לדייק רק עד עשירית השנייה?״)
            if (_dragSec != null) TimeTag(g, X(_dragStart ? _dragSec.A : _dragSec.B), CutDlg.Precise(_dragStart ? _dragSec.A : _dragSec.B));
            else if (_scrub) TimeTag(g, X(Playhead), CutDlg.Precise(Playhead));
            Theme.HLine(g, Theme.Border, 0, W, H - 1);
        }

        /// <summary>תווית זמן קטנה בתחתית הגל, ממורכזת על <paramref name="x"/> (ולא יוצאת מהקצוות).</summary>
        private void TimeTag(Graphics g, float x, string text)
        {
            text = Theme.Ltr(text);
            Size sz = TextRenderer.MeasureText(text, Theme.SmallBold);
            float w = sz.Width + Theme.S(10), h = Theme.S(20);
            float l = Math.Max(Theme.S(2), Math.Min(Width - w - Theme.S(2), x - w / 2));
            RectangleF r = new RectangleF(l, Height - h - Theme.S(5), w, h);
            Theme.FillRound(g, r, Theme.S(5), Theme.Dark ? Color.FromArgb(235, 20, 22, 28) : Color.FromArgb(240, 255, 255, 255));
            Theme.DrawRound(g, r, Theme.S(5), Theme.Border, 1f);
            Theme.Str(g, text, Theme.SmallBold, Theme.Text, r, Theme.SfCenter);
        }

        private void DrawRuler(Graphics g, int top)
        {
            double[] steps = { 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200 };
            double step = steps[steps.Length - 1];
            foreach (double s in steps) if (s * 1000 / MsPerPx >= Theme.S(80)) { step = s; break; }
            long stepMs = (long)(step * 1000);
            Color tick = Theme.Mix(Theme.Ruler, Theme.Text, 0.35f);
            for (long t = (ViewStart / stepMs) * stepMs; t <= ViewEnd; t += stepMs)
            {
                if (t < ViewStart) continue;
                float x = X(t);
                Theme.VLine(g, tick, x, top - Theme.S(5), top, 1);
                Theme.Num(g, Ruler(t, step), Theme.Small, Theme.TextDim, new RectangleF(x + Theme.S(3), 0, Theme.S(70), top), StringAlignment.Near);
            }
        }

        private static string Ruler(long t, double step)
        {
            long s = t / 1000, h = s / 3600, m = (s / 60) % 60, sec = s % 60;
            string ss = step < 1 ? ((t % 60000) / 1000.0).ToString("00.0", CultureInfo.InvariantCulture) : sec.ToString("00");
            return h > 0 ? h + ":" + m.ToString("00") + ":" + ss : m + ":" + ss;
        }

        /// <summary>הקצה שמתחת לעכבר (עד 6 פיקסלים), עדיפות לקטע הפעיל.</summary>
        private CutSection Hit(int x, out bool start)
        {
            start = true;
            CutSection best = null;
            float bd = Theme.S(6) + 0.5f;
            foreach (CutSection s in Sections)
            {
                foreach (bool st in new bool[] { true, false })
                {
                    float d = Math.Abs(X(st ? s.A : s.B) - x);
                    if (d < bd || (best != null && d == bd && s.Id == ActiveId)) { bd = d; best = s; start = st; }
                }
            }
            if (best != null && best.A == best.B) start = x < X(best.A);
            return best;
        }

        /// <summary>שורת המספרים שמעל הגל (ועוד קצת) היא ״פס הנגן״: לחיצה וגרירה שם מזיזות את הנגן, לא יוצרות קטע.
        /// עד 0.8.10 גרירה שם - מה שכל אחד עושה כדי להזיז נגן - יצרה קטע (נוסה 11.10).</summary>
        private bool OnRuler(int y) { return y < RulerH + Theme.S(4); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left || Duration <= 0) return;
            if (OnRuler(e.Y))
            {
                _scrub = true;
                Capture = true;
                long t0 = T(Math.Max(0, Math.Min(Width, e.X)));
                Playhead = t0;
                if (SeekTo != null) SeekTo(t0);
                Invalidate();
                return;
            }
            bool st;
            CutSection s = Hit(e.X, out st);
            if (s != null)
            {
                if (EditStarting != null) EditStarting(this, EventArgs.Empty);
                _dragSec = s; _dragStart = st;
                if (ActiveId != s.Id) { ActiveId = s.Id; if (ActiveChanged != null) ActiveChanged(this, EventArgs.Empty); }
            }
            else { _dragNew = true; _moved = false; _x0 = e.X; _t0 = _t1 = T(e.X); }
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_scrub)
            {
                if (e.X < 0) SetView(ViewStart + (long)(e.X * MsPerPx * 0.3), MsPerPx);
                else if (e.X > Width) SetView(ViewStart + (long)((e.X - Width) * MsPerPx * 0.3), MsPerPx);
                long ts = T(Math.Max(0, Math.Min(Width, e.X)));
                if (ts != Playhead) { Playhead = ts; if (SeekTo != null) SeekTo(ts); Invalidate(); }
                return;
            }
            if (_dragSec == null && !_dragNew)
            {
                bool st;
                Cursor = OnRuler(e.Y) ? Cursors.Hand : (Hit(e.X, out st) != null ? Cursors.SizeWE : Cursors.Cross);
                return;
            }
            // גרירה מעבר לקצה מזיזה את התצוגה
            if (e.X < 0) SetView(ViewStart + (long)(e.X * MsPerPx * 0.3), MsPerPx);
            else if (e.X > Width) SetView(ViewStart + (long)((e.X - Width) * MsPerPx * 0.3), MsPerPx);
            long t = T(Math.Max(0, Math.Min(Width, e.X)));
            if (_dragSec != null)
            {
                // גרירה שחוצה את הקצה השני מחליפה ביניהם - כך מושכים קטע ״הפוך״ בלי שייתקע
                if (_dragStart && t > _dragSec.B) { _dragSec.A = _dragSec.B; _dragStart = false; }
                else if (!_dragStart && t < _dragSec.A) { _dragSec.B = _dragSec.A; _dragStart = true; }
                if (_dragStart) _dragSec.A = t; else _dragSec.B = t;
                if (Edited != null) Edited(this, EventArgs.Empty);
            }
            else
            {
                if (Math.Abs(e.X - _x0) > DragPx) _moved = true;
                _t1 = t;
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Capture = false;
            if (_scrub) { _scrub = false; Invalidate(); return; }
            if (_dragNew)
            {
                _dragNew = false;
                // קטע של פחות מרבע שנייה הוא יד שזזה בלחיצה, לא קטע
                if (_moved && Math.Abs(_t1 - _t0) >= MinNewMs) { if (CreateSection != null) CreateSection(Math.Min(_t0, _t1), Math.Max(_t0, _t1)); }
                else if (SeekTo != null) SeekTo(_t0);
            }
            else if (_dragSec != null && SeekTo != null) SeekTo(_dragStart ? _dragSec.A : _dragSec.B);
            _dragSec = null;
            Invalidate();
        }

        /// <summary>לחיצה כפולה על הגל: לנגן משם (שתי הלחיצות כבר הזיזו את הנגן לנקודה).</summary>
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || OnRuler(e.Y) || Duration <= 0) return;
            bool st;
            if (Hit(e.X, out st) != null) return;
            if (PlayFrom != null) PlayFrom(T(Math.Max(0, Math.Min(Width, e.X))));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((ModifierKeys & Keys.Control) != 0) ZoomAt(e.Delta > 0 ? 0.8 : 1.25, e.X);
            else SetView(ViewStart - (long)(e.Delta / 120.0 * MsPerPx * Theme.S(60)), MsPerPx);
        }
    }

    /// <summary>המפה המוקטנת מתחת לגל: כל הקובץ, הקטעים בצבעים, והחלון שמוצג עכשיו. גרירה מזיזה את התצוגה.</summary>
    internal class CutMap : Control
    {
        private readonly CutView _view;
        private bool _drag;
        private long _grab;
        private Bitmap _cache;
        private string _key = "";

        public CutMap(CutView view)
        {
            _view = view;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int W = Math.Max(1, Width), H = Math.Max(1, Height);
            Waveform w = _view.Wave;
            string key = W + "x" + H + "|" + (w != null && w.Ready) + "|" + Theme.Dark;
            if (_cache == null || _key != key)
            {
                if (_cache != null) _cache.Dispose();
                _cache = new Bitmap(W, H);
                using (Graphics cg = Graphics.FromImage(_cache))
                {
                    using (SolidBrush b = new SolidBrush(Theme.WaveBack)) cg.FillRectangle(b, 0, 0, W, H);
                    double k = _view.Duration / (double)W;
                    float mid = H / 2f;
                    using (SolidBrush b = new SolidBrush(Theme.Mix(Theme.WaveTop, Theme.WaveBack, 0.55f)))
                        for (int x = 0; x < W; x++)
                        {
                            int pk = w != null && w.Ready ? w.PeakAt((long)(x * k), (long)((x + 1) * k) + 1) : 0;
                            float h = Math.Max(0.5f, pk / 255f * (mid - 2));
                            cg.FillRectangle(b, x, mid - h, 1, h * 2);
                        }
                }
                _key = key;
            }
            g.DrawImageUnscaled(_cache, 0, 0);
            double kk = W / (double)Math.Max(1, _view.Duration);
            foreach (CutSection s in _view.Sections)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(170, s.Color)))
                    g.FillRectangle(b, (float)(s.A * kk), H - Theme.S(5), Math.Max(1f, (float)((s.B - s.A) * kk)), Theme.S(5));
            float vx = (float)(_view.ViewStart * kk), vw = Math.Max(Theme.S(3), (float)((_view.ViewEnd - _view.ViewStart) * kk));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(28, Theme.Text))) g.FillRectangle(b, vx, 0, vw, H);
            using (Pen p = new Pen(Color.FromArgb(170, Theme.Text), 1)) g.DrawRectangle(p, vx, 0, Math.Max(1, vw - 1), H - 1);
            Theme.VLine(g, Theme.Dark ? Color.FromArgb(255, 236, 102, 102) : Color.FromArgb(255, 214, 51, 51), (float)(_view.Playhead * kk), 0, H, 1);
        }

        private long T(int x) { return (long)(x / (double)Math.Max(1, Width) * _view.Duration); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            long t = T(e.X), w = _view.ViewEnd - _view.ViewStart;
            _grab = t >= _view.ViewStart && t <= _view.ViewEnd ? t - _view.ViewStart : w / 2;
            _drag = true; Capture = true;
            _view.SetView(t - _grab, _view.MsPerPx);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag) _view.SetView(T(e.X) - _grab, _view.MsPerPx);
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; Capture = false; }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _cache != null) { _cache.Dispose(); _cache = null; }
            base.Dispose(disposing);
        }
    }

    /// <summary>שורה בטבלת הקטעים. הפריסה לפי כיוון הממשק - השורות נבנות גם אחרי שהחלון כבר הוצג, ולכן
    /// לא עוברות דרך ‏MirrorLayout.</summary>
    internal class CutRow : Control
    {
        public readonly CutSection Sec;
        public readonly Btn Chip, Kind, PinA, PinB, Play, Del;
        public readonly Field FA, FB;
        public readonly Lbl Len;
        public bool Active;

        /// <summary>רוחבי העמודות, לפי הסדר מתחילת השורה (מימין בעברית).</summary>
        // הזמנים באלפיות (0.8.10) - העמודות שלהם רחבות יותר
        internal static readonly int[] Cols = { 40, 104, 108, 30, 108, 30, 80, 30, 30 };
        internal const int Gap = 6;

        public CutRow(CutSection s)
        {
            Sec = s;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            Chip = new Btn(); Chip.Kind = BtnKind.Tool; Chip.Font = Theme.Small; Chip.Swatch = s.Color;
            Kind = new Btn(); Kind.Kind = BtnKind.Subtle; Kind.Font = Theme.Small;
            FA = TimeField(); FB = TimeField();
            PinA = Pin(); PinB = Pin();
            Len = new Lbl(); Len.Font = Theme.Small; Len.Color = Theme.TextDim; Len.Numeric = true; Len.Align = StringAlignment.Center;
            Play = IconBtn(Ico.Play, Lang.T("לנגן את הקטע (עוצר בסופו)"));
            Del = IconBtn(Ico.Close, Lang.T("למחוק את הקטע"));
            Ui.Tip.SetToolTip(Chip, Lang.T("להראות את הקטע על פס הקול"));
            Ui.Tip.SetToolTip(Kind, Lang.T("לחיצה מחליפה בין שמירה להסרה"));
            Ui.Tip.SetToolTip(PinA, Lang.T("ההתחלה = איפה שהנגן עומד עכשיו (הקו האדום)"));
            Ui.Tip.SetToolTip(PinB, Lang.T("הסוף = איפה שהנגן עומד עכשיו (הקו האדום)"));
            Controls.AddRange(new Control[] { Chip, Kind, FA, PinA, FB, PinB, Len, Play, Del });
        }

        private static Field TimeField()
        {
            Field f = new Field();
            f.Ltr = true;
            f.Font = Theme.Small;
            Ui.Tip.SetToolTip(f.Box, Lang.T("מקלידים זמן (2:30, ‏150, ‏1:02:30.250) - משפיע מיד · חצים: שנייה · Shift: עשירית · Ctrl: מאית · Esc: לבטל"));
            return f;
        }

        private static Btn Pin()
        {
            Btn b = new Btn(); b.Icon = Ico.Target; b.IconOnly = true; b.Kind = BtnKind.Tool; b.IconSize = Theme.S(15);
            return b;
        }

        private static Btn IconBtn(Ico ico, string tip)
        {
            Btn b = new Btn(); b.Icon = ico; b.IconOnly = true; b.Kind = BtnKind.Tool; b.IconSize = Theme.S(14);
            Ui.Tip.SetToolTip(b, tip);
            return b;
        }

        /// <summary>מיקום של עמודה (משמאל, בפיקסלים) לפי כיוון הממשק.</summary>
        internal static int ColX(int col, int width)
        {
            int x = 0;
            for (int i = 0; i < col; i++) x += Theme.S(Cols[i]) + Theme.S(Gap);
            return Lang.Rtl ? width - x - Theme.S(Cols[col]) : x;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Control[] order = { Chip, Kind, FA, PinA, FB, PinB, Len, Play, Del };
            int h = Height - Theme.S(4);
            for (int i = 0; i < order.Length; i++)
                order[i].SetBounds(ColX(i, Width), Theme.S(2), Theme.S(Cols[i]), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Active ? Theme.Mix(Theme.Panel, Theme.AccentSoft, 0.6f) : Theme.Panel))
                e.Graphics.FillRectangle(b, ClientRectangle);
        }
    }

    /// <summary>חלון החיתוך: קטעים לשמירה ולהסרה, בהשראת ״חותך שמע״ (‏MIT, באישור המפתח). הלוגיקה ב-CutPlan.
    ///
    /// **הקטעים נשמרים לסרט הזה** (MainForm.CutSections): סגירה ופתיחה מחדש לא מאבדות אותם.
    /// **הנגן הוא הנגן של התוכנה** - החלון רק מפעיל אותו, ומציג את התמונה שהוא מקבל (FrameShown).</summary>
    internal class CutDlg : Dlg
    {
        private readonly MainForm _main;
        private readonly MediaInfo _mi;
        private readonly Doc _doc;
        private readonly List<CutSection> _secs;
        private readonly CutView _view;
        private readonly CutMap _map;
        private readonly Btn _play, _modeKeep, _modeRemove, _add;
        private readonly Btn _speed, _markIn, _markOut, _result;
        private SpeedPicker _speedPick;
        private readonly Lbl _clock, _summary, _empty, _info, _kfNote;
        private readonly Field _jump;
        private readonly Toggle _split, _fast, _open;
        /// <summary>״השמעת התוצאה״ פועלת: מדלגים על מה שיוסר, ובסוף עוצרים. ▶, לחיצה על הגל או ניגון קטע - מכבים.</summary>
        private bool _resultMode;
        /// <summary>ביטול וחזרה (Ctrl+Z, ‏Ctrl+Y) לכל שינוי בקטעים (0.8.10). עד אז גרירה או מחיקה בטעות - בלי דרך חזרה.</summary>
        private readonly List<List<CutSection>> _undo = new List<List<CutSection>>(), _redo = new List<List<CutSection>>();
        private bool _typedPushed;
        private readonly bool _hasCues;

        /// <summary>אחרי חיתוך מוצלח עם ״לעבור לקובץ החתוך״: הקובץ שהעורך פותח (הכתוביות כבר הוזזו אליו).</summary>
        internal string OpenAfter;
        private readonly ScrollHost _rows;
        private readonly VideoPreview _pic;
        private readonly Timer _timer;
        private readonly bool _audio;
        private readonly List<CutRow> _rowCtl = new List<CutRow>();
        private bool _keepMode = true;
        private int _nextId = 1;
        private int _stopAt = -1;
        private int _activeId = -1;

        public CutDlg(MainForm main, MediaInfo mi, Doc doc, Waveform wave, List<CutSection> sections)
            : base(Lang.T("חיתוך קטעים"), Ico.Scissors, 1000)
        {
            _main = main; _mi = mi; _doc = doc;
            _secs = sections ?? new List<CutSection>();
            _audio = CutPlan.AudioOnly(mi);
            foreach (CutSection s in _secs) _nextId = Math.Max(_nextId, s.Id + 1);
            Subtitle = Lang.F("{0}  ·  {1}", Theme.FileName(Path.GetFileName(mi.Path)), Theme.Ltr(Tc.Length(mi.DurationMs)));

            int s4 = Theme.S(4), s8 = Theme.S(8), s10 = Theme.S(10);
            int W = ContentW;

            // ---- שורת הנגן ----
            int y = HeadH + Theme.S(12), rowH = Theme.S(40);
            _play = new Btn(); _play.Icon = Ico.Play; _play.IconOnly = true; _play.Kind = BtnKind.Primary; _play.IconSize = Theme.S(16);
            _play.SetBounds(Pad + W - rowH, y, rowH, rowH);
            _play.Click += delegate { _stopAt = -1; _resultMode = false; Toggle(); };
            Ui.Tip.SetToolTip(_play, Lang.T("ניגון ועצירה (רווח)"));
            Controls.Add(_play);
            _clock = new Lbl(); _clock.Font = Theme.F(12f, FontStyle.Bold); _clock.Numeric = true;
            int clockW = Math.Max(Theme.S(196), TextRenderer.MeasureText(Theme.Ltr("00:00:00.00  /  00:00:00.0"), _clock.Font).Width + Theme.S(6));
            _clock.SetBounds(Pad + W - rowH - s10 - clockW, y, clockW, rowH);
            Controls.Add(_clock);
            // **״התחלה כאן״ ו״סוף כאן״** - לפי המקום של הנגן. עד 0.8.10 רק המקשים I ו-O, שלא כתובים בשום מקום בולט, וכפתור
            // ⌖ קטן בכל שורה (בנימין: ״למה אני לא יכול לסמן מיקום התחלה וסיום בצורה נוחה?״)
            _markIn = MarkBtn(Lang.T("התחלה כאן"), Lang.T("ההתחלה של הקטע - איפה שהנגן עומד (המקש I). כשהנגן כבר אחרי הקטע - קטע חדש"));
            _markOut = MarkBtn(Lang.T("סוף כאן"), Lang.T("הסוף של הקטע - איפה שהנגן עומד (המקש O)"));
            int mx = _clock.Left - Theme.S(12);
            _markIn.SetBounds(mx - _markIn.Width, y + s4, _markIn.Width, rowH - s8); mx = _markIn.Left - s8;
            _markOut.SetBounds(mx - _markOut.Width, y + s4, _markOut.Width, rowH - s8); mx = _markOut.Left - Theme.S(16);
            _markIn.Click += delegate { MarkHere(true); _view.Focus(); };
            _markOut.Click += delegate { MarkHere(false); _view.Focus(); };
            // **״השמעת התוצאה״** - רק מה שיישמר, ברצף, ועצירה בסוף. עד 0.8.10 מתג קטן ״לשמוע רק את מה שיישמר״ שמשנה את
            // ▶ - ובנימין לא מצא אותו (״איך אני שומע את הקטע החתוך בלבד?״)
            _result = new Btn(); _result.Text = Lang.T("השמעת התוצאה"); _result.Icon = Ico.Play; _result.Kind = BtnKind.Subtle; _result.Font = Theme.Small;
            int rw = Math.Max(Theme.S(120), _result.NeedWidth());
            _result.SetBounds(mx - rw, y + s4, rw, rowH - s8);
            _result.Click += delegate { PlayResult(); };
            Ui.Tip.SetToolTip(_result, Lang.T("משמיע רק את מה שיישמר, ברצף - בדיוק מה שייצא - ועוצר בסוף"));
            Controls.Add(_markIn); Controls.Add(_markOut); Controls.Add(_result);
            // צד שמאל (בעברית): זום ומהירות
            Btn fit = new Btn(); fit.Text = Lang.T("כל הקובץ"); fit.Kind = BtnKind.Ghost; fit.Font = Theme.Small;
            int fitW = Math.Max(Theme.S(86), fit.NeedWidth());
            fit.SetBounds(Pad, y + s4, fitW, rowH - s8);
            fit.Click += delegate { _view.FitAll(); };
            Btn zin = ZoomBtn(Ico.ZoomIn, Lang.T("התקרבות (Ctrl+גלגלת)")), zout = ZoomBtn(Ico.ZoomOut, Lang.T("התרחקות"));
            zin.SetBounds(fit.Right + s4, y + s4, Theme.S(32), rowH - s8);
            zout.SetBounds(zin.Right + s4, y + s4, Theme.S(32), rowH - s8);
            zin.Click += delegate { _view.ZoomAt(0.5, (int)Math.Max(0, Math.Min(_view.Width, _view.X(Position())))); };
            zout.Click += delegate { _view.ZoomAt(2, (int)Math.Max(0, Math.Min(_view.Width, _view.X(Position())))); };
            Controls.Add(fit); Controls.Add(zin); Controls.Add(zout);
            // מהירות: אותו נגן כמו בחלון הראשי, ועכשיו רואים ומשנים אותה גם כאן. עד 0.8.9 החיתוך ניגן במהירות של הראשי -
            // ״פי 2״ שנשאר מהפעם הקודמת - בלי שום דרך לשנות בלי לצאת (בנימין)
            _speed = new Btn(); _speed.Icon = Ico.Gauge; _speed.Kind = BtnKind.Tool; _speed.Menu = true; _speed.Font = Theme.Small;
            _speed.Text = SpeedPicker.Text(3.85);
            int spW = Math.Max(Theme.S(84), _speed.NeedWidth());
            _speed.SetBounds(zout.Right + s8, y + s4, spW, rowH - s8);
            _speed.Click += delegate { ShowSpeed(); };
            _speed.MouseWheel += delegate (object so, MouseEventArgs me)
            {
                if (_main == null) return;
                _main.PlayerSpeed = SpeedPicker.StepFrom(_main.PlayerSpeed, me.Delta > 0 ? 1 : -1);
                SyncSpeed();
            };
            Ui.Tip.SetToolTip(_speed, Lang.T("מהירות ההשמעה (גם גלגלת). לא משנה את הקובץ, רק את ההשמעה כאן"));
            Controls.Add(_speed);
            SyncSpeed();
            y += rowH + s10;

            // ---- הגל והמפה ----
            _view = new CutView(); _view.Wave = wave; _view.Duration = Math.Max(1, mi.DurationMs); _view.Sections = _secs;
            // 130 ולא 140: שורת ״קפיצה לזמן״ ירדה לכאן (0.8.10), והחלון חייב להיכנס ל-1080p ב-150% (test-screens)
            _view.SetBounds(Pad, y, W, Theme.S(130));
            _view.CreateSection += delegate (long a, long b) { AddSection(a, b, _keepMode); };
            _view.Edited += delegate { RefreshAll(false); };
            _view.SeekTo += delegate (long t) { _resultMode = false; Seek(t); };
            _view.EditStarting += delegate { Push(); };
            _view.PlayFrom += delegate (long t)
            {
                if (_main == null) return;
                _resultMode = false; _stopAt = -1;
                Seek(t);
                if (!_main.PlayerIsPlaying) _main.PlayPlayer();
            };
            _view.ActiveChanged += delegate { SetActive(_view.ActiveId); };
            Ui.Tip.SetToolTip(_view, Lang.T("לחיצה - הנגן עובר לשם · לחיצה כפולה - לנגן משם · גרירה - קטע חדש · גרירת קו צבעוני - הזזה\nהמספרים למעלה: גרירה מזיזה את הנגן · גלגלת - גלילה, ‏Ctrl+גלגלת - זום · פסיק ונקודה - פריים אחורה וקדימה"));
            Controls.Add(_view);
            y += _view.Height + s4;
            _map = new CutMap(_view);
            _map.SetBounds(Pad, y, W, Theme.S(22));
            _view.ViewChanged += delegate { _map.Invalidate(); };
            Controls.Add(_map);
            // מתחת: הסבר קצר (עד 0.8.10 - שורה צפופה של חמש פעולות), ו״קפיצה לזמן״ שעבר לכאן מהשורה של הנגן
            int jy = _map.Bottom + s4, jh = Theme.S(26);
            _jump = new Field(); _jump.Ltr = true; _jump.Font = Theme.Small;
            // דוגמה באורך של הקובץ (4.12.2026): ״1:30:00״ (שעה וחצי) בקובץ של דקה וחצי
            _jump.Placeholder = _mi != null && _mi.DurationMs >= 3600000 ? "1:30:00" : _mi != null && _mi.DurationMs >= 60000 ? "1:30" : "0:15";
            _jump.SetBounds(Pad, jy, Theme.S(100), jh);
            Lbl jl = new Lbl(); jl.Text = Lang.T("קפיצה לזמן:"); jl.Font = Theme.Small; jl.Color = Theme.TextDim; jl.Align = StringAlignment.Far;
            // התווית לפני השדה בכיוון הקריאה: בעברית מימין לו (‏MirrorLayout הופך לאנגלית)
            int jlw = Math.Max(Theme.S(60), TextRenderer.MeasureText(jl.Text, jl.Font).Width + Theme.S(4));
            jl.SetBounds(_jump.Right + Theme.S(6), jy, jlw, jh);
            Controls.Add(jl); Controls.Add(_jump);
            _jump.Box.KeyDown += delegate (object o, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                long t;
                if (!TryTime(_jump.Text, out t)) { Flash(Lang.T("זמן לא תקין. דוגמאות: 2:30, ‏1:02:30, ‏150")); return; }
                Seek(Math.Min(t, _mi.DurationMs));
                if (t < _view.ViewStart || t > _view.ViewEnd) _view.SetView(t - (_view.ViewEnd - _view.ViewStart) / 2, _view.MsPerPx);
            };
            Lbl how = Hint(Lang.T("לחיצה - הנגן עובר לשם · לחיצה כפולה - לנגן · גרירה - קטע חדש · גרירת קו - הזזה · Ctrl+Z - ביטול"));
            how.SetBounds(jl.Right + Theme.S(16), jy, Pad + W - jl.Right - Theme.S(16), jh);
            how.Align = StringAlignment.Near;
            Controls.Add(how);
            y = jy + jh + s8;

            // ---- למטה: הטבלה, ולצידה התמונה וההגדרות ----
            int sideW = Theme.S(300), gapC = Theme.S(16), mainW = W - sideW - gapC;
            int mainX = Pad + sideW + gapC;          // בעברית הטבלה מימין; MirrorLayout הופך לאנגלית
            int half = (mainW - s10) / 2;
            _modeKeep = ModeBtn(Lang.T("לשמור קטעים"), Lang.T("רק המסומנים יישמרו"), Ico.Check);
            _modeRemove = ModeBtn(Lang.T("להסיר קטעים"), Lang.T("המסומנים יוסרו, השאר יישמר"), Ico.Trash);
            _modeKeep.SetBounds(mainX + half + s10, y, half, Theme.S(46));
            _modeRemove.SetBounds(mainX, y, half, Theme.S(46));
            _modeKeep.Click += delegate { SetMode(true); };
            _modeRemove.Click += delegate { SetMode(false); };
            Controls.Add(_modeKeep); Controls.Add(_modeRemove);
            int ty = y + Theme.S(46) + s8;
            // כותרות העמודות - באותם מיקומים כמו בשורות
            string[] heads = { "", Lang.T("סוג"), Lang.T("התחלה"), "", Lang.T("סוף"), "", Lang.T("אורך"), "", "" };
            int rowsW = mainW - Theme.S(14);
            int rowsX = Lang.Rtl ? mainX + Theme.S(14) : mainX;        // לפני השיקוף: פס הגלילה בצד שמאל של הטבלה
            for (int i = 0; i < heads.Length; i++)
            {
                if (heads[i].Length == 0) continue;
                Lbl hl = new Lbl(); hl.Text = heads[i]; hl.Font = Theme.SmallBold; hl.Color = Theme.TextDim;
                hl.Align = StringAlignment.Center;             // מעל התוכן של העמודה, שגם הוא ממורכז
                int colW = Theme.S(CutRow.Cols[i]);
                // בעברית: עמודה i מתחילה מימין. הכותרות הן ילדים ישירים, ו-MirrorLayout ישקף אותן
                int cx = mainX + Theme.S(14);
                int off = 0;
                for (int k = 0; k < i; k++) off += Theme.S(CutRow.Cols[k]) + Theme.S(CutRow.Gap);
                hl.SetBounds(cx + rowsW - off - colW, ty, colW, Theme.S(18));
                Controls.Add(hl);
            }
            ty += Theme.S(20);
            _rows = new ScrollHost();
            _rows.BackColor = Theme.Panel;
            _rows.SetBounds(mainX, ty, mainW, Theme.S(140));
            Controls.Add(_rows);
            _empty = Hint(Lang.T("אין קטעים עדיין. גוררים על פס הקול, או מנגנים ולוחצים ״התחלה כאן״ ו״סוף כאן״."));
            _empty.SetBounds(mainX, ty + Theme.S(10), mainW, Theme.S(22));
            _empty.Align = StringAlignment.Center;
            Controls.Add(_empty);
            _add = new Btn(); _add.Text = Lang.T("להוסיף קטע"); _add.Icon = Ico.Plus; _add.Kind = BtnKind.Ghost; _add.Font = Theme.Small;
            int addW = Math.Max(Theme.S(130), _add.NeedWidth());
            _add.SetBounds(mainX + mainW - addW, _rows.Bottom + s8, addW, Theme.S(32));
            _add.Click += delegate { AddAtPlayhead(); };
            Controls.Add(_add);

            // הצד השני: התמונה (בסרט) או הסבר (בקובץ קול), והאפשרויות
            int sy = y;
            _pic = new VideoPreview();
            _pic.HasMedia = true;
            _pic.SetBounds(Pad, sy, sideW, sideW * 9 / 16);
            if (mi.Width > 0) { _pic.AspectW = mi.Width; _pic.AspectH = mi.Height; }
            _info = Hint("");
            _info.SetBounds(Pad, sy, sideW, Theme.S(60));
            if (_audio)
            {
                _info.Text = AudioNote(mi);
                Controls.Add(_info);
                sy = _info.Bottom + s8;
            }
            else
            {
                Controls.Add(_pic);
                if (main != null)
                {
                    Bitmap f = main.CurrentFrame();
                    if (f != null) _pic.SetFrame(f);
                }
                sy = _pic.Bottom + s8;
            }
            _split = SideToggle(Lang.T("כל קטע לקובץ נפרד"), sy, sideW); sy += Theme.S(30);
            _fast = SideToggle(Lang.T("חיתוך מהיר, בלי פגיעה באיכות"), sy, sideW); sy += Theme.S(30);
            _fast.Checked = true;
            _fast.Visible = !_audio;
            Ui.Tip.SetToolTip(_fast, Lang.T("מהיר ובלי פגיעה באיכות, אבל קטע יכול להתחיל שנייה-שתיים לפני הסימון. לדיוק מלא - לכבות (לוקח יותר זמן)."));
            // **הכתוביות הולכות עם הקובץ.** עד 0.8.6 ״לעדכן גם את הכתוביות״ הזיז אותן לזמנים של הקובץ החתוך, אבל
            // העורך נשאר על המקורי - ושמירה כתבה ליד הסרט המקורי כתוביות שלא מתאימות לו.
            _hasCues = doc != null && doc.Cues.Count > 0;
            _open = SideToggle(_hasCues ? Lang.T("לעבור לקובץ החתוך, עם הכתוביות") : Lang.T("לעבור לקובץ החתוך"), sy, sideW);
            _open.Checked = _hasCues;
            Ui.Tip.SetToolTip(_open, _hasCues
                ? Lang.T("העורך יפתח את הקובץ החדש, והכתוביות יזוזו איתו: מה שבחלק שהוסר יימחק, והשאר יתקדם. קובץ הכתוביות המקורי לא יידרס - השמירה הבאה תשאל לאן.")
                : Lang.T("העורך יפתח את הקובץ החדש - למשל כדי לתמלל אותו."));
            _split.CheckedChanged += delegate { RefreshAll(false); };
            _fast.CheckedChanged += delegate { RefreshAll(false); };

            int bottom = Math.Max(_add.Bottom, _open.Bottom) + s10;
            _summary = Label("", true, Theme.Text);
            _summary.Font = Theme.UiBold;
            int sumW = W * 11 / 20;
            _summary.SetBounds(Pad + W - sumW, bottom, sumW, Theme.S(24));
            Controls.Add(_summary);
            // לצידו: כמה מוקדם יתחיל קטע בחיתוך מהיר (פריים המפתח שלפניו, נמדד ברקע) - כמו בחלון הישן
            _kfNote = new Lbl(); _kfNote.Font = Theme.Small; _kfNote.Color = Theme.Warn; _kfNote.Align = StringAlignment.Far;
            _kfNote.SetBounds(Pad, bottom, W - sumW - s10, Theme.S(24));
            Ui.Tip.SetToolTip(_kfNote, Lang.T("חיתוך מהיר יכול להתחיל רק בנקודות מסוימות בווידאו. לדיוק מלא - לכבות את ״חיתוך מהיר״."));
            Controls.Add(_kfNote);
            Y = _summary.Bottom + Theme.S(4);
            Buttons(Lang.T("לחתוך ולשמור"), Ico.Scissors, Lang.T("סגירה"));

            // **בלי קטע שלא ביקשו.** עד 0.8.10 החלון נפתח עם ״0:00-0:30, יישמר״, ו״לחתוך ולשמור״ בלי לגעת בכלום שמר חצי
            // דקה. עכשיו ריק, וההסבר בטבלה אומר מה עושים (ואם סימנו קטע על הציר בחלון הראשי - הוא כבר כאן)
            if (_secs.Count > 0) { _keepMode = CutPlan.HasKeep(_secs); _activeId = _secs[_secs.Count - 1].Id; }
            SetMode(_keepMode, false);
            RebuildRows();
            _view.Playhead = Position();
            UpdateClock(_view.Playhead);

            _timer = new Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate { OnTick(); };
            Shown += delegate { _view.FitAll(); _timer.Start(); };
            FormClosing += delegate
            {
                _timer.Stop();
                if (_main != null) { _main.FrameShown -= OnFrame; if (_main.PlayerIsPlaying) _main.PausePlayer(); }
            };
            if (_main != null) _main.FrameShown += OnFrame;
        }

        // ---------- בנייה ----------

        /// <summary>מה קורה לקובץ קול, לפי הפורמט שלו (CutPlan.AudioWay).</summary>
        private static string AudioNote(MediaInfo mi)
        {
            string ext;
            string name = Theme.Ltr(Path.GetExtension(mi.Path).TrimStart('.').ToUpperInvariant());
            switch (CutPlan.AudioWay(mi))
            {
                case CutPlan.AudioCut.Copy:
                    return Lang.T("קובץ קול: נחתך מהר, בלי שום פגיעה באיכות, ונשמר באותו פורמט.");
                case CutPlan.AudioCut.Lossless:
                    CutPlan.AudioCodecArgs(mi, out ext);
                    return string.Equals(Path.GetExtension(mi.Path), ext, StringComparison.OrdinalIgnoreCase)
                        ? Lang.F("קובץ {0}: נחתך בדיוק, בלי שום אובדן איכות, ונשמר באותו פורמט.", name)
                        : Lang.F("קובץ {0}: נחתך בדיוק, בלי שום אובדן איכות, ונשמר כ-FLAC.", name);
                default:
                    CutPlan.AudioCodecArgs(mi, out ext);
                    return string.Equals(Path.GetExtension(mi.Path), ext, StringComparison.OrdinalIgnoreCase)
                        ? Lang.F("קובץ {0}: כדי לחתוך את הפורמט הזה בדיוק, הקול נשמר מחדש - באיכות גבוהה, באותו פורמט.", name)
                        : Lang.F("קובץ {0}: כדי לחתוך את הפורמט הזה בדיוק, הקול נשמר מחדש באיכות גבוהה, כ-{1}.",
                                 name, Theme.Ltr(ext.TrimStart('.').ToUpperInvariant()));
            }
        }

        /// <summary>זמן באלפיות: ״01:02.750״, ומעל שעה ״1:01:02.750״ - בשדות, באורך ובגרירה. בנימין (11.10): ״למה אני יכול
        /// לדייק רק עד עשירית השנייה?״ - עד 0.8.10 ‏Tc.Short, שמעגל לעשירית: ״1:02.75״ שהוקלד נשמר נכון, אבל השדה הראה ״01:02.7״.</summary>
        internal static string Precise(long ms)
        {
            if (ms < 0) ms = 0;
            long h = ms / 3600000, m = (ms / 60000) % 60, s = (ms / 1000) % 60, f = ms % 1000;
            string core = m.ToString("00", CultureInfo.InvariantCulture) + ":" + s.ToString("00", CultureInfo.InvariantCulture) + "." +
                          f.ToString("000", CultureInfo.InvariantCulture);
            return h > 0 ? h.ToString(CultureInfo.InvariantCulture) + ":" + core : core;
        }

        /// <summary>השעון: מאיות (אלפיות רצות מרצדות).</summary>
        private static string Hundredths(long ms)
        {
            string p = Precise(ms);
            return p.Substring(0, p.Length - 1);
        }

        private Btn MarkBtn(string text, string tip)
        {
            Btn b = new Btn(); b.Text = text; b.Kind = BtnKind.Subtle; b.Font = Theme.SmallBold;
            b.Width = Math.Max(Theme.S(96), b.NeedWidth());
            Ui.Tip.SetToolTip(b, tip);
            return b;
        }

        /// <summary>״התחלה כאן״ / ״סוף כאן״ (וגם I ו-O): הקצה של הקטע הפעיל עובר לנגן. **קטע חדש** כשאין קטע, וכשהנגן כבר
        /// מעבר לקטע הפעיל (״התחלה״ אחרי הסוף שלו, ״סוף״ לפני ההתחלה) - כך מסמנים כמה קטעים ברצף בזמן הניגון: התחלה, סוף,
        /// ממשיכים לשמוע, התחלה... קטע חדש מ״התחלה״ נמשך עד הקטע הבא (או עד הסוף), ומ״סוף״ - מהקטע שלפני (או מההתחלה).</summary>
        private void MarkHere(bool start)
        {
            long t = Math.Max(0, Math.Min(_mi.DurationMs, Position()));
            CutSection s = Find(_activeId);
            if (s != null && (start ? t < s.B : t > s.A))
            {
                Push();
                CutPlan.SetEdge(s, start, t, _mi.DurationMs);
                RefreshAll(true);
                return;
            }
            long a, b;
            if (start)
            {
                a = t; b = _mi.DurationMs;
                foreach (CutSection o in _secs) if (o.A > t && o.A < b) b = o.A;
            }
            else
            {
                a = 0; b = t;
                foreach (CutSection o in _secs) if (o.B < t && o.B > a) a = o.B;
            }
            if (b - a < 100) { Flash(Lang.T("אין כאן מקום לקטע חדש - הזיזו את הנגן.")); return; }
            AddSection(a, b, _keepMode);
        }

        // ---------- ביטול וחזרה ----------

        private List<CutSection> Snap()
        {
            List<CutSection> l = new List<CutSection>(_secs.Count);
            foreach (CutSection s in _secs)
            {
                CutSection c = new CutSection();
                c.Id = s.Id; c.A = s.A; c.B = s.B; c.Keep = s.Keep; c.Color = s.Color;
                l.Add(c);
            }
            return l;
        }

        /// <summary>לפני כל שינוי בקטעים.</summary>
        private void Push()
        {
            _undo.Add(Snap());
            if (_undo.Count > 200) _undo.RemoveAt(0);
            _redo.Clear();
        }

        /// <summary>חוזרים למצב - **באותה רשימה** (היא משותפת לחלון הראשי ולפס הקול).</summary>
        private void Restore(List<CutSection> st)
        {
            _secs.Clear();
            _secs.AddRange(st);
            if (Find(_activeId) == null) _activeId = _secs.Count > 0 ? _secs[_secs.Count - 1].Id : -1;
            RebuildRows();
        }

        internal void Undo()
        {
            if (_undo.Count == 0) { Flash(Lang.T("אין מה לבטל.")); return; }
            _redo.Add(Snap());
            List<CutSection> st = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            Restore(st);
        }

        internal void Redo()
        {
            if (_redo.Count == 0) return;
            _undo.Add(Snap());
            List<CutSection> st = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            Restore(st);
        }

        /// <summary>פריים אחד אחורה או קדימה (פסיק ונקודה), ובקובץ קול - עשירית. הנגן נעצר: מדייקים על תמונה עומדת.</summary>
        private void StepFrame(int dir)
        {
            if (_main != null && _main.PlayerIsPlaying) _main.PausePlayer();
            _resultMode = false;
            MediaStream v = _mi.FirstVideo();
            long step = v != null && v.Fps > 1 && v.Fps <= 120 ? (long)Math.Round(1000.0 / v.Fps) : 100;
            long t = Math.Max(0, Math.Min(_mi.DurationMs, Position() + dir * step));
            Seek(t);
            _view.Follow(t);
        }

        /// <summary>״השמעת התוצאה״: מתחילת מה שיישמר, ברצף (OnTick מדלג ועוצר). לחיצה בזמן שהיא מתנגנת - עצירה.</summary>
        private void PlayResult()
        {
            if (_main == null) return;
            if (_resultMode && _main.PlayerIsPlaying) { _main.PausePlayer(); _resultMode = false; return; }
            List<long[]> kept = CutPlan.Kept(_secs, _mi.DurationMs);
            if (kept.Count == 0) { Flash(Lang.T("אין מה לשמוע - הכול יוסר.")); return; }
            _stopAt = -1;
            _resultMode = true;
            Seek(kept[0][0]);
            if (kept[0][0] < _view.ViewStart || kept[0][0] > _view.ViewEnd) _view.ShowRange(kept[0][0], kept[kept.Count - 1][1]);
            _main.PlayPlayer();
        }

        private Btn ZoomBtn(Ico ico, string tip)
        {
            Btn b = new Btn(); b.Icon = ico; b.IconOnly = true; b.Kind = BtnKind.Ghost; b.IconSize = Theme.S(15);
            Ui.Tip.SetToolTip(b, tip);
            return b;
        }

        private Btn ModeBtn(string text, string sub, Ico ico)
        {
            Btn b = new Btn(); b.Text = text; b.Sub = sub; b.Icon = ico; b.Kind = BtnKind.Subtle; b.Radio = true; b.Font = Theme.UiBold;
            return b;
        }

        private Toggle SideToggle(string text, int y, int w)
        {
            Toggle t = new Toggle(); t.Text = text; t.Font = Theme.Small;
            t.SetBounds(Pad, y, w, Theme.S(26));
            Controls.Add(t);
            return t;
        }

        // ---------- נגן ----------

        private long Position() { return _main != null ? _main.PlayerPosition : 0; }

        private void SyncSpeed()
        {
            double v = _main != null ? _main.PlayerSpeed : 1.0;
            _speed.Text = SpeedPicker.Text(v);
            _speed.Tint = Math.Abs(v - 1.0) < 0.001 ? Color.Empty : Theme.Accent;
            _speed.Invalidate();
        }

        private void ShowSpeed()
        {
            if (_speedPick == null)
            {
                _speedPick = new SpeedPicker();
                _speedPick.Visible = false;
                Controls.Add(_speedPick);
                _speedPick.Changed += delegate
                {
                    if (_main != null) _main.PlayerSpeed = _speedPick.Value;
                    SyncSpeed();
                };
            }
            _speedPick.Value = _main != null ? _main.PlayerSpeed : 1.0;
            PopupPanel pp = new PopupPanel(_speedPick, _speedPick.PrefWidth + Theme.S(24), SpeedPicker.NeedHeight + Theme.S(24));
            pp.FormClosed += delegate
            {
                // בחזרה לחלון, כדי שהחלונית שנסגרת לא תשמיד אותו
                _speedPick.Parent = this;
                _speedPick.Visible = false;
            };
            _speedPick.Visible = true;
            pp.ShowUnder(_speed);
        }

        private void Seek(long t)
        {
            t = Math.Max(0, Math.Min(_mi.DurationMs, t));
            if (_main != null) _main.SeekPlayer(t);
            _view.Playhead = t;
            _view.Invalidate(); _map.Invalidate();
            UpdateClock(t);
        }

        private void Toggle()
        {
            if (_main == null) return;
            if (_main.PlayerIsPlaying) _main.PausePlayer();
            else _main.PlayPlayer();
        }

        private void OnFrame(Bitmap f)
        {
            if (_audio || f == null || IsDisposed) return;
            try { _pic.SetFrame(new Bitmap(f)); }
            catch { }
        }

        private string _lastClock = "";

        private void UpdateClock(long t)
        {
            string c = Theme.Ltr(Hundredths(t) + "  /  " + Hundredths(_mi.DurationMs));
            if (c != _lastClock) { _lastClock = c; _clock.Text = c; _clock.Invalidate(); }
        }

        // ---------- פריים מפתח: כמה מוקדם יתחיל קטע בחיתוך מהיר ----------

        /// <summary>תחילת חלק ← פריים המפתח שלפניה (‎-1‎ = לא נמצא).</summary>
        private readonly Dictionary<long, long> _kf = new Dictionary<long, long>();
        private List<long> _kfWant = new List<long>();
        private DateTime _kfSince = DateTime.MaxValue;
        private bool _kfBusy;

        private bool KfApplies { get { return !_audio && _fast.Checked; } }

        /// <summary>נמדד ברקע (‏ffmpeg מפענח עד 30 שניות לפני כל תחילה), אחד בכל פעם, ורק כשהקטעים נחו חצי שנייה -
        /// לא בכל פיקסל של גרירה.</summary>
        private void KfPump()
        {
            if (_kfBusy || !KfApplies || DateTime.UtcNow < _kfSince || !IsHandleCreated) return;
            foreach (long t in _kfWant)
            {
                if (_kf.ContainsKey(t)) continue;
                _kfBusy = true;
                string path = _mi.Path;
                long at = t;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    long k = Ff.NearestKeyframeBefore(path, at);
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            _kfBusy = false;
                            if (IsDisposed) return;
                            _kf[at] = k;
                            RefreshAll(false);
                        });
                    }
                    catch { }
                });
                return;
            }
        }

        /// <summary>הכי מוקדם שחלק יתחיל לפני הסימון (ms), ממה שכבר נמדד. רשימה חדשה = הקטעים זזו: מחכים שינוחו.</summary>
        private long KfLead(List<long[]> parts)
        {
            List<long> want = new List<long>();
            long worst = 0;
            foreach (long[] r in parts)
            {
                if (r[0] <= 0) continue;
                want.Add(r[0]);
                long k;
                if (_kf.TryGetValue(r[0], out k) && k >= 0) worst = Math.Max(worst, r[0] - k);
            }
            bool same = want.Count == _kfWant.Count;
            for (int i = 0; same && i < want.Count; i++) same = want[i] == _kfWant[i];
            if (!same) { _kfWant = want; _kfSince = DateTime.UtcNow.AddMilliseconds(500); }
            return worst;
        }

        private void OnTick()
        {
            KfPump();
            if (_main == null || IsDisposed) return;
            long t = Position();
            bool playing = _main.PlayerIsPlaying;
            if (playing)
            {
                CutSection stop = Find(_stopAt);
                if (_stopAt >= 0)
                {
                    if (stop == null || t >= stop.B) { _main.PausePlayer(); _stopAt = -1; if (stop != null) Seek(stop.B); }
                }
                else if (_resultMode && !CutPlan.IsKept(_secs, t))
                {
                    // ״השמעת התוצאה״: קפיצה לתחילת החלק הבא שנשאר, ובסוף - עצירה
                    long next = -1;
                    foreach (long[] r in CutPlan.Kept(_secs, _mi.DurationMs)) if (r[1] > t + 20) { next = Math.Max(r[0], t); break; }
                    if (next >= 0) _main.SeekPlayer(next); else { _main.PausePlayer(); _resultMode = false; }
                }
                _view.Follow(t);
            }
            if (_play.Icon != (playing ? Ico.Pause : Ico.Play)) { _play.Icon = playing ? Ico.Pause : Ico.Play; _play.Invalidate(); }
            bool resultOn = _resultMode && playing;
            if (_result.Checked != resultOn)
            {
                _result.Checked = resultOn;
                _result.Icon = resultOn ? Ico.Pause : Ico.Play;
                _result.Invalidate();
            }
            if (_view.Playhead != t) { _view.Playhead = t; _view.Invalidate(); _map.Invalidate(); }
            UpdateClock(t);
        }

        // ---------- קטעים ----------

        private CutSection Find(int id)
        {
            foreach (CutSection s in _secs) if (s.Id == id) return s;
            return null;
        }

        private void AddSection(long a, long b, bool keep)
        {
            Push();
            CutSection s = new CutSection();
            s.Id = _nextId++;
            s.A = Math.Max(0, Math.Min(a, b));
            s.B = Math.Min(_mi.DurationMs, Math.Max(a, b));
            s.Keep = keep;
            s.Color = CutPlan.PickColor(_secs, keep, null);
            _secs.Add(s);
            _activeId = s.Id;
            RebuildRows();
        }

        /// <summary>״להוסיף קטע״: מהמקום של הנגן, 30 שניות (או עד הסוף).</summary>
        private void AddAtPlayhead()
        {
            long len = Math.Min(30000, _mi.DurationMs);
            long a = Position(), b = a + len;
            if (b > _mi.DurationMs) { b = _mi.DurationMs; a = Math.Max(0, b - len); }
            AddSection(a, b, _keepMode);
            CutSection s = Find(_activeId);
            if (s != null && (s.A < _view.ViewStart || s.B > _view.ViewEnd)) _view.ShowRange(s.A, s.B);
            if (_rowCtl.Count > 0) _rowCtl[_rowCtl.Count - 1].FA.Box.Focus();
        }

        private void RemoveSection(CutSection s)
        {
            Push();
            _secs.Remove(s);
            if (_activeId == s.Id) _activeId = _secs.Count > 0 ? _secs[_secs.Count - 1].Id : -1;
            RebuildRows();
        }

        private void SetActive(int id)
        {
            _activeId = id;
            _view.ActiveId = id;
            foreach (CutRow r in _rowCtl) { bool a = r.Sec.Id == id; if (r.Active != a) { r.Active = a; r.Invalidate(); } }
            _view.Invalidate();
        }

        /// <summary>הכרטיס קובע את סוג הקטע הבא - ואם כל הקטעים מאותו סוג, הם מתהפכים איתו (כמו ב״חותך שמע״):
        /// מי שסימן שלושה קטעים ואז הבין ש״להסיר״ התכוון - לא צריך ללחוץ שלוש פעמים.</summary>
        private void SetMode(bool keep) { SetMode(keep, true); }

        private void SetMode(bool keep, bool flip)
        {
            if (flip && _keepMode != keep && _secs.Count > 0)
            {
                bool uniform = true;
                foreach (CutSection s in _secs) if (s.Keep != _keepMode) uniform = false;
                if (uniform)
                {
                    Push();
                    foreach (CutSection s in _secs) { s.Keep = keep; s.Color = CutPlan.PickColor(_secs, keep, s); }
                }
            }
            _keepMode = keep;
            _modeKeep.Checked = keep; _modeRemove.Checked = !keep;
            _modeKeep.Invalidate(); _modeRemove.Invalidate();
            RebuildRows();
        }

        private void RebuildRows()
        {
            _rows.SuspendLayout();
            foreach (CutRow r in _rowCtl) { _rows.Controls.Remove(r); r.Dispose(); }
            _rowCtl.Clear();
            int rh = Theme.S(36), w = _rows.Width - Theme.S(14);
            int x = Lang.Rtl ? Theme.S(14) : 0;
            for (int i = 0; i < _secs.Count; i++)
            {
                CutRow r = new CutRow(_secs[i]);
                r.SetBounds(x, i * rh, w, rh);
                Wire(r);
                _rows.Controls.Add(r);
                _rowCtl.Add(r);
            }
            _rows.Remember();
            _rows.ResumeLayout();
            _empty.Visible = _secs.Count == 0;
            // ההסבר יושב במקום הטבלה הריקה (0.8.10: החלון נפתח בלי קטעים, ו-test-layout ראה את שניהם זה על זה)
            _rows.Visible = _secs.Count > 0;
            RefreshAll(true);
            SetActive(_activeId);
        }

        private void Wire(CutRow r)
        {
            CutSection s = r.Sec;
            r.Chip.Click += delegate { SetActive(s.Id); _view.ShowRange(s.A, s.B); };
            r.Kind.Click += delegate
            {
                Push();
                s.Keep = !s.Keep;
                s.Color = CutPlan.PickColor(_secs, s.Keep, s);
                SetActive(s.Id);
                RebuildRows();
            };
            r.PinA.Click += delegate { Push(); SetActive(s.Id); CutPlan.SetEdge(s, true, Position(), _mi.DurationMs); RefreshAll(true); };
            r.PinB.Click += delegate { Push(); SetActive(s.Id); CutPlan.SetEdge(s, false, Position(), _mi.DurationMs); RefreshAll(true); };
            r.Play.Click += delegate
            {
                SetActive(s.Id);
                if (s.A < _view.ViewStart || s.A > _view.ViewEnd) _view.ShowRange(s.A, s.B);
                if (_main == null) return;
                _resultMode = false;
                _main.SeekPlayer(s.A);
                _stopAt = s.Id;
                _main.PlayPlayer();
            };
            r.Del.Click += delegate { RemoveSection(s); };
            WireField(r.FA, s, true);
            WireField(r.FB, s, false);
            r.FA.Box.Enter += delegate { SetActive(s.Id); };
            r.FB.Box.Enter += delegate { SetActive(s.Id); };
        }

        private void WireField(Field f, CutSection s, bool start)
        {
            // הערך מלפני ההקלדה - ל-Esc
            f.Box.Enter += delegate { f.Box.Tag = start ? s.A : s.B; _typedPushed = false; };
            f.Box.KeyDown += delegate (object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(f, s, start); f.Box.SelectAll(); }
                else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    long cur;
                    if (!TryTime(f.Text, out cur)) cur = start ? s.A : s.B;
                    // שנייה; Shift - עשירית; Ctrl - מאית
                    long step = (e.Control ? 10 : e.Shift ? 100 : 1000) * (e.KeyCode == Keys.Up ? 1 : -1);
                    Push();
                    CutPlan.SetEdge(s, start, cur + step, _mi.DurationMs);
                    RefreshAll(true);                  // כולל התיבה הזאת - היא תמיד מראה מה שנשמר
                    if (_main != null && !_main.PlayerIsPlaying) Seek(start ? s.A : s.B);
                }
            };
            // **משפיע תוך כדי הקלדה** (בנימין: ״אחרי ההקלדה אם לא לוחצים אנטר זה לא משפיע... הייתי רוצה שזה ישפיע
            // מיידית״, ״ואפילו ההקלדה לא נוחה״). רק ערך שלם ועקבי עם הקצה השני: ״5״ בדרך ל-״50״ כסוף של 10-20 היה הופך
            // את הקטע (SetEdge מזיז קטע הפוך) - ונשאר הפוך. התיבה עצמה לא נכתבת מחדש באמצע ההקלדה.
            f.Box.TextChanged += delegate
            {
                if (!f.Box.Focused) return;
                long t;
                if (!TryTime(f.Text, out t) || t > _mi.DurationMs) return;
                if (start ? t >= s.B : t <= s.A) return;
                if ((start ? s.A : s.B) == t) return;
                if (!_typedPushed) { Push(); _typedPushed = true; }      // הקלדה אחת = ביטול אחד
                if (start) s.A = t; else s.B = t;
                RefreshAll(false);
                if (_main != null && !_main.PlayerIsPlaying) Seek(t);
            };
            f.Box.Leave += delegate { Commit(f, s, start); };
        }

        /// <summary>Esc בתיבת זמן: מה שהיה לפני ההקלדה (היא כבר השפיעה תוך כדי).</summary>
        private bool Revert(Field f, CutSection s, bool start)
        {
            if (f.Box.Tag is long)
            {
                long was = (long)f.Box.Tag;
                if (start) s.A = was; else s.B = was;
            }
            // ההקלדה בוטלה - גם המצב שנשמר לביטול בשבילה
            if (_typedPushed && _undo.Count > 0) { _undo.RemoveAt(_undo.Count - 1); _typedPushed = false; }
            f.Text = Precise(start ? s.A : s.B);
            RefreshAll(true);
            return true;
        }

        private void Commit(Field f, CutSection s, bool start)
        {
            long t;
            string shown = Precise(start ? s.A : s.B);
            if (f.Text.Trim() == shown) return;
            if (!TryTime(f.Text, out t))
            {
                Flash(Lang.T("זמן לא תקין. דוגמאות: 2:30, ‏1:02:30, ‏150"));
                f.Text = shown;
                return;
            }
            if (t > _mi.DurationMs) Flash(Lang.T("הזמן ארוך מהקובץ - נקבע לסוף."));
            if (!_typedPushed && t != (start ? s.A : s.B)) Push();
            _typedPushed = false;
            CutPlan.SetEdge(s, start, t, _mi.DurationMs);
            RefreshAll(true);
            long edge = start ? s.A : s.B;
            if (edge < _view.ViewStart || edge > _view.ViewEnd) _view.SetView(edge - (_view.ViewEnd - _view.ViewStart) / 2, _view.MsPerPx);
        }

        /// <summary>זמן בכל צורה סבירה: 2:30, ‏02:30, ‏1:02:30, ‏150, ‏2:39.5 (וגם פסיק במקום נקודה).</summary>
        internal static bool TryTime(string s, out long ms)
        {
            ms = 0;
            string t = (s ?? "").Trim().Replace(',', '.').Replace('׳', ':').Replace('\'', ':').Replace(" ", "");
            if (t.Length == 0 || !Regex.IsMatch(t, @"^\d+(\.\d*)?$|^\d+(:\d+){1,2}(\.\d*)?$")) return false;
            ms = Tc.Parse(t);
            return true;
        }

        private void Flash(string text)
        {
            _summary.Text = text;
            _summary.Color = Theme.Warn;
            _summary.Invalidate();
            _flashUntil = DateTime.UtcNow.AddSeconds(3);
        }

        private DateTime _flashUntil = DateTime.MinValue;

        /// <summary>מעדכן את כל מה שתלוי בקטעים. <paramref name="all"/>: גם התיבה שבמיקוד (אחרי פעולה שלנו;
        /// בזמן הקלדה של המשתמש - לא).</summary>
        private void RefreshAll(bool all)
        {
            for (int i = 0; i < _rowCtl.Count; i++)
            {
                CutRow r = _rowCtl[i];
                CutSection s = r.Sec;
                r.Chip.SwatchText = (i + 1).ToString(CultureInfo.InvariantCulture);
                r.Chip.Swatch = s.Color;
                r.Kind.Text = s.Keep ? Lang.T("יישמר") : Lang.T("יוסר");
                r.Kind.Icon = s.Keep ? Ico.Check : Ico.Trash;
                r.Kind.Tint = s.Color;
                if (all || !r.FA.Box.Focused) r.FA.Text = Precise(s.A);
                if (all || !r.FB.Box.Focused) r.FB.Text = Precise(s.B);
                r.Len.Text = Precise(s.B - s.A);
                foreach (Control c in r.Controls) c.Invalidate();
            }
            bool hasKeep = CutPlan.HasKeep(_secs);
            _split.Visible = hasKeep;
            bool split = hasKeep && _split.Checked;
            _open.Visible = !split;
            string kfText = "";
            if (KfApplies && _secs.Count > 0)
            {
                List<long[]> parts = new List<long[]>();
                if (split) foreach (List<long[]> item in CutPlan.SplitItems(_secs)) parts.AddRange(item);
                else parts = CutPlan.Kept(_secs, _mi.DurationMs);
                long lead = KfLead(parts);
                if (lead > 400)
                    kfText = Lang.F("חיתוך מהיר: קטע יתחיל עד {0} שניות לפני הסימון", Theme.Ltr((lead / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)));
            }
            if (_kfNote.Text != kfText) { _kfNote.Text = kfText; _kfNote.Invalidate(); }
            if (DateTime.UtcNow > _flashUntil)
            {
                List<long[]> kept = CutPlan.Kept(_secs, _mi.DurationMs);
                string how = CutPlan.Copies(_mi, _fast.Checked) ? Lang.T("בלי פגיעה באיכות")
                    : _audio && CutPlan.AudioWay(_mi) == CutPlan.AudioCut.Lossless ? Lang.T("מדויק, בלי אובדן איכות")
                    : Lang.T("מדויק, לוקח יותר זמן");
                // **בחיתוך מהיר כל חלק מתחיל בפריים המפתח שלפניו** (4.12.2026): סימון של 4.02 שניות יצא קובץ של 6.6, והשורה הבולטת
                // הבטיחה 00:04.024 - רק האזהרה הקטנה מתחת אמרה ״עד 2.4 שניות לפני״. מה שכבר נמדד (`_kf`) נכנס לאורך
                long total = CutPlan.Total(kept), extra = 0;
                if (!split && KfApplies)
                    foreach (long[] r in kept)
                    {
                        long k;
                        if (r[0] > 0 && _kf.TryGetValue(r[0], out k) && k >= 0) extra += r[0] - k;
                    }
                _summary.Text = _secs.Count == 0 ? Lang.T("קודם מסמנים קטע.")
                    : split ? Lang.F("{0} קבצים  ·  {1}", Theme.Ltr(CutPlan.SplitItems(_secs).Count.ToString(CultureInfo.InvariantCulture)), how)
                    : extra > 400 ? Lang.F("אורך התוצאה: כ-{0} (בסימון {1})  ·  {2}", Theme.Ltr(Precise(total + extra)), Theme.Ltr(Precise(total)), how)
                    : Lang.F("אורך התוצאה: {0}  ·  {1}", Theme.Ltr(Precise(total)), how);
                _summary.Color = Theme.Text;
                _summary.Invalidate();
            }
            _view.Invalidate();
            _map.Invalidate();
        }

        // ---------- מקלדת ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            TextBox tb = ActiveControl as TextBox;
            if (tb == null && ActiveControl is Field) tb = ((Field)ActiveControl).Box;
            Control fc = FromHandle(Native.GetFocus());
            bool typing = fc is TextBox;
            if (typing)
            {
                // Esc בתיבת זמן מחזיר את הערך - לא סוגר את החלון
                if (keyData == Keys.Escape)
                {
                    foreach (CutRow r in _rowCtl)
                    {
                        if (r.FA.Box == fc) { Revert(r.FA, r.Sec, true); _view.Focus(); return true; }
                        if (r.FB.Box == fc) { Revert(r.FB, r.Sec, false); _view.Focus(); return true; }
                    }
                    if (fc == _jump.Box) { _jump.Text = ""; _view.Focus(); return true; }
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            switch (keyData)
            {
                case Keys.Space: _stopAt = -1; Toggle(); return true;
                case Keys.Left: Seek(Position() - 5000); return true;
                case Keys.Right: Seek(Position() + 5000); return true;
                case Keys.Shift | Keys.Left: Seek(Position() - 1000); return true;
                case Keys.Shift | Keys.Right: Seek(Position() + 1000); return true;
                // פריים אחורה/קדימה (בקובץ קול - עשירית), כמו בעורכי וידאו
                case Keys.Oemcomma: StepFrame(-1); return true;
                case Keys.OemPeriod: StepFrame(1); return true;
                case Keys.Home: Seek(0); _view.Follow(0); return true;
                case Keys.End: Seek(_mi.DurationMs); _view.Follow(_mi.DurationMs); return true;
                case Keys.I: MarkHere(true); return true;
                case Keys.O: MarkHere(false); return true;
                case Keys.Control | Keys.Z: Undo(); return true;
                case Keys.Control | Keys.Y:
                case Keys.Control | Keys.Shift | Keys.Z: Redo(); return true;
                case Keys.Delete:
                    {
                        CutSection s = Find(_activeId);
                        if (s != null) RemoveSection(s);
                        return true;
                    }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------- שמירה ----------

        /// <summary>עבודת חיתוך מוכנה: מה נשאר, לאן, והפקודות.</summary>
        internal sealed class CutRun
        {
            public FfJob Job;
            public List<long[]> Kept;
            public List<string> Outs;
            public bool Split;
        }

        /// <summary>למה אי אפשר לחתוך עכשיו: {כותרת, הסבר}, או null.</summary>
        internal string[] Problem()
        {
            if (_secs.Count == 0) return new string[] { Lang.T("קודם מסמנים קטע"), Lang.T("גוררים על פס הקול, או ״להוסיף קטע״.") };
            if (CutPlan.Total(CutPlan.Kept(_secs, _mi.DurationMs)) < 100)
                return new string[] { Lang.T("אין מה לשמור"), Lang.T("התוצאה ריקה: כל מה שמסומן מוסר.") };
            return null;
        }

        // SelfVisible: נכון גם לפני שהחלון מוצג (בדיקות) - Visible עונה אז false
        private bool Split { get { return SelfVisible(_split) && _split.Checked; } }

        /// <summary>בונה את העבודה ליעד שנבחר (קובץ, או תיקייה בפיצול). מחזיר null עם הודעה כשאי אפשר.</summary>
        internal CutRun Plan(string target, out string[] problem)
        {
            problem = null;
            CutRun run = new CutRun();
            bool fast = _fast.Checked;
            run.Split = Split;
            run.Kept = CutPlan.Kept(_secs, _mi.DurationMs);
            run.Outs = new List<string>();
            List<List<long[]>> items;
            string ext = Path.GetExtension(_mi.Path);
            if (run.Split)
            {
                List<int> nums = new List<int>();
                items = CutPlan.SplitItems(_secs, nums);
                string name = Path.GetFileNameWithoutExtension(_mi.Path);
                for (int i = 0; i < items.Count; i++)
                    run.Outs.Add(CutPlan.FinalPath(_mi, Path.Combine(target, name + Lang.F(" - קטע {0}", nums[i]) + ext), fast));
            }
            else
            {
                items = new List<List<long[]>> { run.Kept };
                run.Outs.Add(CutPlan.FinalPath(_mi, target, fast));
            }
            foreach (string o in run.Outs)
            {
                bool same = false;
                try { same = string.Equals(Path.GetFullPath(o), Path.GetFullPath(_mi.Path), StringComparison.OrdinalIgnoreCase); }
                catch { }
                if (same) { problem = new string[] { Lang.T("אותו קובץ"), Lang.T("אי אפשר לכתוב על קובץ המקור. בחרו שם אחר.") }; return null; }
            }
            run.Job = CutPlan.BuildJob(_mi, items, run.Outs, fast);
            return run;
        }

        /// <summary>אחרי שהעבודה הצליחה: הכתוביות זזות לזמנים של הקובץ החדש, והעורך עובר אליו.</summary>
        internal void Finish(CutRun run)
        {
            if (run.Split || !_open.Checked) return;
            if (_hasCues && _doc.Cues.Count > 0)
            {
                _doc.Push(Lang.T("חיתוך"));
                List<Cue> moved = CutPlan.MapCues(_doc.Cues, run.Kept);
                _doc.Cues.Clear();
                _doc.Cues.AddRange(moved);
                _doc.RaiseChanged();
            }
            OpenAfter = run.Outs[0];
            KeptAfter = run.Kept;
        }

        /// <summary>עם `OpenAfter`: הקטעים שנשארו (בזמני המקור) - אזורי הטשטוש עוברים לפיהם (`CutPlan.MapZones`).</summary>
        internal List<long[]> KeptAfter;

        protected override bool OnOk()
        {
            string[] problem = Problem();
            if (problem != null) { Ui.Info(this, problem[0], problem[1]); return false; }
            if (_main != null && _main.PlayerIsPlaying) _main.PausePlayer();
            bool split = Split, fast = _fast.Checked;
            string ext = Path.GetExtension(_mi.Path), name = Path.GetFileNameWithoutExtension(_mi.Path);
            string e2 = Path.GetExtension(CutPlan.FinalPath(_mi, "x" + ext, fast));
            string suggest = split ? Path.GetDirectoryName(_mi.Path)
                : name + (CutPlan.HasKeep(_secs) ? Lang.T(" - קטעים") : Lang.T(" - חתוך")) + e2;
            string target = Pick(split, suggest, e2);
            if (string.IsNullOrEmpty(target)) return false;

            CutRun run = Plan(target, out problem);
            if (run == null) { Ui.Error(this, problem[0], problem[1]); return false; }
            // קבצים שיידרסו. בקובץ אחד חלון השמירה כבר שאל - אלא אם הסיומת התחלפה בקידוד מחדש (WEBM ← MP4)
            int exist = 0;
            foreach (string o in run.Outs)
                if (File.Exists(o) && (split || !string.Equals(o, target, StringComparison.OrdinalIgnoreCase))) exist++;
            if (exist > 0)
            {
                string body = split
                    ? Lang.F("{0} מהקבצים כבר קיימים בתיקייה. להחליף אותם?", Theme.Ltr(exist.ToString(CultureInfo.InvariantCulture)))
                    : Lang.F("{0}\nכבר קיים. להחליף אותו?", Theme.FileName(Path.GetFileName(run.Outs[0])));
                if (!Ui.Confirm(this, split ? Lang.T("יש כבר קבצים בשם הזה") : Lang.T("הקובץ קיים"), body, Lang.T("להחליף"), Lang.T("ביטול")))
                    return false;
            }
            if (!ProgressDlg.Run(_main != null ? (IWin32Window)_main : this, run.Job.Title, run.Job)) return false;
            Finish(run);
            return true;
        }

        /// <summary>השם, ואם הוא תפוס - ״שם (2)״, ״שם (3)״...</summary>
        internal static string FreeName(string path)
        {
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; i < 1000; i++)
            {
                string p = Path.Combine(dir, name + " (" + i.ToString(CultureInfo.InvariantCulture) + ")" + ext);
                if (!File.Exists(p)) return p;
            }
            return path;
        }

        /// <summary>חלון הבחירה: קובץ לשמירה, או תיקייה כשכל קטע נשמר לחוד.</summary>
        private string Pick(bool split, string suggest, string ext)
        {
            // **העוזר לחץ** (ההרשאה ״מותר״): בלי ״שמירה בשם״ של ווינדוס - הוא לא רואה אותו ולא יכול ללחוץ בו. נמדד 12.10: ״תחתוך
            // את חמש השניות הראשונות״ - החלון נפתח מוכן, הלחיצה פתחה חלון שמירה, והשיחה נתקעה. שם פנוי ליד המקור
            if (AiUi.Driving)
            {
                string dir = Path.GetDirectoryName(_mi.Path);
                if (split) return dir;
                return FreeName(Path.Combine(dir, suggest));
            }
            if (split)
            {
                using (FolderBrowserDialog fd = new FolderBrowserDialog())
                {
                    fd.Description = Lang.T("לאיזו תיקייה לשמור את הקטעים?");
                    try { fd.SelectedPath = suggest; }
                    catch { }
                    return fd.ShowDialog(this) == DialogResult.OK ? fd.SelectedPath : null;
                }
            }
            using (SaveFileDialog sd = new SaveFileDialog())
            {
                sd.Filter = Lang.F("קובץ {0}|*{1}|כל הקבצים|*.*", ext.TrimStart('.').ToUpperInvariant(), ext);
                try
                {
                    sd.InitialDirectory = Path.GetDirectoryName(_mi.Path);
                    sd.FileName = suggest;
                }
                catch { }
                return sd.ShowDialog(this) == DialogResult.OK ? sd.FileName : null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) _timer.Dispose();
                if (_main != null) _main.FrameShown -= OnFrame;
            }
            base.Dispose(disposing);
        }
    }
}
