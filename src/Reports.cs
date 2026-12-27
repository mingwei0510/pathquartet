using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace PathQuartet
{
    internal static class Reports
    {
        public static void CheckName(string file)
        {
            string suffix = Path.GetExtension(file).ToLowerInvariant();
            if (suffix != ".json" && suffix != ".html") throw new ArgumentException("Use a .json or .html report name.");
            if (File.Exists(file) || Directory.Exists(file)) throw new IOException("Choose a new file name. Report already exists: " + file);
            if (!Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(file)))) throw new DirectoryNotFoundException("Report folder not found.");
        }

        public static void Save(string path, Report report, string mode, int timeout, bool zh)
        {
            CheckName(path);
            // Export only these fields. Commands and captured output may contain private data.
            string text = Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)
                ? new JavaScriptSerializer().Serialize(new {
                    version = Quartet.Version, mode, timeoutSeconds = timeout,
                    passed = report.Passed, pattern = report.Pattern,
                    trials = report.Trials.Select(t => new {
                        folder = t.Folder, status = t.Status, exitCode = t.ExitCode, ms = t.Milliseconds
                    }).ToArray()
                }) : Html(report, mode, timeout, zh);
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.WriteLine(text);
        }

        private static string Html(Report report, string mode, int timeout, bool zh)
        {
            string title = zh ? "Windows 路徑測試報告" : "Windows path test report";
            string kind = mode == "project" ? (zh ? "專案測試" : "Project")
                : mode == "demo-fixed" ? (zh ? "修正後範例" : "Demo with quotes") : (zh ? "故障範例" : "Demo without quotes");
            string rows = String.Join("", report.Trials.Select(t => String.Format(
                "<tr><th><code>{0}</code></th><td class='{1}'>{2}</td><td>{3}</td><td>{4} ms</td></tr>",
                WebUtility.HtmlEncode(t.Folder), t.Status, zh ? (t.Passed ? "通過" : t.ExitCode.HasValue ? "失敗" : "逾時") : t.Status,
                t.ExitCode.HasValue ? t.ExitCode.ToString() : "—", t.Milliseconds)));
            return "<!doctype html><html lang='" + (zh ? "zh-Hant" : "en") + @"'><meta charset='utf-8'>
<meta name='viewport' content='width=device-width, initial-scale=1'>
<title>PathQuartet · " + title + @"</title><style>
body{max-width:710px;margin:6% auto;padding:0 4%;color:#172e38;font:16px/1.55 system-ui,sans-serif}
header{font-weight:700;color:#087265}h1{font-size:clamp(23px,4vw,30px);margin:10px 0}
p{padding:16px;background:#eff6f5;border-left:4px solid #097669}
table{border-collapse:collapse;width:100%;text-align:left;font-size:clamp(12px,2.7vw,16px)}
th,td{padding:14px 4px;border-bottom:1px solid #dce5e7}code{white-space:pre-wrap}
.pass{color:#007059}.fail,.timeout{color:#a94017}td:nth-child(2){font-weight:bold}
footer{font-size:13px;color:#536875;margin-top:18px}</style>
<header>PathQuartet " + Quartet.Version + " · " + kind + "</header><h1>" + title + "</h1><p>" +
                WebUtility.HtmlEncode(report.Summary(zh)) + "</p><table><thead><tr>" +
                (zh ? "<th>路徑名稱</th><th>結果</th><th>結束碼</th><th>耗時</th>" :
                      "<th>Folder</th><th>Status</th><th>Exit</th><th>Time</th>") +
                "</tr></thead><tbody>" + rows + "</tbody></table><footer>" +
                (zh ? "每組時限 " + timeout + " 秒。只記錄結果，不含來源路徑、指令及輸出內容。" :
                      "Limit per run: " + timeout + " s. Source paths, commands and logs are omitted.") + "</footer></html>";
        }
    }
}
