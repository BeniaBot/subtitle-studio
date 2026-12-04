using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SubtitleStudio
{
    internal enum BtnKind { Primary, Ghost, Subtle, Danger, Tool }

    /// <summary>כפתור מצויר עם אייקון + טקסט.</summary>
    /// <summary>פקד **שקוף באמת**: הרקע שלו הוא מה שההורה מצייר מתחתיו.
    ///
    /// ב-WinForms ״שקוף״ הוא צבע רקע אחיד (BackColor). כפתור מעוגל על משטח
    /// בצבע אחר השאיר בכל פינה ריבוע קטן בצבע החלון, וכפתור שקוף על פס כותרת
    /// נראה כריבוע כהה סביב האייקון (ה-× בכל חלון, כפתורי חלון העוזר). במקום
    /// לתקן כל כפתור בנפרד: ההורה מצייר את עצמו לתוך הרקע של הפקד, והפקד מעליו.</summary>
    internal class SurfaceControl : Control
    {
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Control p = Parent;
            if (p == null) { base.OnPaintBackground(e); return; }
            System.Drawing.Drawing2D.GraphicsState st = e.Graphics.Save();
            try
            {
                e.Graphics.TranslateTransform(-Left, -Top);
                // בלי using: PaintEventArgs שנבנה מ-Graphics קיים לא אמור לשחרר אותו
                PaintEventArgs pe = new PaintEventArgs(e.Graphics, new Rectangle(Left, Top, Width, Height));
                InvokePaintBackground(p, pe);
                InvokePaint(p, pe);
            }
            catch
            {
                e.Graphics.Restore(st);
                st = e.Graphics.Save();
                using (SolidBrush b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, ClientRectangle);
            }
            finally { e.Graphics.Restore(st); }
        }
    }

    internal class Btn : SurfaceControl
    {
        public Ico Icon = Ico.None;
        public BtnKind Kind = BtnKind.Subtle;
        public float Radius = 8f;
        public bool Checkable = false;
        /// <summary>**מצייר מחדש כשמשתנה** (4.12.2026): עד כאן שדה - ``SetMode`` בחלון ההטמעה סימן כרטיס אחד ובטל את השני, ושניהם נשארו
        /// מצוירים כבחורים עד שהעכבר עבר מעליהם (ראה ``_research\subtext-handoff\UX-2026-12-02.md`` ממצא 28).</summary>
        public bool Checked
        {
            get { return _checked; }
            set { if (_checked == value) return; _checked = value; Invalidate(); }
        }
        private bool _checked;
        public Color Tint = Color.Empty;
        /// <summary>הרוחב המקורי, לפני שהפריסה מצמצמת לאייקון בלבד.</summary>
        public int PrefWidth;

        /// <summary>הרוחב שהתוכן צריך - באותו חשבון שהציור עושה (ובדיקת test-buttons
        /// בודקת): שוליים משני הצדדים, אייקון, חץ תפריט ודגימת צבע. רוחב קבוע שנמדד
        /// לעברית חתך באנגלית חמישה כפתורים.</summary>
        public int NeedWidth()
        {
            int pad = PadX >= 0 ? PadX : Theme.S(12);
            int w = pad * 2 + Theme.S(2);
            if (!IconOnly && !string.IsNullOrEmpty(Text))
                w += TextRenderer.MeasureText(Text, Sub != null ? Theme.UiBold : Font, new Size(100000, 1000),
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            if (Icon != Ico.None) w += IconSize + Theme.S(8);
            if (Menu) w += Theme.S(16);
            if (!Swatch.IsEmpty) w += Theme.S(30);
            return w;
        }
        public string Sub = null;          // שורת משנה קטנה
        public int IconSize = Theme.S(18);
        public Color Swatch = Color.Empty;
        /// <summary>טקסט קצר בתוך הדגימה (מספר), לבן.</summary>
        public string SwatchText = null;
        /// <summary>מוסיף חץ קטן שמסמן שהכפתור פותח תפריט.</summary>
        public bool Menu = false;
        public bool IconOnly = false;
        /// <summary>להצמיד את התוכן לימין גם כשהכפתור רחב ממנו. ברירת המחדל: ממורכז.</summary>
        public bool AlignRight = false;
        /// <summary>שוליים פנימיים מכל צד. ‎-1 = ברירת המחדל (12). לשבבים צרים
        /// בשורה (כמו ״‎-0.25״ בחלון ההזזה) שבהם 12 מכל צד לא משאירים מקום לכיתוב.</summary>
        public int PadX = -1;
        /// <summary>אחת מכמה אפשרויות (״צריבה״ מול ״ערוץ נפרד״): עיגול בחירה בקצה,
        /// ריק או עם נקודה. עד 0.8.1 רק הצבע הבדיל בין הנבחרת לשאר, ולא היה ברור
        /// שזו בחירה ולא שני כפתורים.</summary>
        public bool Radio = false;
        // ריחוף ולחיצה נעים בהדרגה (Surface.cs). עד 0.8.1 הם התחלפו בבת אחת.
        private readonly Tween _hot, _press;

        public Btn()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(34);
            Font = Theme.Ui;
            Cursor = Cursors.Hand;
            _hot = new Tween(this);
            _press = new Tween(this);
            _press.Ms = 90;
        }

        protected override void OnMouseEnter(EventArgs e) { _hot.To(1); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot.To(0); _press.To(0); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) _press.To(1); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _press.To(0); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _hot.Snap(0); _press.Snap(0); } Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnClick(EventArgs e)
        {
            if (Checkable) { Checked = !Checked; Invalidate(); }
            base.OnClick(e);
        }

        /// <summary>לחיצה מהקוד - כמו של המשתמש (העוזר, `AiUi`). כפתור כבוי או מוסתר לא נלחץ.</summary>
        internal bool PerformClick()
        {
            if (!Enabled || !Visible) return false;
            OnClick(EventArgs.Empty);
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            RectangleF r = new RectangleF(0, 0, Width, Height);

            Color accent = Tint == Color.Empty ? Theme.Accent : Tint;
            Color fg;
            float hot = Enabled ? _hot.Eased : 0f;
            float press = Enabled ? _press.Eased : 0f;

            // **הרקע: משטח עם עומק, לא מלבן בצבע אחד** (Surface.cs). מילוי מדורג
            // וקו מתאר בהיר למעלה וכהה למטה - כאילו האור בא מלמעלה.
            switch (Kind)
            {
                case BtnKind.Primary:
                case BtnKind.Danger:
                    {
                        Color c = Kind == BtnKind.Danger ? Theme.Bad : accent;
                        if (!Enabled) c = Theme.Mix(c, Theme.Bg, 0.55f);
                        Surface.Accent(g, r, Radius, c, hot, press);
                        fg = Enabled ? Color.White : Theme.Mix(Color.White, Theme.Bg, 0.45f);
                        break;
                    }
                case BtnKind.Ghost:
                    // כפתור משני (״ביטול״): הצורה תמיד שם, המילוי מתמלא בריחוף
                    Surface.Raised(g, r, Radius, Theme.PanelAlt, hot, press, 0.45f + 0.55f * hot, Enabled ? 1f : 0.5f);
                    fg = Theme.Text;
                    break;
                case BtnKind.Tool:
                    if (Checked) CheckedFace(g, r, accent);
                    // שקוף במנוחה; המשטח מופיע בהדרגה מתחת לעכבר
                    else Surface.Raised(g, r, Radius, Theme.PanelAlt, hot, press, hot, hot);
                    // כפתור כלי עם גוון משלו (למשל ה-AI) - הצבע הוא סימן ההיכר שלו
                    if (Checked || Tint != Color.Empty) fg = accent;
                    else fg = Theme.Mix(Theme.TextDim, Theme.Text, 0.72f + 0.28f * hot);
                    break;
                default:
                    if (Checked) { CheckedFace(g, r, accent); fg = accent; }
                    else
                    {
                        Color fill = Enabled ? Theme.PanelAlt : Theme.Mix(Theme.PanelAlt, Theme.Bg, 0.5f);
                        Surface.Raised(g, r, Radius, fill, hot, press, Enabled ? 1f : 0.8f, Enabled ? 1f : 0.55f);
                        fg = Theme.Text;
                    }
                    break;
            }
            if (!Enabled) fg = Theme.TextFaint;

            bool hasText = !IconOnly && !string.IsNullOrEmpty(Text);
            float pad = hasText ? (PadX >= 0 ? PadX : Theme.S(12)) : 0;
            float menuW = Menu && hasText ? Theme.S(16) : 0;
            if (Swatch != Color.Empty)
            {
                float sw = Theme.S(22);
                // דגימה בלי טקסט לידה (מספר הקטע בחלון החיתוך) - ממורכזת, והמספר בתוכה
                float sx = hasText ? Width - pad - sw : (Width - sw) / 2f;
                RectangleF sr = Theme.Mir(r, new RectangleF(sx, (Height - sw) / 2f, sw, sw));
                Theme.FillRound(g, sr, Theme.S(5), Swatch);
                Theme.DrawRound(g, sr, Theme.S(5), Theme.Mix(Swatch, Theme.Text, 0.5f), 1f);
                if (!string.IsNullOrEmpty(SwatchText)) Theme.Str(g, SwatchText, Theme.SmallBold, Color.White, sr, Theme.SfCenter);
                if (hasText)
                {
                    RectangleF tr2 = Theme.Mir(r, new RectangleF(pad, 0, Width - pad * 2 - sw - Theme.S(8), Height));
                    Theme.Str(g, Text, Font, fg, tr2, Theme.SfUiFor(Text));
                }
                return;
            }
            // **ממורכז או צמוד לימין.** עד 0.7.2 כל כפתור הצמיד את התוכן לימין, וכל
            // כפתור שרחב מהתוכן שלו נראה עקום: ב״ביטול״ נשארו 94 פיקסלים משמאל
            // מול 15 מימין, בכל חלון. צמוד לימין נשאר רק מה שמתנהג כמו שורה
            // ברשימה ולא כמו כפתור: כרטיס עם שורת הסבר, שורת קישור (Tool),
            // ודגימת צבע.
            // **כפתור תפריט ממורכז גם הוא, והחץ צמוד לכיתוב.** עד 0.8.1 החץ ישב
            // בקצה השני, ובסרגל העליון (״כתוביות ▾״) נשאר חור באמצע הכפתור.
            float right = Width - pad;
            float chevX = Theme.S(8);
            if (hasText && Sub == null && Kind != BtnKind.Tool && !AlignRight)
            {
                float iconW = Icon != Ico.None ? IconSize + Theme.S(8) : 0;
                // אותו מנוע שמצייר (Theme.Str: טקסט אטום דרך TextRenderer). המדידה של
                // GDI+ בולעת רווחים בעברית, והגוש היה יוצא מוזז.
                float textW = fg.A == 255
                    ? TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue),
                                               TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width
                    : Theme.Measure(g, Text, Font).Width;
                float chevW = menuW > 0 ? menuW + Theme.S(6) : 0;
                float group = iconW + textW + chevW;
                if (group <= Width - pad * 2)
                {
                    right = (Width + group) / 2f;
                    if (menuW > 0) chevX = right - iconW - textW - Theme.S(6) - menuW;
                }
            }
            if (menuW > 0)
                Icons.Draw(g, Ico.ChevronDown, Theme.Mir(r, new RectangleF(chevX, (Height - menuW) / 2f, menuW, menuW)),
                    Theme.Mix(fg, Theme.Bg, 0.25f), 2f);

            // בכרטיס עם שורת הסבר: שתי השורות כגוש אחד, ממורכז לגובה
            float subTop = (Height - Theme.S(36)) / 2f;
            if (Icon != Ico.None)
            {
                float isz = IconSize;
                // מחושב בעברית (אייקון בימין) ומשתקף באנגלית לצד השני
                float ix = hasText ? right - isz : (Width - isz) / 2f;
                float iy = (Height - isz) / 2f;
                if (Sub != null) iy = subTop + Theme.S(1);
                Icons.Draw(g, Icon, Theme.Mir(r, new RectangleF(ix, iy, isz, isz)), fg, 1.9f);
            }

            if (hasText)
            {
                float textRight = Icon != Ico.None ? right - IconSize - Theme.S(8) : right;
                float left = pad + menuW;
                if (Radio)
                {
                    float d = Theme.S(18);
                    RectangleF rc = Theme.Mir(r, new RectangleF(pad, (float)Math.Round((Height - d) / 2f), d, d));
                    using (Pen p = new Pen(Checked ? accent : Theme.Mix(Theme.TextFaint, Theme.Text, 0.25f * hot), Checked ? 2f : 1.5f))
                        g.DrawEllipse(p, rc.X + 1, rc.Y + 1, rc.Width - 2, rc.Height - 2);
                    if (Checked)
                    {
                        float dot = Theme.S(8);
                        using (SolidBrush b = new SolidBrush(accent))
                            g.FillEllipse(b, rc.X + (d - dot) / 2f, rc.Y + (d - dot) / 2f, dot, dot);
                    }
                    left += d + Theme.S(10);
                }
                RectangleF tr = new RectangleF(left, 0, textRight - left, Height);
                if (Sub != null)
                {
                    Theme.Str(g, Text, Theme.UiBold, fg, Theme.Mir(r, new RectangleF(tr.X, subTop, tr.Width, Theme.S(19))), Theme.SfUiFor(Text));
                    Theme.Str(g, Sub, Theme.Small, Theme.Mix(fg, Theme.Bg, 0.35f),
                        Theme.Mir(r, new RectangleF(tr.X, subTop + Theme.S(19), tr.Width, Theme.S(17))), Theme.SfUi);
                }
                else Theme.Str(g, Text, Font, fg, Theme.Mir(r, tr), Theme.SfUiFor(Text));
            }

            // מי שמגיע במקלדת רואה איפה הוא. בלחיצת עכבר ווינדוס מסתיר את זה בעצמו.
            if (Focused && ShowFocusCues && Enabled) Surface.FocusRing(g, r, Radius, accent);
        }

        /// <summary>מצב נבחר (מתג בסרגל, בחירה בקבוצה): מילוי בגוון ההדגשה וקו בצבעו.</summary>
        private void CheckedFace(Graphics g, RectangleF r, Color accent)
        {
            Surface.Fill(g, r, Radius, Theme.Mix(Theme.AccentSoft, accent, 0.10f), Theme.AccentSoft);
            Surface.Rim(g, r, Radius, Theme.Mix(accent, Theme.AccentSoft, 0.25f), Theme.Mix(accent, Theme.AccentSoft, 0.45f));
        }
    }

    /// <summary>פאנל מעוגל עם רקע כרטיס.</summary>
    internal class Card : Panel
    {
        public float Radius = 12f;
        public bool Outlined = true;
        public Color Fill = Color.Empty;
        public string Caption = null;
        public Ico CaptionIcon = Ico.None;
        public int HeaderH = 0;
        /// <summary>קו מפריד בתוך הכרטיס (לשני חלקים באותו אזור). 0 = אין.</summary>
        public int SepY = 0;
        /// <summary>מסגרת של שדה קלט שהכרטיס מצייר מאחורי תיבת טקסט חשופה
        /// (טקסט הכתובית בעורך). ריק = אין.</summary>
        public Rectangle FieldRect = Rectangle.Empty;
        public bool FieldFocused = false;

        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Theme.Bg)) e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            using (SolidBrush b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, ClientRectangle);
            int pad = Theme.S(3);
            RectangleF r = new RectangleF(pad, pad, Width - 1 - pad * 2, Height - 1 - pad * 2);
            Theme.Shadow(g, r, Radius, Theme.S(3), Theme.Dark ? 46 : 26);
            // קו מתאר מואר מלמעלה. עד 0.8.1 הקו היה BorderSoft - כמעט בצבע הכרטיס,
            // והכרטיס כמעט לא נבדל מהרקע. **המילוי נשאר אחיד בכוונה:** תוויות
            // וכפתורים בתוך הכרטיס צובעים את הרקע שלהם בצבע אחד, ועל מילוי מדורג
            // כל אחד מהם בלט כטלאי (נוסה ונראה בצילום).
            Theme.FillRound(g, r, Radius, Fill == Color.Empty ? Theme.Panel : Fill);
            if (Outlined)
            {
                if (Theme.Dark)
                    Surface.Rim(g, r, Radius, Color.FromArgb(24, 255, 255, 255), Color.FromArgb(9, 255, 255, 255));
                else
                    Surface.Rim(g, r, Radius, Color.FromArgb(20, 0, 0, 0), Color.FromArgb(34, 0, 0, 0));
            }
            if (HeaderH > 0)
            {
                int m = Theme.S(15), ic = Theme.S(18);
                float tx = Width - m;
                RectangleF all = new RectangleF(0, 0, Width, Height);
                if (CaptionIcon != Ico.None)
                {
                    Icons.Draw(g, CaptionIcon, Theme.Mir(all, new RectangleF(tx - ic, HeaderH / 2f - ic / 2f, ic, ic)), Theme.TextDim, 1.9f);
                    tx -= ic + Theme.S(8);
                }
                if (!string.IsNullOrEmpty(Caption))
                    Theme.Str(g, Caption, Theme.UiBold, Theme.Text, Theme.Mir(all, new RectangleF(m, 0, tx - m, HeaderH)), Theme.SfUi);
                Theme.HLine(g, Theme.BorderSoft, m, Width - m, HeaderH - 1);
            }
            else if (!string.IsNullOrEmpty(Caption))
                Theme.Str(g, Caption, Theme.SmallBold, Theme.TextDim,
                    new RectangleF(Theme.S(13), Theme.S(6), Width - Theme.S(26), Theme.S(20)), Theme.SfUi);

            if (!FieldRect.IsEmpty)
                Surface.Inset(g, FieldRect, Theme.S(8), Theme.PanelAlt, FieldFocused, 0f);

            if (SepY > 0 && SepY < Height - pad)
                Theme.HLine(g, Theme.BorderSoft, Theme.S(14), Width - Theme.S(14), SepY);
        }
    }

    /// <summary>מתג הפעלה/כיבוי.</summary>
    internal class Toggle : SurfaceControl
    {
        private bool _on;
        public event EventHandler CheckedChanged;
        public bool Checked
        {
            get { return _on; }
            set { if (_on != value) { _on = value; _pos.To(value ? 1f : 0f); Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        }

        // הידית מחליקה והמסילה מתמלאת בהדרגה, במקום לקפוץ
        private readonly Tween _pos, _hot;

        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(Theme.S(180), Theme.S(26));
            Cursor = Cursors.Hand;
            Font = Theme.Ui;
            _pos = new Tween(this);
            _pos.Ms = 170;
            _hot = new Tween(this);
        }

        protected override void OnMouseEnter(EventArgs e) { _hot.To(1); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot.To(0); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            float h = Theme.S(20), w = Theme.S(36);
            float x = Width - w, y = (float)Math.Round((Height - h) / 2);
            float t = _pos.Eased, hot = Enabled ? _hot.Eased : 0f;
            RectangleF all = new RectangleF(0, 0, Width, Height);
            RectangleF track = Theme.Mir(all, new RectangleF(x, y, w, h));
            x = track.X;
            // המסילה: כבויה - שקועה ואפורה; דלוקה - בצבע ההדגשה, עם מילוי מדורג
            Color off = Theme.Mix(Theme.PanelAlt, Theme.Border, 0.6f);
            Color on = Theme.Accent;
            Color c = Theme.Mix(off, on, t);
            if (!Enabled) c = Theme.Mix(c, Theme.Bg, 0.5f);
            Surface.Fill(g, track, h / 2, Theme.Mix(c, Color.White, 0.08f * t), Theme.Mix(c, Color.Black, 0.05f));
            Surface.Rim(g, track, h / 2, Theme.Mix(c, Color.Black, 0.30f), Theme.Mix(c, Color.White, 0.12f));
            // הידית: לבנה, עם צל רך, וגדלה מעט בריחוף
            float kn = h - Theme.S(6) + hot * Theme.S(2);
            float x0 = x + Theme.S(3), x1 = x + w - Theme.S(3) - (h - Theme.S(6));
            float kx = x0 + (x1 - x0) * t - (kn - (h - Theme.S(6))) / 2f;
            float ky = y + (h - kn) / 2f;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(Theme.Dark ? 90 : 45, 0, 0, 0)))
                g.FillEllipse(sh, kx - 0.5f, ky + 1f, kn + 1f, kn + 1f);
            using (SolidBrush b = new SolidBrush(Enabled ? Color.White : Theme.Mix(Color.White, Theme.Bg, 0.4f))) g.FillEllipse(b, kx, ky, kn, kn);
            Theme.Str(g, Text, Font, Enabled ? Theme.Text : Theme.TextFaint,
                Theme.Mir(all, new RectangleF(0, 0, Width - w - Theme.S(10), Height)), Theme.SfUi);
        }
    }

    /// <summary>סליידר ערכים.</summary>
    internal class Slider : SurfaceControl
    {
        public double Min = 0, Max = 100, Value = 50, Step = 1;
        public string Suffix = "";
        public bool ShowValue = true;
        /// <summary>איך להציג את הערך (null - המספר והסיומת). למהירות: הערך הוא לוגריתם, והתצוגה ״1.25×״.</summary>
        public Func<double, string> Format;
        /// <summary>סימון קטן על המסילה בערך הזה (NaN - בלי). למהירות: הרגילה, באמצע.</summary>
        public double Mark = double.NaN;
        /// <summary>אפשר להקליד ערך: המספר שבצד מצויר כשדה, לחיצה עליו פותחת תיבה, Enter מאשר ו-Esc מבטל. בנימין
        /// (9.10): ״מלבד הגרירה... שיהיה ניתן להקליד ידנית בדיוק את הגודל המבוקש״ - בגרירה ״התאמה לגודל״ זזה בצעדים
        /// של 5, ו-16 מגה (המגבלה של וואטסאפ) לא היה אפשרי.</summary>
        public bool Editable;
        /// <summary>גבולות להקלדה (NaN - כמו בגרירה). ההקלדה לא מעוגלת לצעד.</summary>
        public double TypeMin = double.NaN, TypeMax = double.NaN;
        /// <summary>מה מופיע בתיבה כשמתחילים להקליד (null - המספר). ומטקסט לערך (null - מספר; NaN - לא תקין).
        /// למהירות: בתיבה ״1.25״, והערך הוא הלוגריתם שלו.</summary>
        public Func<double, string> EditText;
        public Func<string, double> Parse;
        private TextBox _box;
        private bool _committing, _filling;
        private double _orig;
        public event EventHandler ValueChanged;
        private bool _drag;
        private readonly Tween _hot;

        public Slider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(28);
            Font = Theme.Small;
            _hot = new Tween(this);
        }

        protected override void OnMouseEnter(EventArgs e) { _hot.To(1); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { if (!_drag) _hot.To(0); base.OnMouseLeave(e); }

        // שדה להקלדה - קצת רחב יותר, שיכנס גם ״50000 MB״
        private int LabelW { get { return ShowValue ? Theme.S(Editable ? 70 : 54) : 0; } }

        private void SetFromX(int x)
        {
            float w = Width - LabelW - Theme.S(12);
            double t = (x - Theme.S(6)) / (double)Math.Max(1, w);
            if (t < 0) t = 0; if (t > 1) t = 1;
            double v = Min + t * (Max - Min);
            if (Step > 0) v = Math.Round(v / Step) * Step;
            if (Math.Abs(v - Value) > 1e-9)
            {
                Value = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        private bool OnLabel(int x) { return ShowValue && x >= Width - LabelW - Theme.S(4); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            // לחיצה על המספר לא גוררת: עד 0.8.9 היא הקפיצה את הערך לסוף הפס
            if (OnLabel(e.X)) { if (Editable) BeginEdit(); base.OnMouseDown(e); return; }
            _drag = true; SetFromX(e.X); base.OnMouseDown(e);
        }

        private Rectangle LabelRect
        {
            get { int h = Math.Min(Height, Theme.S(24)); return new Rectangle(Width - LabelW, (Height - h) / 2, LabelW - 1, h); }
        }

        /// <summary>פותח את תיבת ההקלדה על המספר.</summary>
        internal void BeginEdit()
        {
            if (_box == null)
            {
                _box = new TextBox();
                _box.BorderStyle = BorderStyle.None;
                _box.TextAlign = HorizontalAlignment.Center;
                _box.RightToLeft = RightToLeft.No;
                _box.KeyDown += delegate (object o, KeyEventArgs ke)
                {
                    if (ke.KeyCode == Keys.Enter) { ke.SuppressKeyPress = true; Commit(true); }
                    else if (ke.KeyCode == Keys.Escape) { ke.SuppressKeyPress = true; Commit(false); }
                };
                _box.LostFocus += delegate { Commit(true); };
                // **משפיע תוך כדי הקלדה** (בנימין, 11.10: ״אחרי ההקלדה אם לא לוחצים אנטר זה לא משפיע... הייתי רוצה שזה
                // ישפיע מיידית״). עד אז רק Enter או יציאה מהתיבה - ולחיצה על ״הפעלה״ לא מוציאה ממנה, אז הכלי רץ על
                // הערך הקודם. מספר שעוד לא שלם (״1״ בדרך ל-16) משפיע גם הוא; Esc מחזיר את מה שהיה לפני ההקלדה.
                _box.TextChanged += delegate { if (!_filling) Apply(_box.Text); };
                Controls.Add(_box);
            }
            _box.BackColor = Theme.PanelAlt;
            _box.ForeColor = Theme.Text;
            _box.Font = Theme.SmallBold;
            Rectangle r = LabelRect;
            int bh = _box.PreferredHeight;
            _box.SetBounds(r.X + Theme.S(4), r.Y + (r.Height - bh) / 2, r.Width - Theme.S(8), bh);
            _orig = Value;
            _filling = true;
            _box.Text = EditText != null ? EditText(Value) : Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            _filling = false;
            _box.Visible = true;
            _box.Focus();
            _box.SelectAll();
            Invalidate();
        }

        /// <summary>טקסט לערך: מספר בכל צורה סבירה (״16״, ״16.5״, ״16,5״, ״16 MB״).</summary>
        internal static double ParseNumber(string t)
        {
            t = (t ?? "").Trim().Replace(',', '.');
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (char c in t) { if (char.IsDigit(c) || c == '.' || (c == '-' && sb.Length == 0)) sb.Append(c); else if (sb.Length > 0) break; }
            double v;
            return double.TryParse(sb.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : double.NaN;
        }

        /// <summary>טקסט שהוקלד ← הערך (אם הוא מספר), בתוך גבולות ההקלדה.</summary>
        private void Apply(string text)
        {
            double v = Parse != null ? Parse(text) : ParseNumber(text);
            if (double.IsNaN(v) || double.IsInfinity(v)) return;
            double lo = double.IsNaN(TypeMin) ? Min : TypeMin, hi = double.IsNaN(TypeMax) ? Max : TypeMax;
            if (v < lo) v = lo;
            if (v > hi) v = hi;
            SetValue(v);
        }

        /// <summary>ערך מהקוד, בגבולות של הקלדה - ומודיע כמו שינוי של המשתמש (העוזר, `AiUi`).</summary>
        internal void SetFromCode(double v)
        {
            double lo = double.IsNaN(TypeMin) ? Min : TypeMin, hi = double.IsNaN(TypeMax) ? Max : TypeMax;
            if (v < lo) v = lo;
            if (v > hi) v = hi;
            SetValue(v);
        }

        private void SetValue(double v)
        {
            if (Math.Abs(v - Value) <= 1e-9) return;
            Value = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        /// <summary>סוגר את התיבה. <paramref name="apply"/>: הערך שהוקלד נשאר (הוא כבר הוחל תוך כדי); אחרת - מה שהיה.</summary>
        private void Commit(bool apply)
        {
            if (_box == null || !_box.Visible || _committing) return;
            _committing = true;
            try
            {
                if (apply) Apply(_box.Text);
                else SetValue(_orig);
                _box.Visible = false;
                Invalidate();
            }
            finally { _committing = false; }
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (_drag) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            _drag = false;
            if (!ClientRectangle.Contains(e.Location)) _hot.To(0);
            base.OnMouseUp(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            double v = Value + (e.Delta > 0 ? Step : -Step);
            if (v < Min) v = Min; if (v > Max) v = Max;
            if (v != Value) { Value = v; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            float w = Width - LabelW - Theme.S(12);
            float cy = Height / 2f;
            float hot = Math.Max(_hot.Eased, _drag ? 1f : 0f);
            float th = Theme.S(6), kr = Theme.S(7) + hot * Theme.S(1.5), x0 = Theme.S(6);
            float t = (float)((Value - Min) / Math.Max(1e-9, Max - Min));
            if (t < 0) t = 0;
            if (t > 1) t = 1;                       // ערך שהוקלד מעבר לטווח הגרירה - הידית בקצה
            // מסילה שקועה, ומילוי בצבע ההדגשה עם גוון בהיר למעלה
            RectangleF track = new RectangleF(x0, (float)Math.Round(cy - th / 2), w, th);
            Color rail = Theme.Mix(Theme.PanelAlt, Theme.Border, 0.7f);
            Theme.FillRound(g, track, th / 2, rail);
            Surface.Rim(g, track, th / 2, Theme.Mix(rail, Color.Black, 0.30f), Theme.Mix(rail, Color.White, 0.08f));
            if (w * t >= 1)
                Surface.Fill(g, new RectangleF(track.X, track.Y, w * t, th), th / 2,
                    Theme.Mix(Theme.Accent, Color.White, 0.14f), Theme.Accent);
            // הידית: לבנה עם צל רך וטבעת בצבע ההדגשה; גדלה בריחוף ובגרירה
            if (!double.IsNaN(Mark) && Max > Min)
            {
                float mx = x0 + w * (float)((Mark - Min) / (Max - Min));
                using (Pen mp = new Pen(Theme.TextFaint, Math.Max(1f, Theme.S(1.5f))))
                    g.DrawLine(mp, mx, cy - th / 2 - Theme.S(5), mx, cy + th / 2 + Theme.S(5));
            }
            float kx = x0 + w * t;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(Theme.Dark ? 90 : 40, 0, 0, 0)))
                g.FillEllipse(sh, kx - kr - 0.5f, cy - kr + 1f, kr * 2 + 1f, kr * 2 + 1f);
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, kx - kr, cy - kr, kr * 2, kr * 2);
            using (Pen p = new Pen(Theme.Accent, 2)) g.DrawEllipse(p, kx - kr + 1, cy - kr + 1, kr * 2 - 2, kr * 2 - 2);
            if (ShowValue && Editable)
            {
                // נראה כמו שדה: מסגרת עדינה, ובריחוף - מודגשת
                Rectangle lr = LabelRect;
                Theme.FillRound(g, lr, Theme.S(6), Theme.PanelAlt);
                Theme.DrawRound(g, lr, Theme.S(6), _hot.Eased > 0.5f ? Theme.Accent : Theme.Border, 1f);
            }
            if (ShowValue && (_box == null || !_box.Visible))
            {
                // ספרות אחידות בגופן הממשק - אבל סיומת עברית (״שנ׳״) מצוירת תו אחר תו
                // משמאל לימין ויוצאת הפוכה, ולכן היא נשארת בדרך הרגילה
                bool heb = false;
                foreach (char ch in Suffix ?? "") if (Theme.IsHebrew(ch)) heb = true;
                RectangleF vr = new RectangleF(Width - LabelW - 2, 0, LabelW, Height);
                if (Editable)
                {
                    // בתוך השדה - באמצע, ובצבע של טקסט שאפשר לערוך
                    Rectangle lr = LabelRect;
                    Theme.Num(g, Format != null ? Format(Value) : Value.ToString("0.##") + Suffix, Theme.SmallBold, Theme.Text,
                              new RectangleF(lr.X, 0, lr.Width, Height), StringAlignment.Center);
                }
                else if (Format != null) Theme.Num(g, Format(Value), Theme.SmallBold, Theme.TextDim, vr, StringAlignment.Far);
                else if (heb) Theme.Str(g, Theme.Ltr(Value.ToString("0.##") + Suffix), Theme.SmallBold, Theme.TextDim, vr, Theme.SfFar);
                else Theme.Num(g, Value.ToString("0.##") + Suffix, Theme.SmallBold, Theme.TextDim, vr, StringAlignment.Far);
            }
        }
    }

    /// <summary>מהירות ניגון: פס גרירה שהמהירות הרגילה באמצע שלו (סולם לוגריתמי, 0.25-4), ושורת כפתורים למהירויות
    /// הנפוצות. בחלון הראשי ובחלון החיתוך. **עד 0.8.9** - תפריט של שש מהירויות (0.5 עד 2), והחלון של החיתוך לא הציג
    /// מהירות בכלל: הוא ניגן במהירות של החלון הראשי, ובנימין נתקע שם עם ״פי 2״ בלי דרך לשנות.</summary>
    internal class SpeedPicker : SurfaceControl
    {
        public const double MinSpeed = 0.25, MaxSpeed = 4.0;
        public static readonly double[] Quick = new double[] { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 };
        private readonly Slider _slider = new Slider();
        private readonly System.Collections.Generic.List<Btn> _quick = new System.Collections.Generic.List<Btn>();
        private readonly Timer _settle = new Timer();
        private double _value = 1.0;
        private bool _quiet;
        public event EventHandler Changed;

        public SpeedPicker()
        {
            _slider.Min = -2; _slider.Max = 2; _slider.Step = 0.01; _slider.Value = 0; _slider.Mark = 0;
            _slider.Format = delegate (double v) { return Plain(Snap(Math.Pow(2, v))); };
            // אפשר להקליד מהירות מדויקת: בתיבה ״1.25״, ונשמר הלוגריתם שלה
            _slider.Editable = true;
            _slider.EditText = delegate (double v) { return Snap(Math.Pow(2, v)).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); };
            _slider.Parse = delegate (string t) { double n = Slider.ParseNumber(t); return double.IsNaN(n) || n <= 0 ? double.NaN : Math.Log(Snap(n), 2); };
            _slider.ValueChanged += delegate
            {
                if (_quiet) return;
                double v = Snap(Math.Pow(2, _slider.Value));
                if (Math.Abs(v - _value) < 0.001) return;
                _value = v;
                UpdateQuick();
                // בגרירה - רק כשהיד נחה רגע: כל שינוי מפעיל מחדש את הניגון
                _settle.Stop();
                _settle.Start();
            };
            _settle.Interval = 180;
            _settle.Tick += delegate { _settle.Stop(); Raise(); };
            Controls.Add(_slider);
            foreach (double q in Quick)
            {
                double cap = q;
                Btn b = new Btn();
                b.Text = Text(q);
                // ‏Subtle ולא Tool: ‏Tool מצמיד את הכיתוב לצד (שורת קישור), ושש מהירויות נראו מפוזרות בלי סדר
                b.Kind = BtnKind.Subtle;
                b.Font = Theme.Small;
                b.Click += delegate { Value = cap; Raise(); };
                _quick.Add(b);
                Controls.Add(b);
            }
            UpdateQuick();
        }

        /// <summary>הרוחב שהפקד צריך: שישה כפתורים שהטקסט שלהם נכנס, בכל קנה מידה ושפה. ברוחב קבוע של 360 ״0.75×״
        /// ו-״1.25×״ נחתכו ב-125% (נמצא ב-shots: ‏Theme.ClipLog).</summary>
        public int PrefWidth
        {
            get
            {
                int bw = 0;
                foreach (Btn b in _quick) bw = Math.Max(bw, b.NeedWidth());
                return Math.Max(Theme.S(300), bw * _quick.Count + Theme.S(6) * (_quick.Count - 1));
            }
        }

        /// <summary>הגובה שהפקד צריך: פס הגרירה ושורת הכפתורים.</summary>
        public static int NeedHeight { get { return Theme.S(28) + Theme.S(10) + Theme.S(30); } }

        /// <summary>המהירות. קביעה מבחוץ לא מפעילה את Changed.</summary>
        public double Value
        {
            get { return _value; }
            set
            {
                _value = Snap(value);
                _quiet = true;
                _slider.Value = Math.Log(_value, 2);
                _quiet = false;
                _slider.Invalidate();
                UpdateQuick();
            }
        }

        private void Raise() { if (Changed != null) Changed(this, EventArgs.Empty); }

        private void UpdateQuick()
        {
            for (int i = 0; i < _quick.Count; i++)
            {
                _quick[i].Checked = Math.Abs(Quick[i] - _value) < 0.001;
                _quick[i].Invalidate();
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int w = ClientSize.Width;
            int sh = Theme.S(28);
            _slider.SetBounds(0, 0, w, sh);
            // נקרא כבר כשהפס נוסף, לפני שיש כפתורים
            if (_quick.Count == 0) return;
            int gap = Theme.S(6);
            int bw = (w - gap * (_quick.Count - 1)) / _quick.Count;
            // משמאל לימין גם בממשק עברי - כמו הפס שמעליהם: האיטית משמאל, המהירה מימין
            for (int i = 0; i < _quick.Count; i++) _quick[i].SetBounds(i * (bw + gap), sh + Theme.S(10), bw, Theme.S(30));
        }

        /// <summary>לרשת של 0.05 ובגבולות 0.25-4.</summary>
        public static double Snap(double v)
        {
            if (double.IsNaN(v) || v <= 0) v = 1;
            v = Math.Round(v / 0.05) * 0.05;
            if (v < MinSpeed) v = MinSpeed;
            if (v > MaxSpeed) v = MaxSpeed;
            return Math.Round(v, 2);
        }

        /// <summary>צעד אחד (גלגלת, Ctrl+חץ): לעשירית השלמה הבאה - כך 0.25 עולה ל-0.3, ומשם בעשיריות ודרך 1.</summary>
        public static double StepFrom(double v, int dir)
        {
            double n = dir > 0 ? Math.Floor(v * 10 + 1e-6) / 10 + 0.1 : Math.Ceiling(v * 10 - 1e-6) / 10 - 0.1;
            return Snap(n);
        }

        public static string Plain(double v) { return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "×"; }

        public static string Text(double v) { return Theme.Ltr(Plain(v)); }
    }
    /// <summary>תיבת טקסט עם מסגרת מעוצבת.</summary>
    internal class Field : SurfaceControl
    {
        public TextBox Box;
        private string _placeholder = "";

        /// <summary>טקסט רמז בתוך התיבה (מוצג על ידי ווינדוס עצמה).</summary>
        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value == null ? "" : value;
                ApplyCue();
            }
        }

        private void ApplyCue()
        {
            try
            {
                if (Box != null && Box.IsHandleCreated)
                    Native.SendMessage(Box.Handle, Native.EM_SETCUEBANNER, (IntPtr)1, _placeholder);
            }
            catch { }
        }
        public bool Multiline { get { return Box.Multiline; } }

        public Field() : this(false) { }

        /// <summary>לנתיבים ולטקסט לטיני - כיוון שמאל לימין.</summary>
        public bool Ltr
        {
            set
            {
                _fixedDir = value;
                Box.RightToLeft = value ? RightToLeft.No : Theme.UiRtl;
                Box.TextAlign = value || !Lang.Rtl ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            }
        }

        private bool _fixedDir;

        /// <summary>שדה שמחזיק נתיב: מה שחשוב למשתמש הוא שם הקובץ בסוף, לא אות הכונן.</summary>
        public bool PathMode;

        /// <summary>מגלגל את התצוגה לסוף הנתיב כשאין מיקוד בתיבה.</summary>
        public void ShowTail()
        {
            if (!PathMode || Box == null || !Box.IsHandleCreated || Box.Focused) return;
            try
            {
                Box.SelectionStart = Box.Text.Length;
                Box.SelectionLength = 0;
                Box.ScrollToCaret();
            }
            catch { }
        }

        public Field(bool multiline)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.PanelAlt;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.Ui;
            // הכיוון לפי מה שכתוב (0.8.22) - חוץ משדה נתיב/לטיני קבוע (Ltr)
            Box.TextChanged += delegate { if (PathMode) Theme.FitPathDirection(Box); else if (!_fixedDir) Theme.FitDirection(Box); ShowTail(); };
            Box.LostFocus += delegate { ShowTail(); };
            Box.HandleCreated += delegate { ShowTail(); };
            Box.Multiline = multiline;
            if (multiline) { Box.ScrollBars = ScrollBars.None; Box.AcceptsReturn = true; Box.WordWrap = true; }
            Controls.Add(Box);
            Height = Theme.S(multiline ? 90 : 34);
            Box.Enter += delegate { Invalidate(); };
            Box.Leave += delegate { Invalidate(); };
            Box.HandleCreated += delegate { ApplyCue(); };
        }

        public override string Text
        {
            get { return Box != null ? Box.Text : ""; }
            set { if (Box != null) Box.Text = value; }
        }


        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int pad = Theme.S(9);
            Box.SetBounds(pad, Box.Multiline ? Theme.S(8) : (Height - Box.PreferredHeight) / 2,
                Width - pad * 2, Box.Multiline ? Height - Theme.S(16) : Box.PreferredHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            Box.BackColor = Theme.PanelAlt;
            Box.ForeColor = Theme.Text;
            // שדה שקוע עם טבעת כחולה בזמן כתיבה (Surface.Inset). עד 0.8.1: קו Border
            // כמעט בצבע השדה, וקו כחול של 1.6 פיקסל שנמרח על שלושה.
            Surface.Inset(g, new RectangleF(0, 0, Width, Height), Theme.S(7), Theme.PanelAlt, Box.Focused, 0f);
            if (Box.Multiline && Box.Text.Length == 0 && !string.IsNullOrEmpty(_placeholder) && !Box.Focused)
                Theme.Str(g, _placeholder, Theme.Ui, Theme.TextFaint,
                    new RectangleF(Theme.S(11), Theme.S(4), Width - Theme.S(22), Theme.S(26)), Theme.SfUi);
        }
    }

    /// <summary>אוסף פריטים לרשימה הנפתחת.</summary>
    internal class ComboItems
    {
        private readonly System.Collections.Generic.List<object> _list = new System.Collections.Generic.List<object>();
        /// <summary>הרשימה שמציירת את הפריטים - **כל שינוי מצייר אותה מחדש** (4.12.2026): ב״המרת פורמט״, במעבר ל״רק הקול״ הפריטים
        /// הוחלפו והבחירה נשארה 0, אז שום דבר לא צייר - והרשימה הסגורה המשיכה להראות ״מהיר - בלי לגעת באיכות״ של הוידאו.</summary>
        internal Control Owner;
        public int Count { get { return _list.Count; } }
        public object this[int i] { get { return _list[i]; } set { _list[i] = value; Changed(); } }
        public void Add(object o) { _list.Add(o); Changed(); }
        public void AddRange(object[] arr) { if (arr != null) _list.AddRange(arr); Changed(); }
        public void Clear() { _list.Clear(); Changed(); }
        private void Changed() { if (Owner != null) Owner.Invalidate(); }
        public int IndexOfText(string t)
        {
            for (int i = 0; i < _list.Count; i++)
                if (string.Equals(Convert.ToString(_list[i]), t, StringComparison.Ordinal)) return i;
            return -1;
        }
    }

    /// <summary>רשימה נפתחת מצוירת - נפתחת בתפריט בעיצוב התוכנה.</summary>
    internal class Combo : SurfaceControl
    {
        public ComboItems Items = new ComboItems();
        private int _index = -1;
        private bool _hover, _open;
        public event EventHandler SelectedIndexChanged;

        public Combo()
        {
            Items.Owner = this;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(34);
            Font = Theme.Ui;
            Cursor = Cursors.Hand;
        }

        public int SelectedIndex
        {
            get { return _index; }
            set
            {
                int v = value;
                if (v < -1) v = -1;
                if (v >= Items.Count) v = Items.Count - 1;
                if (v == _index) return;
                _index = v;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public object SelectedItem
        {
            get { return _index >= 0 && _index < Items.Count ? Items[_index] : null; }
            set
            {
                int i = Items.IndexOfText(Convert.ToString(value));
                if (i >= 0) SelectedIndex = i;
            }
        }

        public override string Text
        {
            get { return _index >= 0 && _index < Items.Count ? Convert.ToString(Items[_index]) : ""; }
            set { }
        }

        private Tween _hot;
        private Tween Hot { get { if (_hot == null) _hot = new Tween(this); return _hot; } }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Hot.To(1); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Hot.To(0); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Items.Count == 0) return;
            System.Collections.Generic.List<MenuItem> items = new System.Collections.Generic.List<MenuItem>();
            for (int i = 0; i < Items.Count; i++)
            {
                int idx = i;
                MenuItem m = new MenuItem();
                m.Text = Convert.ToString(Items[i]);
                m.Icon = idx == _index ? Ico.Check : Ico.None;
                m.Click += delegate { SelectedIndex = idx; };
                items.Add(m);
            }
            int logicalW = (int)Math.Round(Math.Max(Width, Theme.S(180)) / Math.Max(0.1f, Theme.Scale));
            PopupMenu pm = new PopupMenu(items, logicalW);
            _open = true;
            pm.FormClosed += delegate { _open = false; Invalidate(); };
            pm.ShowUnder(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            // בוחר הוא כפתור שפותח רשימה: משטח מורם כמו כפתור, וכשהרשימה פתוחה -
            // טבעת בצבע ההדגשה והחץ מתהפך למעלה
            RectangleF r = new RectangleF(0, 0, Width, Height);
            Surface.Raised(g, r, Theme.S(8), Theme.PanelAlt, Enabled ? Hot.Eased : 0f, 0f, 1f);
            if (_open) Surface.FocusRing(g, r, Theme.S(8), Theme.Accent);
            Theme.Str(g, Text, Font, Enabled ? Theme.Text : Theme.TextFaint,
                Theme.Mir(r, new RectangleF(Theme.S(34), 0, Width - Theme.S(46), Height)), Theme.SfUi);
            Icons.Draw(g, _open ? Ico.ChevronUp : Ico.ChevronDown, Theme.Mir(r, new RectangleF(Theme.S(10), (Height - Theme.S(16)) / 2f, Theme.S(16), Theme.S(16))),
                _open ? Theme.Accent : Theme.TextDim, 2f);
        }
    }

    /// <summary>תווית פשוטה מצוירת (תומכת RTL).</summary>
    internal class Lbl : SurfaceControl
    {
        public bool Rtl = Lang.Rtl;
        public bool Bold = false;
        public Color Color = System.Drawing.Color.Empty;
        public StringAlignment Align = StringAlignment.Near;
        public bool Wrap = false;
        /// <summary>שעון או מספר: ספרות ברוחב אחיד בגופן הממשק (`Theme.Num`),
        /// ומה שאחרי ״/״ מעומעם.</summary>
        public bool Numeric = false;
        private Tween _flash;

        /// <summary>הודעה חדשה: הטקסט מתבהר לרגע ונרגע תוך שנייה וחצי. בשורת המצב
        /// הודעה כמו ״נשמר״ הופיעה עד 0.8.1 בלי שום סימן, וקל היה לפספס אותה.</summary>
        public void Flash()
        {
            if (_flash == null) { _flash = new Tween(this); _flash.Ms = 1500; }
            _flash.Snap(1f);
            _flash.To(0f);
            Invalidate();
        }

        public Lbl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = Theme.Ui;
            Height = Theme.S(20);
        }

        /// <summary>**טקסט חדש = ציור מחדש.** ‏Control (בשונה מ-Label) לא עושה את זה לבד: תווית שכבר הייתה גלויה המשיכה להראות את הטקסט
        /// הישן עד שמשהו אחר צייר אותה. בבדיקת החוויה (2.12.2026, ממצא 7) כתובית חדשה וריקה הראתה ״בחרו כתובית, או צרו חדשה״.</summary>
        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }


        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Smooth(e.Graphics);
            if (Numeric)
            {
                Color c = Color == System.Drawing.Color.Empty ? Theme.Text : Color;
                int slash = Text == null ? -1 : Text.IndexOf('/');
                Theme.Num(e.Graphics, Text, Font, c, new RectangleF(0, 0, Width, Height), Align, slash, Theme.TextDim);
                return;
            }
            StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
            sf.Alignment = Align;
            sf.LineAlignment = Wrap ? StringAlignment.Near : StringAlignment.Center;
            if (Rtl) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            if (!Wrap) { sf.FormatFlags |= StringFormatFlags.NoWrap; sf.Trimming = StringTrimming.EllipsisCharacter; }
            Color col = Color == System.Drawing.Color.Empty ? Theme.Text : Color;
            if (_flash != null && _flash.Value > 0) col = Theme.Mix(col, Theme.Text, _flash.Eased);
            Theme.Str(e.Graphics, Text, Bold ? Theme.F(Font.SizeInPoints, FontStyle.Bold) : Font,
                col, new RectangleF(0, 0, Width, Height), sf);
            sf.Dispose();
        }
    }

    internal static class Ui
    {
        public static ToolTip Tip = MakeTip();

        private static ToolTip MakeTip()
        {
            ToolTip t = new ToolTip();
            t.InitialDelay = 400;
            t.ReshowDelay = 120;
            t.AutoPopDelay = 12000;
            // **מצויר בעצמנו.** הרמז של ווינדוס הוא מלבן אפור בגופן המערכת - הדבר
            // הכי מיושן במסך, והוא קופץ מעל כל כפתור. כאן: המשטח, הגופן והכיוון שלנו,
            // ובווינדוס 11 פינות מעוגלות וקו מתאר דרך DWM.
            t.OwnerDraw = true;
            t.Popup += TipPopup;
            t.Draw += TipDraw;
            return t;
        }

        private static readonly System.Reflection.PropertyInfo TipHandle =
            typeof(ToolTip).GetProperty("Handle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        private static bool _tipFramed;

        private static Font TipFont { get { return Theme.F(9.5f); } }
        private static int TipPadX { get { return Theme.S(11); } }
        private static int TipPadY { get { return Theme.S(7); } }

        private static TextFormatFlags TipFlags
        {
            get
            {
                TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
                if (Lang.Rtl) f |= TextFormatFlags.RightToLeft | TextFormatFlags.Right;
                return f;
            }
        }

        private static Color TipBack { get { return Theme.Dark ? Theme.Mix(Theme.PanelAlt, Color.White, 0.035f) : Color.White; } }
        private static Color TipRim { get { return Theme.Dark ? Theme.Mix(TipBack, Color.White, 0.14f) : Theme.Mix(Color.White, Color.Black, 0.16f); } }

        private static void TipPopup(object sender, PopupEventArgs e)
        {
            ToolTip t = (ToolTip)sender;
            string text = e.AssociatedControl != null ? t.GetToolTip(e.AssociatedControl) : "";
            if (string.IsNullOrEmpty(text)) { e.Cancel = true; return; }
            Size s = TextRenderer.MeasureText(text, TipFont, new Size(Theme.S(340), int.MaxValue), TipFlags);
            e.ToolTipSize = new Size(s.Width + TipPadX * 2 + 1, s.Height + TipPadY * 2);
            try
            {
                IntPtr h = TipHandle != null ? (IntPtr)TipHandle.GetValue(t, null) : IntPtr.Zero;
                if (h != IntPtr.Zero) _tipFramed = Native.SetPopupFrame(h, TipRim);
            }
            catch { _tipFramed = false; }
        }

        private static void TipDraw(object sender, DrawToolTipEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle b = e.Bounds;
            using (SolidBrush bg = new SolidBrush(TipBack)) g.FillRectangle(bg, b);
            // בווינדוס 10 אין קו מתאר מ-DWM - מציירים אחד, חד
            if (!_tipFramed)
                using (Pen p = new Pen(TipRim)) g.DrawRectangle(p, b.X, b.Y, b.Width - 1, b.Height - 1);
            Rectangle tr = new Rectangle(b.X + TipPadX, b.Y + TipPadY, b.Width - TipPadX * 2, b.Height - TipPadY * 2);
            TextRenderer.DrawText(g, e.ToolTipText, TipFont, tr, Theme.Text, TipFlags);
        }

        public static Btn Button(string text, Ico icon, BtnKind kind, int w, int h, EventHandler onClick)
        {
            Btn b = new Btn();
            b.Text = text;
            b.Icon = icon;
            b.Kind = kind;
            b.Size = new Size(w, h);
            if (onClick != null) b.Click += onClick;
            return b;
        }

        public static Lbl Label(string text, Font f, Color c)
        {
            Lbl l = new Lbl();
            l.Text = text;
            l.Font = f;
            l.Color = c;
            return l;
        }

        /// <summary>תיבת הודעה מעוצבת. buttons: כפתורים מימין לשמאל. מחזיר אינדקס.</summary>
        public static int Msg(IWin32Window owner, string title, string body, Ico icon, params string[] buttons)
        {
            if (buttons == null || buttons.Length == 0) buttons = new string[] { Lang.T("אישור") };
            Form f = new Form();
            // השם - גם בלי מסגרת: כך העוזר יודע איזו הודעה פתוחה (עד 0.8.15 ראה ״״ ולחצן ״הבנתי״)
            f.Text = title ?? "";
            f.FormBorderStyle = FormBorderStyle.None;
            f.StartPosition = FormStartPosition.CenterParent;
            f.BackColor = Theme.Panel;
            f.RightToLeft = Theme.UiRtl;
            f.ShowInTaskbar = false;
            f.Font = Theme.Ui;
            f.KeyPreview = true;

            int w = Theme.S(490);
            Lbl tl = Label(title, Theme.Big, Theme.Text);
            // הכותרת נעצרת לפני אזור האייקון - אחרת הרקע שלה מכסה אותו
            tl.SetBounds(Theme.S(22), Theme.S(22), w - Theme.S(22) - Theme.S(78), Theme.S(26));
            Lbl bl = Label(body, Theme.Ui, Theme.TextDim);
            bl.Wrap = true;
            int bodyH = 0;
            using (Graphics g = f.CreateGraphics())
            {
                SizeF sz = g.MeasureString(body, Theme.Ui, w - Theme.S(46));
                bodyH = (int)sz.Height + Theme.S(10);
            }
            bl.SetBounds(Theme.S(22), Theme.S(54), w - Theme.S(44), Math.Max(Theme.S(24), bodyH));

            int y = bl.Bottom + Theme.S(18);
            int result = -1;
            int bx = w - Theme.S(22);
            int bh2 = Theme.S(38);
            for (int i = 0; i < buttons.Length; i++)
            {
                int idx = i;
                Btn b = new Btn();
                b.Text = buttons[i];
                b.Kind = i == 0 ? BtnKind.Primary : BtnKind.Ghost;
                b.Size = new Size(Math.Max(Theme.S(100), TextWidth(buttons[i]) + Theme.S(42)), bh2);
                b.Location = new Point(bx - b.Width, y);
                bx -= b.Width + Theme.S(8);
                b.Click += delegate { result = idx; f.Close(); };
                f.Controls.Add(b);
            }
            f.ClientSize = new Size(w, y + bh2 + Theme.S(20));
            f.Controls.Add(tl);
            f.Controls.Add(bl);

            Color ic = icon == Ico.Warning ? Theme.Warn : (icon == Ico.Info ? Theme.Accent : Theme.Good);
            f.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.Smooth(e.Graphics);
                Theme.DrawRound(e.Graphics, new RectangleF(0, 0, f.Width - 1, f.Height - 1), 12, Theme.Border, 1f);
                if (icon != Ico.None)
                {
                    RectangleF all = new RectangleF(0, 0, w, f.ClientSize.Height);
                    Theme.FillRound(e.Graphics, Theme.Mir(all, new RectangleF(w - Theme.S(54), Theme.S(20), Theme.S(34), Theme.S(34))), Theme.S(10),
                        Theme.Mix(ic, Theme.Panel, 0.82f));
                    Icons.Draw(e.Graphics, icon, Theme.Mir(all, new RectangleF(w - Theme.S(47), Theme.S(27), Theme.S(20), Theme.S(20))), ic, 2f);
                }
            };
            f.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { result = buttons.Length - 1; f.Close(); }
                if (e.KeyCode == Keys.Enter) { result = 0; f.Close(); }
            };
            f.Load += delegate { Native.SetRoundedCorners(f.Handle); };
            Theme.MirrorLayout(f, w);
            f.ShowDialog(owner);
            f.Dispose();
            return result;
        }

        public static void Info(IWin32Window owner, string title, string body) { Msg(owner, title, body, Ico.Info, Lang.T("הבנתי")); }
        public static void Error(IWin32Window owner, string title, string body) { Msg(owner, title, body, Ico.Warning, Lang.T("סגור")); }
        public static bool Confirm(IWin32Window owner, string title, string body, string yes, string no)
        {
            return Msg(owner, title, body, Ico.Question, yes, no) == 0;
        }

        private static int TextWidth(string s)
        {
            using (Bitmap b = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(b))
                return (int)g.MeasureString(s, Theme.Ui).Width;
        }

        /// <summary>מקבל תיבת דיאלוג קטנה לקלט טקסט.</summary>
        public static string Prompt(IWin32Window owner, string title, string label, string initial)
        {
            Form f = new Form();
            f.FormBorderStyle = FormBorderStyle.None;
            f.StartPosition = FormStartPosition.CenterParent;
            f.BackColor = Theme.Panel;
            f.RightToLeft = Theme.UiRtl;
            f.ShowInTaskbar = false;
            f.ClientSize = new Size(Theme.S(430), Theme.S(176));
            f.KeyPreview = true;

            int pw = Theme.S(430) - Theme.S(40);
            Lbl t = Label(title, Theme.Big, Theme.Text); t.SetBounds(Theme.S(20), Theme.S(18), pw, Theme.S(26));
            Lbl l = Label(label, Theme.Small, Theme.TextDim); l.SetBounds(Theme.S(20), Theme.S(48), pw, Theme.S(18));
            Field fld = new Field(); fld.SetBounds(Theme.S(20), Theme.S(70), pw, Theme.S(36)); fld.Text = initial == null ? "" : initial;
            string res = null;
            Btn ok = new Btn(); ok.Text = Lang.T("אישור"); ok.Kind = BtnKind.Primary;
            ok.SetBounds(Theme.S(430) - Theme.S(20) - Theme.S(100), Theme.S(124), Theme.S(100), Theme.S(36));
            ok.Click += delegate { res = fld.Text; f.Close(); };
            Btn cancel = new Btn(); cancel.Text = Lang.T("ביטול"); cancel.Kind = BtnKind.Ghost;
            cancel.SetBounds(Theme.S(430) - Theme.S(28) - Theme.S(200), Theme.S(124), Theme.S(100), Theme.S(36));
            cancel.Click += delegate { f.Close(); };
            f.Controls.AddRange(new Control[] { t, l, fld, ok, cancel });
            f.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) f.Close();
                if (e.KeyCode == Keys.Enter) { res = fld.Text; f.Close(); }
            };
            f.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.DrawRound(e.Graphics, new RectangleF(0, 0, f.Width - 1, f.Height - 1), 12, Theme.Border, 1f);
            };
            f.Load += delegate { Native.SetRoundedCorners(f.Handle); fld.Box.Focus(); fld.Box.SelectAll(); };
            Theme.MirrorLayout(f, Theme.S(430));
            f.ShowDialog(owner);
            f.Dispose();
            return res;
        }
    }
}

