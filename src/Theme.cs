using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SubtitleStudio
{
    /// <summary>ערכת הצבעים והכלים הגרפיים של כל התוכנה.</summary>
    internal static class Theme
    {
        public static bool Dark = true;

        // רקעים
        public static Color Bg { get { return Dark ? C(0x14, 0x16, 0x1B) : C(0xF3, 0xF5, 0xF9); } }
        public static Color Panel { get { return Dark ? C(0x1B, 0x1E, 0x25) : C(0xFF, 0xFF, 0xFF); } }
        public static Color PanelAlt { get { return Dark ? C(0x21, 0x25, 0x2E) : C(0xE9, 0xED, 0xF3); } }
        public static Color Hover { get { return Dark ? C(0x2B, 0x30, 0x3B) : C(0xDF, 0xE5, 0xEE); } }
        public static Color Border { get { return Dark ? C(0x2C, 0x31, 0x3C) : C(0xD5, 0xDB, 0xE5); } }
        public static Color BorderSoft { get { return Dark ? C(0x24, 0x28, 0x31) : C(0xE4, 0xE8, 0xEF); } }

        // טקסט
        public static Color Text { get { return Dark ? C(0xE8, 0xEB, 0xF2) : C(0x16, 0x1A, 0x22); } }
        public static Color TextDim { get { return Dark ? C(0x9A, 0xA3, 0xB4) : C(0x5D, 0x66, 0x76); } }
        public static Color TextFaint { get { return Dark ? C(0x6A, 0x73, 0x85) : C(0x8C, 0x95, 0xA5); } }

        // צבעי מותג
        public static Color Accent { get { return Dark ? C(0x4C, 0x8D, 0xFF) : C(0x1F, 0x6F, 0xEB); } }
        public static Color AccentSoft { get { return Dark ? C(0x1E, 0x30, 0x4F) : C(0xDC, 0xE9, 0xFF); } }
        public static Color Good { get { return Dark ? C(0x3F, 0xC1, 0x7C) : C(0x1A, 0x9E, 0x5C); } }
        public static Color Warn { get { return Dark ? C(0xF5, 0xB1, 0x4C) : C(0xC9, 0x7A, 0x0B); } }
        public static Color Bad { get { return Dark ? C(0xF2, 0x62, 0x62) : C(0xD1, 0x3C, 0x3C); } }
        public static Color Purple { get { return Dark ? C(0xA9, 0x7B, 0xFF) : C(0x7B, 0x4C, 0xE0); } }

        // ציר הזמן
        public static Color WaveBack { get { return Dark ? C(0x11, 0x13, 0x18) : C(0xFF, 0xFF, 0xFF); } }
        public static Color Wave { get { return Dark ? C(0x39, 0x6A, 0xB5) : C(0x9C, 0xBD, 0xEC); } }
        public static Color WaveTop { get { return Dark ? C(0x5D, 0x9C, 0xF0) : C(0x6D, 0x9F, 0xE0); } }
        public static Color Ruler { get { return Dark ? C(0x1A, 0x1D, 0x24) : C(0xEE, 0xF1, 0xF6); } }

        private static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        // ---------- גופנים ----------
        private static readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();

        /// <summary>מקדם הגדלה לפי רזולוציית המסך (125% וכו').</summary>
        public static float Scale = 1f;

        /// <summary>מתאים מידה קבועה לרזולוציית המסך.</summary>
        public static int S(double v) { return (int)Math.Round(v * Scale); }

        public static Font F(float size, FontStyle style)
        {
            string key = size.ToString("0.##") + "|" + (int)style;
            Font f;
            if (_fonts.TryGetValue(key, out f)) return f;
            f = Fonts.Make(size, style);
            _fonts[key] = f;
            return f;
        }
        public static Font F(float size) { return F(size, FontStyle.Regular); }

        /// <summary>חצי-מודגש: נראה נקי ויקר יותר מבולד מלא, ומדגיש מספיק.</summary>
        public static Font Semi(float size)
        {
            string key = size.ToString("0.##") + "|semi";
            Font f;
            if (_fonts.TryGetValue(key, out f)) return f;
            f = Fonts.MakeSemi(size);
            _fonts[key] = f;
            return f;
        }

        public static Font Ui { get { return F(10.25f); } }
        public static Font UiBold { get { return Semi(10.25f); } }
        public static Font UiHeavy { get { return F(10.25f, FontStyle.Bold); } }
        public static Font Small { get { return F(8.75f); } }
        public static Font SmallBold { get { return Semi(8.75f); } }
        public static Font Title { get { return F(14f, FontStyle.Bold); } }
        public static Font Big { get { return Semi(11.5f); } }
        public static Font Mono { get { return MonoFont(9f); } }

        private static readonly Dictionary<float, Font> _mono = new Dictionary<float, Font>();
        public static Font MonoFont(float size)
        {
            Font f;
            if (_mono.TryGetValue(size, out f)) return f;
            f = new Font("Consolas", size, FontStyle.Regular, GraphicsUnit.Point);
            if (f.Name != "Consolas") f = new Font(FontFamily.GenericMonospace, size);
            _mono[size] = f;
            return f;
        }

        // ---------- ציור ----------
        /// <summary>הפלטה הנוכחית, לפי סדר קבוע - למיפוי צבעים בהחלפת ערכה.</summary>
        public static Color[] Palette()
        {
            return new Color[]
            {
                Bg, Panel, PanelAlt, Hover, Border, BorderSoft,
                Text, TextDim, TextFaint,
                Accent, AccentSoft, Good, Warn, Bad, Purple,
                WaveBack, Wave, WaveTop, Ruler
            };
        }

        private static readonly System.Reflection.BindingFlags PubInst =
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;

        /// <summary>ממיר כל צבע מהפלטה הישנה למקביל לו בחדשה, בכל עץ הפקדים.</summary>
        public static void Swap(Control c, Color[] from, Color[] to)
        {
            if (c == null) return;
            try
            {
                c.BackColor = Map(c.BackColor, from, to);
                if (!(c is Form)) c.ForeColor = Map(c.ForeColor, from, to);

                foreach (System.Reflection.FieldInfo f in c.GetType().GetFields(PubInst))
                {
                    if (f.FieldType != typeof(Color)) continue;
                    Color v = (Color)f.GetValue(c);
                    if (v.IsEmpty) continue;
                    Color n = Map(v, from, to);
                    if (n != v) f.SetValue(c, n);
                }
            }
            catch { }
            foreach (Control k in c.Controls) Swap(k, from, to);
            c.Invalidate(true);
        }

        private static Color Map(Color v, Color[] from, Color[] to)
        {
            for (int i = 0; i < from.Length && i < to.Length; i++)
                if (v.A == from[i].A && v.R == from[i].R && v.G == from[i].G && v.B == from[i].B)
                    return to[i];
            return v;
        }

        /// <summary>מרענן צבעים בכל עץ הפקדים אחרי החלפת ערכה.
        /// הפקדים מציירים את הרקע שלהם לפי BackColor, ובלי זה חצי המסך נשאר לבן.</summary>
        public static void Reapply(Control c, Color back)
        {
            if (c == null) return;
            string t = c.GetType().Name;

            if (c is TextBox)
            {
                c.BackColor = t == "TextBox" && c.Parent != null && c.Parent.GetType().Name == "Field"
                    ? PanelAlt : PanelAlt;
                c.ForeColor = Text;
                return;
            }

            Color mine = back;
            Color childBack = back;
            switch (t)
            {
                case "Card": mine = Bg; childBack = Panel; break;
                case "TimelineControl": mine = WaveBack; childBack = WaveBack; break;
                case "CueList": mine = Panel; childBack = Panel; break;
                case "HeroPanel": mine = Bg; childBack = Bg; break;
                case "VideoPreview": mine = Panel; childBack = Panel; break;
            }
            c.BackColor = mine;
            if (!(c is Form)) c.ForeColor = Text;

            foreach (Control k in c.Controls) Reapply(k, childBack);
            c.Invalidate(true);
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            // מלבן ריק או שלילי מפיל את GDI+ - מחזירים נתיב ריק
            if (r.Width <= 0.5f || r.Height <= 0.5f) return p;
            if (radius <= 0.1f) { p.AddRectangle(r); return p; }
            float d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>צל רך מתחת לכרטיס. עדיף על מסגרת דקה - נותן עומק במקום קו.</summary>
        public static void Shadow(Graphics g, RectangleF r, float radius, int layers, int strength)
        {
            if (r.Width <= 2 || r.Height <= 2) return;
            Color c = Dark ? Color.Black : C(0x2A, 0x35, 0x4A);
            for (int i = layers; i >= 1; i--)
            {
                RectangleF rr = new RectangleF(r.X - i, r.Y - i * 0.35f, r.Width + i * 2, r.Height + i * 1.6f);
                int a = strength / i;
                if (a < 1) continue;
                using (GraphicsPath p = RoundRect(rr, radius + i))
                using (Pen pen = new Pen(Color.FromArgb(a, c), 1.7f))
                    g.DrawPath(pen, p);
            }
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color color)
        {
            if (r.Width <= 0.5f || r.Height <= 0.5f) return;
            using (GraphicsPath p = RoundRect(r, radius))
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, RectangleF r, float radius, Color color, float w)
        {
            if (r.Width - w <= 0.5f || r.Height - w <= 0.5f) return;
            using (GraphicsPath p = RoundRect(new RectangleF(r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w), radius))
            using (Pen pen = new Pen(color, w))
                g.DrawPath(pen, p);
        }

        public static void Card(Graphics g, RectangleF r, float radius)
        {
            FillRound(g, r, radius, Panel);
            DrawRound(g, r, radius, BorderSoft, 1f);
        }

        private static readonly StringFormat _sfNear = MakeFormat(StringAlignment.Near, StringAlignment.Center, false);
        private static readonly StringFormat _sfCenter = MakeFormat(StringAlignment.Center, StringAlignment.Center, false);
        private static readonly StringFormat _sfFar = MakeFormat(StringAlignment.Far, StringAlignment.Center, false);
        private static readonly StringFormat _sfRtl = MakeFormat(StringAlignment.Near, StringAlignment.Center, true);

        private static StringFormat MakeFormat(StringAlignment h, StringAlignment v, bool rtl)
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.Alignment = h;
            f.LineAlignment = v;
            f.Trimming = StringTrimming.EllipsisCharacter;
            f.FormatFlags |= StringFormatFlags.NoWrap;
            if (rtl) f.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            return f;
        }

        public static StringFormat SfNear { get { return _sfNear; } }
        public static StringFormat SfCenter { get { return _sfCenter; } }
        public static StringFormat SfFar { get { return _sfFar; } }
        public static StringFormat SfRtl { get { return _sfRtl; } }

        private static readonly StringFormat _sfRtlWrap = MakeWrap(true);
        private static readonly StringFormat _sfWrap = MakeWrap(false);

        /// <summary>גלישת שורות אמיתית - לבועות טקסט ולפסקאות.</summary>
        private static StringFormat MakeWrap(bool rtl)
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.Alignment = StringAlignment.Near;
            f.LineAlignment = StringAlignment.Near;
            f.Trimming = StringTrimming.Word;
            if (rtl) f.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            return f;
        }

        public static StringFormat SfRtlWrap { get { return _sfRtlWrap; } }
        public static StringFormat SfWrap { get { return _sfWrap; } }

        private static readonly StringFormat _sfLtrEnd = MakeFormat(StringAlignment.Far, StringAlignment.Center, false);

        /// <summary>טקסט **ממשק** שמתחיל בתחילת השורה: בעברית מימין,
        /// באנגלית משמאל. זה מה שרוב הפקדים צריכים.
        ///
        /// ‏**לא** לשימוש בתוכן של המשתמש - כתובית עברית נשארת עברית גם
        /// בממשק אנגלי, ושם היעד הוא `SfRtl` או `Theme.FileName`.</summary>
        public static StringFormat SfUi { get { return Lang.Rtl ? _sfRtl : _sfNear; } }

        private static readonly StringFormat _sfRtlEnd = MakeFormat(StringAlignment.Far, StringAlignment.Center, true);

        /// <summary>טקסט ממשק בקצה הנגדי (בעברית משמאל, באנגלית מימין).
        /// עד 0.8.1 הגרסה העברית החזירה Far בלי דגל RTL - כלומר ימין.</summary>
        public static StringFormat SfUiEnd { get { return Lang.Rtl ? _sfRtlEnd : _sfLtrEnd; } }

        /// <summary>פסקת ממשק עם גלישת שורות.</summary>
        public static StringFormat SfUiWrap { get { return Lang.Rtl ? _sfRtlWrap : _sfWrap; } }

        /// <summary>**תוכן** של המשתמש (טקסט כתובית): הכיוון נקבע לפי הטקסט, לא
        /// לפי הממשק. כתובית עברית בממשק אנגלי נשארת מימין לשמאל, וכתובית
        /// אנגלית בו משמאל לימין. בממשק עברי - כמו תמיד, מימין.</summary>
        public static StringFormat SfText(string s) { return Lang.Rtl || RtlText(s) ? _sfRtl : _sfNear; }

        /// <summary>כמו `SfText`, עם גלישת שורות.</summary>
        public static StringFormat SfTextWrap(string s) { return Lang.Rtl || RtlText(s) ? _sfRtlWrap : _sfWrap; }

        /// <summary>**טקסט בפקד שממקם אותו בעצמו** (כפתור): באותו צד כמו `SfUi`, אבל הכיוון לפי הטקסט - ״לעברית״ בממשק אנגלי (0.8.34,
        /// כפתור השפה בהגדרות) נקרא מימין לשמאל וצמוד לאייקון כמו כל כפתור. בממשק עברי - `SfUi` כמו תמיד.</summary>
        public static StringFormat SfUiFor(string s) { return !Lang.Rtl && RtlText(s) ? _sfRtlEnd : SfUi; }

        /// <summary>האות החזקה הראשונה עברית או ערבית.</summary>
        public static bool RtlText(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s)
            {
                if ((c >= 0x0590 && c <= 0x08FF) || (c >= 0xFB1D && c <= 0xFDFF) || (c >= 0xFE70 && c <= 0xFEFF)) return true;
                if (char.IsLetter(c)) return false;
            }
            return false;
        }

        /// <summary>הגובה שפסקה צריכה ברוחב נתון - באותו מנוע שמצייר אותה
        /// (TextRenderer עם גלישת מילים).</summary>
        public static int TextHeight(string s, Font f, int width)
        {
            if (string.IsNullOrEmpty(s) || width <= 0) return 0;
            TextFormatFlags fl = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
            if (Lang.Rtl) fl |= TextFormatFlags.RightToLeft;
            return TextRenderer.MeasureText(s, f, new Size(width, int.MaxValue), fl).Height;
        }

        /// <summary>כיוון הממשק לפקדי ווינדוס (תיבות טקסט, טפסים).</summary>
        public static RightToLeft UiRtl { get { return Lang.Rtl ? RightToLeft.Yes : RightToLeft.No; } }

        /// <summary>**שיקוף פריסה** לממשק אנגלי.
        ///
        /// החלונות נכתבו במיקומים קבועים לימין-לשמאל: הסמל מימין, הסגירה משמאל,
        /// האישור משמאל למטה. במקום לכתוב כל חלון פעמיים, כל פקד מוזז למקום
        /// הסימטרי שלו סביב מרכז ההורה, ובתוך מיכלים פשוטים (Panel, Card,
        /// ScrollHost) - גם הילדים. פקד שמצייר את עצמו (Btn, Field...) לא נכנס
        /// פנימה: הוא אחראי לכיוון שלו בעצמו, דרך `Mir` ו-`SfUi`.
        ///
        /// בעברית - כלום. לקרוא אחרי שכל הפקדים במקומם, לפני שהחלון מוצג.</summary>
        public static void MirrorLayout(Control parent, int width)
        {
            if (Lang.Rtl || parent == null) return;
            foreach (Control c in parent.Controls)
            {
                c.Left = width - c.Right;
                if (c is Card || c is ScrollHost || c.GetType() == typeof(Panel))
                    MirrorLayout(c, c.ClientSize.Width);
            }
        }

        /// <summary>קו אופקי של פיקסל אחד, **חד**.
        ///
        /// ‏`Smooth` מפעיל `PixelOffsetMode.HighQuality`: מרכז הפיקסל ב-x.5. קו של
        /// פיקסל אחד שמצויר על מספר שלם יושב בדיוק בין שתי שורות, וכל אחת מקבלת
        /// חצי עוצמה - קו מרוח ועמום. נמדד ב-0.8.0 על המפריד שבין שורות הרשימה:
        /// שתי שורות ב-#1F232A במקום אחת ב-#242831. מילוי של מלבן בגובה פיקסל
        /// יושב בדיוק על השורה.</summary>
        public static void HLine(Graphics g, Color c, float x1, float x2, float y)
        {
            if (x2 < x1) { float t = x1; x1 = x2; x2 = t; }
            using (SolidBrush b = new SolidBrush(c))
                g.FillRectangle(b, (float)Math.Round(x1), (float)Math.Floor(y), (float)Math.Round(x2 - x1), 1f);
        }

        /// <summary>קו אנכי של פיקסל אחד (או יותר), חד - כמו `HLine`.</summary>
        public static void VLine(Graphics g, Color c, float x, float y1, float y2, int width)
        {
            if (y2 < y1) { float t = y1; y1 = y2; y2 = t; }
            using (SolidBrush b = new SolidBrush(c))
                g.FillRectangle(b, (float)Math.Floor(x - (width - 1) / 2f), (float)Math.Round(y1), width, (float)Math.Round(y2 - y1));
        }

        public static void VLine(Graphics g, Color c, float x, float y1, float y2) { VLine(g, c, x, y1, y2, 1); }

        private static readonly Dictionary<Font, float> _digitW = new Dictionary<Font, float>();

        /// <summary>רוחב הספרה הרחבה ביותר בגופן - תא אחיד לכל ספרה.</summary>
        private static float DigitWidth(Font f)
        {
            float w;
            if (_digitW.TryGetValue(f, out w)) return w;
            w = 0;
            for (char d = '0'; d <= '9'; d++)
            {
                Size s = TextRenderer.MeasureText(new string(d, 10), f, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                w = Math.Max(w, s.Width / 10f);
            }
            _digitW[f] = w;
            return w;
        }

        private static readonly Dictionary<string, float> _charW = new Dictionary<string, float>();

        /// <summary>רוחב תו בודד. נקרא בכל ציור של שעון, ולכן שמור.</summary>
        private static float CharWidth(Font f, char ch)
        {
            string key = f.Name + "|" + f.SizeInPoints + "|" + (int)f.Style + "|" + ch;
            float w;
            if (_charW.TryGetValue(key, out w)) return w;
            // עשרה עותקים לחלק לעשר: מדידה של תו בודד מוסיפה ריווח, והשעון יצא
            // ״00 : 02 . 1״ (נוסה)
            w = TextRenderer.MeasureText(new string(ch, 10), f, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width / 10f;
            _charW[key] = w;
            return w;
        }

        /// <summary>זמנים ומספרים **בגופן של הממשק**, בספרות ברוחב אחיד.
        ///
        /// עד 0.8.1 הזמנים היו ב-Consolas, גופן מכונת כתיבה, ליד גופן הממשק - שני
        /// עולמות באותה שורה. כל ספרה מצוירת במרכז תא ברוחב אחיד, כך ששעון רץ לא
        /// ״רוקד״ כשמתחלפת ספרה. ב-IBM Plex הספרות כבר אחידות (8.9 כל אחת); ב-Assistant
        /// ה-1 היה צר בפיקסל - והתא מגן גם מפני גופן כזה.
        /// תמיד משמאל לימין, גם בממשק עברי. מ-`dimFrom` והלאה - בצבע `dim`
        /// (״00:02.1 / 00:40.0״: עכשיו בהיר, האורך הכולל מעומעם).</summary>
        public static void Num(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment align, int dimFrom, Color dim)
        {
            if (string.IsNullOrEmpty(s)) return;
            // **יחידה בעברית** (0.8.34): ״1 שנ׳״ בפס של ״דהייה״ צויר אות-אות משמאל לימין - ״'נש 1״. טקסט עם אותיות עבריות
            // נכתב כמו כל טקסט, מימין לשמאל, באותו צד (`align` הוא הצד על המסך)
            if (HasRtl(s))
            {
                StringFormat sf = align == StringAlignment.Near ? _sfRtlEnd : align == StringAlignment.Far ? _sfRtl : _sfCenter;
                Str(g, s, f, c, r, sf);
                return;
            }
            float dw = DigitWidth(f);
            float[] w = new float[s.Length];
            float total = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsDigit(s[i])) w[i] = dw;
                else w[i] = CharWidth(f, s[i]);
                if (s[i] == ' ') w[i] = dw * 0.45f;
                total += w[i];
            }
            float x = align == StringAlignment.Near ? r.X : align == StringAlignment.Far ? r.Right - total : r.X + (r.Width - total) / 2f;
            int top = (int)Math.Round(r.Y), h = (int)Math.Round(r.Height);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != ' ')
                {
                    Color col = (dimFrom >= 0 && i >= dimFrom) ? dim : c;
                    Rectangle cell = new Rectangle((int)Math.Round(x) - 2, top, (int)Math.Round(w[i]) + 4, h);
                    if (col.A == 255)
                        TextRenderer.DrawText(g, s[i].ToString(), f, cell, col,
                            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.PreserveGraphicsClipping);
                    else
                        Str(g, s[i].ToString(), f, col, cell, SfCenter);
                }
                x += w[i];
            }
        }

        public static void Num(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment align)
        {
            Num(g, s, f, c, r, align, -1, c);
        }

        /// <summary>מלבן במראה.
        ///
        /// הממשק מצויר ביד, ולכן אין מי שיהפוך אותו: כל מלבן מחושב לפי
        /// עברית. במקום לכתוב כל חישוב פעמיים - מחשבים כרגיל, ועוטפים.
        /// באנגלית המלבן משתקף בתוך `outer`, ובעברית חוזר כמו שהוא.</summary>
        public static RectangleF Mir(RectangleF outer, RectangleF r)
        {
            if (Lang.Rtl) return r;
            return new RectangleF(outer.X + (outer.Right - r.Right), r.Y, r.Width, r.Height);
        }

        public static Rectangle Mir(Rectangle outer, Rectangle r)
        {
            if (Lang.Rtl) return r;
            return new Rectangle(outer.X + (outer.Right - r.Right), r.Y, r.Width, r.Height);
        }

        /// <summary>מראה של קואורדינטת X בלבד, כשהרוחב ידוע.</summary>
        public static float MirX(RectangleF outer, float x, float w)
        {
            if (Lang.Rtl) return x;
            return outer.X + (outer.Right - (x + w));
        }

        /// <summary>לבדיקות בלבד: כל טקסט של שורה אחת שצויר ונחתך בשלוש נקודות. ‏null = לא
        /// עוקבים (ברירת המחדל - המדידה עולה זמן). ‏shots.ps1 מדפיס את הרשימה לכל חלון: עד
        /// 0.8.1 תיאורים נחתכו בשתי השפות, וכל אחד נמצא רק בעין.</summary>
        internal static System.Collections.Generic.List<string> ClipLog;

        public static void Str(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf)
        {
            if (string.IsNullOrEmpty(s)) return;
            if (ClipLog != null && (sf.FormatFlags & StringFormatFlags.NoWrap) != 0 && r.Width > 4)
            {
                int need = TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue),
                                                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                if (need > r.Width + 1 && !ClipLog.Contains(s)) ClipLog.Add(s);
            }
            // מלבן נמוך מגובה הגופן גורם ל-GDI+ לא לצייר בכלל - מרחיבים סביב המרכז
            float fh = f.GetHeight(g) + 2;
            if (r.Height < fh)
            {
                float cy = r.Y + r.Height / 2f;
                r = new RectangleF(r.X, cy - fh / 2f, r.Width, fh);
            }
            bool rtl = (sf.FormatFlags & StringFormatFlags.DirectionRightToLeft) != 0;
            bool nowrap = (sf.FormatFlags & StringFormatFlags.NoWrap) != 0;
            // **ממורכז - הכיוון לפי הטקסט** (0.8.22). ״{0} כתוביות · התקרבו...״ בציר הזמן צויר משמאל לימין, והמספר
            // קפץ לקצה השני (בנימין, צילום מ-14.10). במרכז הכיוון לא מזיז את המקום - רק את סדר החלקים.
            bool flip = !rtl && sf.Alignment == StringAlignment.Center && CenterRtl(s);
            if (flip) rtl = true;
            // **ובלי אף אות מימין לשמאל - משמאל לימין, באותו מקום** (0.8.22). כתובית באנגלית בממשק עברי (סרטון של 1,430 כתוביות
            // מ-Groq) צוירה מימין לשמאל: ״.Subtitles in English, too״ - הנקודה בהתחלה. בלי עברית אין שום סיבה לכיוון הזה; הצד נשאר
            // (ימין בממשק עברי, כדי שהעמודה לא תקפוץ), רק הסדר מתוקן.
            bool unflip = rtl && !HasRtl(s);
            bool right = sf.Alignment == StringAlignment.Center ? false : (sf.Alignment == StringAlignment.Far) != rtl;
            if (unflip) rtl = false;
            // וכמה שורות - כל שורה בכיוון שלה (תשובה עברית של העוזר עם ציטוט באנגלית בשורה משלו)
            if (s.IndexOf('\n') >= 0) s = BidiLines(s, rtl);
            if (BidiLog != null)
            {
                string bad = null;
                if (!rtl && CenterRtl(s)) bad = "LTR " + s;     // בממשק אנגלי: משפט אנגלי עם ציטוט עברי - תקין
                else if (rtl && MixSuspect(s)) bad = "MIX " + s;
                if (bad != null && !BidiLog.Contains(bad)) BidiLog.Add(bad);
            }

            // טקסט אטום נצייר עם מנוע ה-GDI: חד יותר ומטפל נכון ברווחים בעברית
            if (c.A == 255)
            {
                TextFormatFlags fl = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
                if (rtl) fl |= TextFormatFlags.RightToLeft;
                if (sf.Alignment == StringAlignment.Center) fl |= TextFormatFlags.HorizontalCenter;
                else fl |= right ? TextFormatFlags.Right : TextFormatFlags.Left;
                if (nowrap)
                {
                    fl |= TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                    if (sf.LineAlignment == StringAlignment.Center) fl |= TextFormatFlags.VerticalCenter;
                }
                else fl |= TextFormatFlags.WordBreak;
                // מנוע ה-GDI מתעלם כברירת מחדל מהזזה ומחיתוך של ה-Graphics. כשפקד
                // מבקש מההורה לצייר לתוך הרקע שלו (SurfaceControl), הטקסט של ההורה
                // נחת במקום הלא נכון - כותרת החלון הופיעה בתוך כפתור (נמצא בצילום).
                fl |= TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.PreserveGraphicsClipping;
                TextRenderer.DrawText(g, s, f, Rectangle.Round(r), c, fl);
                return;
            }
            using (SolidBrush b = new SolidBrush(c))
            {
                if (!flip && !unflip) { g.DrawString(s, f, b, r, sf); return; }
                using (StringFormat f2 = (StringFormat)sf.Clone())
                {
                    if (flip) f2.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                    else
                    {
                        f2.FormatFlags &= ~StringFormatFlags.DirectionRightToLeft;
                        f2.Alignment = right ? StringAlignment.Far : StringAlignment.Near;
                    }
                    g.DrawString(s, f, b, r, f2);
                }
            }
        }

        /// <summary>לבדיקות: טקסט עברי עם חלק לטיני/מספר שמתהפך בכיוון מימין לשמאל - ״185 MB״ (נראה ״MB 185״), ״+0.5״,
        /// ״1.25×״, נתיב ״C:\...״. **ניחוש, לא האלגוריתם המלא** - מה שהוא מוצא מסתכלים עליו בעין, ועוטפים ב-`Ltr`.</summary>
        internal static bool MixSuspect(string s)
        {
            if (string.IsNullOrEmpty(s) || !HasRtl(s)) return false;
            // מספר עטוף (`Ltr`) ומיד אחריו ״%״ - מוצג ״%12״ (נבדק בציור, 1.11). ״12%״ רגיל, או ``Ltr`` סביב ״12%״ כולו - תקין
            if (System.Text.RegularExpressions.Regex.IsMatch(s, "[‬⁩]%")) return true;
            System.Text.RegularExpressions.RegexOptions o = System.Text.RegularExpressions.RegexOptions.None;
            foreach (string seg in System.Text.RegularExpressions.Regex.Split(s, "[\u202A\u202D\u2066][^\u202C\u2069]*[\u202C\u2069]"))
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(seg, @"(?<![A-Za-z][^\u0590-\u05FF]*)\d[\d.,:]*\s+[A-Za-z]", o)) return true;
                if (System.Text.RegularExpressions.Regex.IsMatch(seg, @"(^|[\s(])[+\-−]\d", o)) return true;   // ״ב-00:09״ תקין: המקף נצמד לאות
                if (System.Text.RegularExpressions.Regex.IsMatch(seg, @"\d\s?[×″]", o)) return true;
                if (System.Text.RegularExpressions.Regex.IsMatch(seg, @"[A-Za-z]:\\", o)) return true;
            }
            return false;
        }

        /// <summary>לבדיקות בלבד: ״LTR״ - טקסט עם אותיות עבריות שצויר משמאל לימין; ״MIX״ - עברית עם חלק שמתהפך (`MixSuspect`).
        /// ‏shots.ps1 ו-main-shot.ps1 מדפיסים.</summary>
        internal static System.Collections.Generic.List<string> BidiLog;

        /// <summary>**כל שורה בכיוון שלה** (0.8.22). כיוון הבסיס חל על כל הפסקאות: בתשובה עברית, שורה ״"Hello there."״ יצאה
        /// ״."Hello there"״. שורה בלי עברית בטקסט מימין לשמאל נעטפת ב-LRE…PDF, ושורה שמתחילה בעברית בטקסט משמאל לימין - ב-RLE…PDF.
        /// הסימנים ברוחב אפס; הצד של השורה לא זז.</summary>
        internal static string BidiLines(string s, bool rtl)
        {
            string[] ls = s.Split('\n');
            bool changed = false;
            for (int i = 0; i < ls.Length; i++)
            {
                string ln = ls[i].TrimEnd('\r');
                if (ln.Trim().Length == 0 || ln[0] == '\u202A' || ln[0] == '\u202B') continue;
                if (rtl && !HasRtl(ln) && HasLetterLatin(ln)) { ls[i] = "\u202A" + ln + "\u202C" + (ls[i].EndsWith("\r") ? "\r" : ""); changed = true; }
                else if (!rtl && RtlText(ln)) { ls[i] = "\u202B" + ln + "\u202C" + (ls[i].EndsWith("\r") ? "\r" : ""); changed = true; }
            }
            return changed ? string.Join("\n", ls) : s;
        }

        private static bool HasLetterLatin(string s)
        {
            foreach (char c in s) if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return true;
            return false;
        }

        /// <summary>**תיבת טקסט בכיוון של מה שכתוב בה** (0.8.22). ״Harry Potter, Rupert Grint.״ ברקע של התמלול, או שאלה באנגלית לעוזר,
        /// הוצגו בממשק העברי ״.Harry Potter, Rupert Grint״. בממשק עברי: יש אות עברית, או אין אותיות - מימין; רק לועזית - משמאל; בממשק
        /// אנגלי - לפי האות הראשונה. ריק - כיוון הממשק. **מחליפים רק כשהסוג משתנה** (ההחלפה בונה את התיבה מחדש) - והסמן חוזר למקומו.</summary>
        internal static void FitDirection(TextBox b)
        {
            if (b == null || b.IsDisposed) return;
            string s = b.Text ?? "";
            bool letters = false;
            foreach (char ch in s) if (char.IsLetter(ch)) { letters = true; break; }
            if (s.Length > 0 && !letters) return;                 // רק מספרים וסימנים - נשאר כמו שהוא
            bool rtl = s.Length == 0 ? Lang.Rtl : (Lang.Rtl ? HasRtl(s) : RtlText(s));
            RightToLeft want = rtl ? RightToLeft.Yes : RightToLeft.No;
            if (b.RightToLeft == want) return;
            int ss = b.SelectionStart, sl = b.SelectionLength;
            bool focused = b.Focused;
            b.RightToLeft = want;
            b.TextAlign = HorizontalAlignment.Left;               // בתיבה מימין לשמאל Left = תחילת השורה, כלומר ימין
            try { b.Select(Math.Min(ss, b.TextLength), sl); if (focused && !b.Focused) b.Focus(); } catch { }
        }

        /// <summary>**שדה נתיב: מימין לשמאל כששם הקובץ (הקטע האחרון) עברי**, ואחרת משמאל לימין. בשדה משמאל לימין ״שיעור לדוגמה.mp4״
        /// נראה לקורא עברי כאילו ״.mp4״ בתחילת השם (בדיקת חוויה, 2.12.2026, ממצא 18) - כך גם בחלון השמירה של ווינדוס בעברית.
        /// תיקייה עברית עם שם לועזי נקראת נכון בשני הכיוונים.</summary>
        internal static void FitPathDirection(TextBox b)
        {
            if (b == null || b.IsDisposed) return;
            string s = b.Text ?? "";
            int cut = s.LastIndexOfAny(new char[] { '\\', '/' });
            RightToLeft want = HasRtl(cut >= 0 ? s.Substring(cut + 1) : s) ? RightToLeft.Yes : RightToLeft.No;
            if (b.RightToLeft == want) return;
            int ss = b.SelectionStart, sl = b.SelectionLength;
            bool focused = b.Focused;
            b.RightToLeft = want;
            b.TextAlign = HorizontalAlignment.Left;               // בתיבה מימין לשמאל Left = תחילת השורה, כלומר ימין
            try { b.Select(Math.Min(ss, b.TextLength), sl); if (focused && !b.Focused) b.Focus(); } catch { }
        }

        /// <summary>טקסט ממורכז מימין לשמאל: בממשק עברי - כשיש בו אות עברית (גם אחרי מספר או מילה לועזית);
        /// בממשק אנגלי - כשהאות החזקה הראשונה עברית.</summary>
        internal static bool CenterRtl(string s) { return Lang.Rtl ? HasRtl(s) : RtlText(s); }

        /// <summary>יש בטקסט אות עברית או ערבית.</summary>
        internal static bool HasRtl(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s)
                if ((c >= 0x0590 && c <= 0x08FF) || (c >= 0xFB1D && c <= 0xFDFF) || (c >= 0xFE70 && c <= 0xFEFC)) return true;
            return false;
        }

        public static SizeF Measure(Graphics g, string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return SizeF.Empty;
            return g.MeasureString(s, f, 10000, StringFormat.GenericTypographic);
        }

        /// <summary>אות שימוש לפני שם: ‏<c>Pfx("ל", "גוגל")</c> ← ״לגוגל״, ו-<c>Pfx("ל", "Groq")</c>
        /// ← ״ל-Groq״. המקף נכון רק לפני מילה לועזית.
        ///
        /// **עד 0.8.0 היה מקף תמיד**, ובחלון התמלול נכתב ״הקול מהסרט יישלח ל-גוגל״.</summary>
        public static string Pfx(string letter, string name)
        {
            if (string.IsNullOrEmpty(name)) return letter;
            // באנגלית ״letter״ הוא מילה שלמה (״Connect to״): רווח, ולא מקף
            if (Lang.IsEn) return letter + " " + name;
            return letter + (IsHebrew(name[0]) ? "" : "-") + name;
        }

        public static bool IsHebrew(char c) { return c >= 'א' && c <= 'ת'; }

        /// <summary>עוטף מחרוזת טכנית (נתיב, זמן, רזולוציה) כדי שתוצג משמאל לימין בתוך טקסט עברי.</summary>
        public static string Ltr(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return "‪" + s + "‬";
        }

        /// <summary>שם קובץ או נתיב שעשוי להיות בעברית.
        ///
        /// ‏`Ltr` מכריח הקשר לטיני על כל המחרוזת, וזה נכון לנתיב באנגלית -
        /// אבל שם קובץ עברי נשבר: הסיומת ‎.mp4‎ נדחפת לתחילת השורה במקום
        /// לסופה, ונראה ״‪mp4.מחזיק אותי חזק‬״. כשיש עברית בשם, ההקשר
        /// הטבעי של הפקד (‏RTL) הוא הנכון, ואסור לכפות עליו כלום.</summary>
        public static string FileName(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            for (int i = 0; i < s.Length; i++)
                if (s[i] >= '֐' && s[i] <= '׿') return s;   // יש עברית - משאירים טבעי
            return Ltr(s);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        /// <summary>צבע קבוע לפי אינדקס - לצביעת בלוקים בציר הזמן.</summary>
        public static Color BlockColor(int i)
        {
            Color[] set = Dark
                ? new Color[] { C(0x3D, 0x6E, 0xC4), C(0x37, 0x84, 0x9B), C(0x63, 0x59, 0xB8), C(0x2F, 0x86, 0x6A), C(0x9A, 0x60, 0x38) }
                : new Color[] { C(0x74, 0xA5, 0xEE), C(0x6C, 0xBB, 0xCE), C(0x9B, 0x92, 0xE4), C(0x67, 0xBB, 0x9E), C(0xE0, 0xA9, 0x72) };
            return set[Math.Abs(i) % set.Length];
        }
    }
}
