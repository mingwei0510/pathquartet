using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

[assembly: System.Reflection.AssemblyProduct("PathQuartet")]
[assembly: System.Reflection.AssemblyVersion(PathQuartet.Quartet.Version + ".0")]
[assembly: System.Reflection.AssemblyInformationalVersion(PathQuartet.Quartet.Version)]

namespace PathQuartet
{
    internal sealed class Trial
    {
        public string Folder;
        public int? ExitCode;
        public long Milliseconds;
        public string Output;
        public bool Passed { get { return ExitCode == 0; } }
        public string Status { get { return Passed ? "pass" : ExitCode.HasValue ? "fail" : "timeout"; } }
    }

    internal sealed class Report
    {
        public readonly List<Trial> Trials = new List<Trial>();
        public bool Passed { get { return Trials.Count == 4 && Trials.TrueForAll(t => t.Passed); } }

        public string Pattern
        {
            get
            {
                if (Trials.Count != 4) return "incomplete";
                if (Trials.Exists(t => !t.ExitCode.HasValue)) return "timeout";
                if (!Trials[0].Passed) return "baseline";
                if (Passed) return "pass";
                if (!Trials[3].Passed)
                {
                    if (Trials[1].Passed && Trials[2].Passed) return "combined";
                    if (Trials[2].Passed) return "spaces";
                    if (Trials[1].Passed) return "chinese";
                }
                return "mixed";
            }
        }

        public string Summary(bool zh)
        {
            switch (Pattern)
            {
                case "pass": return zh ? "四組都通過。這次測試沒有重現路徑問題。" : "All four passed. No path failure reproduced in this run.";
                case "baseline": return zh ? "英文基準組也失敗。先確認測試指令、依賴套件和副本是否完整。" : "The baseline failed too. Check the command, dependencies and copied files first.";
                case "timeout": return zh ? "有測試逾時。請先確認執行時間，暫時無法判斷路徑的影響。" : "A run timed out. Check the time limit before attributing a failure to the path.";
                case "spaces": return zh ? "只有含空格的兩組失敗。先檢查指令中的路徑是否正確加上引號。" : "Only the paths with spaces failed. Check how path arguments are quoted.";
                case "chinese": return zh ? "只有含中文的兩組失敗。先檢查檔名編碼和外部程式的字元處理。" : "Only the Chinese paths failed. Check filename encoding and external tools.";
                case "combined": return zh ? "只有中文加空格的組合失敗。請檢查兩者同時出現時的處理方式。" : "Only the combination of Chinese and a space failed. Check their interaction.";
                case "mixed": return zh ? "看不出單一規律。請比較輸出並重跑，確認能否重現。" : "No single pattern. Compare the output and repeat the run.";
                default: return zh ? "測試未完成。" : "Test incomplete.";
            }
        }
    }

    internal static class Quartet
    {
        public const string Version = "0.1.0";
        public static readonly string[] Folders = { "test-app", "test app", "測試專案-app", "測試專案 app" };
        public const string Broken = "type %CD%\\sample.txt";
        public const string Fixed = "type \"%CD%\\sample.txt\"";

        public static string Scratch(string path)
        {
            string dir = Path.GetFullPath(path ?? Path.GetTempPath());
            if (!Directory.Exists(dir) || !Regex.IsMatch(dir, @"\A[A-Za-z]:\\[A-Za-z0-9_.\\-]*\z"))
                throw new ArgumentException("Choose an existing local work folder with only ASCII letters, digits, dots, hyphens or underscores. No spaces.");
            for (var p = new DirectoryInfo(dir); p != null; p = p.Parent)
                if ((p.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new ArgumentException("Choose a work folder without links or junctions.");
            return dir;
        }

        public static Report Run(string source, string command, string scratch, int seconds,
                                 CancellationToken cancel, Action<int, Trial> progress)
        {
            if (seconds < 1 || seconds > 86400) throw new ArgumentException("Timeout must be 1 to 86400 seconds.");
            if (String.IsNullOrWhiteSpace(command) || command.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new ArgumentException("Enter one non-empty command for cmd.exe.");
            string parent = Scratch(scratch);
            string work = Path.Combine(parent, "pq-" + Guid.NewGuid().ToString("N"));
            if (source != null)
            {
                source = Path.GetFullPath(source);
                if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Project folder not found: " + source);
                if (work.StartsWith(source.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("The temporary work folder must be outside the project.");
            }
            cancel.ThrowIfCancellationRequested();
            var report = new Report();
            Directory.CreateDirectory(work);
            try
            {
                string seed = Path.Combine(work, "seed");
                if (source == null)
                {
                    Directory.CreateDirectory(seed);
                    File.WriteAllText(Path.Combine(seed, "sample.txt"), "Read sample.txt successfully.\r\n", Encoding.ASCII);
                }
                else CopyTree(source, seed, cancel);

                for (int i = 0; i < Folders.Length; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (progress != null) progress(i, null);
                    string folder = Path.Combine(work, Folders[i]);
                    CopyTree(seed, folder, cancel);
                    Trial trial = Runner.Execute(folder, command, seconds, cancel);
                    trial.Output = trial.Output.Replace(work + "\\", "<work>\\");
                    report.Trials.Add(trial);
                    if (progress != null) progress(i, trial);
                    Clean(work, folder);
                }
                return report;
            }
            finally { Clean(parent, work); }
        }

        private static void CopyTree(string source, string dest, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked folder not copied: " + source);
            if (Directory.Exists(dest)) throw new IOException("Unexpected directory already exists: " + dest);
            Directory.CreateDirectory(dest);
            foreach (string path in Directory.EnumerateFileSystemEntries(source))
            {
                cancel.ThrowIfCancellationRequested();
                string name = Path.GetFileName(path);
                if (name.Equals(".git", StringComparison.OrdinalIgnoreCase)) continue;
                var attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked item not copied: " + path);
                string target = Path.Combine(dest, name);
                if ((attrs & FileAttributes.Directory) != 0) CopyTree(path, target, cancel);
                else File.Copy(path, target);
            }
        }

        private static void Clean(string parent, string dir)
        {
            if (!String.Equals(Path.GetDirectoryName(Path.GetFullPath(dir)).TrimEnd('\\'), Path.GetFullPath(parent).TrimEnd('\\'),
                               StringComparison.OrdinalIgnoreCase) || (File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Unexpected cleanup location: " + dir);
            for (int attempt = 0; ; attempt++)
            {
                try { RemoveTree(dir); return; }
                catch (DirectoryNotFoundException) { return; }
                catch (IOException) { if (attempt == 4) throw; }
                catch (UnauthorizedAccessException) { if (attempt == 4) throw; }
                Thread.Sleep(50 * (attempt + 1));
            }
        }

        private static void RemoveTree(string dir)
        {
            // A test can create a junction. Remove the link, never descend into its target.
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0)
            {
                foreach (string item in Directory.EnumerateFileSystemEntries(dir))
                {
                    var attr = File.GetAttributes(item);
                    if ((attr & FileAttributes.Directory) != 0) RemoveTree(item);
                    else
                    {
                        if ((attr & (FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) == FileAttributes.ReadOnly)
                            File.SetAttributes(item, attr & ~FileAttributes.ReadOnly);
                        File.Delete(item);
                    }
                }
            }
            Directory.Delete(dir);
        }
    }
}