namespace SubtitleStudio
{
    /// <summary>פס הגלילה הדק של הרשימות המצוירות (`ZoneList`, ‏`WordList`): ידית שרואים, נגררת, ולחיצה מעליה או מתחתיה - עמוד. בצד השמאלי בעברית,
    /// בימני באנגלית. עד 0.8.48 ב״המילון שלי״ הפס רק צויר, וברשימת האזורים לא היה בכלל.</summary>
    internal class ThinBar
    {
        public bool Dragging, Hover;
        private int _y, _from;

        public static int W { get { return Theme.S(8); } }

        public static RectangleF Thumb(int width, int top, int view, int total, int scroll)
        {
            float th = Math.Max(Theme.S(24), view * (float)view / Math.Max(1, total));
            float ty = top + (view - th) * (scroll / (float)Math.Max(1, total - view));
            return new RectangleF(Lang.Rtl ? Theme.S(4) : width - Theme.S(4) - W, ty, W, th);
        }

        /// <summary>האזור שלוכד את העכבר - רחב מהידית, שיהיה קל לתפוס.</summary>
        public static bool In(Point p, int width)
        {
            int w = W + Theme.S(8);
            return Lang.Rtl ? p.X < w : p.X >= width - w;
        }

        /// <summary>לחיצה בפס: על הידית - מתחילה גרירה (0); מעליה ‎-1‎, מתחתיה ‎1‎ - לגלול עמוד.</summary>
        public int Down(int y, RectangleF thumb, int scroll)
        {
            if (y < thumb.Top) return -1;
            if (y > thumb.Bottom) return 1;
            Dragging = true; _y = y; _from = scroll;
            return 0;
        }

