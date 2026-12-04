using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace SubtitleStudio
{
    internal static class App
    {
        /// <summary>גרסת התוכנה. חייבת להיות זהה לתגית ה-Release בגיטהאב (בלי v).</summary>
        public const string Version = "0.8.50";
        public const string Repo = "BeniaBot/subtitle-studio";
        public const string HomePage = "https://github.com/" + Repo;

        public static int[] Parse(string v)
        {
            int[] r = new int[] { 0, 0, 0 };
            if (string.IsNullOrEmpty(v)) return r;
            v = v.Trim().TrimStart('v', 'V');
            string[] parts = v.Split('.');
            for (int i = 0; i < 3 && i < parts.Length; i++)
            {
                int n;
                string digits = "";
                foreach (char c in parts[i]) { if (char.IsDigit(c)) digits += c; else break; }
                int.TryParse(digits, out n);
                r[i] = n;
            }
            return r;
        }

        /// <summary>האם remote חדש יותר מהגרסה שרצה כרגע.</summary>
        public static bool IsNewer(string remote)
        {
            int[] a = Parse(remote), b = Parse(Version);
            for (int i = 0; i < 3; i++)
            {
                if (a[i] > b[i]) return true;
                if (a[i] < b[i]) return false;
            }
            return false;
        }
    }

    /// <summary>בדיקת עדכון מגיטהאב והחלפת ה-EXE בלחיצה.</summary>
    internal static class Updater
    {
        internal class Release
        {
            public string Version = "";
            public string Url = "";          // Subtext.exe - הקובץ הנייד
            public string Notes = "";
            public long Size;
            public string SetupUrl = "";     // Subtext-Setup.exe
            public long SetupSize;
            /// <summary>טביעת SHA-256 שגיטהאב מפרסם לכל קובץ (‎"digest": "sha256:..."‎), או ריק.</summary>
            public string Sha256 = "";
            public string SetupSha256 = "";
            /// <summary>העדכון הקטן (0.8.8): חלק התוכנה בלבד, דחוס. ריק = לשחרור הזה אין, ומורידים הכול.</summary>
            public string AppUrl = "";
            public long AppSize;
            public string AppSha256 = "";
            /// <summary>16 התווים הראשונים של זהות המנוע בגרסה החדשה, מתוך שם הקובץ הקטן; ריק = לא ידוע.</summary>
            public string AppEngine = "";
        }

        /// <summary>תחילת השם של הקובץ הקטן: ‏``Subtext-app-update-<16 תווי זהות המנוע>.gz``.
        ///
        /// **השם לא נגמר ב-exe בכוונה:** גרסאות 0.8.7 ומטה לוקחות כקובץ הנייד את ה-exe הראשון שאינו
        /// מתקין, וקובץ עדכון בשם כזה היה מחליף אצלן את התוכנה בחצי תוכנה.
        ///
        /// **הזהות בשם:** כשהמנוע בגרסה החדשה אחר, הקטן לא יסתדר בכל מקרה. בלי הזהות ההצעה אמרה ״הורדה של
        /// 473 KB״ - ואחרי ניסיון ונפילה ירדו 27 מגה (נמצא בצילומי test-slim-update, 8.10).</summary>
        internal const string AppAsset = "Subtext-app-update";

        /// <summary>האם זה הקובץ הקטן, ואם בשמו זהות של מנוע - מהי (באותיות קטנות).</summary>
        internal static bool IsAppAsset(string name, out string engine)
        {
            engine = "";
            if (name == null || name.Length < AppAsset.Length + 3) return false;
            if (!name.StartsWith(AppAsset, StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)) return false;
            string mid = name.Substring(AppAsset.Length, name.Length - AppAsset.Length - 3);
            if (mid.Length == 0) return true;
            if (mid.Length != 17 || mid[0] != '-') return false;
            for (int i = 1; i < mid.Length; i++)
                if (!Uri.IsHexDigit(mid[i])) return false;
            engine = mid.Substring(1).ToLowerInvariant();
            return true;
        }

        private const string GitHubApi = "https://api.github.com/repos/" + App.Repo + "/releases/latest";

        /// <summary>שרת מדומה לבדיקת קצה-לקצה של העדכון (build\test-slim-update.ps1): **רק כתובת על המחשב הזה** -
        /// כל דבר אחר במשתנה הסביבה פשוט לא נחשב.</summary>
        internal static string LocalApi
        {
            get
            {
                string v = Environment.GetEnvironmentVariable("SUBSTUDIO_UPDATE_API");
                Uri u;
                if (string.IsNullOrEmpty(v) || !Uri.TryCreate(v, UriKind.Absolute, out u) || !u.IsLoopback) return null;
                return v;
            }
        }

        private static string Api { get { return LocalApi ?? GitHubApi; } }

        /// <summary>מה בדיקת הקצה-לקצה ״לוחצת״ לבד: update / cancel, או null. **רק עם LocalApi** - בלי שרת מדומה על
        /// המחשב הזה המשתנה לא נחשב.</summary>
        internal static string TestClick
        {
            get { return LocalApi != null ? Environment.GetEnvironmentVariable("SUBSTUDIO_TEST_CLICK") : null; }
        }

        /// <summary>מוריד את פרטי הגרסה האחרונה. מחזיר null אם אין רשת או אין שחרור.</summary>
        public static Release Check(out string error)
        {
            error = null;
            try
            {
                ServicePointManager.SecurityProtocol =
                    (SecurityProtocolType)3072 | (SecurityProtocolType)768;      // TLS 1.2 + 1.1
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Api);
                req.UserAgent = "Subtext/" + App.Version;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 12000;
                req.ReadWriteTimeout = 12000;

                string json;
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                    json = sr.ReadToEnd();

                // דף חסימה של סינון מגיע כ״הצלחה״. בלי זה: ״תשובה לא מובנת מהמאגר״
                if (json.TrimStart().StartsWith("<")) { error = ErrorText.Filtered; return null; }
                return Parse(json, out error);
            }
            catch (WebException wex)
            {
                error = ErrorText.Web(wex, Lang.T("לא נמצאה אף גרסה במאגר."));
                return null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        /// <summary>קורא את תשובת GitHub. ציבורי כדי שאפשר יהיה לבדוק אותו
        /// בלי רשת - הגרסה הקודמת נשענה על ביטוי רגולרי שדילג בין שדות של
        /// נכסים שונים, וכשגיטהאב הגדיל את אובייקט ה-uploader הוא הפסיק
        /// להתאים בשקט וכיבה את כל מנגנון העדכון.</summary>
        public static Release Parse(string json, out string error)
        {
            error = null;
            Dictionary<string, object> root;
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 16 * 1024 * 1024;
                root = js.DeserializeObject(json) as Dictionary<string, object>;
            }
            catch (Exception ex) { error = Lang.F("תשובה לא מובנת מהמאגר: {0}", ex.Message); return null; }
            if (root == null) { error = Lang.T("תשובה לא מובנת מהמאגר."); return null; }

            Release r = new Release();
            // התגית בגיטהאב היא "v0.5.1"; מציגים למשתמש "0.5.1" כמו שכתוב
            // בחלון "על התוכנה". ההשוואה עצמה מתעלמת מה-v ממילא.
            r.Version = Str(root, "tag_name").Trim().TrimStart('v', 'V');
            if (r.Version.Length == 0) { error = Lang.T("לא נמצאה גרסה במאגר."); return null; }
            r.Notes = Str(root, "body");          // המפענח כבר פורק את התווים המוברחים

            object[] assets = Get(root, "assets") as object[];
            if (assets != null)
                foreach (object o in assets)
                {
                    Dictionary<string, object> a = o as Dictionary<string, object>;
                    if (a == null) continue;
                    string name = Str(a, "name");
                    string url = Str(a, "browser_download_url");
                    if (name.Length == 0 || url.Length == 0) continue;
                    string engine;
                    if (IsAppAsset(name, out engine))
                    {
                        if (r.AppUrl.Length == 0 && IsOurDownload(url))
                        { r.AppUrl = url; r.AppSize = Num(a, "size"); r.AppSha256 = Digest(Str(a, "digest")); r.AppEngine = engine; }
                        continue;
                    }
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!IsOurDownload(url)) continue;
                    long sz = Num(a, "size");
                    string sha = Digest(Str(a, "digest"));
                    // "setup" בשם = המתקין; כל השאר = הקובץ הנייד. הראשון מנצח
                    // בשני הצדדים, כדי שנכס נוסף שיועלה מאוחר יותר לא ידרוס.
                    if (name.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0)
                    { if (r.SetupUrl.Length == 0) { r.SetupUrl = url; r.SetupSize = sz; r.SetupSha256 = sha; } }
                    else if (r.Url.Length == 0)
                    { r.Url = url; r.Size = sz; r.Sha256 = sha; }
                }
            return r;
        }

        /// <summary>״sha256:abc…״ ← ״ABC…״. כל צורה אחרת ← ריק (ואז בודקים רק אורך).</summary>
        private static string Digest(string d)
        {
            if (string.IsNullOrEmpty(d) || !d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return "";
            string h = d.Substring(7).Trim();
            return h.Length == 64 ? h.ToUpperInvariant() : "";
        }

        /// <summary>השמות שהמאגר נקרא בהם. **גשר לשינוי השם ל-Subtext:** גרסאות
        /// 0.7.x ומטה מקבלות רק את הראשון, ולכן המאגר לא משנה שם עד שרוב המשתמשים
        /// עברו לגרסה שמקבלת את שניהם. אחרי שינוי שם, גיטהאב מפנה את הבקשה הישנה,
        /// אבל כתובות ההורדה שבתשובה כבר בשם החדש.</summary>
        internal static readonly string[] RepoNames = { "BeniaBot/subtitle-studio", "BeniaBot/subtext" };

        /// <summary>הקובץ הזה יורד ומורץ, ולכן הכתובת חייבת להיות של המאגר
        /// שלנו ותו לא. קודם נבדק רק שיש בה ‎"/releases/download/"‎ - כלומר
        /// המארח עצמו לא נבדק בכלל.</summary>
        internal static bool IsOurDownload(string url)
        {
            try
            {
                Uri u = new Uri(url);
                // בבדיקת קצה-לקצה: הקבצים מאותו שרת מדומה על המחשב הזה, ותו לא
                string local = LocalApi;
                if (local != null)
                {
                    Uri l = new Uri(local);
                    return u.IsLoopback && u.Port == l.Port && u.AbsolutePath.IndexOf("/releases/download/", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (u.Scheme != Uri.UriSchemeHttps) return false;
                if (!string.Equals(u.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
                    !u.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)) return false;
                foreach (string repo in RepoNames)
                    if (u.AbsolutePath.StartsWith("/" + repo + "/releases/download/", StringComparison.OrdinalIgnoreCase))
                        return true;
                return false;
            }
            catch { return false; }
        }

        private static object Get(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v = Get(d, key);
            return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static long Num(Dictionary<string, object> d, string key)
        {
            object v = Get(d, key);
            if (v == null) return 0;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        /// <summary>הורדה אחת: כמה ירד, מתוך כמה, וביטול. ״ביטול״ בחלון קוטע גם את החיבור עצמו (Abort) - בלי זה
        /// הקריאה הבאה הייתה מחכה עד דקה.</summary>
        internal sealed class Transfer
        {
            public volatile bool Cancel;
            public HttpWebRequest Req;
            public long Total, Got;
            /// <summary>מורידים רק את התוכנה - מנוע הווידאו כבר אצלנו (העדכון הקטן).</summary>
            public volatile bool Slim;

            public void Abort()
            {
                Cancel = true;
                try { if (Req != null) Req.Abort(); }
                catch { }
            }
        }

        /// <summary>מוריד את הגרסה החדשה ומחליף את ה-EXE הנוכחי (התוכנה תיסגר ותיפתח מחדש).
        ///
        /// **קודם העדכון הקטן** (0.8.8): רק חלק התוכנה (כ-2 מגה במקום 37), והמנוע שכבר בסוף הקובץ שלנו מודבק אליו
        /// (`FetchSlim`). התוצאה נבדקת מול הטביעה שגיטהאב מפרסם ל-Subtext.exe, ולכן היא זהה לו בדיוק או שהיא לא
        /// בשימוש. כל דבר שלא מסתדר (אין קובץ קטן בשחרור, מנוע אחר, אין טביעה, תיקייה שאי אפשר לכתוב בה) - ההורדה
        /// המלאה, כמו עד עכשיו. גם עותק מותקן מתעדכן כך במקום, והגרסה החדשה מעדכנת בעצמה את רשומת ההתקנה
        /// (`Install.Refresh`); שחרור שצריך את המתקין (מתקין או מנוע חדשים) פשוט לא מצרף את הקובץ הקטן.</summary>
        public static void DownloadAndApply(IWin32Window owner, Release rel)
        {
            string exe = Application.ExecutablePath;
            string dir = Path.GetDirectoryName(exe);

            // מותקן מתעדכן דרך המתקין, נייד דרך הקובץ הבודד. כל אחד בערוץ שלו.
            bool installed = Install.IsInstalled();
            bool useSetup = installed && rel.SetupUrl.Length > 0;
            if (installed && rel.SetupUrl.Length == 0 && rel.Url.Length == 0)
            {
                Ui.Error((Form)owner, Lang.T("אין קובץ להורדה"), Lang.T("בשחרור הזה לא צורף קובץ."));
                return;
            }
            if (!installed && rel.Url.Length == 0)
            {
                // יש רק מתקין, והעותק הזה נייד - לא מתקינים בשקט מאחורי הגב
                if (Ui.Confirm((Form)owner, Lang.T("העדכון מגיע כמתקין"),
                    Lang.T("בגרסה הזאת פורסם רק קובץ התקנה. אפשר לפתוח את דף ההורדה ולהחליט."),
                    Lang.T("לפתוח את הדף"), Lang.T("אחר כך")))
                {
                    try { Process.Start("https://github.com/" + App.Repo + "/releases/latest"); }
                    catch { }
                }
                return;
            }

            string why;
            bool trySlim = SlimPossible(rel, exe, out why);
            if (!trySlim) Ai.Log("עדכון: הורדה מלאה - " + why);

            string url = useSetup ? rel.SetupUrl : rel.Url;
            string tmp = Path.Combine(Path.GetTempPath(),
                (useSetup ? "Subtext-Setup-" : "Subtext-") + rel.Version + ".exe");
            // הקובץ הנייד שנבנה מהעדכון הקטן (גם לעותק מותקן - הוא מוחלף במקום)
            string tmpSlim = Path.Combine(Path.GetTempPath(), "Subtext-" + rel.Version + ".exe");

            long expectSize = useSetup ? rel.SetupSize : rel.Size;
            string expectSha = useSetup ? rel.SetupSha256 : rel.Sha256;
            Transfer tr = new Transfer();
            tr.Slim = trySlim;
            tr.Total = trySlim ? rel.AppSize : expectSize;
            bool done = false, slimOk = false;
            string error = null;

            Thread worker = new Thread(delegate ()
            {
                try
                {
                    if (trySlim)
                    {
                        string e = FetchSlim(rel, exe, tmpSlim, tr);
                        if (e == null) slimOk = true;
                        else if (!tr.Cancel)
                        {
                            // לא הסתדר - הכול, כמו עד עכשיו
                            Ai.Log("עדכון: הקטן לא הסתדר (" + e + ") - הורדה מלאה");
                            tr.Slim = false; tr.Got = 0; tr.Total = expectSize;
                        }
                    }
                    if (!slimOk && !tr.Cancel) error = FetchFile(url, tmp, expectSize, expectSha, 1000000, tr);
                }
                catch (Exception ex) { error = ErrorText.Of(ex); }
                if (tr.Cancel)
                {
                    foreach (string f in new string[] { tmp, tmpSlim })
                    {
                        try { if (File.Exists(f)) File.Delete(f); }
                        catch { }
                    }
                }
                done = true;
            });
            worker.IsBackground = true;

            DownloadDlg dlg = new DownloadDlg(Lang.F("מוריד את הגרסה {0}", rel.Version));
            dlg.Canceled += delegate { tr.Abort(); };
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 120;
            t.Tick += delegate
            {
                long tot = tr.Total, got = tr.Got;
                dlg.Note = tr.Slim ? Lang.T("רק התוכנה - מנוע העיבוד כבר אצלכם") : "";
                dlg.SetProgress(tot > 0 ? got / (double)tot : 0, got, tot);
                if (done) { t.Stop(); dlg.Close(); }
            };
            dlg.Shown += delegate { worker.Start(); t.Start(); };
            dlg.ShowDialog(owner);
            t.Dispose();
            dlg.Dispose();

            // ״ביטול״, או סגירה באמצע - הקובץ חלקי, ואסור להתקין אותו (החוט מנקה אותו בעצמו)
            if (!done || tr.Cancel) { tr.Abort(); return; }
            if (error != null)
            {
                Ui.Error((Form)owner, Lang.T("העדכון נכשל"), error);
                try { if (File.Exists(tmp)) File.Delete(tmp); }
                catch { }
                return;
            }

            // סקריפט קטן שמחליף את הקובץ אחרי שהתוכנה נסגרת.
            // הכול בנתיבים קצרים (8.3) כי cmd קורא את הקובץ בקידוד OEM,
            // ושם התיקייה של המשתמש הוא לרוב בעברית.
            if (useSetup && !slimOk)
            {
                // המתקין עושה הכול בעצמו: ממתין שהתהליך ייסגר, מחליף, מרענן
                // קיצורים, מעדכן את הרישום, מפעיל מחדש, ומוחק את עצמו.
                // TrimEnd חובה: בקסלש לפני מרכאה בשורת פקודה מבריח אותה.
                string target = dir.TrimEnd('\\');
                string args = "/S" +
                              " /D=\"" + target + "\"" +
                              " /waitpid=" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) +
                              " /run" +
                              " /cleanself";
                ProcessStartInfo si = new ProcessStartInfo(tmp, args);
                si.UseShellExecute = true;            // כדי שה-manifest של המתקין ייקרא
                si.WorkingDirectory = Path.GetTempPath();
                try { Process.Start(si); }
                catch (Exception ex)
                {
                    Ui.Error((Form)owner, Lang.T("העדכון לא הצליח"), ErrorText.Of(ex));
                    return;
                }
                Application.Exit();
                return;
            }
            string fresh = slimOk ? tmpSlim : tmp;

            // החלפה בלי שום סקריפט: אפשר לשנות שם ל-EXE שרץ כרגע, אז מזיזים
            // את הישן הצידה, מכניסים את החדש למקומו ומפעילים אותו. זה עוקף
            // את כל משפחת התקלות של cmd - קידוד OEM, נתיבים בעברית, ו-8.3
            // שכבוי כברירת מחדל בכוננים שאינם כונן המערכת.
            string old = exe + ".old";
            try
            {
                try { if (File.Exists(old)) File.Delete(old); }
                catch { }
                File.Move(exe, old);
                try { File.Move(fresh, exe); }
                catch { File.Move(old, exe); throw; }     // מחזירים את הישן ונכשלים בנקי
            }
            catch (Exception ex)
            {
                ManualUpdate((Form)owner, fresh, ex.Message);
                return;
            }
            Ai.Log("עדכון: " + App.Version + " ← " + rel.Version + (slimOk ? " (קטן)" : " (מלא)"));

            try
            {
                ProcessStartInfo run = new ProcessStartInfo(exe);
                run.Arguments = SingleInstance.AfterMe;        // מחכה שהעותק הזה ייצא - אחרת היה מוסר את עצמו אליו ונעלם
                run.UseShellExecute = true;
                run.WorkingDirectory = dir;
                Process.Start(run);
            }
            catch { }
            Application.Exit();
        }

        /// <summary>האם אפשר לנסות את העדכון הקטן, ואם לא - למה (ליומן).</summary>
        internal static bool SlimPossible(Release rel, string selfExe, out string why)
        {
            why = "";
            if (rel.AppUrl.Length == 0) { why = "אין בשחרור קובץ קטן"; return false; }
            // בלי הטביעה של Subtext.exe אין איך לדעת שמה שנבנה כאן הוא בדיוק הגרסה החדשה
            if (rel.Url.Length == 0 || rel.Sha256.Length == 0) { why = "אין טביעה לקובץ המלא"; return false; }
            string id;
            if (Runtime.ReadTrailer(selfExe, out id) == null) { why = "אין מנוע בסוף הקובץ הזה"; return false; }
            // מנוע אחר בגרסה החדשה: התוכנה החדשה + המנוע שלי ≠ הקובץ שפורסם. לא מורידים לשווא, וההצעה אומרת את הגודל האמיתי
            if (rel.AppEngine.Length > 0 && !id.StartsWith(rel.AppEngine, StringComparison.OrdinalIgnoreCase)) { why = "מנוע אחר בגרסה החדשה"; return false; }
            if (!Runtime.CanWrite(Path.GetDirectoryName(selfExe))) { why = "אי אפשר לכתוב בתיקיית התוכנה"; return false; }
            return true;
        }

        /// <summary>העדכון הקטן: מוריד את חלק התוכנה (דחוס), מדביק אחריו את המנוע ואת החלק האחרון מהקובץ שלנו כמו
        /// שהם, ובודק שהתוצאה היא **בדיוק** Subtext.exe שפורסם (גודל וטביעה). מחזיר null, או למה לא - ואז אין קובץ.</summary>
        internal static string FetchSlim(Release rel, string selfExe, string outExe, Transfer tr)
        {
            string gz = Path.Combine(Path.GetTempPath(), "Subtext-app-" + rel.Version + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".gz");
            try
            {
                string e = FetchFile(rel.AppUrl, gz, rel.AppSize, rel.AppSha256, 20000, tr);
                if (e != null) return e;
                string id;
                long[] eng = Runtime.ReadTrailer(selfExe, out id);
                if (eng == null) return Lang.T("אין מנוע בסוף הקובץ הנוכחי.");
                using (FileStream o = new FileStream(outExe, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    using (FileStream gs = File.OpenRead(gz))
                    using (GZipStream z = new GZipStream(gs, CompressionMode.Decompress))
                        z.CopyTo(o, 1 << 20);
                    using (FileStream s = new FileStream(selfExe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
                    {
                        s.Seek(eng[0], SeekOrigin.Begin);
                        s.CopyTo(o, 1 << 20);
                    }
                }
                long len = new FileInfo(outExe).Length;
                if ((rel.Size > 0 && len != rel.Size) ||
                    !string.Equals(Sha256Of(outExe), rel.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(outExe); }
                    catch { }
                    // הצפוי כשהמנוע בגרסה החדשה אחר: התוכנה החדשה + המנוע הישן ≠ הקובץ שפורסם
                    return Lang.T("הקובץ שנבנה לא זהה לגרסה שפורסמה.");
                }
                return null;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(outExe)) File.Delete(outExe); }
                catch { }
                return ErrorText.Of(ex);
            }
            finally
            {
                try { if (File.Exists(gz)) File.Delete(gz); }
                catch { }
            }
        }

        /// <summary>כמו FetchFile, בלי ביטול ובלי מעקב משותף (נשאר בשביל test-release).</summary>
        internal static string Fetch(string url, string tmp, long expectSize, string expectSha, ref long total, ref long got)
        {
            Transfer tr = new Transfer();
            tr.Total = total;
            string e = FetchFile(url, tmp, expectSize, expectSha, 1000000, tr);
            total = tr.Total; got = tr.Got;
            return e;
        }

        /// <summary>מוריד לקובץ, ובודק שהוא בדיוק מה שפורסם: לא דף חסימה של סינון,
        /// לא קובץ שנקטע באמצע, ואותה טביעה שגיטהאב מפרסם. מחזיר null, או הודעה למשתמש.
        ///
        /// **עד 0.8.0 נבדק רק שהקובץ גדול מ-1MB.** חיבור שנפל אחרי 20MB השאיר קובץ
        /// חתוך, והוא היה מחליף את התוכנה. נפרד כדי ש-test-release יריץ אותו מול שרת מדומה.
        /// <paramref name="minSize"/>: מתחת לזה זו לא תוכנה (העדכון הקטן - הרבה פחות ממגה).</summary>
        internal static string FetchFile(string url, string tmp, long expectSize, string expectSha, long minSize, Transfer tr)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "Subtext/" + App.Version;
                req.Timeout = 20000;
                req.ReadWriteTimeout = 60000;
                tr.Req = req;
                if (tr.Cancel) return Lang.T("ההורדה בוטלה.");
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                {
                    if (res.ContentLength > 0) tr.Total = res.ContentLength;
                    byte[] head = new byte[64];
                    int headLen = 0;
                    using (Stream src = res.GetResponseStream())
                    using (FileStream dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 18))
                    {
                        byte[] buf = new byte[1 << 18];
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (tr.Cancel) return Lang.T("ההורדה בוטלה.");
                            if (headLen < head.Length)
                            {
                                int k = Math.Min(n, head.Length - headLen);
                                Array.Copy(buf, 0, head, headLen, k);
                                headLen += k;
                            }
                            dst.Write(buf, 0, n);
                            tr.Got += n;
                        }
                    }
                    if (ErrorText.IsWebPage(res.ContentType, head, headLen)) return ErrorText.Filtered;
                    if (res.ContentLength > 0 && tr.Got != res.ContentLength) return Lang.T("ההורדה נקטעה באמצע. אפשר לנסות שוב.");
                }
                long len = new FileInfo(tmp).Length;
                if (len < minSize) return Lang.T("הקובץ שהתקבל קטן מדי - ההורדה נכשלה.");
                if (expectSize > 0 && len != expectSize) return Lang.T("ההורדה נקטעה באמצע. אפשר לנסות שוב.");
                if (!string.IsNullOrEmpty(expectSha) &&
                    !string.Equals(Sha256Of(tmp), expectSha, StringComparison.OrdinalIgnoreCase))
                    return Lang.T("הקובץ שירד לא זהה לגרסה שפורסמה. אפשר לנסות שוב.");
                return null;
            }
            catch (WebException wex)
            {
                if (tr.Cancel) return Lang.T("ההורדה בוטלה.");
                return ErrorText.Web(wex, Lang.T("הקובץ לא נמצא בשרת. אפשר לנסות שוב מאוחר יותר."));
            }
            catch (IOException ioex)
            {
                if (tr.Cancel) return Lang.T("ההורדה בוטלה.");
                // כונן מלא נשאר כונן מלא; כל השאר כאן הוא חיבור שנפל באמצע הקריאה
                string m = ErrorText.Of(ioex);
                return m.StartsWith(Lang.T("הפעולה לא הצליחה.")) ? Lang.T("החיבור נותק באמצע. אפשר לנסות שוב.") : m;
            }
            finally { tr.Req = null; }
        }

        internal static string Sha256Of(string path)
        {
            using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
                return BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "");
        }

        /// <summary>כשההחלפה האוטומטית לא הצליחה - לא סוגרים את התוכנה
        /// ולא משאירים את המשתמש בלי כלום. אומרים איפה הקובץ ופותחים את
        /// התיקייה, והעותק הישן ממשיך לעבוד.</summary>
        private static void ManualUpdate(Form owner, string tmp, string why)
        {
            int r = Ui.Msg(owner, Lang.T("לא הצלחתי להחליף את הקובץ"),
                Lang.T("הגרסה החדשה ירדה, אבל לא הצלחתי להחליף את הקובץ הקיים.") +
                Environment.NewLine + Theme.Ltr(why) + Environment.NewLine + Environment.NewLine +
                Lang.T("אפשר לסגור את התוכנה ולהעתיק את הקובץ החדש במקום הישן."),
                Ico.Info, Lang.T("לפתוח את התיקייה"), Lang.T("אחר כך"));
            if (r != 0) return;
            try { Process.Start("explorer.exe", "/select,\"" + tmp + "\""); }
            catch { }
        }
    }

    /// <summary>האם העותק שרץ הותקן, או שהוא קובץ בודד שמישהו הוריד.
    /// המתקין משאיר installed.txt ליד ה-EXE ורישום ב-HKCU; שניהם נבדקים
    /// מול התיקייה שבה ה-EXE **באמת** יושב, כי אפשר להעתיק תיקייה שלמה
    /// לדיסק-און-קי ואז הסימן משקר.</summary>
    internal static class Install
    {
        public const string Marker = "installed.txt";
        public const string RegApp = "Software\\SubtitleStudio";

        public static bool IsInstalled()
        {
            try
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);

                // בחירה מפורשת של המשתמש גוברת על כל סימן אחר
                if (File.Exists(Path.Combine(dir, "portable.txt"))) return false;

                string marker = Path.Combine(dir, Marker);
                if (File.Exists(marker))
                {
                    foreach (string line in File.ReadAllLines(marker, Encoding.UTF8))
                    {
                        string t = line.Trim();
                        if (!t.StartsWith("dir=", StringComparison.OrdinalIgnoreCase)) continue;
                        if (SameDir(t.Substring(4).Trim(), dir)) return true;
                        break;                       // הסימן קיים אבל מצביע למקום אחר
                    }
                }

                using (Microsoft.Win32.RegistryKey k =
                       Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RegApp))
                {
                    if (k != null)
                    {
                        string v = k.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(v) && SameDir(v, dir)) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public const string RegUninstall = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\SubtitleStudio";

        /// <summary>**אחרי עדכון קטן המתקין לא רץ** (0.8.8), ולכן הגרסה החדשה מעדכנת בעצמה את מה שהוא היה כותב על
        /// הגרסה: installed.txt, ורשומת ״אפליקציות מותקנות״. רק עותק מותקן, רק רשומה שמצביעה לתיקייה שלו, ורק כשהגרסה
        /// הרשומה שונה. נקרא בהפעלה (לא בבדיקות).</summary>
        public static void Refresh()
        {
            Refresh(Application.ExecutablePath, RegUninstall, RegApp);
            // ״פתיחה באמצעות ▸ Subtext״ (0.8.9): עדכון קטן לא מריץ את המתקין, אז עותק מותקן מוודא בעצמו. נייד - לא
            if (IsInstalled())
            {
                string err = OpenWith.Ensure(OpenWith.Classes, Application.ExecutablePath);
                if (err != null) Ai.Log("פתיחה באמצעות: " + err);
            }
        }

        internal static bool Refresh(string exe, string uninstallKey, string appKey)
        {
            bool changed = false;
            try
            {
                string dir = Path.GetDirectoryName(exe);
                if (File.Exists(Path.Combine(dir, "portable.txt"))) return false;
                long size = new FileInfo(exe).Length;
                string marker = Path.Combine(dir, Marker);
                if (File.Exists(marker))
                {
                    string[] lines = File.ReadAllLines(marker, Encoding.UTF8);
                    bool ours = false, stale = false;
                    foreach (string l in lines)
                    {
                        if (l.StartsWith("dir=", StringComparison.OrdinalIgnoreCase) && SameDir(l.Substring(4).Trim(), dir)) ours = true;
                        if (l.StartsWith("version=", StringComparison.OrdinalIgnoreCase) && l.Substring(8).Trim() != App.Version) stale = true;
                    }
                    if (ours && stale)
                    {
                        for (int i = 0; i < lines.Length; i++)
                        {
                            if (lines[i].StartsWith("version=", StringComparison.OrdinalIgnoreCase)) lines[i] = "version=" + App.Version;
                            else if (lines[i].StartsWith("date=", StringComparison.OrdinalIgnoreCase))
                                lines[i] = "date=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                            else if (lines[i].StartsWith("size=", StringComparison.OrdinalIgnoreCase))
                                lines[i] = "size=" + size.ToString(CultureInfo.InvariantCulture);
                        }
                        File.WriteAllLines(marker, lines, Encoding.UTF8);
                        changed = true;
                    }
                }
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(uninstallKey, true))
                {
                    if (k != null && SameDir(k.GetValue("InstallLocation") as string, dir) &&
                        (k.GetValue("DisplayVersion") as string) != App.Version)
                    {
                        k.SetValue("DisplayVersion", App.Version);
                        long un = 0;
                        try { un = new FileInfo(Path.Combine(dir, "uninstall.exe")).Length; }
                        catch { }
                        k.SetValue("EstimatedSize", (int)((size + un) / 1024), Microsoft.Win32.RegistryValueKind.DWord);
                        changed = true;
                    }
                }
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(appKey, true))
                {
                    if (k != null && SameDir(k.GetValue("InstallLocation") as string, dir) &&
                        (k.GetValue("Version") as string) != App.Version)
                    {
                        k.SetValue("Version", App.Version);
                        changed = true;
                    }
                }
            }
            catch { }
            return changed;
        }

        private static bool SameDir(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try
            {
                a = Path.GetFullPath(a).TrimEnd('\\');
                b = Path.GetFullPath(b).TrimEnd('\\');
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }

    /// <summary>חלון התקדמות להורדת עדכון. **עם ״ביטול״** - עד 0.8.8 לא היה איך לעצור הורדה של 37 מגה בקו איטי.</summary>
    internal class DownloadDlg : Form
    {
        private double _p;
        private string _title, _sub = "";
        private readonly Btn _cancel;

        /// <summary>שורה מתחת לגודל (״רק התוכנה - מנוע הווידאו כבר אצלכם״), או ריק.</summary>
        public string Note = "";
        public event EventHandler Canceled;

        public DownloadDlg(string title)
        {
            _title = title;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Panel;
            RightToLeft = Theme.UiRtl;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(430), Theme.S(196));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            _cancel = new Btn();
            _cancel.Text = Lang.T("ביטול");
            _cancel.Kind = BtnKind.Ghost;
            int bw = Math.Max(Theme.S(110), _cancel.NeedWidth()), pad = Theme.S(24);
            // הכפתורים בצד השמאלי בעברית, בימני באנגלית - כמו בכל חלון
            _cancel.SetBounds(Lang.Rtl ? pad : ClientSize.Width - pad - bw, Theme.S(138), bw, Theme.S(38));
            _cancel.Click += delegate { DoCancel(); };
            Controls.Add(_cancel);
            KeyPreview = true;
            KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) DoCancel(); };
            Load += delegate { Native.SetRoundedCorners(Handle); };
            // בדיקת הקצה-לקצה: ״ביטול״ לבד אחרי שנייה וחצי (ראו UpdateDlg)
            if (Updater.TestClick == "cancel")
            {
                System.Windows.Forms.Timer auto = new System.Windows.Forms.Timer();
                auto.Interval = 1500;
                auto.Tick += delegate { auto.Stop(); auto.Dispose(); DoCancel(); };
                Shown += delegate { auto.Start(); };
            }
        }

        private void DoCancel()
        {
            if (!_cancel.Enabled) return;
            _cancel.Enabled = false;
            _cancel.Text = Lang.T("מבטל...");
            _cancel.Invalidate();
            if (Canceled != null) Canceled(this, EventArgs.Empty);
        }

        public void SetProgress(double p, long got, long total)
        {
            _p = p;
            // כל גודל עטוף לבד: בלי זה ״37 MB״ בתוך משפט עברי מתהפך ל-״MB 37״
            // (נראה בצילום של השדרוג 0.7.1 ל-0.7.2). את המשפט כולו לא עוטפים -
            // אז ״מתוך״ היה נקרא הפוך, ״37 מתוך 1.2״.
            _sub = Theme.Ltr(MediaInfo.FormatSize(got)) +
                   (total > 0 ? Lang.F(" מתוך {0}", Theme.Ltr(MediaInfo.FormatSize(total))) : "");
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            using (SolidBrush b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, ClientRectangle);
            Theme.DrawRound(g, new RectangleF(0, 0, Width - 1, Height - 1), 12, Theme.Border, 1f);
            int pad = Theme.S(24);
            Theme.Str(g, _title, Theme.Big, Theme.Text, new RectangleF(pad, Theme.S(22), Width - pad * 2, Theme.S(26)), Theme.SfUi);
            Theme.Str(g, Theme.Ltr(_sub), Theme.Small, Theme.TextDim,
                new RectangleF(pad, Theme.S(50), Width - pad * 2, Theme.S(20)), Theme.SfUi);
            if (!string.IsNullOrEmpty(Note))
                Theme.Str(g, Note, Theme.Small, Theme.Good, new RectangleF(pad, Theme.S(70), Width - pad * 2, Theme.S(20)), Theme.SfUi);
            RectangleF bar = new RectangleF(pad, Theme.S(102), Width - pad * 2, Theme.S(12));
            Theme.FillRound(g, bar, bar.Height / 2, Theme.Mix(Theme.PanelAlt, Theme.Border, 0.6f));
            float w = (float)(bar.Width * Math.Max(0.02, Math.Min(1, _p)));
            // מתמלא מכיוון הקריאה, כמו חלון ההתקדמות: עד 0.8.1 תמיד משמאל, גם בעברית
            RectangleF fill = Theme.Mir(new RectangleF(0, 0, Width, Height), new RectangleF(bar.Right - w, bar.Y, w, bar.Height));
            Theme.FillRound(g, fill, bar.Height / 2, Theme.Accent);
        }
    }
}

