using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SubtitleStudio
{
    /// <summary>**עותק אחד של התוכנה** (בדיקת חוויה, 2.12.2026, ממצא 5: ארבעה עותקים נערמו בדיוק זה על זה, שלושה ריקים, ונראה כאילו
    /// העבודה נעלמה). העותק הראשון מחזיק מוטקס ומקשיב בצינור בשם; פתיחה נוספת (מסך התחל, לחיצה כפולה על קובץ, ״פתיחה באמצעות״)
    /// שולחת לו את הנתיב ויוצאת, והוא עולה לחזית ופותח את הקובץ.
    /// - **לפי נתיב ה-EXE** (וסשן ההתחברות): עותק נייד או בנייה מ-dist לא מוסרים קבצים לתוכנה המותקנת, ולהפך.
    /// - **הפעלה מחדש** (החלפת שפה, עדכון) מעבירה ``--after &lt;pid&gt;``: החדש מחכה שהישן ייצא. בלי זה הוא היה מוסר את עצמו
    ///   לעותק שנסגר ונעלם. גרסאות עד 0.8.50 לא מחזיקות מוטקס, אז עדכון מהן לא צריך את זה.
    /// - הראשון לא עונה (תקוע, או נסגר בדיוק עכשיו) - עדיף עוד חלון מכלום.
    /// - **בבדיקות (SUBSTUDIO_TEST) כבוי** - הן מפעילות כמה עותקים בכוונה.</summary>
    internal static class SingleInstance
    {
        internal const string AfterArg = "--after";

        private static Mutex _mutex;
        private static string _pipe;
        private static readonly object _lock = new object();
        private static readonly List<string> _queue = new List<string>();
        private static Action<string> _handler;

        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int pid);
        private const int ASFW_ANY = -1;

        private static string Id(string exe)
        {
            string key = (exe ?? "").ToLowerInvariant() + "|" + Process.GetCurrentProcess().SessionId;
            using (SHA256 h = SHA256.Create())
            {
                byte[] d = h.ComputeHash(Encoding.UTF8.GetBytes(key));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(d[i].ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>true - התהליך הזה הוא התוכנה; false - הקובץ (או סתם ״תעלה לחזית״) נמסר לעותק שכבר פתוח, וצריך לצאת.</summary>
        internal static bool Claim(string exe, string path, int afterPid)
        {
            if (Environment.GetEnvironmentVariable("SUBSTUDIO_TEST") == "1") return true;
            try
            {
                if (afterPid > 0) WaitExit(afterPid, 30000);
                string id = Id(exe);
                _pipe = "Subtext-" + id;
                bool created;
                _mutex = new Mutex(true, "Local\\Subtext-" + id, out created);
                if (!created && !Take(0))
                {
                    if (Send(path)) return false;
                    // אולי הראשון בדיוק נסגר: עוד רגע, ואז ממשיכים בכל מקרה
                    if (!Take(3000)) { _mutex.Dispose(); _mutex = null; return true; }
                }
                Thread t = new Thread(Serve);
                t.IsBackground = true;
                t.Name = "single-instance";
                t.Start();
                return true;
            }
            catch { return true; }
        }

        private static bool Take(int ms)
        {
            try { return _mutex.WaitOne(ms); }
            catch (AbandonedMutexException) { return true; }        // הקודם יצא בלי לשחרר - עכשיו הוא שלנו
        }

        private static void WaitExit(int pid, int ms)
        {
            try { using (Process p = Process.GetProcessById(pid)) p.WaitForExit(ms); }
            catch { }                                                // כבר יצא
        }

        private static bool Send(string path)
        {
            try
            {
                AllowSetForegroundWindow(ASFW_ANY);                  // הראשון רשאי לעלות לחזית - בלעדיו ווינדוס רק מהבהב בשורת המשימות
                using (NamedPipeClientStream c = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut))
                {
                    c.Connect(3000);
                    byte[] b = Encoding.UTF8.GetBytes((path ?? "") + "\n");
                    c.Write(b, 0, b.Length);
                    c.Flush();
                    return c.ReadByte() == 'k';
                }
            }
            catch { return false; }
        }

        private static void Serve()
        {
            while (true)
            {
                try
                {
                    using (NamedPipeServerStream s = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.None))
                    {
                        s.WaitForConnection();
                        List<byte> buf = new List<byte>();
                        int c;
                        while ((c = s.ReadByte()) >= 0 && c != '\n' && buf.Count < 32768) buf.Add((byte)c);
                        s.WriteByte((byte)'k');
                        s.Flush();
                        try { s.WaitForPipeDrain(); } catch { }
                        Deliver(Encoding.UTF8.GetString(buf.ToArray()).Trim());
                    }
                }
                catch { Thread.Sleep(500); }
            }
        }

        private static void Deliver(string path)
        {
            Action<string> h;
            lock (_lock)
            {
                h = _handler;
                if (h == null) { _queue.Add(path); return; }        // החלון עוד לא מוכן - יקבל ב-Listen
            }
            try { h(path); } catch { }
        }

        /// <summary>החלון הראשי מוכן לקבל: כל פתיחה נוספת מגיעה לכאן (בחוט של הצינור - לעבור לחוט הממשק).</summary>
        internal static void Listen(Action<string> handler)
        {
            List<string> waiting;
            lock (_lock)
            {
                _handler = handler;
                waiting = new List<string>(_queue);
                _queue.Clear();
            }
            foreach (string p in waiting) try { handler(p); } catch { }
        }

        /// <summary>הארגומנטים להפעלה מחדש של התוכנה מתוך התהליך הזה.</summary>
        internal static string AfterMe { get { return AfterArg + " " + Process.GetCurrentProcess().Id.ToString(System.Globalization.CultureInfo.InvariantCulture); } }
    }
}