        /// <summary>הגלילה בזמן גרירה (לפני הגבלה לקצוות).</summary>
        public int DragTo(int y, RectangleF thumb, int view, int total)
        {
            return _from + (int)Math.Round((y - _y) / Math.Max(1, view - thumb.Height) * Math.Max(0, total - view));
        }

        public void Paint(Graphics g, RectangleF thumb)
        {
            Theme.FillRound(g, thumb, W / 2f, Theme.Mix(Theme.PanelAlt, Theme.TextDim, Dragging || Hover ? 0.9f : 0.6f));
        }
    }

    internal class MenuItem
    {
        public string Text = "";
        public string Desc = "";
        public Ico Icon = Ico.None;
        public EventHandler Click;
        public bool Separator;
        public bool Header;
        public bool Enabled = true;

        public static MenuItem Sep() { MenuItem m = new MenuItem(); m.Separator = true; return m; }

        /// <summary>כותרת קטע בתוך התפריט (לא ניתנת ללחיצה).</summary>
        public static MenuItem Group(string text)
        {
            MenuItem m = new MenuItem();
            m.Header = true;
            m.Text = text;
            m.Enabled = false;
            return m;
        }
        public static MenuItem Make(string text, string desc, Ico icon, EventHandler click)
        {
            MenuItem m = new MenuItem();
            m.Text = text; m.Desc = desc; m.Icon = icon; m.Click = click;
            return m;
        }