namespace SubtitleStudio
{
    /// <summary>חלון "על התוכנה" - גרסה, מנוע וידאו ועדכונים.</summary>
    /// <summary>״על התוכנה״ - זהות, גרסה, רישיון וקישורים. **בלי מתגים.**
    ///
    /// עד 0.6.4 ישבו כאן גם מתג העדכונים וניהול מנוע הווידאו, כי לא היה
    /// חלון הגדרות. עכשיו יש - וחלון ״אודות״ בכל תוכנה אחרת הוא מסך קריאה
    /// בלבד. מה שנשאר כאן שייך לזהות התוכנה: מי היא, איזו גרסה, לפי איזה
    /// רישיון, ואיפה הקוד.</summary>
    internal class AboutDlg : Dlg
    {
        private Lbl _status;

        public AboutDlg() : base(Lang.T("על התוכנה"), Ico.Info, 540)
        {
            Subtitle = Lang.F("Subtext · אולפן הכתוביות · גרסה {0}", App.Version);

            Lbl what = Hint(Lang.T("תוכנה חופשית ליצירה, לתיקון ולהטמעה של כתוביות בעברית.") + Environment.NewLine +
                            Lang.T("רצה בלי התקנה ובלי אינטרנט - הכול נמצא בתוך הקובץ הזה.") + Environment.NewLine +
                            Lang.T("הפעולות היחידות שיוצאות החוצה הן התרגום, התמלול והעוזר."));
            Row(what, 60, 14);

            Section(Lang.T("גרסה"));
            Lbl ver = Hint(Lang.F("גרסה {0}   ·   {1}   ·   {2}", Theme.Ltr(App.Version), (Install.IsInstalled() ? Lang.T("עותק מותקן") : Lang.T("עותק נייד")), Theme.Ltr(IntPtr.Size == 8 ? "64 bit" : "32 bit")));
            Row(ver, 20, 6);

            _status = Hint(string.IsNullOrEmpty(Settings.LastCheck)
                ? Lang.T("לחצו ״בדיקת עדכון״ כדי לראות אם יצאה גרסה חדשה.")
                : Lang.F("נבדק לאחרונה: {0}", Theme.Ltr(Settings.LastCheck)));
            Row(_status, 32, 6);

            Btn copy = Small(Lang.T("העתקת פרטי הגרסה"), Ico.Copy);
            copy.Click += delegate { CopyDiagnostics(); };
            Row(copy, 30, 16);

            Section(Lang.T("רישיון"));
            Lbl lic = Hint(Lang.F("הקוד של התוכנה חופשי (רישיון {0}) - מותר לקחת אותו,\r\nלשנות ולבנות ממנו מה שרוצים. מנוע העיבוד {1} מגיע ברישיון {2},\r\nהגופן {3} ברישיון {4}, ומילון האיות (יורד בנפרד) ברישיון {5}.\r\nהנוסח המלא של כולם נמצא בתוך הקובץ.", Theme.Ltr("MIT"), Theme.Ltr("FFmpeg"), Theme.Ltr("GPLv3"), Theme.Ltr("IBM Plex Sans Hebrew"), Theme.Ltr("OFL"), Theme.Ltr("AGPLv3")));
            Row(lic, 84, 6);

            Btn save = Small(Lang.T("שמירת נוסח הרישיונות לתיקייה"), Ico.Save);
            save.Click += delegate { SaveLicenses(); };
            Row(save, 30, 16);

            Section(Lang.T("קוד ותמיכה"));
            Btn src = Small(Lang.T("קוד המקור באינטרנט"), Ico.Export);
            src.Click += delegate { Open("https://github.com/" + App.Repo); };
            Row(src, 30, 6);

            Btn iss = Small(Lang.T("דיווח על תקלה או בקשה"), Ico.Chat);
            iss.Click += delegate { Open("https://github.com/" + App.Repo + "/issues"); };
            Row(iss, 30, 6);

            Btn log = Small(Lang.T("יומן השינויים המלא"), Ico.List);
            log.Click += delegate { Open("https://github.com/" + App.Repo + "/blob/main/CHANGELOG.md"); };
            Row(log, 30, 6);

            Buttons(Lang.T("בדיקת עדכון עכשיו"), Ico.Refresh, Lang.T("סגירה"));
        }

