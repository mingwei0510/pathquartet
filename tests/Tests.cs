using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PathQuartet
{
    internal static class Tests
    {
        private static readonly string Self = "\"" + Assembly.GetExecutingAssembly().Location + "\"";
        private static int checks;

        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception(reason);
            checks++;
        }

        private static void Reject<T>(Action action, string reason) where T : Exception
        {
            try { action(); }
            catch (T) { checks++; return; }
            throw new Exception(reason);
        }

        private static int Fixture(string name)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (name == "sleep")
            {
                Console.WriteLine(Process.GetCurrentProcess().Id);
                Thread.Sleep(30000);
                return 0;
            }
            if (name == "verbose")
            {
                Console.Write(new string('法', 40000) + "結束");
                Console.Error.Write(new string('y', 64000) + "done");
                return 17;
            }
            string dir = Environment.CurrentDirectory;
            if (name == "ascii")
            {
                Console.WriteLine(dir);
                return dir.Any(c => c > 127) ? 9 : 0;
            }
            if (name != "copy" || File.Exists(".git") || Directory.Exists(".git")) return 3;
            if (File.ReadAllText(@"sub folder\資料.txt") != "fresh") return 4;
            File.WriteAllText(@"sub folder\資料.txt", "edited");
            Console.WriteLine("private-marker-xyz");
            Console.WriteLine(Path.GetFileName(dir));
            return 0;
        }

        private static void RunChecks(string root)
        {
            string project = Path.Combine(root, "來源 project");
            string nested = Path.Combine(project, "sub folder");
            Directory.CreateDirectory(nested);
            File.WriteAllText(Path.Combine(project, ".git"), "not a real git link");
            string original = Path.Combine(nested, "資料.txt");
            File.WriteAllText(original, "fresh");
            string readOnly = Path.Combine(project, "read-only");
            File.WriteAllText(readOnly, "data");
            File.SetAttributes(readOnly, FileAttributes.ReadOnly);
            try
            {
                Check(Quartet.Folders.Distinct().Count() == 4 && Quartet.Folders.All(s => s.Length == 8), "case controls");
                var broken = Quartet.Run(null, Quartet.Broken, root, 10, CancellationToken.None, null);
                Check(broken.Pattern == "spaces" && !broken.Passed, "unquoted demo");
                Check(broken.Trials.All(t => !t.Output.Contains(root)), "temporary path revealed in demo");
                var fixedDemo = Quartet.Run(null, Quartet.Fixed, root, 10, CancellationToken.None, null);
                Check(fixedDemo.Passed && fixedDemo.Pattern == "pass", "quoted demo");
                var unicode = Quartet.Run(project, Self + " ascii", root, 10, CancellationToken.None, null);
                Check(unicode.Pattern == "chinese" && unicode.Trials[2].ExitCode == 9, "non-ASCII cases");
                var combination = Quartet.Run(project, "if \"%CD:~-8%\"==\"測試專案 app\" (exit /b 8) else (exit /b 0)", root, 10, CancellationToken.None, null);
                Check(combination.Pattern == "combined", "combined case");
                combination.Trials[3].ExitCode = 0;
                combination.Trials[1].ExitCode = 7;
                Check(combination.Pattern == "mixed", "irregular pattern");
                combination.Trials[1].ExitCode = null;
                Check(combination.Pattern == "timeout", "timeout pattern");
                var baseline = Quartet.Run(project, "exit /b 42", root, 10, CancellationToken.None, null);
                Check(baseline.Pattern == "baseline" && baseline.Trials.All(t => t.ExitCode == 42), "failed baseline");
                var copy = Quartet.Run(project, Self + " copy", root, 10, CancellationToken.None, null);
                Check(copy.Passed && copy.Trials.All(t => t.Output.Contains(t.Folder)), "independent copies / actual folders");
                Check(File.ReadAllText(original) == "fresh" && File.GetAttributes(readOnly).HasFlag(FileAttributes.ReadOnly), "original changed");
                foreach (string ext in new[] { ".json", ".html" })
                {
                    string file = Path.Combine(root, "report" + ext);
                    Reports.Save(file, copy, "project", 10, true);
                    string text = File.ReadAllText(file);
                    Check(Quartet.Folders.All(s => text.Contains(s)), "incomplete report");
                    Check(!text.Contains("private-marker-xyz") && !text.Contains(root) && !text.Contains(Self.Trim('"')), "private output leaked");
                    Reject<IOException>(() => Reports.Save(file, baseline, "project", 10, false), "overwrote an existing report");
                    Check(File.ReadAllText(file) == text, "report corrupted");
                }
                Reject<ArgumentException>(() => Quartet.Run(project, "echo hi", root, 0, CancellationToken.None, null), "zero timeout");
                Reject<ArgumentException>(() => Quartet.Run(project, "echo hi\r\nexit", root, 5, CancellationToken.None, null), "multiline input");
                Reject<ArgumentException>(() => Quartet.Scratch(project), "invalid control path");
                Reject<ArgumentException>(() => Quartet.Run(root, "exit /b 0", root, 10, CancellationToken.None, null), "recursive copy");
                string outside = Path.Combine(root, "outside");
                Directory.CreateDirectory(outside);
                string marker = Path.Combine(outside, "keep.txt");
                File.WriteAllText(marker, "keep");
                string junction = "mklink /J link \"" + outside + "\"";
                var links = Quartet.Run(project, junction, root, 10, CancellationToken.None, null);
                Check(links.Passed && File.ReadAllText(marker) == "keep", "cleanup must not follow a junction");
                Check(Runner.Execute(project, junction, 10, CancellationToken.None).Passed, "junction fixture");
                try
                {
                    Reject<IOException>(() => Quartet.Run(project, "exit /b 0", root, 10, CancellationToken.None, null), "followed a source junction");
                }
                finally { Directory.Delete(Path.Combine(project, "link")); }
                Check(File.ReadAllText(marker) == "keep", "modified the junction target");
                var verbose = Runner.Execute(root, Self + " verbose", 10, CancellationToken.None);
                Check(verbose.ExitCode == 17 && verbose.Output.Length < 17000 && verbose.Output.Contains("結束") && verbose.Output.EndsWith("done"), "bounded UTF-8 output");
                var timed = Runner.Execute(root, Self + " sleep", 2, CancellationToken.None);
                Check(timed.Status == "timeout" && timed.Milliseconds < 10000, "command timeout");
                int child = Int32.Parse(timed.Output);
                try { using (var p = Process.GetProcessById(child)) Check(p.WaitForExit(1000), "lingering child"); }
                catch (ArgumentException) { checks++; }
                using (var cancel = new CancellationTokenSource())
                {
                    Reject<OperationCanceledException>(() => Quartet.Run(project, Self + " sleep", root, 15, cancel.Token,
                        (i, t) => cancel.CancelAfter(500)), "cancel did not stop the command");
                }
                Check(!Directory.GetDirectories(root, "pq-*").Any(), "test folders leaked");
            }
            finally { File.SetAttributes(readOnly, FileAttributes.Normal); }
        }

        private static void DesktopChecks()
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var ui = new Desktop();
            var win = ui.Window;
            var rows = (ListBox)win.FindName("Rows");
            var demo = (Button)win.FindName("Demo");
            var language = (Button)win.FindName("Language");
            string initial = (string)language.Content;
            language.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, language));
            Check(initial != (string)language.Content && rows.Items.Count == 4, "desktop language or rows");
            foreach (int passed in new[] { 2, 4 })
            {
                demo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, demo));
                var clock = Stopwatch.StartNew();
                while (!demo.IsEnabled && clock.Elapsed.TotalSeconds < 15)
                {
                    win.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
                    Thread.Sleep(10);
                }
                Check(demo.IsEnabled && ((Button)win.FindName("Save")).IsEnabled &&
                    ((TextBlock)win.FindName("Score")).Text.Contains(passed + " / 4"), "desktop demo " + passed);
            }
            win.Close();
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 0) return Fixture(args[0]);
            string root = Path.Combine(Quartet.Scratch(null), "quartet-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                RunChecks(root);
                DesktopChecks();
                Console.WriteLine("PASS: " + checks + " checks");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally { Directory.Delete(root, true); }
        }
    }
}