        /// <summary>סוג הפעולה בהרשאות של העוזר (`AiPerms`): מה מותר לו כשהוא מפעיל את הפריט הזה. ‏-1 - רק מראה מידע.</summary>
        public int AiCat = AiPerms.Edit;
        public MenuItem Cat(int c) { AiCat = c; return this; }
    }

    /// <summary>תפריט נפתח מעוצב - עם שם והסבר לכל פעולה.</summary>
    /// <summary>חלונית קופצת שמארחת פקד כלשהו - אותו מראה כמו תפריט, בלי הרשימה.
    /// נסגרת כשמאבדים מיקוד, כדי שלא תישאר תלויה על המסך.</summary>
    internal class PopupPanel : Form
    {
        public PopupPanel(Control content, int w, int h)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Panel;
            RightToLeft = Theme.UiRtl;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            ClientSize = new Size(w, h);
            content.Location = new Point(Theme.S(12), Theme.S(12));
            content.Size = new Size(w - Theme.S(24), h - Theme.S(24));
            Controls.Add(content);
            Deactivate += delegate { Close(); };
            Load += delegate { Native.SetRoundedCorners(Handle); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Smooth(e.Graphics);
            using (SolidBrush b = new SolidBrush(Theme.Panel)) e.Graphics.FillRectangle(b, ClientRectangle);
            Theme.DrawRound(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), 10, Theme.Border, 1f);
        }