        private Btn Small(string text, Ico icon)
        {
            Btn b = new Btn();
            b.Text = text;
            b.Kind = BtnKind.Tool;
            b.Font = Theme.Small;
            b.Icon = icon;
            b.IconSize = Theme.S(14);
            return b;
        }

        private static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(url); }
            catch { }
        }

        /// <summary>שורה אחת להדביק בדיווח על תקלה. בלי זה מי שמדווח צריך
        /// לתאר במילים איזו גרסה של ווינדוס יש לו.</summary>
        private void CopyDiagnostics()
        {
            string s = "Subtext " + App.Version +
                       " | " + (Install.IsInstalled() ? "installed" : "portable") +
                       " | " + (IntPtr.Size == 8 ? "x64" : "x86") +
                       " | Windows " + Environment.OSVersion.Version +
                       " | .NET " + Environment.Version +
                       " | engine " + (Ff.IsOwnEngine ? "embedded" : "system");
            try { Clipboard.SetText(s); Ui.Info(this, Lang.T("הועתק"), s); }
            catch { Ui.Error(this, Lang.T("לא הועתק"), s); }
        }

        /// <summary>כותב את שלושת נוסחי הרישיון מהמשאבים לתיקייה שהמשתמש בוחר.
        /// ‏GPLv3 דורש שהנוסח ילווה את התוכנה - ההטמעה בקובץ מספיקה, וזה מנגיש אותו.</summary>
        private void SaveLicenses()
        {
            FolderBrowserDialog fb = new FolderBrowserDialog();
            fb.Description = Lang.T("לאן לשמור את נוסחי הרישיון?");
            if (fb.ShowDialog(this) != DialogResult.OK) { fb.Dispose(); return; }
            string dir = fb.SelectedPath;
            fb.Dispose();

            string[][] files = new string[][]
            {
                new string[] { "MIT.txt",      "Subtext-MIT.txt" },
                new string[] { "MIT-GifX.txt", "GifX-encoder-MIT.txt" },
                new string[] { "GPL-3.0.txt",  "FFmpeg-GPLv3.txt" },
                new string[] { "OFL-1.1.txt",  "IBM-Plex-font-OFL.txt" },
                new string[] { "AGPL-3.0.txt", "Hspell-dictionary-AGPLv3.txt" }
            };
            int n = 0;
            string err = null;
            foreach (string[] f in files)
            {
                try
                {
                    using (System.IO.Stream st = System.Reflection.Assembly.GetExecutingAssembly()
                        .GetManifestResourceStream(f[0]))
                    {
                        if (st == null) continue;
                        using (System.IO.FileStream fs = System.IO.File.Create(System.IO.Path.Combine(dir, f[1])))
                            st.CopyTo(fs);
                        n++;
                    }
                }
                catch (Exception ex) { err = ex.Message; }
            }
            if (n > 0) Ui.Info(this, Lang.T("נשמר"), Lang.F("נכתבו {0} קבצים אל\r\n{1}", n, Theme.Ltr(dir)));
            else Ui.Error(this, Lang.T("לא נשמר"), err != null ? err : Lang.T("לא נמצאו נוסחי רישיון בקובץ."));
        }

        /// <summary>מוחק את המנוע שהתוכנה פרסה. סטטי כי גם חלון ההגדרות
        /// מציע את זה, ואין סיבה לשתי הודעות שונות לאותה פעולה.</summary>
        public static void RemoveEngine(Form owner)
        {
            if (!Ui.Confirm(owner, Lang.T("למחוק את מנוע העיבוד?"),
                Lang.T("התוכנה תפרוס אותו מחדש בהפעלה הבאה (כמה שניות)."), Lang.T("למחוק"), Lang.T("ביטול"))) return;
            string msg;
            bool ok = Runtime.Remove(out msg);
            if (ok) Ui.Info(owner, Lang.T("נמחק"), msg);
            else Ui.Error(owner, Lang.T("לא נמחק"), msg);
        }

        private void SetStatus(string text, Color color)
        {
            _status.Text = text;
            _status.Color = color;
            _status.Invalidate();
        }

        private bool _checking;

        protected override bool OnOk()
        {
            // הבדיקה יוצאת לרשת ויכולה לקחת עד 12 שניות. על חוט הממשק
            // זה נראה למשתמש כמו תוכנה תקועה, אז היא רצה ברקע.
            if (_checking) return false;
            _checking = true;
            SetStatus(Lang.T("בודק..."), Theme.TextDim);
            Refresh();

            Thread th = new Thread(delegate ()
            {
                string err;
                Updater.Release rel = Updater.Check(out err);
                ChangeSummary sum = rel != null && App.IsNewer(rel.Version)
                    ? Changelog.Fetch(App.Version, rel.Version) : null;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _checking = false;
                        if (IsDisposed) return;
                        if (rel == null)
                            SetStatus(err == null ? Lang.T("לא הצלחתי לבדוק כרגע.") : err, Theme.Warn);
                        else if (!App.IsNewer(rel.Version))
                            SetStatus(Lang.T("הגרסה שלכם היא העדכנית ביותר."), Theme.Good);
                        else
                        {
                            SetStatus(Lang.F("יש גרסה חדשה: {0}", rel.Version), Theme.Accent);
                            Updates.Offer(this, rel, sum);
                        }
                    });
                }
                catch { _checking = false; }
            });
            th.IsBackground = true;
            th.Start();
            return false;                       // החלון נשאר פתוח
        }
    }

    /// <summary>פריט אחד ביומן: מה השתנה, ובאיזו גרסה.</summary>
    internal class ChangeItem
    {
        public string Kind = "";        // major / feature / fix
        public string Text = "";
        public string Version = "";
    }

    internal class ChangeGroup
    {
        public string Title = "";
        public readonly List<string> Items = new List<string>();
    }

    /// <summary>תקציר מוכן להצגה: כותרת, קבוצות, וכמה גרסאות דילגו.</summary>
    internal class ChangeSummary
    {
        public string Headline = "";
        public string From = "", To = "";
        public int Jump;
        public readonly List<string> Versions = new List<string>();
        public readonly List<ChangeGroup> Groups = new List<ChangeGroup>();
        public int Majors, Features, Fixes;

        public bool Empty { get { return Groups.Count == 0; } }
    }

    /// <summary>יומן השינויים הקריא-למכונה שבשורש המאגר.
    ///
    /// **למה לא לקחת את זה מה-Release.** ‏`/releases/latest` מחזיר גרסה
    /// **אחת**, ולכן מי שנשאר על 0.3 וקפץ ל-0.6.4 ראה רק מה השתנה בגרסה
    /// האחרונה - ועוד חתוך ב-400 תווים. הטקסט של ה-Release גם כתוב
    /// לקריאה בדפדפן: כותרות Markdown, ציטוטים, פסקאות שלמות. אי אפשר
    /// לקצר אותו בלי לחתוך באמצע משפט.
    ///
    /// ‏`changelog.json` הוא רשימה מתויגת - כל שינוי הוא שורה אחת עם
    /// תווית major/feature/fix. מכאן אפשר **לבנות** תקציר לפי גודל
    /// הקפיצה, במקום לחתוך אחד קיים.
    ///
    /// נקרא מ-raw.githubusercontent.com ולא מה-API: אין שם מגבלת קצב לפי
    /// כתובת IP, וזה חשוב כשכל הפעלה בודקת עדכון.</summary>
    internal static class Changelog
    {
        private const string RawUrl =
            "https://raw.githubusercontent.com/" + App.Repo + "/main/changelog.json";

        /// <summary>מוריד את היומן ובונה תקציר. מחזיר null אם אין רשת -
        /// דיאלוג העדכון יציג אז את הטקסט של ה-Release במקום.</summary>
        public static ChangeSummary Fetch(string from, string to)
        {
            try
            {
                ServicePointManager.SecurityProtocol =
                    (SecurityProtocolType)3072 | (SecurityProtocolType)768;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(RawUrl);
                req.UserAgent = "Subtext/" + App.Version;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                string json;
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                    json = sr.ReadToEnd();
                return Build(json, from, to);
            }
            catch { return null; }
        }

        /// <summary>בונה את התקציר מתוך ה-JSON. נפרד מ-Fetch כדי שאפשר
        /// יהיה לבדוק את כללי הקיצור בלי רשת.</summary>
        public static ChangeSummary Build(string json, string from, string to)
        {
            Dictionary<string, object> root;
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 8 * 1024 * 1024;
                root = js.DeserializeObject(json) as Dictionary<string, object>;
            }
            catch { return null; }
            if (root == null) return null;

            object[] arr = Get(root, "versions") as object[];
            if (arr == null) return null;

            // כל גרסה שגדולה מזו שרצה, ולא גדולה מזו שמוצעת. החסם העליון
            // נחוץ כי הקובץ נקרא מענף main, והוא יכול להכיל גרסה שכבר
            // נכתבה ועדיין לא שוחררה.
            List<string> vers = new List<string>();
            List<ChangeItem> items = new List<ChangeItem>();
            for (int i = 0; i < arr.Length; i++)
            {
                Dictionary<string, object> e = arr[i] as Dictionary<string, object>;
                if (e == null) continue;
                string v = Str(e, "v").Trim();
                if (v.Length == 0) continue;
                if (Cmp(v, from) <= 0) continue;
                if (!string.IsNullOrEmpty(to) && Cmp(v, to) > 0) continue;
                vers.Add(v);
                object[] its = Get(e, "items") as object[];
                if (its == null) continue;
                for (int k = 0; k < its.Length; k++)
                {
                    Dictionary<string, object> it = its[k] as Dictionary<string, object>;
                    if (it == null) continue;
                    // ‏"en": השורה באנגלית, מ-0.8.1. גרסאות ישנות מתעלמות מהשדה, ופריט
                    // בלי אנגלית מוצג בעברית (עדיף על שורה חסרה)
                    string s = Lang.IsEn ? Str(it, "en").Trim() : "";
                    if (s.Length == 0) s = Str(it, "s").Trim();
                    if (s.Length == 0) continue;
                    ChangeItem ci = new ChangeItem();
                    ci.Kind = Str(it, "t").Trim().ToLowerInvariant();
                    ci.Text = s;
                    ci.Version = v;
                    items.Add(ci);
                }
            }

            ChangeSummary sum = new ChangeSummary();
            sum.From = from; sum.To = to;
            sum.Jump = vers.Count;
            sum.Versions.AddRange(vers);
            if (vers.Count == 0) return sum;

            List<string> majors = OfKind(items, "major");
            List<string> feats = OfKind(items, "feature");
            List<string> fixes = OfKind(items, "fix");
            sum.Majors = majors.Count; sum.Features = feats.Count; sum.Fixes = fixes.Count;

            if (sum.Jump == 1)
            {
                // גרסה אחת: הכול, מקובץ לפי סוג
                Add(sum, Lang.T("חשוב לדעת"), majors, int.MaxValue);
                Add(sum, Lang.T("מה חדש"), feats, int.MaxValue);
                Add(sum, Lang.T("תיקונים"), fixes, int.MaxValue);
            }
            else if (sum.Jump <= 3)
            {
                // קפיצה קטנה: מה שחשוב במלואו, התיקונים כמספר. גם כאן יש
                // תקרה לתוספות - בלעדיה קפיצה של שלוש גרסאות עמוסות יוצאת
                // **ארוכה** מקפיצה של שש, שכן מוגבלת. התקרה חייבת לרדת עם
                // גודל הקפיצה, אחרת ה״קיצור״ הוא רק הבטחה.
                Add(sum, Lang.T("חשוב לדעת"), majors, int.MaxValue);
                Add(sum, Lang.T("מה חדש"), feats, 6);
                List<string> tail = new List<string>();
                int rest = Math.Max(0, feats.Count - 6);
                if (rest > 0) tail.Add(Lang.F("ועוד {0}", Count(rest, Lang.T("תוספת אחת"), Lang.T("תוספות"))));
                if (fixes.Count > 0) tail.Add(Lang.F("{0} ושיפורים", Count(fixes.Count, Lang.T("תיקון אחד"), Lang.T("תיקונים"))));
                if (tail.Count > 0) Tail(sum, string.Join(" · ", tail.ToArray()));
            }
            else
            {
                // קפיצה גדולה: רק הכותרות. **התקרה מתהדקת ככל שהקפיצה
                // גדלה** - מי שדילג על תשע גרסאות צריך פחות טקסט, לא יותר.
                // הוא ממילא לא יקרא ארבעים שורות, והמטרה כאן היא שילחץ
                // ״לעדכן״ - לא שיֵדע הכול.
                int nm = sum.Jump <= 6 ? 3 : 2;
                int nf = sum.Jump <= 6 ? 4 : 3;
                Add(sum, Lang.T("חשוב לדעת"), majors, nm);
                Add(sum, Lang.T("העיקר שנוסף"), feats, nf);
                List<string> tail = new List<string>();
                int rest = Math.Max(0, majors.Count - nm) + Math.Max(0, feats.Count - nf);
                if (rest > 0) tail.Add(Lang.F("ועוד {0}", Count(rest, Lang.T("תוספת אחת"), Lang.T("תוספות"))));
                if (fixes.Count > 0) tail.Add(Count(fixes.Count, Lang.T("תיקון אחד"), Lang.T("תיקונים")));
                if (tail.Count > 0) Tail(sum, string.Join(" · ", tail.ToArray()));
            }

            string newest = vers[0], oldest = vers[0];
            for (int i = 1; i < vers.Count; i++)
            {
                if (Cmp(vers[i], newest) > 0) newest = vers[i];
                if (Cmp(vers[i], oldest) < 0) oldest = vers[i];
            }
            sum.Headline = sum.Jump == 1
                ? Lang.F("מה השתנה בגרסה {0}", newest)
                : Lang.F("דילגתם על {0} ({1} ← {2}) — הנה העיקר", Count(sum.Jump, Lang.T("גרסה אחת"), Lang.T("גרסאות")), oldest, newest);
            return sum;
        }

        /// <summary>״תיקון אחד״ מול ״7 תיקונים״. ‏״1 תיקונים״ נראה כמו באג.</summary>
        private static string Count(int n, string singular, string plural)
        {
            return n == 1 ? singular : n.ToString(CultureInfo.InvariantCulture) + " " + plural;
        }

        private static void Add(ChangeSummary sum, string title, List<string> src, int max)
        {
            if (src.Count == 0) return;
            ChangeGroup g = new ChangeGroup();
            // ״תיקונים״ הוא גם כותרת (״Fixes״) וגם מילה במשפט (״23 fixes״): בעברית
            // אין הבדל, באנגלית זו אות גדולה. התרגום באות קטנה, והכותרת מתוקנת כאן.
            g.Title = Lang.Rtl || title.Length == 0 ? title : char.ToUpperInvariant(title[0]) + title.Substring(1);
            for (int i = 0; i < src.Count && i < max; i++) g.Items.Add(src[i]);
            sum.Groups.Add(g);
        }

        private static void Tail(ChangeSummary sum, string line)
        {
            ChangeGroup g = new ChangeGroup();
            g.Title = Lang.T("ובנוסף");
            g.Items.Add(line);
            sum.Groups.Add(g);
        }

        private static List<string> OfKind(List<ChangeItem> items, string kind)
        {
            List<string> r = new List<string>();
            for (int i = 0; i < items.Count; i++)
                if (items[i].Kind == kind) r.Add(items[i].Text);
            return r;
        }

        /// <summary>השוואת גרסאות. ‏App.Parse מטפל ב-v מוביל ובחלקים לא-מספריים.</summary>
        public static int Cmp(string a, string b)
        {
            int[] x = App.Parse(a), y = App.Parse(b);
            for (int i = 0; i < 3; i++)
            {
                if (x[i] > y[i]) return 1;
                if (x[i] < y[i]) return -1;
            }
            return 0;
        }

        private static object Get(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v = Get(d, key);
            return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }

    internal static class Updates
    {
        /// <summary>בדיקה שקטה בהפעלה - מציעה עדכון רק אם באמת יש.</summary>
        public static void CheckSilent(Form owner)
        {
            if (!Settings.AutoUpdate) return;

            Thread t = new Thread(delegate ()
            {
                string err;
                Updater.Release rel = Updater.Check(out err);
                if (rel != null)
                {
                    // מתי נבדק בפעם האחרונה - מוצג ב״על התוכנה״
                    Settings.LastCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm",
                        System.Globalization.CultureInfo.InvariantCulture);
                }
                if (rel == null || !App.IsNewer(rel.Version)) return;
                // עוד על חוט הרקע: הבאת היומן היא בקשת רשת שנייה,
                // וחלון ההצעה לא אמור להיפתח לפני שיש לו מה להראות.
                ChangeSummary sum = Changelog.Fetch(App.Version, rel.Version);
                try
                {
                    owner.BeginInvoke((MethodInvoker)delegate { Offer(owner, rel, sum); });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public static void Offer(Form owner, Updater.Release rel) { Offer(owner, rel, null); }

        /// <summary>‏<paramref name="sum"/> נאסף מראש על חוט הרקע. מותר לו
        /// להיות null - אז החלון מציג את הטקסט של ה-Release. מה שאסור הוא
        /// למשוך אותו כאן: זה חוט הממשק, וההורדה יכולה לקחת עשר שניות.</summary>
        public static void Offer(Form owner, Updater.Release rel, ChangeSummary sum)
        {
            using (UpdateDlg d = new UpdateDlg(rel, sum))
            {
                d.ShowDialog(owner);
                if (!d.Ok) return;
            }
            // בלי בדיקה על rel.Url כאן: העותק המותקן מתעדכן דרך SetupUrl,
            // ו-DownloadAndApply הוא זה שיודע להבחין בין שני הערוצים.
            Updater.DownloadAndApply(owner, rel);
        }
    }
}
