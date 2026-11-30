using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SubtitleStudio
{
    /// <summary>מה המחשב הזה מסוגל להריץ (0.8.46, הרתמה למודלים מקומיים).
    ///
    /// **רוב המשתמשים עם מחשב חלש בהרבה משל בנימין** (בנימין, 16.11): 4 ליבות ישנות, 8GB זיכרון שמהם פנויים 3-4,
    /// בלי כרטיס מסך. התוכנה לא מניחה כלום - היא שואלת את ווינדוס, וליד כל מודל אומרת ״מתאים״ או ״כבד למחשב הזה״.
    /// לא חוסמים: מי שרוצה מודל כבד מוריד אותו, אבל יודע מראש.</summary>
    internal static class MachineInfo
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MemStatus
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemStatus m);

        [DllImport("kernel32.dll")]
        private static extern bool IsProcessorFeaturePresent(int feature);

        /// <summary>לבדיקות: מחשב מדומה (זיכרון כולל ופנוי במגה, ליבות). ‏-1 = האמיתי.</summary>
        internal static long FakeTotalMB = -1, FakeFreeMB = -1;
        internal static int FakeCores = -1;

        public static long TotalMB { get { long t, f; Read(out t, out f); return t; } }
        /// <summary>פנוי **עכשיו** - משתנה כל רגע (דפדפן שנפתח). להחלטה ״מתאים / כבד״ משתמשים ב-`Budget`.</summary>
        public static long FreeMB { get { long t, f; Read(out t, out f); return f; } }

        private static void Read(out long total, out long free)
        {
            total = 0; free = 0;
            if (FakeTotalMB >= 0) { total = FakeTotalMB; free = FakeFreeMB >= 0 ? FakeFreeMB : FakeTotalMB / 2; return; }
            try
            {
                MemStatus m = new MemStatus();
                m.Length = (uint)Marshal.SizeOf(typeof(MemStatus));
                if (GlobalMemoryStatusEx(ref m))
                {
                    total = (long)(m.TotalPhys / (1024 * 1024));
                    free = (long)(m.AvailPhys / (1024 * 1024));
                }
            }
            catch { }
        }

        public static int Cores { get { return FakeCores > 0 ? FakeCores : Environment.ProcessorCount; } }

        /// <summary>AVX2 - בלעדיו מנועי המודלים רצים בגרסה האיטית שלהם (מעבד מלפני 2013 בערך).</summary>
        public static bool Avx2
        {
            get
            {
                try { return IsProcessorFeaturePresent(40); }        // PF_AVX2_INSTRUCTIONS_AVAILABLE
                catch { return false; }
            }
        }

        /// <summary>כמה זיכרון מודל יכול לתפוס בלי שהמחשב ייתקע: הגבוה מבין ״מה שפנוי עכשיו״ ו״הכולל פחות 4GB״
        /// (ווינדוס, הדפדפן והתוכנה עצמה), ולא יותר מחצי מהכולל. במחשב של 8GB - כ-4GB; של 16GB - 8GB.</summary>
        public static long BudgetMB
        {
            get
            {
                long total, free;
                Read(out total, out free);
                if (total <= 0) return 0;
                long b = Math.Max(free, total - 4096);
                return Math.Min(b, total / 2);
            }
        }
    }

    /// <summary>יכולת של התוכנה שמודל מקומי יכול לשרת.</summary>
    internal enum ModelTask { Transcribe, Translate, Assistant, Punctuate, Engine }

    /// <summary>קל / מאוזן / כבד - מה שהמשתמש בוחר בכפתורים ״רק הקלים״ / ״הכול״ / ״רק המדויקים״.</summary>
    internal enum ModelTier { Light, Balanced, Heavy }

    /// <summary>חבילה אחת בקטלוג: מודל (או מנוע) שאפשר להוריד. ״מה שנמדד״ - נמדד באמת, ובמחשב של בנימין
    /// (Core Ultra 5 125U, ‏16GB); ``docs/RESEARCH-local-models.md``.</summary>
    internal class ModelPack
    {
        public string Id = "";
        public ModelTask Task;
        public ModelTier Tier;
        /// <summary>השם שהמשתמש רואה, ושורה אחת: במה הוא טוב ובמה לא. דרך `Lang.T` במקום שמציג אותם.</summary>
        public string Title = "", Line = "";
        /// <summary>שפות: ״he״, ״en-he״, ״*״ = כל השפות שהמודל יודע.</summary>
        public string Langs = "";
        public long DiskMB, RamMB;
        /// <summary>רישיון, והערה כשיש בו מגבלה שהמשתמש צריך לדעת (לא מסחרי, טריטוריה).</summary>
        public string License = "", LicenseNote = "";
        /// <summary>מי פיתח ועל מה אומן - נאמר למשתמש לפני ההורדה (CC-BY מחייב קרדיט). קבוע, בלי `Lang.T` (שמות).</summary>
        public string Credit = "";
        /// <summary>חבילת מנוע משותפת שחייבת להיות לפני (``engine-sherpa``, ``engine-llama``), או ריק.</summary>
        public string Requires = "";
        /// <summary>אפשר להוריד כבר עכשיו. חבילה שעוד בבדיקה נשארת בקטלוג מוסתרת.</summary>
        public bool Available;

        /// <summary>איפה הקבצים: תגית המהדורה בגיטהאב (טרום הפצה), שם התיקייה תחת ``models``, וטבלת הקבצים -
        /// כמו ש-``build\make-local-stt.ps1`` מדפיס (שם, גודל, גודל דחוס, טביעה של הקובץ הפתוח).</summary>
        public string Tag = "", Folder = "";
        public string[] Files = new string[0], Sha256 = new string[0];
        public long[] Sizes = new long[0], GzSizes = new long[0];

        /// <summary>״מתאים למחשב הזה״ - הזיכרון שהמודל תופס בזמן ריצה בתוך התקציב (`MachineInfo.BudgetMB`).</summary>
        public bool Fits { get { long b = MachineInfo.BudgetMB; return b <= 0 || RamMB <= b; } }
    }

    /// <summary>כל המודלים שהתוכנה מכירה. **היום נמצאת בו חבילה אחת זמינה** - התמלול הקל של 0.8.45 (``LocalModel``);
    /// השאר נכנסים כשהם נמדדים על מחשב הייחוס (WORKPLAN 2לד). הערכים כאן - מדידות, לא ניחושים.</summary>
    internal static class ModelCatalog
    {
        private static List<ModelPack> _all;

        public static List<ModelPack> All
        {
            get
            {
                if (_all == null) _all = Build();
                return _all;
            }
        }

        private static ModelPack Pack(string id, ModelTask task, ModelTier tier, string title, string line, string langs,
                                      long disk, long ram, string license, string note, string requires, bool available)
        {
            ModelPack p = new ModelPack();
            p.Id = id; p.Task = task; p.Tier = tier; p.Title = title; p.Line = line; p.Langs = langs;
            p.DiskMB = disk; p.RamMB = ram; p.License = license; p.LicenseNote = note; p.Requires = requires; p.Available = available;
            return p;
        }

        private static List<ModelPack> Build()
        {
            List<ModelPack> r = new List<ModelPack>();
            // נמדד 15-16.11: 9.3% שגיאות על ״כאן״ (8.1% עם מילים מהרקע), פי 18 מזמן אמת על 2 ליבות, 179MB זיכרון
            r.Add(Pack("stt-he-fast", ModelTask.Transcribe, ModelTier.Light, Lang.T("תמלול עברית - קל ומהיר"),
                       Lang.T("שעה של שיעור בכמה דקות, גם במחשב חלש. טועה במילה בערך בכל משפט שני."), "he",
                       89, 180, "CC BY 4.0 · Apache 2.0", "", "", true));
            r[r.Count - 1].Credit = "Yakov Kolani · ivrit.ai · sherpa-onnx";
            // נמדד 16.11: 8.68% על ״כאן״, עם פיסוק, פי 4.5 על 2 ליבות; 1.37GB זיכרון על דקה וחצי - צריך חיתוך לקטעים קצרים
            r.Add(Pack("stt-he-parakeet", ModelTask.Transcribe, ModelTier.Balanced, Lang.T("תמלול עברית - מדויק יותר"),
                       Lang.T("פחות טעויות, ועדיין בלי להכביד: שעה של שיעור בכרבע שעה."), "he",
                       673, 1400, "CC BY 4.0", "", "engine-sherpa", false));
            r[r.Count - 1].Credit = "Yakov Kolani · ivrit.ai · NVIDIA Parakeet · sherpa-onnx";
            // **התמלול המדויק** (22.11, RESEARCH 3ב): ‏Whisper large-v3-turbo של ivrit.ai, ב-CTranslate2 עם המשקלים ב-8 ביט, דרך faster-whisper
            // בניחוש מיידי. על ״כאן״: 7.9% בקטעים (whisper.cpp ‏7.15% - שקול), ובחמש דקות רצופות פי 2.2 מזמן אמת בארבע ליבות כולל זמני
            // מילים (whisper.cpp: פי 0.57, ועם OpenBLAS פי 1.2); 1.6GB זיכרון. עם פיסוק
            r.Add(Pack(LocalStt.AccurateId, ModelTask.Transcribe, ModelTier.Heavy, Lang.T("תמלול עברית - מדויק, כבד"),
                       Lang.T("פחות טעויות, ועם פיסוק. איטי: שעה של שיעור בחצי שעה עד שעה, והמחשב עמוס בזמן הזה."), "he",
                       785, 1700, "Apache 2.0", "", "engine-whisper", true));
            ModelPack p = r[r.Count - 1];
            p.Credit = "ivrit.ai · OpenAI Whisper · CTranslate2 · faster-whisper";
            p.Tag = "local-stt-he-2";
            p.Files = new string[] { "config.json", "ivrit-ai-whisper-LICENSE.txt", "model.bin", "preprocessor_config.json", "tokenizer.json", "vocabulary.json" };
            p.Sizes = new long[] { 1405, 12157, 819450972, 357, 2710337, 1068114 };
            p.GzSizes = new long[] { 311, 4355, 685506124, 221, 651685, 257568 };
            p.Sha256 = new string[] {
                "C805EFF43FC2A1D00D5CFA315E4B2230895F34994257C185959808A116E7C4F0",
                "8AED2ADF19D04F7F8DDDE1586699B6178B3141E041499C95ED3C234F0E30A039",
                "DF694666FB1D382A9E5EE7DC6A576FDFC0F057CDE9C978C00DD2DDD0FDD7A6B1",
                "654CF18D3E163B948CEAF9766DA56CE0B52DE265D58673CF61C9376F126BD499",
                "297B13372AC43916285644FB9687ADD3CC62EE2A1ADB60DA3DC25CC94C1871FD",
                "C69260F2AB26D659B7C398F9A2B2B48ED0DF16C3B47D7326782FD9CBA71690C1" };
            // התוספת למנוע של התמלול המדויק (22.11): faster-whisper, ‏NumPy, ‏Tokenizers ו-tqdm, ליד הפייתון של ``engine-ct2`` - מי שכבר
            // הוריד את המתרגם הקל לא מוריד פייתון שוב. ‏``stt_runner.py`` בתוכה. **גרסה חדשה = שם חדש לקובץ**
            r.Add(Pack("engine-whisper", ModelTask.Engine, ModelTier.Heavy, Lang.T("מנוע התמלול המדויק"), "", "he",
                       41, 0, "MIT · BSD · Apache 2.0", "", "engine-ct2", true));
            p = r[r.Count - 1];
            p.Credit = "faster-whisper · NumPy · Tokenizers";
            p.Tag = "local-stt-he-2";
            p.Files = new string[] { "engine-whisper-1.zip" };
            p.Sizes = new long[] { 42614000 };
            p.GzSizes = new long[] { 13364826 };
            p.Sha256 = new string[] { "F51B88EBCADC543D3EEF09AC7F35ED7DD0FBF388F35F881B77AAFB68B5782A62" };
            // המנוע של המתרגם הקל (17.11): פייתון מוטמע רשמי + CTranslate2 + SentencePiece + זמן הריצה של ++C, ב-ZIP אחד שנפרס.
            // לא מוצג בחלון - יורד לבד לפני מודל שצריך אותו. **גרסה חדשה = שם חדש לקובץ**: הסימן ``.ok`` לא יודע גרסה.
            // גרסה 2 (17.11): גם sherpa-onnx (המודול לפייתון, עם ONNX Runtime) - לפיסוק של אנגלית לפני התרגום, באותו תהליך
            r.Add(Pack("engine-ct2", ModelTask.Engine, ModelTier.Light, Lang.T("מנוע התרגום הקל"), "", "*",
                       103, 0, "PSF · MIT · Apache 2.0", "", "", true));
            p = r[r.Count - 1];
            p.Credit = "Python · CTranslate2 · SentencePiece";
            p.Tag = "local-mt-1";
            p.Files = new string[] { "engine-ct2-2.zip" };
            p.Sizes = new long[] { 107838377 };
            p.GzSizes = new long[] { 38744109 };
            p.Sha256 = new string[] { "5ACAB535EB8C0C5B7EC5E07499CFD6E71CBE8846200133ABE8BBF99560FF1D9F" };
            // נמדד 16.11: chrF++ 50.4 על WMT24++ (OPUS-MT 42.7), 0.05-0.08 שנ׳ לשורה על 2 ליבות. 17.11: המשקלים נשמרו ב-8 ביט
            // (כמו ש-CTranslate2 עושה בטעינה) - 410MB ← 211MB, ותרגום זהה ב-255 מתוך 255 משפטים
            r.Add(Pack("mt-en-he-quick", ModelTask.Translate, ModelTier.Light, Lang.T("תרגום מאנגלית לעברית - קל ומהיר"),
                       Lang.T("מתרגם מאות שורות בדקה. טוב במשפטים שלמים, פחות בשמות ובמונחים."), "en-he",
                       212, 400, "CC BY 4.0 · Apache 2.0", "", "engine-ct2", true));
            p = r[r.Count - 1];
            p.Credit = "quickmt · CTranslate2 · Edge-Punct-Casing · sherpa-onnx";
            p.Tag = "local-mt-1";
            p.Files = new string[] { "config.json", "model.bin", "punct-en.int8.onnx", "punct-en.vocab", "quickmt-en-he-LICENSE.txt", "source_vocabulary.json", "src.spm.model", "target_vocabulary.json", "tgt.spm.model" };
            p.Sizes = new long[] { 223, 210822367, 7490500, 149430, 1079, 545941, 802664, 1157365, 882724 };
            p.GzSizes = new long[] { 145, 188934113, 1962854, 59971, 588, 144716, 404210, 165968, 403529 };
            p.Sha256 = new string[] {
                "66EDC5D58CEB812A41B4B784497001F815C35400884F40984B19DE29E1BC3D69",
                "AD18583B6F1C30E771F5EDBB2DFDA1D18762D12EA30113C45F4CCC8919E0ECD7",
                "9D611F445FE4A46186080FE161BE6059D87D72EB88D3A8CB00C1A06E83A6067E",
                "E118B7AD88C54DB562517DF49E1CFFD4836D166C34FB190FD311D7F34EB238F5",
                "3E4B5D053F2F48EB67F47CCB1F242166A78FC50F4C0B53F75B646BD41844B9AA",
                "FF81562987774EABA94282D8737A4754322512995E909206BB19198D4267681C",
                "38AADFAE3DD591032D6E46DDCC38A7EC706E1F1429236CE9266882DBA6C3CE83",
                "E1BD37402EA3EA193D7116FA5FAEAEDB182EA7499A239BAD4D74472B8D7F5411",
                "006E2E0F144AE9425CF7FF6B81EB25DE0165DA5BFA8D220DFB75203AD9CA4EE4" };
            // **מעברית לאנגלית, קל** (23.11, quickmt-he-en ב-8 ביט - זהה ב-255/255): COMET ‏0.8125 / 0.735 (משפטים / כתוביות) - כמו
            // TranslateGemma (0.811 / 0.732), ופי 100 מהיר (0.06 שנ׳ לשורה). אותו מנוע; בלי מודל פיסוק (הוא לאנגלית)
            r.Add(Pack(LocalTranslator.PackHeEnId, ModelTask.Translate, ModelTier.Light, Lang.T("תרגום מעברית לאנגלית - קל ומהיר"),
                       Lang.T("מתרגם מאות שורות בדקה. טוב במשפטים שלמים, פחות בשמות ובמונחים."), "he-en",
                       205, 400, "CC BY 4.0", "", "engine-ct2", true));
            p = r[r.Count - 1];
            p.Credit = "quickmt · CTranslate2";
            p.Tag = "local-mt-2";
            p.Files = new string[] { "config.json", "model.bin", "quickmt-he-en-LICENSE.txt", "source_vocabulary.json", "src.spm.model", "target_vocabulary.json", "tgt.spm.model" };
            p.Sizes = new long[] { 223, 210822299, 674, 1157365, 882724, 545941, 802664 };
            p.GzSizes = new long[] { 145, 188978149, 408, 165968, 403529, 144716, 404210 };
            p.Sha256 = new string[] {
                "66EDC5D58CEB812A41B4B784497001F815C35400884F40984B19DE29E1BC3D69",
                "D183EC45C0E64BAE8171469D54E47FE2DCB524E2F65FD860BA836B0D2EC652A5",
                "04B1F838066B2BA277EB19F0C0865A3D5CFEED52E2D09AEED179859A7F804670",
                "E1BD37402EA3EA193D7116FA5FAEAEDB182EA7499A239BAD4D74472B8D7F5411",
                "006E2E0F144AE9425CF7FF6B81EB25DE0165DA5BFA8D220DFB75203AD9CA4EE4",
                "FF81562987774EABA94282D8737A4754322512995E909206BB19198D4267681C",
                "38AADFAE3DD591032D6E46DDCC38A7EC706E1F1429236CE9266882DBA6C3CE83" };
            // **המדויק ביותר על המחשב** (18.11, COMET - מדד המשמעות של WMT): משפטים 0.813, כתוביות 0.783; המתרגם הקל 0.784 / 0.679.
            // (chrF++ דירג אותו נמוך - הוא מתגמל תרגום מילולי; בעין הקל כותב ״סלט מילים״ בכתוביות גולמיות.) התבנית הרשמית שבקובץ,
            // בחירה ודאית, בלי ״קנס חזרה״. 7 שנ׳ לשורה על 4 ליבות של Core Ultra 5, ‏5.4GB זיכרון. לכל השפות
            r.Add(Pack("mt-translategemma-4b", ModelTask.Translate, ModelTier.Heavy, Lang.T("תרגום מדויק - כבד"),
                       Lang.T("המתרגם המדויק ביותר על המחשב, לכל השפות. איטי: שעה של כתוביות בכשעה וחצי, במחשב חזק."), "*",
                       2375, 5400, "Gemma", "", "engine-llama", true));
            p = r[r.Count - 1];
            p.Credit = "Google TranslateGemma · mradermacher (GGUF) · llama.cpp";
            p.LicenseNote = Lang.T("בכפוף לתנאי השימוש של Gemma.");
            p.Tag = "local-llm-1";
            p.Files = new string[] { "GEMMA-NOTICE.txt", "translategemma-4b-it.Q4_K_M.gguf" };
            p.Sizes = new long[] { 812, 2489909760 };
            p.GzSizes = new long[] { 451, 2489909760 };
            p.Sha256 = new string[] {
                "4A54AE1A6D53928CBEA80DADC521095583768C156D1232B5188A6A27878CB2E5",
                "81200D03E843D2EC1ECE6EEAFE7D13CB6E5211E1FCD336ADE55790B683A08330" };
            // המנוע של המודלים הכבדים (18.11): llama.cpp build 12074, הבנייה הרשמית לווינדוס בלי כרטיס מסך, + זמן הריצה של ++C. ‏ZIP שנפרס
            r.Add(Pack("engine-llama", ModelTask.Engine, ModelTier.Heavy, Lang.T("מנוע המודלים הכבדים"), "", "*",
                       45, 0, "MIT · Apache 2.0", "", "", true));
            p = r[r.Count - 1];
            p.Credit = "llama.cpp";
            p.Tag = "local-llm-1";
            p.Files = new string[] { "engine-llama-1.zip" };
            p.Sizes = new long[] { 47272732 };
            p.GzSizes = new long[] { 19062211 };
            p.Sha256 = new string[] { "D0C371D99C53892CFDE19D9B5650801001C68A54CEE0FA29CEBB4A107B1ECE78" };
            // **העוזר על המחשב** (22.11, `LocalAssist`, RESEARCH 4ג): Gemma 4 E2B ב-Q4_0 של ggml-org וראש הניחוש שלו (MTP), Apache 2.0.
            // ברתמה למודל קטן: 38 מתוך 40 בקשות, 1-3 שניות לבקשה על ארבע ליבות; זיכרון פרטי 1.6GB, ובמחשב עם מעט זיכרון (``--no-repack``)
            // 0.6GB ו-2.7 שניות על שתי ליבות. ``engine-llama`` - אותו מנוע של המתרגם המדויק
            r.Add(Pack(LocalAssist.PackId, ModelTask.Assistant, ModelTier.Balanced, Lang.T("העוזר החכם על המחשב"),
                       Lang.T("בלי אינטרנט ובלי מפתח: מבין בקשות ועושה אותן. פחות חכם מהעוזר של גוגל, ולא רואה ולא שומע את הקובץ."), "he",
                       2770, 3000, "Apache 2.0", "", "engine-llama", LocalAssist.Released));
            p = r[r.Count - 1];
            p.Credit = "Google Gemma 4 · ggml-org (GGUF) · llama.cpp";
            p.Tag = "local-assist-1";
            p.Files = new string[] { "GEMMA4-LICENSE.txt", "gemma-4-E2B-it-Q4_0.gguf", "mtp-gemma-4-E2B-it-Q4_0.gguf" };
            p.Sizes = new long[] { 11988, 2841481184, 59235872 };
            p.GzSizes = new long[] { 4237, 2841481184, 45603457 };
            p.Sha256 = new string[] {
                "974190512A61CDFB74B1695102F460320E106E321D2DE01E78A493F90C79E330",
                "8E30DFF3AC4C8434C49A7036FA15564BDBB6044E42BF04550BF1A096AD7E6A52",
                "718D3A44057924D5840C65A0AEEDF7929366ADEEDA92A2006955CCABAF645EF4" };
            // 30MB, רבע שנייה לכל התמלול; העלה את התרגום מ-36.4 ל-42.3 על כתוביות בלי פיסוק
            r.Add(Pack("punct-en", ModelTask.Punctuate, ModelTier.Light, Lang.T("פיסוק לאנגלית"),
                       Lang.T("מוסיף נקודות ופסיקים לטקסט אנגלי לפני התרגום - התרגום יוצא טוב יותר."), "en",
                       30, 100, "Apache 2.0", "", "engine-sherpa", false));
            r[r.Count - 1].Credit = "k2-fsa · sherpa-onnx";
            // **Caspi-1.7B (על Qwen3-ASR) - לא בקטלוג** (נמדד 17.11, Q4_K_M דרך llama-server): 12.77% שגיאות על ״כאן״ - גרוע מהקל (9.3%)
            // ומ-Parakeet (8.7%), כזמן אמת על 2 ליבות. הכרטיס אומר 4.2-7.1% - כנראה על GPU ובדיוק מלא. לבדוק Q8_0 לפני שמחזירים
            return r;
        }

        // ---------- התקנה, הורדה, מחיקה (לכל חבילה) ----------

        /// <summary>החבילה של 0.8.45 - יושבת ב-``models\stt-he`` עם המנוע בתוכה, והטבלה שלה ב-`LocalModel`. עד שהמנוע
        /// יפוצל לחבילה משלו (WORKPLAN 2לד), כל מה שנוגע בה עובר דרך `LocalModel` - כך גם הבדיקות הקיימות.</summary>
        internal const string LegacyId = "stt-he-fast";

        /// <summary>לבדיקות: תיקיית ``models`` אחרת.</summary>
        internal static string RootOverride;

        /// <summary>``models`` - האב של התיקייה של התמלול הקל (``%LOCALAPPDATA%\SubtitleStudio\models``, או ליד ה-EXE במצב נייד).</summary>
        public static string Root
        {
            get
            {
                if (!string.IsNullOrEmpty(RootOverride)) return RootOverride;
                return System.IO.Path.GetDirectoryName(LocalModel.Folder.TrimEnd(System.IO.Path.DirectorySeparatorChar));
            }
        }

        public static string FolderOf(ModelPack p)
        {
            if (p.Id == LegacyId) return LocalModel.Folder;
            return System.IO.Path.Combine(Root, string.IsNullOrEmpty(p.Folder) ? p.Id : p.Folder);
        }

        /// <summary>כל הקבצים במקום - וגם המנוע שהיא צריכה.</summary>
        public static bool Installed(ModelPack p)
        {
            if (p == null) return false;
            if (p.Id == LegacyId) return LocalModel.Installed;
            if (p.Files.Length == 0) return false;
            if (!LocalModel.FilesOk(FolderOf(p), p.Files, p.Sizes)) return false;
            return string.IsNullOrEmpty(p.Requires) || Installed(ById(p.Requires));
        }

        /// <summary>כמה מודלים של תמלול ותרגום מותקנים - בלי המנועים (22.11, לשורה בהגדרות). כמו בחלון ״מודלים על המחשב״:
        /// רק מה שזמין להורדה.</summary>
        public static int InstalledCount()
        {
            int n = 0;
            foreach (ModelPack p in All)
                if (p.Available && (p.Task == ModelTask.Transcribe || p.Task == ModelTask.Translate || p.Task == ModelTask.Assistant) && Installed(p)) n++;
            return n;
        }

        /// <summary>כמה יורד בפועל, כולל מנוע שעוד לא הורד.</summary>
        public static long DownloadBytes(ModelPack p)
        {
            if (p.Id == LegacyId) return LocalModel.DownloadBytes;
            long n = 0;
            foreach (long g in p.GzSizes) n += g;
            ModelPack req = string.IsNullOrEmpty(p.Requires) ? null : ById(p.Requires);
            if (req != null && !Installed(req)) n += DownloadBytes(req);
            return n;
        }

        /// <summary>מוריד את החבילה - קודם את המנוע שהיא צריכה, אם חסר. ההתקדמות מצטברת על פני שתיהן.</summary>
        public static bool Download(ModelPack p, Action<long, long> progress, Func<bool> canceled, out string error)
        {
            error = null;
            if (p.Id == LegacyId) return LocalModel.Download(progress, canceled, out error);
            if (!LocalModel.Supported) { error = Lang.T("התמלול על המחשב צריך ווינדוס של 64 ביט."); return false; }
            long total = DownloadBytes(p), offset = 0;
            ModelPack req = string.IsNullOrEmpty(p.Requires) ? null : ById(p.Requires);
            if (req != null && !Installed(req))
            {
                long reqBytes = DownloadBytes(req);
                if (!Download(req, delegate (long d, long t) { if (progress != null) progress(d, total); }, canceled, out error)) return false;
                offset = reqBytes;
            }
            string url = "https://github.com/" + App.Repo + "/releases/download/" + p.Tag + "/";
            return LocalModel.DownloadFiles(UrlOverride ?? url, FolderOf(p), p.Files, p.Sizes, p.GzSizes, p.Sha256,
                delegate (long d, long t) { if (progress != null) progress(offset + d, total); }, canceled, out error);
        }

        /// <summary>לבדיקות: שרת מדומה במקום גיטהאב.</summary>
        internal static string UrlOverride;

        public static long SizeOnDisk(ModelPack p)
        {
            if (p.Id == LegacyId) return LocalModel.SizeOnDisk;
            long n = 0;
            try
            {
                string d = FolderOf(p);
                if (!System.IO.Directory.Exists(d)) return 0;
                foreach (string f in System.IO.Directory.GetFiles(d, "*", System.IO.SearchOption.AllDirectories))
                    try { n += new System.IO.FileInfo(f).Length; }
                    catch { }
            }
            catch { }
            return n;
        }

        /// <summary>מוחק רק את החבילה. **מנוע לא נמחק כל עוד חבילה מותקנת אחרת צריכה אותו** - מחזיר false עם הסבר.</summary>
        public static bool Remove(ModelPack p, out string error)
        {
            error = null;
            if (p.Id == LegacyId) return LocalModel.Remove(out error);
            foreach (ModelPack o in All)
                if (o != p && o.Requires == p.Id && Installed(o))
                {
                    error = Lang.F("המנוע הזה משמש את ״{0}״. מוחקים קודם אותו.", o.Title);
                    return false;
                }
            try
            {
                string d = FolderOf(p);
                if (System.IO.Directory.Exists(d)) System.IO.Directory.Delete(d, true);
                return true;
            }
            catch (Exception ex)
            {
                error = ErrorText.Of(ex);
                Ai.Log("מחיקת " + p.Id + " נכשלה: " + ex.Message);
                return false;
            }
        }

        public static ModelPack ById(string id)
        {
            foreach (ModelPack p in All) if (p.Id == id) return p;
            return null;
        }

        /// <summary>החבילות שאפשר להוריד ליכולת, מהקלה לכבדה.</summary>
        public static List<ModelPack> For(ModelTask task)
        {
            List<ModelPack> r = new List<ModelPack>();
            foreach (ModelPack p in All) if (p.Task == task && p.Available) r.Add(p);
            r.Sort(delegate (ModelPack a, ModelPack b) { int c = a.Tier.CompareTo(b.Tier); return c != 0 ? c : a.RamMB.CompareTo(b.RamMB); });
            return r;
        }

        /// <summary>מה לכתוב ליד מודל: ״מתאים למחשב הזה״, או למה הוא כבד - במספרים שהמשתמש מבין.</summary>
        public static string FitText(ModelPack p)
        {
            if (p.Fits) return Lang.T("מתאים למחשב הזה");
            return Lang.F("כבד למחשב הזה: צריך כ-{0} זיכרון פנוי, ויש כ-{1}", Theme.Ltr(Gb(p.RamMB)), Theme.Ltr(Gb(MachineInfo.BudgetMB)));
        }

        private static string Gb(long mb)
        {
            return mb >= 1024 ? (mb / 1024.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " GB" : mb + " MB";
        }
    }
}
