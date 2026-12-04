using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace SubtitleStudio
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate (object s, System.Threading.ThreadExceptionEventArgs e)
            {
                Crash(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
            {
                Crash(e.ExceptionObject as Exception);
            };

            try
            {
                using (Bitmap probe = new Bitmap(1, 1))
                using (Graphics g = Graphics.FromImage(probe))
                {
                    float sc = g.DpiX / 96f;
                    if (sc > 0.5f && sc < 4f) Theme.Scale = sc;
                }
            }
            catch { }

            // **השפה נקבעת לפני כל דבר אחר**, גם לפני ההגדרות: טעינת ההגדרות
            // נוגעת בעוזר, בתמלול ובאיות, ומחרוזת קבועה שנוצרת שם לפני הבחירה
            // הייתה ננעלת בעברית. לכן קוראים קודם רק את שורת השפה.
            // בפעם הראשונה השפה נקבעת לפי ווינדוס; מרגע שהמשתמש בחר, הבחירה
            // שלו קובעת. הבדיקות מריצות את אותו חלון בשתי השפות, ולכן יש עקיפה.
            string forced = Environment.GetEnvironmentVariable("SUBTEXT_LANG");
            string saved = Settings.PeekLang();
            if (!string.IsNullOrEmpty(forced)) Lang.Set(forced);
            else if (saved != null) Lang.Set(saved);
            else Lang.Set(Lang.Detect());

            // **עותק אחד** (ממצא 5 בבדיקת החוויה): פתיחה נוספת מוסרת את הקובץ לחלון שכבר פתוח ויוצאת - לפני ההגדרות והמנוע,
            // שלא יעלה חלון פריסה רגע לפני היציאה. ``--after <pid>`` - הפעלה מחדש שמחכה שהעותק הישן ייצא.
            int afterPid = 0;
            string file = null;
            if (args != null)
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == SingleInstance.AfterArg && i + 1 < args.Length) { int.TryParse(args[++i], out afterPid); continue; }
                    if (file == null && File.Exists(args[i])) file = Path.GetFullPath(args[i]);
                }
            if (!SingleInstance.Claim(Application.ExecutablePath, file, afterPid)) return;

            SubStyle style = Settings.Load();

            // פריסת מנוע הווידאו המוטמע (בפעם הראשונה בלבד)
            Runtime.Prepare();

            MainForm f = new MainForm();
            f.ApplyLoadedStyle(style);
            if (Settings.Maximized) f.WindowState = FormWindowState.Maximized;   // רק בהרצה אמיתית - הבדיקות בונות את החלון בעצמן
            if (file != null) f.OpenOnStart(file);
            Application.Run(f);
        }

        private static void Crash(Exception ex)
        {
            if (ex == null) return;
            try
            {
                string p = Path.Combine(Path.GetTempPath(), "SubStudio-error.txt");
                File.WriteAllText(p, ex.ToString(), Encoding.UTF8);
            }
            catch { }
            // חלון של ווינדוס (התוכנה עצמה אולי לא במצב לצייר) - ובעברית מימין לשמאל, אחרת הנקודה עוברת צד (0.8.33)
            MessageBox.Show(Lang.F("קרתה תקלה בלתי צפויה:\n\n{0}", ex.Message), "Subtext",
                MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Lang.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
        }
    }

    /// <summary>שמירת העדפות בקובץ טקסט פשוט.</summary>
    internal static class Settings
    {
        private static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SubtitleStudio");
                try { if (!Directory.Exists(d)) Directory.CreateDirectory(d); }
                catch { }
                return d;
            }
        }
        /// <summary>לבדיקות בלבד: קובץ הגדרות זמני במקום האמיתי. כשהוא מוגדר, השמירה
        /// פועלת גם תחת SUBSTUDIO_TEST - כך בודקים שמירה אמיתית בלי לגעת בהגדרות של המשתמש.</summary>
        internal static string FileOverride;
        private static string File_ { get { return FileOverride ?? Path.Combine(Dir, "settings.ini"); } }

        public static bool AutoUpdate = true;
        public static string LastCheck = "";
        /// <summary>עוצמת ההשמעה ומהירותה - העדפות של המשתמש, לא של הקובץ.</summary>
        public static int Volume = 80;
        public static double Speed = 1.0;
        /// <summary>החלון נסגר מוגדל - ייפתח מוגדל (בדיקת חוויה, 2.12.2026, ממצא 1: נסגר מוגדל ועלה בחלון רגיל).</summary>
        public static bool Maximized;
        private static SubStyle _last = new SubStyle();

        /// <summary>שמירה בלי להעביר סגנון (משמש למתגים בהגדרות).</summary>
        public static void SaveAll() { Save(_last); }

        /// <summary>קבצים שנפתחו לאחרונה (הנתיב המלא).</summary>
        public static System.Collections.Generic.List<string> Recent = new System.Collections.Generic.List<string>();

        public static void AddRecent(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                for (int i = Recent.Count - 1; i >= 0; i--)
                    if (string.Equals(Recent[i], path, StringComparison.OrdinalIgnoreCase)) Recent.RemoveAt(i);
                Recent.Insert(0, path);
                while (Recent.Count > 6) Recent.RemoveAt(Recent.Count - 1);
            }
            catch { }
            // ‏**נשמר מיד, לא רק בסגירה.** ב-0.8.1 משתמש עבד רבע שעה, סגר כרגיל, והקובץ לא
            // נכתב - לא בסגירה ולא בשום שלב. הסיבה לא נמצאה (כל שחזור שמר כמו שצריך), ולכן
            // לפחות פתיחת קובץ כבר שומרת את מה שיש
            SaveAll();
        }

        /// <summary>למה השמירה האחרונה נכשלה; ריק אם הצליחה. עד 0.8.1 כל כישלון נבלע
        /// ב-catch ריק: המשתמש לחץ ״שמירה״ על המפתח, ובהפעלה הבאה הוא לא היה - בלי
        /// שום סימן. עכשיו מי ששומר משהו חשוב בודק את זה ומספר.</summary>
        public static string LastError = "";

        /// <summary>המפתח נקבע (או נמחק) בתהליך הזה, בחלון המפתח. בלי זה תהליך שלא
        /// הכיר מפתח בכלל - חלון שני שנפתח לפני שהמפתח הוזן - דרס אותו בשמירה הבאה
        /// שלו: כל תהליך כותב את כל הקובץ, והאחרון שכותב קובע. נראה ב-23.9.</summary>
        public static bool AiKeyTouched, GroqKeyTouched;

        /// <summary>הערך השמור בקובץ עכשיו (מוצפן), או ריק.</summary>
        private static string OnDisk(string key)
        {
            try
            {
                if (!System.IO.File.Exists(File_)) return "";
                foreach (string line in System.IO.File.ReadAllLines(File_, Encoding.UTF8))
                    if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                        return line.Substring(key.Length + 1).Trim();
            }
            catch { }
            return "";
        }

        /// <summary>האם יש מפתח שמור בקובץ - לבדיקה אחרי ״שמירה״.</summary>
        public static bool KeyOnDisk(string key) { return OnDisk(key).Length > 0; }

        public static void Save(SubStyle s)
        {
            try
            {
                if (s != null) _last = s;
                if (s == null) s = _last;
                // בדיקות אוטומטיות בונות חלונות ומחליפות ערכה - אסור שזה
                // ידרוס את ההעדפות האמיתיות של המשתמש
                if (Environment.GetEnvironmentVariable("SUBSTUDIO_TEST") == "1" && FileOverride == null) return;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("dark=" + (Theme.Dark ? "1" : "0"));
                sb.AppendLine("lang=" + (LangChoice ?? Lang.Code));
                sb.AppendLine("autoupdate=" + (AutoUpdate ? "1" : "0"));
                sb.AppendLine("lastcheck=" + LastCheck);
                sb.AppendLine("volume=" + Volume.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("speed=" + Speed.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("maximized=" + (Maximized ? "1" : "0"));
                // מפתח שהתהליך הזה לא הכיר ולא נגע בו - נשאר כמו שהוא בקובץ
                sb.AppendLine("aikey=" + (string.IsNullOrEmpty(Ai.Key) && !AiKeyTouched ? OnDisk("aikey") : Ai.Protect(Ai.Key)));
                sb.AppendLine("aimodel=" + Ai.Preferred);
                if (Ai.ChatFastToday != null) sb.AppendLine("aifast=" + Ai.ChatFast + "|" + Ai.ChatFastDay);
                sb.AppendLine("groqkey=" + (string.IsNullOrEmpty(Stt.GroqKey) && !GroqKeyTouched ? OnDisk("groqkey") : Ai.Protect(Stt.GroqKey)));
                sb.AppendLine("stt=" + Stt.ProviderId);
                sb.AppendLine("sttmodel=" + LocalStt.ModelId);
                sb.AppendLine("mt=" + LocalTranslator.ProviderId);
                sb.AppendLine("mtmodel=" + LocalTranslator.ModelId);
                sb.AppendLine("aiwhere=" + LocalAssist.Where);
                sb.AppendLine("spell=" + (Spell.Enabled ? "1" : "0"));
                sb.AppendLine("aiperms=" + AiPerms.Serialize());
                sb.AppendLine("aispeak=" + (AiVoice.SpeakOn ? "1" : "0"));
                sb.AppendLine("font=" + s.FontName);
                sb.AppendLine("size=" + s.FontPct.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("bold=" + (s.Bold ? "1" : "0"));
                sb.AppendLine("box=" + (s.OpaqueBox ? "1" : "0"));
                sb.AppendLine("align=" + s.Alignment);
                sb.AppendLine("marginv=" + s.MarginVPct.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("outline=" + s.OutlineWidth.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("primary=" + s.Primary.ToArgb().ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("outlinecol=" + s.Outline.ToArgb().ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("boxcol=" + s.BoxColor.ToArgb().ToString(CultureInfo.InvariantCulture));
                foreach (string r in Recent) sb.AppendLine("recent=" + r);
                // הקבצים שנוצרו (0.8.44) - ״הקובץ האחרון שיצרתי״ של העוזר, גם אחרי סגירה ופתיחה
                foreach (string m in AppLog.Made) sb.AppendLine("made=" + m);
                System.IO.File.WriteAllText(File_, sb.ToString(), Encoding.UTF8);
                LastError = "";
            }
            catch (Exception ex)
            {
                LastError = ErrorText.Of(ex);
                try { Ai.Log("שמירת ההגדרות נכשלה: " + ex.GetType().Name + ": " + ex.Message); }
                catch { }
            }
        }

        /// <summary>רק שורת השפה, בלי לגעת בשום מחלקה אחרת. ‏null = אין קובץ, כלומר
        /// התקנה חדשה (ואז Lang.Detect).
        ///
        /// **קובץ בלי שורת שפה = משתמש של גרסה קודמת**, וכל הגרסאות עד 0.8.1 היו בעברית:
        /// הוא נשאר בעברית. בלי זה מי שווינדוס שלו באנגלית - ורבים כאלה בארץ - היה
        /// מעדכן ומקבל פתאום את כל התוכנה באנגלית, בלי שום דרך לחזור.</summary>
        public static string PeekLang()
        {
            try
            {
                if (!System.IO.File.Exists(File_)) return null;
                foreach (string line in System.IO.File.ReadAllLines(File_, Encoding.UTF8))
                    if (line.StartsWith("lang=", StringComparison.OrdinalIgnoreCase))
                    {
                        string v = line.Substring(5).Trim();
                        return v.Length > 0 ? v : Lang.He;
                    }
                return Lang.He;
            }
            catch { }
            return null;
        }

        /// <summary>השפה שהמשתמש בחר בהגדרות ועוד לא נכנסה לתוקף (נכנסת בהפעלה הבאה).
        /// ‏null = כמו עכשיו.</summary>
        public static string LangChoice;

        public static SubStyle Load()
        {
            SubStyle s = new SubStyle();
            _last = s;
            try
            {
                if (!System.IO.File.Exists(File_)) return s;
                foreach (string line in System.IO.File.ReadAllLines(File_, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim().ToLowerInvariant();
                    string v = line.Substring(i + 1).Trim();
                    switch (k)
                    {
                        case "dark": Theme.Dark = v == "1"; break;
                        case "font": if (v.Length > 0) s.FontName = v; break;
                        case "size": s.FontPct = D(v, s.FontPct); break;
                        case "bold": s.Bold = v == "1"; break;
                        case "box": s.OpaqueBox = v == "1"; break;
                        case "align": s.Alignment = (int)D(v, 2); break;
                        case "marginv": s.MarginVPct = D(v, s.MarginVPct); break;
                        // ‏2.2 היה ברירת המחדל עד 0.8.2, ונשמר אצל כולם גם בלי שנגעו בו. מי שלא שינה -
                        // מקבל את ברירת המחדל החדשה, הקריאה יותר
                        case "outline": { double o = D(v, s.OutlineWidth); if (Math.Abs(o - 2.2) > 0.001) s.OutlineWidth = o; } break;
                        case "primary": s.Primary = Color.FromArgb((int)D(v, s.Primary.ToArgb())); break;
                        case "outlinecol": s.Outline = Color.FromArgb((int)D(v, s.Outline.ToArgb())); break;
                        // צבע הרקע ושקיפותו (0.8.28; עד כאן לא נשמר - כל הפעלה חזרה לשחור)
                        case "boxcol": s.BoxColor = Color.FromArgb((int)D(v, s.BoxColor.ToArgb())); break;
                        case "recent": if (v.Length > 0 && Recent.Count < 6) Recent.Add(v); break;
                        case "made": if (v.Length > 0 && AppLog.Made.Count < AppLog.MadeMax && !AppLog.Made.Contains(v)) AppLog.Made.Add(v); break;
                        case "autoupdate": AutoUpdate = v != "0"; break;
                        case "lastcheck": LastCheck = v; break;
                        case "volume": Volume = Math.Max(0, Math.Min(100, (int)D(v, 80))); break;
                        case "speed": Speed = Math.Max(0.25, Math.Min(4.0, D(v, 1.0))); break;
                        case "maximized": Maximized = v == "1"; break;
                        case "aikey": Ai.Key = Ai.Unprotect(v); break;
                        // עד 0.8.4 נשמר כאן גם דגם גיבוי שנבחר בגלל מכסה. דגם מהחצי השני של הרשימה
                        // (הגיבויים) חוזר לברירת המחדל - מכסה מתחדשת כל יום
                        case "aimodel":
                            if (v.Length > 0 && Array.IndexOf(Ai.Models, v) < 2) { Ai.Model = v; Ai.Preferred = v; }
                            break;
                        case "aifast":
                            {
                                int bar = v.IndexOf('|');
                                if (bar > 0) { Ai.ChatFast = v.Substring(0, bar); Ai.ChatFastDay = v.Substring(bar + 1); }
                                break;
                            }
                        case "groqkey": Stt.GroqKey = Ai.Unprotect(v) ?? ""; break;
                        case "stt": Stt.ProviderId = v; break;
                        case "sttmodel": LocalStt.ModelId = v; break;
                        case "mt": LocalTranslator.ProviderId = v; break;
                        case "mtmodel": LocalTranslator.ModelId = v; break;
                        case "aiwhere": LocalAssist.Where = v; break;
                        case "spell": Spell.Enabled = v != "0"; break;
                        case "aiperms": AiPerms.Parse(v); break;
                        case "aispeak": AiVoice.SpeakOn = v == "1"; break;
                    }
                }
            }
            catch { }
            return s;
        }

        private static double D(string v, double def)
        {
            double r;
            if (double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out r)) return r;
            return def;
        }
    }

    /// <summary>אייקון החלון - מצויר בקוד.</summary>
    internal static class AppIcon
    {
        public static Icon Build()
        {
            using (Bitmap b = new Bitmap(64, 64))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (LinearGradientBrush lg = new LinearGradientBrush(new Rectangle(0, 0, 64, 64),
                        Color.FromArgb(0x4C, 0x8D, 0xFF), Color.FromArgb(0xA9, 0x7B, 0xFF), 45f))
                    using (GraphicsPath p = Theme.RoundRect(new RectangleF(2, 2, 60, 60), 14))
                        g.FillPath(lg, p);
                    using (SolidBrush w = new SolidBrush(Color.White))
                    {
                        using (GraphicsPath p = Theme.RoundRect(new RectangleF(12, 38, 40, 7), 3.5f)) g.FillPath(w, p);
                        using (GraphicsPath p = Theme.RoundRect(new RectangleF(20, 49, 24, 7), 3.5f)) g.FillPath(w, p);
                        g.FillPolygon(w, new PointF[] { new PointF(25, 11), new PointF(43, 22), new PointF(25, 33) });
                    }
                }
                IntPtr h = b.GetHicon();
                try { return (Icon)Icon.FromHandle(h).Clone(); }   // עותק מנוהל
                finally { Native.DestroyIcon(h); }                 // וההנדל משוחרר
            }
        }
    }
}
