using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SubtitleStudio
{
    /// <summary>
    /// ״יצירת GIF״ (1.12.2026). עד 0.8.48 - חלון כלי רגיל: בחירת גודל במילים (״בינוני - מומלץ (480)״), שם קובץ, ״הפעלה״ - ורק
    /// אחרי ההמתנה רואים מה יצא וכמה הוא שוקל. **עכשיו הגיף נוצר כשהחלון נפתח, ומתנגן בו:** מה שרואים הוא בדיוק מה שיישמר, וליד
    /// כל גודל - כמה הוא שוקל באמת. ״שמירה״ רק מעתיקה את הקובץ שכבר מוכן. המקודד - <see cref="GifEncoder"/>.
    /// </summary>
    internal class GifDlg : Dlg
    {
        /// <summary>שלושת הגדלים: צלע הריבוע שהתמונה נכנסת בו, ותמונות לשנייה (כמו עד 0.8.48).</summary>
        internal static readonly int[] Boxes = { 320, 480, 640 };
        internal static readonly int[] Rates = { 10, 12, 15 };
        /// <summary>מעל דקה - לא. אחרי חצי רבע דקה - אזהרה.</summary>
        internal const double MaxSec = 60, HeavySec = 15;

        private readonly MainForm _main;
        private readonly MediaInfo _mi;
        private long _from, _dur;
        private readonly long _full;
        // **הקטע - בחלון עצמו** (2.12.2026, בנימין: ״איך אני אמור לסמן קטע ליצירת גיף? באיזה חלון בדיוק?״): עד אז רק על הציר בחלון הראשי
        // (I/O), ומי שרצה קטע אחר סגר, סימן ופתח שוב. פס עם שתי ידיות ושני שדות זמן; שינוי - הגיף נוצר מחדש
        private readonly GifRangeBar _bar;
        private readonly Field _fromF, _toF;
        private readonly System.Windows.Forms.Timer _rangeTimer = new System.Windows.Forms.Timer();
        private bool _syncing;
        /// <summary>וידאו ארוך מדקה בלי סימון: הקטע שהחלון נפתח עליו - מהמקום של הנגן, באורך הזה.</summary>
        internal const long DefaultMs = 5000;
        private readonly GifView _view;
        private readonly Lbl _stats, _note;
        private readonly Btn[] _sizes = new Btn[3];
        private readonly Field _out;
        private readonly Btn _ok;
        private Btn _folder;
        private int _sel = 1;
        private readonly string[] _made = new string[3];          // הקובץ הזמני של כל גודל, כשמוכן
        private readonly GifMaker.Result[] _res = new GifMaker.Result[3];
        private volatile int _gen;                                          // עבודה שהתחילה בדור אחר - מתבטלת
        private int _working = -1;
        private bool _saveWhenReady, _saved;
        private volatile bool _closing;
        private readonly string _tmp;

        // **עריכה** (1.12.2026): מהירות, כיוון, חיתוך מסגרת, כתוביות - ארבעה כרטיסים מתחת לגדלים. כל שינוי יוצר את הגיף מחדש.
        private readonly GifEdit _edit = new GifEdit();
        private readonly Btn[] _opts = new Btn[4];
        private readonly List<Cue> _cues;
        private readonly SubStyle _style;
        private bool _subsOn;
        private RectangleF _cropBefore;
        internal static readonly double[] Speeds = { 0.5, 1, 1.5, 2 };
        /// <summary>מעל שתי דקות של גיף (קטע של דקה בחצי מהירות ובבומרנג) - לא: קובץ ענק, ושום שיתוף לא מקבל אותו.</summary>
        internal const double MaxOutSec = 120;

        public GifDlg(MainForm main, MediaInfo mi, long a, long b)
            : this(main, mi, a, b, main != null ? main.CurrentCues : null, main != null ? main.CurrentStyle : null) { }

        /// <summary>עם הכתוביות והעיצוב שבחלון הראשי (בבדיקות - בלי חלון ראשי).</summary>
        public GifDlg(MainForm main, MediaInfo mi, long a, long b, List<Cue> cues, SubStyle style)
            : base(Lang.T("יצירת GIF"), Ico.Sparkles, 600)
        {
            _main = main; _mi = mi; _cues = cues; _style = style;
            _full = mi != null ? mi.DurationMs : 0;
            if (_full > 0 && b > _full) b = _full;                         // קטע לא יוצא מהקובץ
            bool range = a >= 0 && b > a;
            // וידאו ארוך מדקה בלי סימון: חמש שניות מהמקום של הנגן (עד כאן - ״סמנו על הציר קטע קצר״, וחלון חסום)
            if (!range && _full > MaxSec * 1000 && mi != null && mi.HasVideo)
            {
                long pos = main != null ? main.PlayerPosition : 0;
                a = Math.Max(0, Math.Min(pos, _full - DefaultMs));
                b = Math.Min(_full, a + DefaultMs);
                range = true;
            }
            _from = range ? a : 0;
            _dur = range ? b - a : _full;
            Subtitle = RangeTitle();
            _tmp = Path.Combine(Ff.TempDir(), "gif-" + Guid.NewGuid().ToString("N").Substring(0, 8));

            _view = new GifView();
            _view.CropDone += delegate { EndCrop(true); };
            _view.CropCancel += delegate { EndCrop(false); };
            Row(_view, 270, 10);

            // הקטע: [התחלה] ━━●━━━━●━━ [סוף]. הזמן בפס משמאל לימין, כמו בציר הראשי - ולכן ההתחלה משמאל בשתי השפות (הפריסה
            // משתקפת לאנגלית - כאן מחשבים בעברית את מה שישתקף)
            {
                int fh = Theme.S(30), fw = Theme.S(84), rgap = Theme.S(10);
                bool startLeft = Lang.Rtl;
                _fromF = new Field(); _fromF.Ltr = true; _fromF.Placeholder = "00:00.0";
                _toF = new Field(); _toF.Ltr = true; _toF.Placeholder = "00:00.0";
                _fromF.SetBounds(startLeft ? Pad : Pad + ContentW - fw, Y, fw, fh);
                _toF.SetBounds(startLeft ? Pad + ContentW - fw : Pad, Y, fw, fh);
                Ui.Tip.SetToolTip(_fromF.Box, Lang.T("תחילת הקטע"));
                Ui.Tip.SetToolTip(_toF.Box, Lang.T("סוף הקטע"));
                _bar = new GifRangeBar();
                _bar.Duration = Math.Max(1, _full);
                _bar.Start = _from; _bar.End = _from + _dur;
                _bar.SetBounds(Pad + fw + rgap, Y, ContentW - fw * 2 - rgap * 2, fh);
                Controls.Add(_fromF); Controls.Add(_bar); Controls.Add(_toF);
                Y += fh + Theme.S(8);
                _bar.Changed += delegate { ShowRange(_bar.Start, _bar.End, true); };
                _bar.Committed += delegate { _rangeTimer.Stop(); ApplyRange(_bar.Start, _bar.End); };
                _fromF.Box.TextChanged += delegate { if (!_syncing) Typed(); };
                _toF.Box.TextChanged += delegate { if (!_syncing) Typed(); };
                _rangeTimer.Interval = 700;
                _rangeTimer.Tick += delegate { _rangeTimer.Stop(); ApplyRange(_bar.Start, _bar.End); };
                ShowRange(_from, _from + _dur, false);
            }

            _stats = Hint("");
            _stats.Wrap = false;
            _stats.Align = StringAlignment.Center;
            Row(_stats, 20, 14);

            Section(Lang.T("גודל"));
            string[] names = { Lang.T("קטן"), Lang.T("בינוני"), Lang.T("גדול") };
            int gap = Theme.S(8), w = (ContentW - gap * 2) / 3, h = Theme.S(56);
            for (int k = 0; k < 3; k++)
            {
                int kk = k;
                Btn s = new Btn();
                s.Text = names[k];
                s.Kind = BtnKind.Subtle;
                s.Radio = true;
                s.Font = Theme.UiBold;
                // בעברית מימין לשמאל: קטן מימין. Theme.MirrorLayout הופך לאנגלית
                s.SetBounds(Pad + ContentW - w - k * (w + gap), Y, w, h);
                s.Click += delegate { Pick(kk); };
                Controls.Add(s);
                _sizes[k] = s;
            }
            Y += h + Theme.S(14);

            Section(Lang.T("עריכה"));
            Options();

            _note = Hint("");
            Row(_note, 20, 10);

            Section(Lang.T("שמירה בשם"));
            _out = FilePicker(Lang.T("נתיב קובץ היעד"), Suggest(), Lang.T("תמונה מונפשת") + " (*.gif)|*.gif", true);

            _ok = Buttons(Lang.T("שמירה"), Ico.Save, Lang.T("ביטול"));
            Refresh3();
            UpdateNote();
            Shown += delegate { if (Blocked == null) Start(_sel); };
            FormClosed += delegate { Cleanup(); };
        }

        /// <summary>מתחת לכותרת: הקטע והאורך שלו.</summary>
        private string RangeTitle()
        {
            return _from > 0 || _dur < _full
                ? Lang.F("מהקטע המסומן: {0} – {1}  ·  {2}", Tc.Short(_from), Tc.Short(_from + _dur), Seconds(_dur))
                : Lang.F("כל הווידאו  ·  {0}", Seconds(_dur));
        }

        /// <summary>הקטע בשדות ובכותרת (בזמן גרירה - בלי ליצור מחדש).</summary>
        private void ShowRange(long a, long b, bool live)
        {
            _syncing = true;
            _fromF.Text = Tc.Short(a);
            _toF.Text = Tc.Short(b);
            _syncing = false;
            if (live)
            {
                Subtitle = _from == a && _dur == b - a ? RangeTitle()
                    : Lang.F("מהקטע המסומן: {0} – {1}  ·  {2}", Tc.Short(a), Tc.Short(b), Seconds(b - a));
                Invalidate(new Rectangle(0, 0, ClientSize.Width, HeadH));
            }
        }

        private static readonly System.Text.RegularExpressions.Regex TimeRx =
            new System.Text.RegularExpressions.Regex(@"^\s*(\d+:)?\d{1,2}(:\d{1,2})?([.,]\d+)?\s*$|^\s*\d+([.,]\d+)?\s*$");

        /// <summary>הוקלד זמן: רק ערך שלם ועקבי (״5״ בדרך ל-״50״ לא הופך את הקטע), ואז - אחרי רגע בלי הקלדה - יוצרים מחדש.</summary>
        private void Typed()
        {
            if (!TimeRx.IsMatch(_fromF.Text) || !TimeRx.IsMatch(_toF.Text)) return;
            long a = Tc.Parse(_fromF.Text), b = Tc.Parse(_toF.Text);
            if (a < 0 || b > _full || b - a < GifRangeBar.MinMs) return;
            _bar.Start = a; _bar.End = b; _bar.Invalidate();
            ShowRangeTitleOnly(a, b);
            _rangeTimer.Stop(); _rangeTimer.Start();
        }

        private void ShowRangeTitleOnly(long a, long b)
        {
            Subtitle = Lang.F("מהקטע המסומן: {0} – {1}  ·  {2}", Tc.Short(a), Tc.Short(b), Seconds(b - a));
            Invalidate(new Rectangle(0, 0, ClientSize.Width, HeadH));
        }

        /// <summary>קטע חדש: התמונה הראשונה שלו, הכתוביות שבו, והגיף מחדש (או למה אי אפשר - יותר מדקה).</summary>
        internal void ApplyRange(long a, long b)
        {
            if (_saved) return;
            a = Math.Max(0, a); b = Math.Min(_full, b);
            if (b - a < GifRangeBar.MinMs) return;
            if (a == _from && b - a == _dur) { ShowRange(a, b, true); return; }
            _from = a; _dur = b - a;
            _bar.Start = a; _bar.End = b; _bar.Invalidate();
            ShowRange(a, b, false);
            Subtitle = RangeTitle();
            Invalidate(new Rectangle(0, 0, ClientSize.Width, HeadH));
            if (_view.Poster != null) { _view.Poster.Dispose(); _view.Poster = null; }
            Restart();
        }

        internal long From { get { return _from; } }
        internal long Duration { get { return _dur; } }

        internal static string Seconds(long ms)
        {
            double s = ms / 1000.0;
            return s < 10 ? Lang.F("{0} שניות", Theme.Ltr(s.ToString("0.#", CultureInfo.InvariantCulture)))
                          : Lang.F("{0} שניות", Theme.Ltr(Math.Round(s).ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>״480 × 270״ - עם סימן LRM בשני הקצוות. בשורה עברית מנוע הטקסט של ווינדוס (TextRenderer) מתעלם מהעטיפה של
        /// Theme.Ltr, וה-× הניטרלי בין שני מספרים הפך את הסדר ל״270 × 480״ (נמצא בצילום; נבדק לבד - רק LRM לפני המספר הראשון מתקן).</summary>
        internal static string Dims(int w, int h) { return Theme.Ltr("\u200E" + w + " × " + h + "\u200E"); }

        /// <summary>המידות שייצאו בגודל הזה: בתוך ריבוע, בלי להגדיל (כמו השרשרת של ffmpeg).</summary>
        internal static Size Fit(MediaInfo mi, int box)
        {
            return FitCrop(mi, box, RectangleF.Empty);
        }

        /// <summary><see cref="Fit"/> של החלק שנחתך (בזוגיים, כמו המסנן).</summary>
        internal static Size FitCrop(MediaInfo mi, int box, RectangleF crop)
        {
            int w = mi != null && mi.Width > 0 ? mi.Width : 16, h = mi != null && mi.Height > 0 ? mi.Height : 9;
            if (!crop.IsEmpty)
            {
                w = Math.Max(2, (int)(w * crop.Width) / 2 * 2);
                h = Math.Max(2, (int)(h * crop.Height) / 2 * 2);
            }
            double k = Math.Min(1.0, Math.Min(box / (double)w, box / (double)h));
            return new Size(Math.Max(1, (int)Math.Round(w * k)), Math.Max(1, (int)Math.Round(h * k)));
        }

        /// <summary>למה אי אפשר (או null).</summary>
        internal string Blocked
        {
            get
            {
                if (_mi == null || !_mi.HasVideo) return Lang.T("הכלי הזה עובד על התמונה, ובקובץ הפתוח יש רק קול.");
                if (_dur / 1000.0 <= MaxSec)
                    return OutSec > MaxOutSec
                        ? Lang.F("כך ייצא GIF של {0} - ענק. לבחור מהירות רגילה או בלי בומרנג, או לסמן קטע קצר יותר.", Seconds((long)(OutSec * 1000)))
                        : null;
                return Lang.T("הקטע ארוך מדקה - GIF כזה יוצא ענק. קצרו אותו בפס שמתחת לתמונה, עד דקה (ולשיתוף - עד 15 שניות).");
            }
        }

        private string Suggest()
        {
            try { return Path.Combine(Path.GetDirectoryName(_mi.Path), Path.GetFileNameWithoutExtension(_mi.Path) + ".gif"); }
            catch { return ""; }
        }

        private void Pick(int k)
        {
            if (_saved || k == _sel) { Refresh3(); return; }
            _sel = k;
            Refresh3();
            if (_made[k] != null) ShowSize(k);
            else if (_working == k)
            {
                // כבר נוצר ברקע - רק להראות שמחכים לו, לא להתחיל מחדש
                _bgK = -1;
                _view.Busy = true;
                _view.Status = Lang.T("מכין את ה-GIF…");
                _stats.Text = ""; _stats.Invalidate();
                _view.Invalidate();
            }
            else Start(k);
            UpdateNote();
        }

        /// <summary>הכפתורים: הנבחר מסומן, ומתחת לכל גודל - המידות, ובשורה של מה שכבר מוכן - כמה הוא שוקל.</summary>
        private void Refresh3()
        {
            for (int k = 0; k < 3; k++)
            {
                Size d = FitCrop(_mi, Boxes[k], _edit.Crop);
                string sub = Dims(d.Width, d.Height);
                if (_res[k] != null && _res[k].Ok) sub += "  ·  " + Theme.Ltr(MediaInfo.FormatSize(_res[k].Bytes));
                else if (k == 0) sub += "  ·  " + Lang.T("לצ׳אט");
                _sizes[k].Sub = sub;
                _sizes[k].Checked = k == _sel;
                _sizes[k].Invalidate();
            }
        }

        private void UpdateNote()
        {
            string block = Blocked;
            // החסימה יכולה לבוא וללכת (חצי מהירות ובומרנג על קטע ארוך) - הכפתורים חוזרים כשהיא הולכת
            if (!_saved)
            {
                _ok.Enabled = block == null;
                foreach (Btn s in _sizes) s.Enabled = block == null;
                bool video = _mi != null && _mi.HasVideo && _dur / 1000.0 <= MaxSec;
                for (int k = 0; k < 4; k++) if (_opts[k] != null) _opts[k].Enabled = video && (k != 3 || HasCues);
            }
            if (block != null)
            {
                _view.Message = block;
                _view.Busy = false;
                _view.Clear();
                _view.Invalidate();
                _note.Text = "";
            }
            else if (_saved) { /* נקבע ב-Save */ }
            else if (_saveWhenReady) { _note.Text = Lang.T("יישמר ברגע שיהיה מוכן…"); _note.Color = Theme.TextDim; }
            else if (OutSec > HeavySec)
            {
                _note.Text = Lang.F("{0} - GIF ארוך יוצא כבד. לשיתוף, עדיף עד 15 שניות.", Seconds((long)(OutSec * 1000)));
                _note.Color = Theme.Warn;
            }
            else _note.Text = "";
            _note.Invalidate();
            bool show = _note.Text.Length > 0;
            if (SelfVisible(_note) != show) { _note.Visible = show; Restack(); }
        }

        // ---------- העבודה ----------

        private void Start(int k) { Start(k, false); }

        /// <summary>מתחיל ליצור גודל אחד. **ברקע** (גודל שלא נבחר, בשביל המשקל שלו) - בלי לגעת בתצוגה: עד שהבדיקה תפסה את
        /// זה, יצירה ברקע החזירה את התצוגה ל״מכין…״ ומחקה את שורת הפרטים, בזמן שהנבחר כבר היה מוכן ומתנגן.</summary>
        private void Start(int k, bool background)
        {
            int gen = ++_gen;
            _working = k;
            if (!background)
            {
                _view.Busy = true;
                _view.Progress = 0;
                _view.Status = Lang.T("מכין את ה-GIF…");
                _stats.Text = "";
                _stats.Invalidate();
                if (_view.Poster == null) LoadPoster();
            }
            // **שם לכל יצירה** (1.12.2026): שני שינויים ברצף (מהירות ואז כתוביות) - היצירה הקודמת עוד כתבה לאותו קובץ, והחדשה נכשלה ב״הקובץ
            // בשימוש״; ומחיקת הקובץ של הקודמת (Done) הייתה מוחקת את של החדשה. test-gif תפסה
            string path = _tmp + "-" + Boxes[k] + "-" + gen + ".gif";
            string input = _mi.Path;
            long from = _from, dur = _dur;
            int box = Boxes[k], fps = Rates[k];
            GifEdit edit = _edit.Clone();
            Thread t = new Thread(delegate ()
            {
                GifMaker.Result r = GifMaker.MakeWith(input, from, dur, box, fps, path,
                    delegate { return gen != _gen || _closing; },
                    delegate (double p) { OnUi(delegate { if (gen == _gen && k == _sel) { _view.Progress = p; _view.Invalidate(); } }); },
                    new GifOptions(), edit);
                OnUi(delegate { Done(k, gen, r, path); });
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        /// <summary>גדלים שעוד לא נוצרו - ברקע, אחרי שהנבחר מוכן, כדי שליד כל אחד יופיע המשקל האמיתי. רק בקטע קצר.</summary>
        private void StartOthers()
        {
            if (_saved || _closing || OutSec > HeavySec || _view.Cropping) return;
            for (int k = 0; k < 3; k++)
                if (_made[k] == null && _res[k] == null) { _bgK = k; Start(k, true); return; }
        }
        private int _bgK = -1;

        private void Done(int k, int gen, GifMaker.Result r, string path)
        {
            if (_closing) { try { File.Delete(path); } catch { } return; }
            if (gen != _gen) { try { File.Delete(path); } catch { } return; }   // נבחר גודל אחר באמצע
            _working = -1;
            _res[k] = r;
            if (r.Ok) _made[k] = path;
            bool background = k == _bgK && k != _sel;
            _bgK = -1;
            Refresh3();
            if (background)
            {
                // הנבחר כבר מוצג - רק להמשיך לגודל הבא
                StartOthers();
                return;
            }
            if (!r.Ok)
            {
                _view.Busy = false;
                // במילים, בלי שורת היומן של ffmpeg (״[in#0 @ 0000…] Error opening input…״); הפרטים - ביומן, כמו בחלון ההתקדמות
                _view.Message = r.Cancelled ? "" : Lang.T("לא הצלחנו ליצור GIF מהקטע הזה.");
                if (!r.Cancelled) AppLog.SaveFailure("GIF " + Boxes[k] + ": " + _mi.Path + "\r\n" + r.Error);
                _view.Invalidate();
                return;
            }
            ShowSize(k);
            if (_saveWhenReady) { _saveWhenReady = false; if (Save()) { if (AiUi.Driving) Close(); return; } }
            StartOthers();
        }

        // ---------- עריכה ----------

        /// <summary>אורך הגיף שייצא (שניות): הקטע, במהירות שנבחרה, ופעמיים בבומרנג.</summary>
        internal double OutSec { get { return _edit.OutSec(_dur / 1000.0); } }

        internal GifEdit Edit { get { return _edit; } }

        /// <summary>יש כתובית עם טקסט בתוך הקטע.</summary>
        internal bool HasCues
        {
            get
            {
                if (_cues == null) return false;
                long end = _from + _dur;
                foreach (Cue c in _cues) if (c.End > _from && c.Start < end && !string.IsNullOrEmpty(c.Text) && c.Text.Trim().Length > 0) return true;
                return false;
            }
        }

        /// <summary>ארבעה כרטיסים בשורה: מהירות, כיוון, חיתוך, כתוביות. השם, ומתחתיו הבחירה; כרטיס שאינו ״רגיל״ מודגש, שיראו מה השתנה.</summary>
        private void Options()
        {
            string[] t = { Lang.T("מהירות"), Lang.T("כיוון"), Lang.T("חיתוך מסגרת"), Lang.T("כתוביות") };
            Ico[] ic = { Ico.Gauge, Ico.ShiftLR, Ico.Grid, Ico.TextIcon };
            int gap = Theme.S(8), w = (ContentW - gap * 3) / 4, h = Theme.S(52);
            for (int k = 0; k < 4; k++)
            {
                int kk = k;
                Btn b = new Btn();
                b.Text = t[k];
                b.Icon = ic[k];
                b.Kind = BtnKind.Subtle;
                b.Sub = "";
                // שוליים ואייקון קטנים מהרגיל: ברבע רוחב ״חיתוך מסגרת״ חסרו לה 10 פיקסלים ונחתכה ב״...״ (test-buttons, 1.12.2026)
                b.PadX = Theme.S(8);
                b.IconSize = Theme.S(16);
                b.SetBounds(Pad + ContentW - w - k * (w + gap), Y, w, h);
                b.Click += delegate { OptionClick(kk); };
                Controls.Add(b);
                _opts[k] = b;
            }
            Y += h + Theme.S(12);
            RefreshOpts();
        }

        internal static string SpeedName(double v)
        {
            if (Math.Abs(v - 0.5) < 0.01) return Lang.T("חצי מהירות");
            if (Math.Abs(v - 1.5) < 0.01) return Lang.T("פי 1.5");
            if (Math.Abs(v - 2) < 0.01) return Lang.T("פי 2");
            return Lang.T("רגילה");
        }

        internal static string DirName(int d)
        {
            return d == 1 ? Lang.T("הפוך") : d == 2 ? Lang.T("בומרנג") : Lang.T("רגיל");
        }

        private void RefreshOpts()
        {
            if (_opts[0] == null) return;
            _opts[0].Sub = SpeedName(_edit.Speed);
            _opts[0].Checked = Math.Abs(_edit.Speed - 1) > 0.01;
            _opts[1].Sub = DirName(_edit.Direction);
            _opts[1].Checked = _edit.Direction != 0;
            bool crop = !_edit.Crop.IsEmpty;
            _opts[2].Sub = crop ? Dims(FitCrop(_mi, int.MaxValue, _edit.Crop).Width, FitCrop(_mi, int.MaxValue, _edit.Crop).Height) : Lang.T("כל התמונה");
            _opts[2].Checked = crop;
            bool has = HasCues;
            _opts[3].Sub = !has ? Lang.T("אין בקטע") : _subsOn ? Lang.T("בתוך הגיף") : Lang.T("בלי");
            _opts[3].Checked = _subsOn && has;
            foreach (Btn b in _opts) b.Invalidate();
        }

        private void OptionClick(int k)
        {
            if (_saved || _view.Cropping) return;
            if (k == 3) { SetSubs(!_subsOn); return; }
            List<MenuItem> items = new List<MenuItem>();
            if (k == 0)
            {
                string[] desc = { Lang.T("הילוך איטי"), "", "", Lang.T("מהיר כפליים") };
                for (int i = 0; i < Speeds.Length; i++)
                {
                    double v = Speeds[i];
                    items.Add(MenuItem.Make(SpeedName(v), desc[i], Math.Abs(_edit.Speed - v) < 0.01 ? Ico.Check : Ico.None,
                        delegate { SetSpeed(v); }));
                }
            }
            else if (k == 1)
            {
                string[] desc = { Lang.T("מההתחלה לסוף"), Lang.T("מהסוף להתחלה"), Lang.T("קדימה ואחורה, בלי סוף") };
                for (int i = 0; i < 3; i++)
                {
                    int d = i;
                    items.Add(MenuItem.Make(DirName(d), desc[d], _edit.Direction == d ? Ico.Check : Ico.None, delegate { SetDirection(d); }));
                }
            }
            else
            {
                items.Add(MenuItem.Make(Lang.T("כל התמונה"), Lang.T("בלי חיתוך"), _edit.Crop.IsEmpty ? Ico.Check : Ico.None, delegate { SetCrop(RectangleF.Empty); }));
                items.Add(MenuItem.Make(Lang.T("ריבוע"), Theme.Ltr("1:1"), Ico.None, delegate { BeginCrop(1f); }));
                items.Add(MenuItem.Make(Lang.T("לגובה"), Lang.T("כמו מסך טלפון") + "  ·  " + Theme.Ltr("9:16"), Ico.None, delegate { BeginCrop(9f / 16f); }));
                items.Add(MenuItem.Make(Lang.T("לרוחב"), Theme.Ltr("16:9"), Ico.None, delegate { BeginCrop(16f / 9f); }));
                items.Add(MenuItem.Make(Lang.T("חופשי"), Lang.T("גוררים מסגרת על התמונה"), Ico.None, delegate { BeginCrop(0f); }));
            }
            PopupMenu m = new PopupMenu(items, 260);
            m.ShowUnder(_opts[k]);
        }

        internal void SetSpeed(double v) { if (Math.Abs(_edit.Speed - v) > 0.001) { _edit.Speed = v; Restart(); } }
        internal void SetDirection(int d) { if (_edit.Direction != d) { _edit.Direction = d; Restart(); } }

        internal void SetSubs(bool on)
        {
            if (on && !HasCues) return;
            if (_subsOn == on) return;
            _subsOn = on;
            Restart();
        }

        internal void SetCrop(RectangleF rel)
        {
            RectangleF c = NormalCrop(rel);
            if (c == _edit.Crop) { RefreshOpts(); return; }
            _edit.Crop = c;
            Restart();
        }

        /// <summary>מסגרת כמעט מלאה = בלי חיתוך; ואחרת בתוך התמונה, ולא פחות מ-8% מכל צלע.</summary>
        internal static RectangleF NormalCrop(RectangleF r)
        {
            if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) return RectangleF.Empty;
            float x = Math.Max(0, Math.Min(1, r.X)), y = Math.Max(0, Math.Min(1, r.Y));
            float w = Math.Max(0.08f, Math.Min(1 - x, r.Width)), h = Math.Max(0.08f, Math.Min(1 - y, r.Height));
            if (w >= 0.995f && h >= 0.995f) return RectangleF.Empty;
            return new RectangleF(x, y, w, h);
        }

        /// <summary>המסגרת הגדולה ביותר ביחס <paramref name="aspect"/> (רוחב/גובה בפיקסלים), באמצע התמונה.</summary>
        internal static RectangleF CenterCrop(MediaInfo mi, float aspect)
        {
            float sw = mi != null && mi.Width > 0 ? mi.Width : 16, sh = mi != null && mi.Height > 0 ? mi.Height : 9;
            if (aspect <= 0) return new RectangleF(0.1f, 0.1f, 0.8f, 0.8f);
            float w = 1, h = 1;
            if (sw / sh > aspect) w = aspect * sh / sw;
            else h = sw / (aspect * sh);
            return new RectangleF((1 - w) / 2, (1 - h) / 2, w, h);
        }

        /// <summary>מצב חיתוך: התמונה בתצוגה, ומסגרת שגוררים (בגודל קבוע ביחס, או חופשי). ״סיום״ / Enter - יוצר מחדש; ״ביטול״ / Esc - חוזר.</summary>
        internal void BeginCrop(float aspect)
        {
            if (_view.Poster == null) { LoadPoster(); return; }
            _cropBefore = _edit.Crop;
            _view.Source = new Size(_mi.Width > 0 ? _mi.Width : 16, _mi.Height > 0 ? _mi.Height : 9);
            _view.Aspect = aspect;
            _view.Crop = aspect > 0 ? CenterCrop(_mi, aspect) : (_edit.Crop.IsEmpty ? CenterCrop(_mi, 0) : _edit.Crop);
            _view.Cropping = true;
            _ok.Enabled = false;
            foreach (Btn b in _sizes) b.Enabled = false;
            foreach (Btn b in _opts) b.Enabled = false;
            _view.Focus();
            _view.Invalidate();
        }

        private void EndCrop(bool apply)
        {
            if (!_view.Cropping) return;
            _view.Cropping = false;
            if (apply) { SetCrop(_view.Crop); if (NormalCrop(_view.Crop) == _cropBefore) UpdateNote(); }
            else { UpdateNote(); _view.Invalidate(); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_view.Cropping)
            {
                if (keyData == Keys.Enter) { EndCrop(true); return true; }
                if (keyData == Keys.Escape) { EndCrop(false); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>משהו השתנה בעריכה: כל הגדלים שכבר נוצרו לא נכונים - מוחקים, ויוצרים את הנבחר מחדש.</summary>
        private void Restart()
        {
            _gen++;
            for (int k = 0; k < 3; k++)
            {
                if (_made[k] != null) { try { File.Delete(_made[k]); } catch { } }
                _made[k] = null;
                _res[k] = null;
            }
            _working = -1;
            _bgK = -1;
            PrepareSubs();
            _view.Crop = _edit.Crop;
            Refresh3();
            RefreshOpts();
            UpdateNote();
            if (Blocked == null) Start(_sel);
        }

        /// <summary>הכתוביות של הקטע ל-ASS זמני, **במידות של מה שנחתך** (בלעדי זה libass מותח אותן למסגרת אחרת), בעיצוב שבחלון הראשי.</summary>
        private void PrepareSubs()
        {
            DeleteSubs();
            if (!_subsOn || !HasCues) { _edit.SubsFile = null; _edit.SubsDir = null; return; }
            int w = _mi.Width > 0 ? _mi.Width : 1920, h = _mi.Height > 0 ? _mi.Height : 1080;
            if (!_edit.Crop.IsEmpty) { w = Math.Max(2, (int)(w * _edit.Crop.Width)); h = Math.Max(2, (int)(h * _edit.Crop.Height)); }
            string dir;
            try
            {
                _edit.SubsFile = Burn.WriteTempAss(_cues, _style ?? new SubStyle(), w, h, _from, out dir);
                _edit.SubsDir = dir;
            }
            catch { _edit.SubsFile = null; _edit.SubsDir = null; }
        }

        private void DeleteSubs()
        {
            if (_edit.SubsFile == null || _edit.SubsDir == null) return;
            try { File.Delete(Path.Combine(_edit.SubsDir, _edit.SubsFile)); } catch { }
            _edit.SubsFile = null;
        }

        private void ShowSize(int k)
        {
            GifMaker.Result r = _res[k];
            _view.Busy = false;
            _view.Message = "";
            try { _view.SetGif(File.ReadAllBytes(_made[k])); }
            catch (Exception ex) { _view.Message = ex.Message; }
            // סימן כיוון (RLM) אחרי כל מפריד: בלעדיו ה-12 נדבק למידות שלפניו, ובשורה העברית יצא ״12 · 270 × 480 תמונות בשנייה״ (נמצא בצילום)
            string sep = Lang.Rtl ? "  ·  \u200F" : "  ·  ";
            _stats.Text = Dims(r.Width, r.Height) + sep + Lang.F("{0} תמונות בשנייה", Rates[k]) + sep +
                          Theme.Ltr(MediaInfo.FormatSize(r.Bytes)) + sep + Lang.T("חוזר בלולאה");
            _stats.Invalidate();
        }

        private void LoadPoster()
        {
            string input = _mi.Path;
            long at = _from;
            Size d = Fit(_mi, 640);
            Thread t = new Thread(delegate ()
            {
                Bitmap bmp = null;
                try { bmp = FrameGrabber.Grab(input, at, d.Width & ~1, d.Height & ~1); }
                catch { }
                OnUi(delegate { if (!_closing && bmp != null && _view.Poster == null) { _view.Poster = bmp; _view.Invalidate(); } else if (bmp != null) bmp.Dispose(); });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnUi(MethodInvoker a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); }
            catch { }
        }

        // ---------- שמירה ----------

        protected override bool OnOk()
        {
            if (_saved) return true;
            if (Blocked != null) return false;
            string outPath = _out.Text.Trim();
            if (outPath.Length == 0) { SubtitleStudio.Ui.Error(this, Lang.T("חסר קובץ יעד"), Lang.T("בחרו לאן לשמור.")); return false; }
            if (!outPath.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) { outPath += ".gif"; _out.Text = outPath; }
            if (AiUi.Driving) { outPath = CutDlg.FreeName(outPath); _out.Text = outPath; }
            else if (File.Exists(outPath) && !SubtitleStudio.Ui.Confirm(this, Lang.T("הקובץ קיים"), Lang.T("להחליף את הקובץ הקיים?"), Lang.T("להחליף"), Lang.T("ביטול"))) return false;
            if (_made[_sel] == null)
            {
                _saveWhenReady = true;
                UpdateNote();
                if (_working != _sel) Start(_sel);
                return false;
            }
            return Save() && AiUi.Driving;
        }

        private bool Save()
        {
            string outPath = _out.Text.Trim();
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.Copy(_made[_sel], outPath, true);
            }
            catch (Exception ex)
            {
                SubtitleStudio.Ui.Error(this, Lang.T("השמירה נכשלה"), ex.Message);
                ProgressDlg.Report(false, false, ex.Message, outPath);
                return false;
            }
            _saved = true;
            _gen++;                      // גדלים ברקע - לעצור
            FileInfo fi = new FileInfo(outPath);
            // סימן כיוון לפני הגודל: בלעדיו שם קובץ באנגלית והגודל נדבקו לרצף אחד, וקראו ״נשמר: 2.7 MB · x.gif״ (נמצא בצילום)
            string said = Lang.F("נשמר: {0}  ·  {1}", Theme.FileName(fi.Name), (Lang.Rtl ? "\u200F" : "") + Theme.Ltr(MediaInfo.FormatSize(fi.Length)));
            _note.Text = "✓  " + said;
            _note.Color = Theme.Good;
            _note.Invalidate();
            if (!SelfVisible(_note)) { _note.Visible = true; Restack(); }
            foreach (Btn s in _sizes) s.Enabled = false;
            foreach (Btn s in _opts) if (s != null) s.Enabled = false;
            _bar.Enabled = false; _fromF.Enabled = false; _toF.Enabled = false;
            _ok.Text = Lang.T("סגירה");
            _ok.Icon = Ico.Check;
            _ok.Invalidate();
            if (_folder == null)
            {
                _folder = BottomButton(Lang.T("פתיחת התיקייה"), Ico.Folder, delegate
                {
                    try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + outPath + "\""); }
                    catch { }
                });
                // ״ביטול״ אחרי שכבר נשמר לא מבטל כלום - ״פתיחת התיקייה״ נכנס במקומו
                Btn cancel = CancelButton;
                if (cancel != null)
                {
                    cancel.Visible = false;
                    _folder.Left = Lang.Rtl ? cancel.Left : cancel.Right - _folder.Width;
                }
            }
            AppLog.AddMade(outPath);
            Settings.SaveAll();
            ProgressDlg.Report(true, false, said, outPath);
            return true;
        }

        private void Cleanup()
        {
            _closing = true;
            _rangeTimer.Stop();
            _gen++;
            _view.Clear();
            if (_view.Poster != null) { _view.Poster.Dispose(); _view.Poster = null; }
            // העבודה שרצה מוחקת את הקובץ שלה כשהיא רואה ש-_closing; את המוכנים - כאן
            for (int k = 0; k < 3; k++)
                if (_made[k] != null) { try { File.Delete(_made[k]); } catch { } _made[k] = null; }
            DeleteSubs();
        }
    }

    /// <summary>פס הקטע בחלון הגיף (2.12.2026): כל הווידאו, והקטע מודגש עם ידית בכל קצה. גוררים ידית - קצה; גוררים את הקטע - מזיזים אותו
    /// כמו שהוא; לחיצה מחוץ לקטע - הקצה הקרוב קופץ לשם. ‏<see cref="Changed"/> בזמן הגרירה, <see cref="Committed"/> כשעוזבים.
    /// הזמן משמאל לימין בשתי השפות, כמו ציר הזמן הראשי.</summary>
    internal class GifRangeBar : SurfaceControl
    {
        public long Duration = 1, Start, End;
        public const long MinMs = 500;
        public event EventHandler Changed, Committed;
        private int _drag = -1;                  // 0 התחלה, 1 סוף, 2 הזזה
        private long _downMs, _s0, _e0;

        public GifRangeBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            RightToLeft = RightToLeft.No;
        }

        private float Pad { get { return Theme.S(9); } }
        private float X(long ms) { return Pad + (float)(ms / (double)Math.Max(1, Duration)) * (Width - Pad * 2); }
        private long Ms(int x) { return (long)Math.Round(Math.Max(0, Math.Min(1, (x - Pad) / (double)Math.Max(1, Width - Pad * 2))) * Duration); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            float near = Theme.S(10);
            _downMs = Ms(e.X); _s0 = Start; _e0 = End;
            if (Math.Abs(e.X - X(End)) <= near && Math.Abs(e.X - X(End)) <= Math.Abs(e.X - X(Start))) _drag = 1;
            else if (Math.Abs(e.X - X(Start)) <= near) _drag = 0;
            else if (e.X > X(Start) && e.X < X(End)) _drag = 2;
            else { _drag = e.X < X(Start) ? 0 : 1; Move(e.X); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag < 0)
            {
                float near = Theme.S(10);
                Cursor = Math.Abs(e.X - X(Start)) <= near || Math.Abs(e.X - X(End)) <= near ? Cursors.SizeWE
                       : e.X > X(Start) && e.X < X(End) ? Cursors.SizeAll : Cursors.Hand;
                return;
            }
            Move(e.X);
        }

        private void Move(int x)
        {
            long ms = Ms(x);
            if (_drag == 0) Start = Math.Max(0, Math.Min(ms, End - MinMs));
            else if (_drag == 1) End = Math.Min(Duration, Math.Max(ms, Start + MinMs));
            else
            {
                long len = _e0 - _s0, d = ms - _downMs;
                long a = Math.Max(0, Math.Min(Duration - len, _s0 + d));
                Start = a; End = a + len;
            }
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_drag < 0) return;
            _drag = -1;
            if (Committed != null) Committed(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            float th = Theme.S(8), cy = Height / 2f;
            RectangleF track = new RectangleF(Pad, cy - th / 2, Width - Pad * 2, th);
            Theme.FillRound(g, track, th / 2, Theme.Mix(Theme.PanelAlt, Theme.Border, 0.5f));
            float x1 = X(Start), x2 = X(End);
            Color acc = Enabled ? Theme.Accent : Theme.Mix(Theme.Accent, Theme.Panel, 0.5f);
            RectangleF sel = new RectangleF(x1, cy - th / 2 - Theme.S(2), Math.Max(2, x2 - x1), th + Theme.S(4));
            Theme.FillRound(g, sel, Theme.S(4), Theme.Mix(acc, Theme.Panel, 0.35f));
            float hw = Theme.S(8), hh = Height - Theme.S(6);
            foreach (float hx in new float[] { x1, x2 })
            {
                RectangleF h = new RectangleF(hx - hw / 2, (Height - hh) / 2, hw, hh);
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(Theme.Dark ? 90 : 40, 0, 0, 0)))
                    g.FillRectangle(sh, h.X + 1, h.Y + 1, h.Width, h.Height);
                Theme.FillRound(g, h, Theme.S(3), acc);
                using (Pen grip = new Pen(Color.FromArgb(200, 255, 255, 255), 1f))
                    g.DrawLine(grip, hx, h.Y + Theme.S(7), hx, h.Bottom - Theme.S(7));
            }
        }
    }

    /// <summary>התצוגה: הגיף עצמו מתנגן (ImageAnimator), ובזמן היצירה - התמונה הראשונה מעומעמת עם פס התקדמות.</summary>
    internal class GifView : SurfaceControl
    {
        public bool Busy;
        public double Progress;
        public string Status = "";
        public string Message = "";
        public Bitmap Poster;
        /// <summary>החלק של התמונה שנחתך (יחסי; ריק - כולה): כך התמונה בזמן היצירה מראה את מה שייצא.</summary>
        public RectangleF Crop = RectangleF.Empty;
        /// <summary>מצב חיתוך: התמונה כולה, ומסגרת שגוררים. <see cref="Aspect"/> - רוחב/גובה בפיקסלים של <see cref="Source"/> (0 - חופשי).</summary>
        public bool Cropping;
        public float Aspect;
        public Size Source = new Size(16, 9);
        public event EventHandler CropDone, CropCancel;
        private int _drag = -1;                  // 0 הזזה, 1-4 פינה (שמאל-למעלה, ימין-למעלה, ימין-למטה, שמאל-למטה), 5 מסגרת חדשה
        private PointF _downRel;
        private RectangleF _startCrop;
        private RectangleF _pic, _doneR, _cancelR;
        private Image _img;
        private MemoryStream _ms;
        private readonly EventHandler _tick;
        private float _phase;
        private readonly System.Windows.Forms.Timer _anim = new System.Windows.Forms.Timer();

        public GifView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            _tick = delegate { try { if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)Invalidate); } catch { } };
            // ברק עדין שרץ לאורך הפס - שלא ייראה תקוע
            _anim.Interval = 40;
            _anim.Tick += delegate { if (Busy) { _phase = (_phase + 0.02f) % 1f; Invalidate(); } };
            _anim.Start();
        }

        private Bitmap _dimmed;
        private Bitmap _dimmedOf;

        private Bitmap Dimmed()
        {
            if (_dimmed != null && _dimmedOf == Poster) return _dimmed;
            if (_dimmed != null) _dimmed.Dispose();
            _dimmedOf = Poster;
            Bitmap d = new Bitmap(Poster.Width, Poster.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(d)) g.DrawImageUnscaled(Poster, 0, 0);
            System.Drawing.Imaging.BitmapData bd = d.LockBits(new Rectangle(0, 0, d.Width, d.Height), System.Drawing.Imaging.ImageLockMode.ReadWrite, d.PixelFormat);
            byte[] px = new byte[bd.Stride * d.Height];
            System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, px, 0, px.Length);
            // כהה: 38% מהאור; בהיר: 38% מהתמונה ועוד לבן
            int add = Theme.Dark ? 0 : 158;
            for (int i = 0; i < px.Length; i++) px[i] = (byte)(px[i] * 97 / 256 + add);
            System.Runtime.InteropServices.Marshal.Copy(px, 0, bd.Scan0, px.Length);
            d.UnlockBits(bd);
            return _dimmed = d;
        }

        public void SetGif(byte[] data)
        {
            Clear();
            _ms = new MemoryStream(data);
            _img = Image.FromStream(_ms);
            if (ImageAnimator.CanAnimate(_img)) ImageAnimator.Animate(_img, _tick);
            Invalidate();
        }

        public void Clear()
        {
            if (_img != null)
            {
                try { ImageAnimator.StopAnimate(_img, _tick); } catch { }
                _img.Dispose(); _img = null;
            }
            if (_ms != null) { _ms.Dispose(); _ms = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _anim.Stop(); _anim.Dispose(); Clear(); if (_dimmed != null) _dimmed.Dispose(); }
            base.Dispose(disposing);
        }

        private static RectangleF FitIn(Size img, RectangleF box)
        {
            float k = Math.Min(box.Width / img.Width, box.Height / img.Height);
            float w = img.Width * k, h = img.Height * k;
            return new RectangleF(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
        }

        // ---------- מצב חיתוך ----------

        private PointF ToRel(Point p)
        {
            if (_pic.Width <= 0 || _pic.Height <= 0) return PointF.Empty;
            return new PointF(Math.Max(0, Math.Min(1, (p.X - _pic.X) / _pic.Width)), Math.Max(0, Math.Min(1, (p.Y - _pic.Y) / _pic.Height)));
        }

        private RectangleF ToScreen(RectangleF rel)
        {
            if (rel.IsEmpty) rel = new RectangleF(0, 0, 1, 1);
            return new RectangleF(_pic.X + rel.X * _pic.Width, _pic.Y + rel.Y * _pic.Height, rel.Width * _pic.Width, rel.Height * _pic.Height);
        }

        private int CornerAt(Point p)
        {
            RectangleF c = ToScreen(Crop);
            PointF[] k = { new PointF(c.Left, c.Top), new PointF(c.Right, c.Top), new PointF(c.Right, c.Bottom), new PointF(c.Left, c.Bottom) };
            float near = Theme.S(14);
            for (int i = 0; i < 4; i++) if (Math.Abs(p.X - k[i].X) <= near && Math.Abs(p.Y - k[i].Y) <= near) return i + 1;
            return 0;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Cropping || e.Button != MouseButtons.Left) return;
            Focus();
            if (_doneR.Contains(e.Location)) { if (CropDone != null) CropDone(this, EventArgs.Empty); return; }
            if (_cancelR.Contains(e.Location)) { if (CropCancel != null) CropCancel(this, EventArgs.Empty); return; }
            _downRel = ToRel(e.Location);
            _startCrop = Crop.IsEmpty ? new RectangleF(0, 0, 1, 1) : Crop;
            int corner = CornerAt(e.Location);
            if (corner > 0) _drag = corner;
            else if (ToScreen(Crop).Contains(e.Location)) _drag = 0;
            else if (_pic.Contains(e.Location)) _drag = 5;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Cropping) { if (Cursor != Cursors.Default) Cursor = Cursors.Default; return; }
            if (_drag < 0)
            {
                int c = CornerAt(e.Location);
                Cursor = c == 1 || c == 3 ? Cursors.SizeNWSE : c == 2 || c == 4 ? Cursors.SizeNESW :
                         ToScreen(Crop).Contains(e.Location) ? Cursors.SizeAll :
                         _doneR.Contains(e.Location) || _cancelR.Contains(e.Location) ? Cursors.Hand : Cursors.Cross;
                return;
            }
            PointF m = ToRel(e.Location);
            RectangleF s0 = _startCrop;
            if (_drag == 0)
            {
                float x = Math.Max(0, Math.Min(1 - s0.Width, s0.X + m.X - _downRel.X));
                float y = Math.Max(0, Math.Min(1 - s0.Height, s0.Y + m.Y - _downRel.Y));
                Crop = new RectangleF(x, y, s0.Width, s0.Height);
            }
            else
            {
                // העוגן: הפינה שמול זו שנגררת, או המקום שבו התחילה מסגרת חדשה
                PointF a = _drag == 1 ? new PointF(s0.Right, s0.Bottom) : _drag == 2 ? new PointF(s0.Left, s0.Bottom) :
                           _drag == 3 ? new PointF(s0.Left, s0.Top) : _drag == 4 ? new PointF(s0.Right, s0.Top) : _downRel;
                Crop = Span(a, m);
            }
            Invalidate();
        }

        /// <summary>מסגרת מהעוגן עד העכבר - ביחס הקבוע אם יש, בתוך התמונה, ולא פחות מ-8%.</summary>
        private RectangleF Span(PointF a, PointF m)
        {
            float w = Math.Abs(m.X - a.X), h = Math.Abs(m.Y - a.Y);
            float maxW = m.X >= a.X ? 1 - a.X : a.X, maxH = m.Y >= a.Y ? 1 - a.Y : a.Y;
            const float min = 0.08f;
            if (Aspect > 0)
            {
                float k = Aspect * Source.Height / (float)Source.Width;     // רוחב/גובה ביחידות יחסיות
                w = Math.Max(w, h * k);
                w = Math.Min(w, Math.Min(maxW, maxH * k));
                w = Math.Max(w, Math.Min(min, Math.Min(maxW, maxH * k)));
                h = w / k;
            }
            else
            {
                w = Math.Min(maxW, Math.Max(min, w));
                h = Math.Min(maxH, Math.Max(min, h));
            }
            float x = m.X >= a.X ? a.X : a.X - w, y = m.Y >= a.Y ? a.Y : a.Y - h;
            return new RectangleF(x, y, w, h);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _drag = -1;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (Cropping && ToScreen(Crop).Contains(e.Location) && CropDone != null) CropDone(this, EventArgs.Empty);
        }

        /// <summary>כפתור מצויר על התמונה (״סיום״ / ״ביטול״) - מחזיר את המלבן שלו.</summary>
        private RectangleF Pill(Graphics g, string text, float right, float y, bool primary)
        {
            Size ts = TextRenderer.MeasureText(text, Theme.UiBold, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            float h = Theme.S(32), w = ts.Width + Theme.S(32);
            RectangleF r = new RectangleF(right - w, y, w, h);
            using (GraphicsPath p = Theme.RoundRect(r, h / 2))
            using (SolidBrush b = new SolidBrush(primary ? Theme.Accent : Color.FromArgb(215, 24, 26, 32)))
                g.FillPath(b, p);
            Theme.Str(g, text, Theme.UiBold, Color.White, r, Theme.SfCenter);
            return r;
        }

        private void PaintCrop(Graphics g)
        {
            RectangleF c = ToScreen(Crop);
            // מחוץ למסגרת - כהה; המסגרת, קווי שליש דקים, ופינות
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
            {
                g.FillRectangle(dim, _pic.X, _pic.Y, _pic.Width, c.Top - _pic.Y);
                g.FillRectangle(dim, _pic.X, c.Bottom, _pic.Width, _pic.Bottom - c.Bottom);
                g.FillRectangle(dim, _pic.X, c.Top, c.Left - _pic.X, c.Height);
                g.FillRectangle(dim, c.Right, c.Top, _pic.Right - c.Right, c.Height);
            }
            using (Pen thin = new Pen(Color.FromArgb(90, 255, 255, 255), 1f))
                for (int i = 1; i < 3; i++)
                {
                    g.DrawLine(thin, c.Left + c.Width * i / 3, c.Top, c.Left + c.Width * i / 3, c.Bottom);
                    g.DrawLine(thin, c.Left, c.Top + c.Height * i / 3, c.Right, c.Top + c.Height * i / 3);
                }
            using (Pen border = new Pen(Color.White, Theme.S(2)))
                g.DrawRectangle(border, c.X, c.Y, c.Width, c.Height);
            float hs = Theme.S(10);
            using (SolidBrush hb = new SolidBrush(Color.White))
                foreach (PointF k in new PointF[] { new PointF(c.Left, c.Top), new PointF(c.Right, c.Top), new PointF(c.Right, c.Bottom), new PointF(c.Left, c.Bottom) })
                    g.FillRectangle(hb, k.X - hs / 2, k.Y - hs / 2, hs, hs);
            // למעלה - מה עושים; למטה - סיום וביטול
            string tip = Lang.T("גוררים את המסגרת או את הפינות");
            Size ts = TextRenderer.MeasureText(tip, Theme.Small, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            RectangleF tr = new RectangleF((Width - ts.Width - Theme.S(24)) / 2f, Theme.S(16), ts.Width + Theme.S(24), Theme.S(26));
            using (GraphicsPath p = Theme.RoundRect(tr, tr.Height / 2))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 18, 20, 26)))
                g.FillPath(b, p);
            Theme.Str(g, tip, Theme.Small, Color.White, tr, Theme.SfCenter);
            float y = Height - Theme.S(32) - Theme.S(18);
            float gap = Theme.S(8);
            // ״סיום״ בצד של הקריאה (מימין בעברית), ״ביטול״ לידו
            string done = Lang.T("סיום"), cancel = Lang.T("ביטול");
            float wd = TextRenderer.MeasureText(done, Theme.UiBold, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width + Theme.S(32);
            float wc = TextRenderer.MeasureText(cancel, Theme.UiBold, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width + Theme.S(32);
            float left = (Width - wd - wc - gap) / 2f;
            if (Lang.Rtl)
            {
                _cancelR = Pill(g, cancel, left + wc, y, false);
                _doneR = Pill(g, done, left + wc + gap + wd, y, true);
            }
            else
            {
                _doneR = Pill(g, done, left + wd, y, true);
                _cancelR = Pill(g, cancel, left + wd + gap + wc, y, false);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - 1);
            float rad = Theme.S(12);
            Theme.FillRound(g, r, rad, Theme.Dark ? Color.FromArgb(0x10, 0x12, 0x16) : Color.FromArgb(0xE6, 0xEA, 0xF0));
            Image show = _img != null && !Busy && !Cropping ? _img : Poster;
            if (show != null)
            {
                if (show == _img) ImageAnimator.UpdateFrames(_img);
                // התמונה הראשונה (בזמן היצירה) - רק החלק שנחתך, כמו שייצא; בחיתוך - כולה
                bool part = show == Poster && !Cropping && !Crop.IsEmpty;
                RectangleF src = part
                    ? new RectangleF(Crop.X * show.Width, Crop.Y * show.Height, Crop.Width * show.Width, Crop.Height * show.Height)
                    : new RectangleF(0, 0, show.Width, show.Height);
                RectangleF pic = FitIn(new Size(Math.Max(1, (int)src.Width), Math.Max(1, (int)src.Height)), RectangleF.Inflate(r, -Theme.S(10), -Theme.S(10)));
                if (show == Poster) _pic = pic;
                using (GraphicsPath clip = Theme.RoundRect(pic, Theme.S(6)))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(clip);
                    // הגדלה בפיקסלים חדים: גיף קטן נראה כמו שהוא, לא מרוח
                    g.InterpolationMode = pic.Width >= src.Width ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    // **מעומעם מראש, פיקסל-פיקסל:** מילוי חצי-שקוף מעל התמונה, וגם ColorMatrix, השאירו נקודות לבנות בקצוות חדים
                    // (פנים, שיער) - נמצא בצילום, הגדלה פי 4. התמונה הרגילה בלי עמעום - נקייה, אז מעמעמים עותק ומציירים אותו כרגיל
                    g.DrawImage(Busy && show == Poster && !Cropping ? Dimmed() : show, pic, src, GraphicsUnit.Pixel);
                    g.Restore(st);
                }
                if (Cropping && show == Poster) PaintCrop(g);
            }
            if (Cropping) { Theme.DrawRound(g, r, rad, Theme.BorderSoft, 1f); return; }
            if (Busy)
            {
                float bw = Math.Min(Width * 0.5f, Theme.S(260)), bh = Theme.S(6);
                RectangleF bar = new RectangleF((Width - bw) / 2, Height / 2f + Theme.S(6), bw, bh);
                Theme.FillRound(g, bar, bh / 2, Theme.Mix(Theme.Border, Theme.PanelAlt, 0.3f));
                float fill = (float)Math.Max(0.03, Math.Min(1, Progress)) * bw;
                Theme.FillRound(g, new RectangleF(bar.X + (Lang.Rtl ? bw - fill : 0), bar.Y, fill, bh), bh / 2, Theme.Accent);
                // המילים ומתחתן האחוז - כל אחד בשורה משלו, בלי ערבוב כיוונים (״GIF… 42%-מכין את ה״ יצא כשהם היו בשורה אחת)
                Theme.Str(g, Status, Theme.UiBold, Theme.Text, new RectangleF(0, bar.Y - Theme.S(36), Width, Theme.S(24)), Theme.SfCenter);
                if (Progress > 0.01)
                    Theme.Str(g, ((int)(Progress * 100)).ToString(CultureInfo.InvariantCulture) + "%", Theme.Small, Theme.TextDim,
                              new RectangleF(0, bar.Bottom + Theme.S(8), Width, Theme.S(18)), Theme.SfCenter);
            }
            else if (!string.IsNullOrEmpty(Message))
            {
                RectangleF tr = RectangleF.Inflate(r, -Theme.S(48), -Theme.S(30));
                int th = Theme.TextHeight(Message, Theme.Ui, (int)tr.Width);
                float top = tr.Y + (tr.Height - th - Theme.S(40)) / 2;
                Icons.Draw(g, Ico.Warning, new RectangleF(Width / 2f - Theme.S(14), top, Theme.S(28), Theme.S(28)), Theme.Warn, 2f);
                // כמה שורות, ממורכזות - הודעה ארוכה נחתכה ב״...״ (נמצא בצילום של קטע ארוך מדקה)
                using (StringFormat sf = new StringFormat(Theme.SfUiWrap))
                {
                    sf.Alignment = StringAlignment.Center;
                    Theme.Str(g, Message, Theme.Ui, Theme.TextDim, new RectangleF(tr.X, top + Theme.S(40), tr.Width, th + Theme.S(6)), sf);
                }
            }
            Theme.DrawRound(g, r, rad, Theme.BorderSoft, 1f);
        }
    }
}
