using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace PathQuartet
{
    internal sealed class Desktop
    {
        internal readonly Window Window;
        private readonly TextBox project, command, limit, output;
        private readonly ListBox rows;
        private bool zh = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        private readonly Trial[] trials = new Trial[4];
        private Report report;
        private string scratch, mode, title, message;
        private int timeout, active = -1;
        private CancellationTokenSource stop;
        private bool closeAfterCancel;

        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.Run(new Desktop().Window);
        }

        private Button Btn(string name) { return (Button)Window.FindName(name); }
        private TextBlock Label(string name) { return (TextBlock)Window.FindName(name); }
        private string T(string chinese, string english) { return zh ? chinese : english; }

        internal Desktop()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
                Window = (Window)XamlReader.Load(stream);
            Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height);
            Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width);
            project = (TextBox)Window.FindName("Project");
            command = (TextBox)Window.FindName("Command");
            limit = (TextBox)Window.FindName("Limit");
            output = (TextBox)Window.FindName("Output");
            rows = (ListBox)Window.FindName("Rows");
            rows.SelectionChanged += (s, e) => ShowLog();
            Btn("Language").Click += (s, e) => { zh = !zh; Refresh(); };
            Btn("Browse").Click += (s, e) => PickFolder(false);
            Btn("Temp").Click += (s, e) => PickFolder(true);
            Btn("Run").Click += async (s, e) =>
            {
                if (stop != null) { stop.Cancel(); return; }
                await Start("project");
            };
            Btn("Demo").Click += async (s, e) => await Start(mode == "demo" ? "demo-fixed" : "demo");
            Btn("Save").Click += (s, e) => Save();
            project.PreviewDragOver += (s, e) =>
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            project.PreviewDrop += (s, e) =>
            {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length == 1 && Directory.Exists(paths[0])) project.Text = paths[0];
                e.Handled = true;
            };
            Window.Closing += (s, e) =>
            {
                if (stop == null) return;
                e.Cancel = true;
                closeAfterCancel = true;
                stop.Cancel();
            };
            Refresh();
        }

        private void PickFolder(bool temporary)
        {
            using (var picker = new Forms.FolderBrowserDialog())
            {
                picker.Description = temporary ? T("選擇暫存位置，請使用不含中文與空格的英文路徑。", "Choose a local ASCII path without spaces.")
                                               : T("選擇可信任的專案資料夾。", "Select a trusted project.");
                picker.ShowNewFolderButton = temporary;
                if (picker.ShowDialog() != Forms.DialogResult.OK) return;
                if (!temporary) { project.Text = picker.SelectedPath; return; }
                try { scratch = Quartet.Scratch(picker.SelectedPath); Refresh(); }
                catch (ArgumentException) { Alert(picker.Description); }
            }
        }

        private void Refresh()
        {
            bool idle = stop == null;
            project.IsEnabled = command.IsEnabled = limit.IsEnabled = idle;
            Btn("Browse").IsEnabled = Btn("Temp").IsEnabled = Btn("Demo").IsEnabled = idle;
            Btn("Save").IsEnabled = idle && report != null;
            Btn("Language").Content = T("English", "繁體中文");
            Btn("Browse").Content = T("選擇資料夾", "Browse");
            Btn("Temp").Content = T("暫存位置…", "Work folder…");
            Btn("Temp").ToolTip = scratch ?? Path.GetTempPath();
            Btn("Run").Content = idle ? T("開始測試", "Run tests") : T("取消測試", "Cancel");
            Btn("Demo").Content = mode == "demo" ? T("加上引號再跑", "Retry with quotes") : T("試跑範例", "Run demo");
            Btn("Save").Content = T("儲存報告", "Save report");
            Label("Tagline").Text = T("Windows 路徑測試", "Windows path tests");
            Label("SourceLabel").Text = T("專案資料夾", "Project folder");
            Label("CommandLabel").Text = T("測試指令（cmd.exe）", "Test command (cmd.exe)");
            Label("LimitLabel").Text = T("每組秒數", "Seconds");
            Label("Safety").Text = T("指令會在四份副本中執行，仍可存取你的電腦。請只測試可信任的專案。",
                                     "Copies are not a sandbox. Run only projects and commands you trust.");
            Label("CaseHeader").Text = T("路徑情境", "Case");
            Label("FolderHeader").Text = T("資料夾名稱", "Folder");
            Label("StatusHeader").Text = T("結果", "Result");
            Label("CodeHeader").Text = T("結束碼", "Exit code");
            Label("TimeHeader").Text = T("耗時", "Time");
            Label("Heading").Text = mode == "demo" ? T("範例 · 未加引號", "Demo · no quotes")
                : mode == "demo-fixed" ? T("範例 · 已加引號", "Demo · quoted")
                : T("測試結果", "Results") + (String.IsNullOrEmpty(title) ? "" : " · " + title);
            Label("Score").Text = trials.Any(x => x != null)
                ? String.Format(T("通過 {0} / 4", "{0} / 4 passed"), trials.Count(t => t != null && t.Passed)) : "";
            var notice = (Border)Window.FindName("Notice");
            notice.Background = new SolidColorBrush(report != null && !report.Passed ? Color.FromRgb(254, 239, 220) : Color.FromRgb(225, 241, 237));
            Label("Summary").Text = message ?? (report != null ? report.Summary(zh) : !idle ?
                (active < 0 ? T("正在準備副本…", "Preparing snapshot…") : T("正在測試 ", "Testing ") + Quartet.Folders[active] + "…")
                : T("第一次使用？按「試跑範例」看路徑少了引號會發生什麼事。", "Try the demo to see what happens when a path is missing quotes."));
            int selected = rows.SelectedIndex;
            var labels = zh ? new[] { "英文基準", "英文＋空格", "中文", "中文＋空格" }
                            : new[] { "ASCII baseline", "ASCII + space", "Chinese", "Chinese + space" };
            rows.ItemsSource = trials.Select((t, i) => new
            {
                Label = labels[i], Name = Quartet.Folders[i],
                Status = t == null ? (i == active ? T("執行中", "Running") : T("待測試", "Ready")) :
                    t.Passed ? T("通過", "Passed") : t.ExitCode.HasValue ? T("失敗", "Failed") : T("逾時", "Timeout"),
                Ink = t == null ? "#4B626F" : t.Passed ? "#006952" : "#963B17",
                Fill = t == null ? "#EEF2F5" : t.Passed ? "#DEF5EB" : "#FDEADB",
                Code = t != null && t.ExitCode.HasValue ? t.ExitCode.ToString() : "—",
                Time = t == null ? "—" : t.Milliseconds + " ms"
            }).ToList();
            rows.SelectedIndex = selected;
            ShowLog();
        }

        private void ShowLog()
        {
            int i = rows.SelectedIndex;
            Label("OutputLabel").Text = T("執行輸出　·　點選結果列查看，不會寫入報告", "Output · select a row to inspect, excluded from reports");
            var trial = i >= 0 ? trials[i] : null;
            if (trial == null)
                output.Text = mode == null ? T("指令範例　python -m unittest discover", "Example command: python -m unittest discover") : "";
            else
            {
                string cmd = mode == "demo" ? Quartet.Broken : mode == "demo-fixed" ? Quartet.Fixed : null;
                output.Text = (cmd == null ? "" : "> " + cmd + Environment.NewLine) +
                    (trial.Output.Length == 0 ? T("沒有輸出。", "No output.") : trial.Output);
            }
            output.ScrollToHome();
        }

        private async Task Start(string kind)
        {
            bool demo = kind != "project";
            string source = demo ? null : project.Text.Trim().Trim('"');
            string cmd = demo ? (kind == "demo" ? Quartet.Broken : Quartet.Fixed) : command.Text;
            if (!demo && (String.IsNullOrWhiteSpace(cmd) || !Directory.Exists(source)))
            {
                Alert(T("請先選擇專案資料夾並填寫測試指令。", "Choose a project and enter a command."));
                return;
            }
            int seconds = 60;
            if (!demo && (!Int32.TryParse(limit.Text, out seconds) || seconds < 1 || seconds > 86400))
            {
                Alert(T("每組秒數請填 1 到 86400 之間的整數。", "Enter a timeout between 1 and 86400 seconds."));
                return;
            }
            try { Quartet.Scratch(scratch); }
            catch (ArgumentException)
            {
                Alert(T("請先用「暫存位置」選一個不含空格的英文資料夾，避免四組測試同時受到影響。",
                    "Choose a work folder with a local ASCII path and no spaces."));
                return;
            }
            title = demo ? null : new DirectoryInfo(source).Name;
            mode = kind;
            timeout = seconds;
            report = null;
            message = null;
            rows.SelectedIndex = -1;
            Array.Clear(trials, 0, trials.Length);
            stop = new CancellationTokenSource();
            Refresh();
            try
            {
                report = await Task.Run(() => Quartet.Run(source, cmd, scratch, seconds, stop.Token,
                    (i, t) => Window.Dispatcher.Invoke(() => { active = i; trials[i] = t; Refresh(); })));
            }
            catch (OperationCanceledException) { message = T("測試已取消。", "Test cancelled."); }
            catch (Exception ex) { message = T("測試未完成。", "Could not complete tests. ") + ex.Message; }
            finally
            {
                stop.Dispose();
                stop = null;
                active = -1;
                Refresh();
                int fail = Array.FindIndex(trials, t => t != null && !t.Passed);
                rows.SelectedIndex = fail >= 0 ? fail : 0;
                if (closeAfterCancel) Window.Close();
            }
        }

        private void Alert(string text)
        {
            MessageBox.Show(Window, text, "PathQuartet", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Save()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = T("網頁報告|*.html|JSON 資料|*.json", "HTML report|*.html|JSON data|*.json"),
                FileName = "PathQuartet-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
                OverwritePrompt = false
            };
            if (dialog.ShowDialog(Window) != true) return;
            try { Reports.Save(dialog.FileName, report, mode, timeout, zh); Alert(T("已儲存報告。", "Report saved.")); }
            catch (Exception ex) { Alert(ex.Message); }
        }
    }
}