        /// <summary>פותח מתחת לפקד, מיושר לימין שלו ובתוך גבולות המסך.</summary>
        public void ShowUnder(Control anchor)
        {
            Point p = anchor.PointToScreen(new Point(anchor.Width, anchor.Height + 4));
            int x = Lang.Rtl ? p.X - Width : anchor.PointToScreen(Point.Empty).X;
            int y = p.Y;
            Screen sc = Screen.FromControl(anchor);
            if (x + Width > sc.WorkingArea.Right - 4) x = sc.WorkingArea.Right - Width - 4;
            if (x < sc.WorkingArea.Left + 4) x = sc.WorkingArea.Left + 4;
            if (y + Height > sc.WorkingArea.Bottom - 4) y = anchor.PointToScreen(Point.Empty).Y - Height - 4;
            Location = new Point(x, y);
            Show(anchor.FindForm());
            Activate();
        }
    }

    internal class PopupMenu : Form
    {
        private readonly System.Collections.Generic.List<MenuItem> _items;
        private int _hover = -1;
        private static int RowH { get { return Theme.S(50); } }
        private static int HeadRowH { get { return Theme.S(30); } }
        private static int SepH { get { return Theme.S(9); } }
        private static int PadY { get { return Theme.S(8); } }

        private readonly int _colW;
        private Rectangle[] _rects;
        private int _cols = 1;

        /// <summary>כמה עמודות יצאו בסידור האחרון. לבדיקות.</summary>
        internal int Columns { get { return _cols; } }

        public PopupMenu(System.Collections.Generic.List<MenuItem> items, int width)
        {
            _items = items;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Panel;
            RightToLeft = Theme.UiRtl;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            _colW = FitWidth(items, Theme.S(width));
            Arrange(int.MaxValue);
            Deactivate += delegate { Close(); };
            // בווינדוס 11 הפינות והקו המתאר של DWM, בצבע שלנו. עד 0.8.1 גם DWM וגם
            // אנחנו ציירנו מסגרת - בפינות היו שתיים, ברדיוסים שונים.
            Load += delegate { _framed = Native.SetPopupFrame(Handle, MenuRim, false); };
        }

        private bool _framed;
        private static Color MenuRim { get { return Theme.Dark ? Theme.Mix(Theme.Panel, Color.White, 0.13f) : Theme.Mix(Color.White, Color.Black, 0.17f); } }

        private static int HeightOf(MenuItem m) { return m.Separator ? SepH : (m.Header ? HeadRowH : RowH); }

        /// <summary>רוחב העמודה: מה שנקבע, ועד רבע יותר אם תיאור לא נכנס. עד 0.8.1
        /// הרוחב היה קבוע, ובממשק אנגלי (ארוך בכחמישית) שלושה מכל ארבעה תיאורים
        /// בתפריט הכתוביות נחתכו בשלוש נקודות.</summary>
        private static int FitWidth(System.Collections.Generic.List<MenuItem> items, int given)
        {
            int need = 0;
            foreach (MenuItem m in items) need = Math.Max(need, TextNeed(m));
            need += Theme.S(56) + Theme.S(4);
            return Math.Max(given, Math.Min(need, given * 5 / 4));
        }

        /// <summary>רוחב הטקסט של פריט: הכותרת או התיאור, הרחב מביניהם.</summary>
        private static int TextNeed(MenuItem m)
        {
            if (m.Separator || m.Header) return 0;
            TextFormatFlags fl = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            bool desc = !string.IsNullOrEmpty(m.Desc);
            int w = TextRenderer.MeasureText(m.Text ?? "", desc ? Theme.UiBold : Theme.Ui, Size.Empty, fl).Width;
            if (desc) w = Math.Max(w, TextRenderer.MeasureText(m.Desc, Theme.Small, Size.Empty, fl).Width);
            return w;
        }

        /// <summary>פריטים שהטקסט שלהם ייחתך בשלוש נקודות. לבדיקות.</summary>
        internal System.Collections.Generic.List<string> Clipped()
        {
            System.Collections.Generic.List<string> r = new System.Collections.Generic.List<string>();
            foreach (MenuItem m in _items)
                if (TextNeed(m) > _colW - Theme.S(56)) r.Add(m.Text);
            return r;
        }

        /// <summary>מסדר את הפריטים כך שהתפריט ייכנס לגובה הנתון.
        ///
        /// **למה:** תפריט הכתוביות גדל ל-19 פעולות. ב-125% הוא צריך כ-1,390
        /// פיקסלים, ובמסך 1920×1200 יש 1,140 - הפריטים התחתונים פשוט לא
        /// הוצגו, בלי שום סימן שהם קיימים. ‏(זה התחיל כבר ב-0.6.4, כשנוספה
        /// קבוצת ״קובץ״, ואף בדיקה לא מדדה את גובה התפריט מול המסך.)
        ///
        /// **איך:** כשאין מקום - עמודות, **ושבירה רק בין קבוצות**: כותרת
        /// ״תזמון״ לעולם לא נשארת בתחתית עמודה אחת כשהפריטים שלה בעמודה
        /// הבאה. בוחרים את מספר העמודות הקטן ביותר שנכנס, ובתוכו את החלוקה
        /// שהעמודה הגבוהה בה הכי נמוכה. העמודה הראשונה מימין, כמו קריאה.
        /// גלילה נשקלה ונדחתה: היא מסתירה בדיוק את הפעולות שמחפשים.</summary>
        internal void Arrange(int maxH)
        {
            System.Collections.Generic.List<int> starts = new System.Collections.Generic.List<int>();
            for (int i = 0; i < _items.Count; i++)
                if (i == 0 || _items[i].Header) starts.Add(i);
            int groups = starts.Count;
            int[] gh = new int[groups];
            for (int g = 0; g < groups; g++)
            {
                int stop = g + 1 < groups ? starts[g + 1] : _items.Count;
                for (int i = starts[g]; i < stop; i++) gh[g] += HeightOf(_items[i]);
            }

            // best[k, j] = העמודה הגבוהה ביותר בחלוקה הטובה של j הקבוצות הראשונות ל-k עמודות
            int maxCols = Math.Max(1, Math.Min(4, groups));
            int[] groupCol = new int[groups];
            int chosen = 1;
            for (int k = 1; k <= maxCols; k++)
            {
                int[] cut = BestSplit(gh, k);
                int tallest = 0, c = 0, cur = 0;
                for (int g = 0; g < groups; g++)
                {
                    if (c < cut.Length && g == cut[c]) { tallest = Math.Max(tallest, cur); cur = 0; c++; }
                    groupCol[g] = c;
                    cur += gh[g];
                }
                tallest = Math.Max(tallest, cur);
                chosen = k;
                if (tallest + PadY * 2 <= maxH) break;
            }
            _cols = chosen;

            _rects = new Rectangle[_items.Count];
            int[] colY = new int[_cols];
            for (int c = 0; c < _cols; c++) colY[c] = PadY;
            int width = _colW * _cols;
            int bottom = 0;
            for (int g = 0; g < groups; g++)
            {
                int col = groupCol[g];
                int stop = g + 1 < groups ? starts[g + 1] : _items.Count;
                // העמודה הראשונה בתחילת הקריאה: מימין בעברית, משמאל באנגלית
                int x = Lang.Rtl ? width - (col + 1) * _colW : col * _colW;
                for (int i = starts[g]; i < stop; i++)
                {
                    int h = HeightOf(_items[i]);
                    _rects[i] = new Rectangle(x, colY[col], _colW, h);
                    colY[col] += h;
                }
                bottom = Math.Max(bottom, colY[col]);
            }
            if (_items.Count == 0) bottom = PadY;
            ClientSize = new Size(width, bottom + PadY);
        }

        /// <summary>נקודות החיתוך (אינדקס הקבוצה שפותחת עמודה) לחלוקה של
        /// הקבוצות ל-k עמודות רצופות, כך שהעמודה הגבוהה נמוכה ככל האפשר.
        /// לכל היותר עשר קבוצות וארבע עמודות - חיפוש מלא, בלי חוכמות.</summary>
        private static int[] BestSplit(int[] gh, int k)
        {
            int n = gh.Length;
            if (k <= 1 || n <= 1) return new int[0];
            k = Math.Min(k, n);
            int[] best = null;
            int bestTall = int.MaxValue;
            int[] cur = new int[k - 1];
            Search(gh, cur, 0, 1, ref best, ref bestTall);
            return best ?? new int[0];
        }

        private static void Search(int[] gh, int[] cur, int depth, int from, ref int[] best, ref int bestTall)
        {
            int n = gh.Length;
            if (depth == cur.Length)
            {
                int tall = 0, acc = 0, c = 0;
                for (int g = 0; g < n; g++)
                {
                    if (c < cur.Length && g == cur[c]) { tall = Math.Max(tall, acc); acc = 0; c++; }
                    acc += gh[g];
                }
                tall = Math.Max(tall, acc);
                if (tall < bestTall) { bestTall = tall; best = (int[])cur.Clone(); }
                return;
            }
            for (int i = from; i <= n - (cur.Length - depth); i++)
            {
                cur[depth] = i;
                Search(gh, cur, depth + 1, i + 1, ref best, ref bestTall);
            }
        }

        private int IndexAt(Point p)
        {
            for (int i = 0; i < _items.Count; i++)
                if (_rects[i].Contains(p))
                    return (_items[i].Separator || _items[i].Header) ? -1 : i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != _hover) { _hover = i; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i >= 0 && _items[i].Enabled && _items[i].Click != null)
            {
                EventHandler h = _items[i].Click;
                Close();
                h(this, EventArgs.Empty);
            }
            base.OnMouseClick(e);
        }

        /// <summary>**מקלדת** (4.12.2026): Esc סוגר, חצים עוברים בין הפריטים, Enter בוחר. עד כאן התפריט (וכל רשימה נפתחת, שנפתחת בו)
        /// התעלם מהמקלדת - Esc לא סגר את רשימת האיכות ב״המרת פורמט״.</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Down: case Keys.Up:
                {
                    int step = keyData == Keys.Down ? 1 : -1, n = _items.Count;
                    for (int k = 1; k <= n; k++)
                    {
                        int i = ((_hover < 0 ? (step > 0 ? -1 : 0) : _hover) + step * k % n + n) % n;
                        if (!_items[i].Separator && !_items[i].Header && _items[i].Enabled) { _hover = i; Invalidate(); break; }
                    }
                    return true;
                }
                case Keys.Enter: case Keys.Space:
                    if (_hover >= 0 && _hover < _items.Count && _items[_hover].Enabled && _items[_hover].Click != null)
                    {
                        EventHandler h = _items[_hover].Click;
                        Close();
                        h(this, EventArgs.Empty);
                    }
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            using (SolidBrush b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, ClientRectangle);
            if (_cols > 1)
                for (int c = 1; c < _cols; c++)
                    Theme.VLine(g, Theme.BorderSoft, Width - c * _colW, PadY + Theme.S(6), Height - PadY - Theme.S(6));
            for (int i = 0; i < _items.Count; i++)
            {
                MenuItem m = _items[i];
                Rectangle r = _rects[i];
                int y = r.Y;
                if (m.Separator)
                {
                    Theme.HLine(g, Theme.BorderSoft, r.Left + 12, r.Right - 12, y + SepH / 2);
                    continue;
                }
                if (m.Header)
                {
                    Theme.Str(g, m.Text, Theme.SmallBold, Theme.TextFaint,
                        new RectangleF(r.Left + Theme.S(14), y + Theme.S(8), r.Width - Theme.S(28), Theme.S(18)), Theme.SfUi);
                    continue;
                }
                if (i == _hover && m.Enabled)
                {
                    RectangleF hr = new RectangleF(r.Left + Theme.S(6), y + 1, r.Width - Theme.S(12), RowH - 2);
                    Theme.FillRound(g, hr, Theme.S(8), Theme.Mix(Theme.Hover, Theme.Accent, 0.10f));
                    Surface.Rim(g, hr, Theme.S(8), Color.FromArgb(Theme.Dark ? 22 : 0, 255, 255, 255), Color.FromArgb(0, 0, 0, 0));
                }
                Color fg = m.Enabled ? Theme.Text : Theme.TextFaint;
                if (m.Icon != Ico.None)
                    Icons.Draw(g, m.Icon, Theme.Mir(r, new RectangleF(r.Right - Theme.S(42), y + (RowH - Theme.S(20)) / 2f, Theme.S(20), Theme.S(20))),
                        m.Enabled ? Theme.Accent : Theme.TextFaint, 1.9f);
                float tw = r.Width - Theme.S(56);
                float tx = Theme.Mir(r, new RectangleF(r.Left + Theme.S(14), 0, tw, 1)).X;
                if (string.IsNullOrEmpty(m.Desc))
                    Theme.Str(g, m.Text, Theme.Ui, fg, new RectangleF(tx, y, tw, RowH), Theme.SfUi);
                else
                {
                    Theme.Str(g, m.Text, Theme.UiBold, fg, new RectangleF(tx, y + Theme.S(7), tw, Theme.S(19)), Theme.SfUi);
                    Theme.Str(g, m.Desc, Theme.Small, Theme.TextDim, new RectangleF(tx, y + Theme.S(27), tw, Theme.S(17)), Theme.SfUi);
                }
            }
            if (!_framed) Theme.DrawRound(g, new RectangleF(0, 0, Width, Height), 0, MenuRim, 1f);
        }

        /// <summary>פתיחה במיקום עכבר (קליק ימני), בתוך גבולות המסך.</summary>
        public void ShowAt(Point screen)
        {
            Screen sc = Screen.FromPoint(screen);
            Arrange(sc.WorkingArea.Height - 8);
            int x = Lang.Rtl ? screen.X - Width : screen.X;
            int y = screen.Y;
            if (x + Width > sc.WorkingArea.Right - 4) x = sc.WorkingArea.Right - Width - 4;
            if (x < sc.WorkingArea.Left + 4) x = sc.WorkingArea.Left + 4;
            if (y + Height > sc.WorkingArea.Bottom - 4) y = sc.WorkingArea.Bottom - Height - 4;
            if (y < sc.WorkingArea.Top + 4) y = sc.WorkingArea.Top + 4;
            Location = new Point(x, y);
            Show();
            Activate();
        }

        /// <summary>פותח את התפריט מתחת לפקד, מיושר לימין שלו. אם למטה אין
        /// מקום גם בעמודות ולמעלה יש יותר - נפתח מעליו.</summary>
        public void ShowUnder(Control anchor)
        {
            Point p = anchor.PointToScreen(new Point(anchor.Width, anchor.Height + 4));
            Screen sc = Screen.FromControl(anchor);
            int top = anchor.PointToScreen(Point.Empty).Y;
            int below = sc.WorkingArea.Bottom - 4 - p.Y;
            int above = top - 4 - (sc.WorkingArea.Top + 4);
            Arrange(below);
            bool up = Height > below && above > below;
            if (up) Arrange(above);
            int x = Lang.Rtl ? p.X - Width : anchor.PointToScreen(Point.Empty).X;
            if (x + Width > sc.WorkingArea.Right - 4) x = sc.WorkingArea.Right - Width - 4;
            if (x < sc.WorkingArea.Left + 4) x = sc.WorkingArea.Left + 4;
            int y = up ? top - Height - 4 : p.Y;
            if (y < sc.WorkingArea.Top + 4) y = sc.WorkingArea.Top + 4;
            Location = new Point(x, y);
            Show(anchor.FindForm());
            Activate();
        }
    }
}

