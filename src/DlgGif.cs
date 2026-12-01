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
        private readonly long _from, _dur;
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

        public GifDlg(MainForm main, MediaInfo mi, long a, long b)
            : base(Lang.T("יצירת GIF"), Ico.Sparkles, 600)
        {
            _main = main; _mi = mi;
            bool range = a >= 0 && b > a;
            _from = range ? a : 0;
            _dur = range ? b - a : (mi != null ? mi.DurationMs : 0);
            Subtitle = range
                ? Lang.F("מהקטע המסומן: {0} – {1}  ·  {2}", Tc.Short(a), Tc.Short(b), Seconds(_dur))
                : Lang.F("כל הווידאו  ·  {0}", Seconds(_dur));
            _tmp = Path.Combine(Ff.TempDir(), "gif-" + Guid.NewGuid().ToString("N").Substring(0, 8));

            _view = new GifView();
            Row(_view, 300, 8);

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
            Y += h + Theme.S(10);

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
            int w = mi != null && mi.Width > 0 ? mi.Width : 16, h = mi != null && mi.Height > 0 ? mi.Height : 9;
            double k = Math.Min(1.0, Math.Min(box / (double)w, box / (double)h));
            return new Size(Math.Max(1, (int)Math.Round(w * k)), Math.Max(1, (int)Math.Round(h * k)));
        }

        /// <summary>למה אי אפשר (או null).</summary>
        internal string Blocked
        {
            get
            {
                if (_mi == null || !_mi.HasVideo) return Lang.T("הכלי הזה עובד על התמונה, ובקובץ הפתוח יש רק קול.");
                if (_dur / 1000.0 <= MaxSec) return null;
                return _from > 0 || (_dur < (_mi != null ? _mi.DurationMs : 0))
                    ? Lang.T("הקטע המסומן ארוך מדקה - GIF כזה יוצא ענק. סמנו קטע של עד דקה (ולשיתוף - עד 15 שניות).")
                    : Lang.T("לא סומן קטע, והווידאו ארוך מדקה - GIF של כל הווידאו יוצא ענק. סמנו על הציר קטע קצר (I ו-O), עד דקה.");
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
                Size d = Fit(_mi, Boxes[k]);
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
            if (block != null)
            {
                _view.Message = block;
                _note.Text = "";
                _ok.Enabled = false;
                foreach (Btn s in _sizes) s.Enabled = false;
            }
            else if (_saved) { /* נקבע ב-Save */ }
            else if (_saveWhenReady) { _note.Text = Lang.T("יישמר ברגע שיהיה מוכן…"); _note.Color = Theme.TextDim; }
            else if (_dur / 1000.0 > HeavySec)
            {
                _note.Text = Lang.F("{0} - GIF ארוך יוצא כבד. לשיתוף, עדיף עד 15 שניות.", Seconds(_dur));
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
            string path = _tmp + "-" + Boxes[k] + ".gif";
            string input = _mi.Path;
            long from = _from, dur = _dur;
            int box = Boxes[k], fps = Rates[k];
            Thread t = new Thread(delegate ()
            {
                GifMaker.Result r = GifMaker.Make(input, from, dur, box, fps, path,
                    delegate { return gen != _gen || _closing; },
                    delegate (double p) { OnUi(delegate { if (gen == _gen && k == _sel) { _view.Progress = p; _view.Invalidate(); } }); },
                    new GifOptions());
                OnUi(delegate { Done(k, gen, r, path); });
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        /// <summary>גדלים שעוד לא נוצרו - ברקע, אחרי שהנבחר מוכן, כדי שליד כל אחד יופיע המשקל האמיתי. רק בקטע קצר.</summary>
        private void StartOthers()
        {
            if (_saved || _closing || _dur / 1000.0 > HeavySec) return;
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
            Size d = Fit(_mi, 480);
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
            _gen++;
            _view.Clear();
            if (_view.Poster != null) { _view.Poster.Dispose(); _view.Poster = null; }
            // העבודה שרצה מוחקת את הקובץ שלה כשהיא רואה ש-_closing; את המוכנים - כאן
            for (int k = 0; k < 3; k++)
                if (_made[k] != null) { try { File.Delete(_made[k]); } catch { } _made[k] = null; }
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
        private Image _img;
        private MemoryStream _ms;
        private readonly EventHandler _tick;
        private float _phase;
        private readonly System.Windows.Forms.Timer _anim = new System.Windows.Forms.Timer();

        public GifView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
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

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - 1);
            float rad = Theme.S(12);
            Theme.FillRound(g, r, rad, Theme.Dark ? Color.FromArgb(0x10, 0x12, 0x16) : Color.FromArgb(0xE6, 0xEA, 0xF0));
            Image show = _img != null && !Busy ? _img : Poster;
            if (show != null)
            {
                if (show == _img) ImageAnimator.UpdateFrames(_img);
                RectangleF pic = FitIn(show.Size, RectangleF.Inflate(r, -Theme.S(10), -Theme.S(10)));
                using (GraphicsPath clip = Theme.RoundRect(pic, Theme.S(6)))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(clip);
                    // הגדלה בפיקסלים חדים: גיף קטן נראה כמו שהוא, לא מרוח
                    g.InterpolationMode = pic.Width >= show.Width ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    // **מעומעם מראש, פיקסל-פיקסל:** מילוי חצי-שקוף מעל התמונה, וגם ColorMatrix, השאירו נקודות לבנות בקצוות חדים
                    // (פנים, שיער) - נמצא בצילום, הגדלה פי 4. התמונה הרגילה בלי עמעום - נקייה, אז מעמעמים עותק ומציירים אותו כרגיל
                    g.DrawImage(Busy && show == Poster ? Dimmed() : show, pic);
                    g.Restore(st);
                }
            }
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
