using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace PathQuartet
{
    internal static class Runner
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);

        public static Trial Execute(string directory, string command, int seconds, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            // Wait on stdin until the shell belongs to our job, before it can start children.
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /s /c \"set /p PQ_READY= >nul && " + command + "\"")
            {
                WorkingDirectory = directory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string key in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR" })
                start.EnvironmentVariables.Remove(key);
            start.EnvironmentVariables["GIT_CEILING_DIRECTORIES"] = Path.GetDirectoryName(directory);
            start.EnvironmentVariables["PWD"] = directory;
            start.EnvironmentVariables["INIT_CWD"] = directory;
            using (var job = CreateJobObject(IntPtr.Zero, null))
            using (var shell = new Process { StartInfo = start })
            {
                if (job.IsInvalid) throw new Win32Exception();
                shell.Start();
                if (!AssignProcessToJobObject(job, shell.Handle))
                {
                    var error = new Win32Exception();
                    if (!shell.HasExited) shell.Kill();
                    throw error;
                }
                var output = Task.Run(() => Drain(shell.StandardOutput.BaseStream));
                var errorText = Task.Run(() => Drain(shell.StandardError.BaseStream));
                var clock = Stopwatch.StartNew();
                int? exit = null;
                try
                {
                    shell.StandardInput.WriteLine("go");
                    shell.StandardInput.Close();
                    while (!shell.WaitForExit(50))
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (clock.Elapsed.TotalSeconds >= seconds) break;
                    }
                    if (shell.HasExited) exit = shell.ExitCode;
                }
                finally
                {
                    clock.Stop();
                    if (!TerminateJobObject(job, 1)) throw new Win32Exception();
                    if (!shell.WaitForExit(5000) || !Task.WaitAll(new Task[] { output, errorText }, 5000))
                        throw new IOException("A command did not release its output handles.");
                }
                cancel.ThrowIfCancellationRequested();
                return new Trial
                {
                    Folder = Path.GetFileName(directory),
                    Milliseconds = clock.ElapsedMilliseconds,
                    ExitCode = exit,
                    Output = (output.Result + "\n" + errorText.Result).Trim()
                };
            }
        }

        private static string Drain(Stream stream)
        {
            // Drain both pipes even for verbose tests, retaining only the final 8 KiB per stream.
            byte[] buffer = new byte[8192];
            int offset = 0, total;
            bool full = false;
            while ((total = stream.Read(buffer, offset, buffer.Length - offset)) > 0)
            {
                offset += total;
                if (offset == buffer.Length) { full = true; offset = 0; }
            }
            if (full)
            {
                byte[] ordered = new byte[buffer.Length];
                int tail = buffer.Length - offset;
                Array.Copy(buffer, offset, ordered, 0, tail);
                Array.Copy(buffer, 0, ordered, tail, offset);
                buffer = ordered;
                offset = buffer.Length;
            }
            string prefix = full ? "[last 8 KiB]\n" : "";
            // The retained tail can start partway through a UTF-8 character.
            int first = 0;
            while (full && first < 3 && (buffer[first] & 0xC0) == 0x80) first++;
            try { return prefix + new UTF8Encoding(false, true).GetString(buffer, first, offset - first); }
            catch (DecoderFallbackException)
            {
                return prefix + Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage).GetString(buffer, 0, offset);
            }
        }
    }
}