namespace SubtitleStudio
{
    /// <summary>אזור גלילה עם פס גלילה מעוצב (במקום פס הגלילה הלבן של ווינדוס).</summary>
    internal class ScrollHost : Panel
    {
        private int _offset;
        private readonly System.Collections.Generic.Dictionary<Control, int> _tops =
            new System.Collections.Generic.Dictionary<Control, int>();
        private bool _drag;
        private int _dragY, _dragOffset;

        public ScrollHost()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoScroll = false;
            BackColor = Theme.Panel;
        }

        private int BarW { get { return Theme.S(10); } }

        public int ContentHeight
        {
            get
            {
                int h = 0;
                foreach (Control c in Controls)
                {
                    int top;
                    if (!_tops.TryGetValue(c, out top)) top = c.Top;
                    if (top + c.Height > h) h = top + c.Height;
                }
                return h;
            }
        }

        public void Remember()
        {
            _tops.Clear();
            foreach (Control c in Controls) _tops[c] = c.Top;
        }

        private void Apply()
        {
            int max = Math.Max(0, ContentHeight - Height);
            if (_offset > max) _offset = max;
            if (_offset < 0) _offset = 0;
            foreach (Control c in Controls)
            {
                int top;
                if (!_tops.TryGetValue(c, out top)) { top = c.Top; _tops[c] = top; }
                c.Top = top - _offset;
            }
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _offset -= e.Delta / 120 * Theme.S(60);
            Apply();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Lang.Rtl ? e.X <= BarW + Theme.S(4) : e.X >= Width - BarW - Theme.S(4))
            {
                _drag = true;
                _dragY = e.Y;
                _dragOffset = _offset;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag)
            {
                int max = Math.Max(1, ContentHeight - Height);
                _offset = _dragOffset + (int)((e.Y - _dragY) * (ContentHeight / (double)Math.Max(1, Height)));
                Apply();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            int content = ContentHeight;
            if (content <= Height) return;
            Theme.Smooth(g);
            float th = Math.Max(Theme.S(40), Height * (float)Height / content);
            float ty = (Height - th) * (_offset / (float)Math.Max(1, content - Height));
            Theme.FillRound(g, Theme.Mir(new RectangleF(0, 0, Width, Height), new RectangleF(Theme.S(2), ty, BarW - Theme.S(4), th)), (BarW - Theme.S(4)) / 2f,
                Theme.Mix(Theme.Border, Theme.Text, 0.25f));
        }
    }
}
