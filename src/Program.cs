using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Sage (addon for Lenny's Mod Loader)")]
[assembly: System.Reflection.AssemblyDescription("Requires Lenny's Mod Loader. Load order doctor, conflict analyser and author-instruction advisor.")]
[assembly: System.Reflection.AssemblyProduct("Sage — Doctor & Advisor addon for Lenny's Mod Loader")]
[assembly: System.Reflection.AssemblyVersion("0.2.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.2.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.2")]

namespace LmlSage
{
    public static class AppInfo { public const string Version = "0.2"; public const string Name = "Sage"; }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "--hoot")   // Sage.exe --hoot out.wav [flavor] [seed]: write the owl sound to a file
            {
                int seed = 1; if (args.Length > 3) int.TryParse(args[3], out seed);
                File.WriteAllBytes(args[1], Hoot.Wav(args.Length > 2 ? args[2] : "", seed)); return 0;
            }
            if (args.Length > 0 && (args[0] == "--analyze" || args[0] == "--mine" || args[0] == "--roundtrip"))
                return Cli(args);
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) { try { SetProcessDPIAware(); } catch { } }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => MessageBox.Show(e.Exception.ToString(), "Sage — unexpected error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.Run(new MainForm(args.Length > 0 && Directory.Exists(args[0]) ? args[0] : null));
            return 0;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        // Console mode, e.g.:  Sage.exe --analyze "X:\...\Red Dead Redemption 2" --html report.html [--local]
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        static int Cli(string[] args)
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) { try { AttachConsole(-1); } catch { } }
            string game = args.Length > 1 ? Lml.ResolveGameDir(args[1]) : null;
            if (game == null) { Console.Error.WriteLine("usage: --analyze <game folder (or any folder inside/above it)> [--html file] [--local]"); return 2; }
            var lmlDir = Lml.FindLmlDirs(game, null).Select(c => c.Dir).FirstOrDefault();
            var store = new LmlStore(game, lmlDir); store.Load();
            if (args[0] == "--roundtrip")
            {
                var x = store.BuildXml();
                var ms = new MemoryStream();
                using (var w = System.Xml.XmlWriter.Create(ms, new System.Xml.XmlWriterSettings { Indent = true, IndentChars = "  ", Encoding = new UTF8Encoding(store.ModsXmlHadBom), NewLineChars = "\r\n" })) x.Save(w);
                File.WriteAllBytes(args.Length > 2 ? args[2] : "roundtrip.xml", ms.ToArray());
                return 0;
            }
            var a = Analyzer.Run(store);
            var rules = new List<OrderRule>(Advisor.BuiltinRules(a));
            if (args.Contains("--local") || args[0] == "--mine")
            {
                var miner = new Miner(store.Mods, null, Advisor.Relatedness(a));
                foreach (var m in store.Mods)
                    foreach (var doc in Advisor.LocalDocs(m, store.LmlDir))
                        rules.AddRange(miner.Mine(doc.Value, m, "readme: " + m.Folder + "/" + Path.GetFileName(doc.Key), doc.Key, true));
            }
            int hi = Array.IndexOf(args, "--html");
            if (hi > 0 && hi + 1 < args.Length) File.WriteAllText(args[hi + 1], Report.Html(a, rules), Encoding.UTF8);
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine(Report.Text(a));
            Func<string, string> nm = f => { var mm = store.Mods.FirstOrDefault(z => z.Folder == f); return mm != null ? mm.DisplayName : f; };
            foreach (var r in rules) Console.WriteLine("RULE " + (int)(r.Confidence * 100) + "% " + r.Describe(nm) + "  [" + Advisor.Satisfied(r, store.Mods) + "]  <" + r.Source + "> " + Util.Clip(r.Evidence, 160));
            return 0;
        }
    }
}
