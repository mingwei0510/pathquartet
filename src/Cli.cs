using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace PathQuartet
{
    internal static class Cli
    {
        private const string Help = @"PathQuartet · Windows project path tester
  pq-run.exe [--timeout SECONDS] [--temp DIR] [--out FILE] PROJECT ""COMMAND""
  pq-run.exe --demo [--out FILE]
  pq-run.exe --demo-fixed [--out FILE]

Example: pq-run.exe --out results.json . ""python -m unittest""
Runs a trusted cmd.exe command four times in independent copies. This is not a sandbox.
Default: 60 s per command. Use a new .json or .html file to save a summary.
Exit codes: 0 all passed, 1 test failed or timed out, 2 setup error, 130 cancelled.";

        public static int Main(string[] args)
        {
            if (Console.IsOutputRedirected)
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            if (args.Length == 0 || (args.Length == 1 && args[0] == "--help")) { Console.WriteLine(Help); return 0; }
            if (args.Length == 1 && args[0] == "--version") { Console.WriteLine(Quartet.Version); return 0; }
            try { return Run(args); }
            catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled."); return 130; }
            catch (Exception ex) { Console.Error.WriteLine("PathQuartet: " + ex.Message); return 2; }
        }

        private static int Run(string[] args)
        {
            string scratch = null, file = null, mode = "project";
            int seconds = 60;
            var positional = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == "--demo" || arg == "--demo-fixed")
                {
                    if (mode != "project") throw new ArgumentException("Select only one demo.");
                    mode = arg.Substring(2);
                }
                else if (arg == "--timeout" || arg == "--temp" || arg == "--out")
                {
                    if (++i == args.Length) throw new ArgumentException("Missing value for " + arg);
                    if (arg == "--temp") scratch = args[i];
                    else if (arg == "--out") file = args[i];
                    else if (!Int32.TryParse(args[i], out seconds)) throw new ArgumentException("Invalid timeout.");
                }
                else if (arg.StartsWith("--")) throw new ArgumentException("Unknown option: " + arg);
                else positional.Add(arg);
            }
            bool demo = mode != "project";
            if (positional.Count != (demo ? 0 : 2)) throw new ArgumentException("Expected PROJECT and one quoted COMMAND, or a demo. See --help.");
            if (file != null) Reports.CheckName(file);
            string source = demo ? null : positional[0];
            string command = demo ? (mode == "demo" ? Quartet.Broken : Quartet.Fixed) : positional[1];
            var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; stop.Cancel(); };
            Console.WriteLine("PathQuartet {0}  /  {1}  /  {2} s per test", Quartet.Version, mode, seconds);
            var report = Quartet.Run(source, command, scratch, seconds, stop.Token, (index, trial) =>
            {
                if (trial == null) { Console.Write("[{0}/4] {1} ... ", index + 1, Quartet.Folders[index]); return; }
                Console.WriteLine("{0}  exit={1}  {2} ms", trial.Status, trial.ExitCode.HasValue ? trial.ExitCode.ToString() : "-", trial.Milliseconds);
                if (!trial.Passed && trial.Output.Length > 0) Console.WriteLine(trial.Output);
            });
            Console.WriteLine(report.Summary(false));
            if (file != null) Reports.Save(file, report, mode, seconds, false);
            return report.Passed ? 0 : 1;
        }
    }
}
