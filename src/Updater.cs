using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DeskChat
{
    internal sealed class UpdateInfo
    {
        public Version Version;
        public string TagName;
        public string DownloadUrl;
        public string ReleasePageUrl;
        public string Notes;
    }

    internal static class Updater
    {
        public const string CurrentVersionText = "1.1.0";
        private const string LatestReleaseApiUrl = "https://api.github.com/repos/Igorhls/deskchat/releases/latest";

        public static Version CurrentVersion
        {
            get { return new Version(CurrentVersionText); }
        }

        public static Task<UpdateInfo> CheckForUpdateAsync()
        {
            return Task.Run(delegate
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleaseApiUrl);
                req.Method = "GET";
                req.UserAgent = "DeskChat/" + CurrentVersionText;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 15000;
                req.ReadWriteTimeout = 15000;

                string json;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream stream = resp.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    json = reader.ReadToEnd();
                }

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> data = serializer.Deserialize<Dictionary<string, object>>(json);
                if (data == null || !data.ContainsKey("tag_name"))
                {
                    return null;
                }

                string tagName = Convert.ToString(data["tag_name"] ?? "").Trim();
                Version remoteVersion = ParseVersion(tagName);
                if (remoteVersion == null || remoteVersion <= CurrentVersion)
                {
                    return null;
                }

                string downloadUrl = null;
                if (data.ContainsKey("assets") && data["assets"] is ArrayList)
                {
                    ArrayList assets = (ArrayList)data["assets"];
                    foreach (object item in assets)
                    {
                        Dictionary<string, object> asset = item as Dictionary<string, object>;
                        if (asset == null) continue;
                        string name = Convert.ToString(asset.ContainsKey("name") ? asset["name"] : "");
                        string url = Convert.ToString(asset.ContainsKey("browser_download_url") ? asset["browser_download_url"] : "");
                        if (name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(url))
                        {
                            downloadUrl = url;
                            break;
                        }
                    }
                }

                if (string.IsNullOrEmpty(downloadUrl))
                {
                    return null;
                }

                UpdateInfo info = new UpdateInfo();
                info.Version = remoteVersion;
                info.TagName = tagName;
                info.DownloadUrl = downloadUrl;
                info.ReleasePageUrl = data.ContainsKey("html_url") ? Convert.ToString(data["html_url"] ?? "") : "";
                info.Notes = data.ContainsKey("body") ? Convert.ToString(data["body"] ?? "") : "";
                return info;
            });
        }

        public static Task DownloadAndLaunchUpdaterAsync(UpdateInfo info)
        {
            return Task.Run(delegate
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

                string tempRoot = Path.Combine(Path.GetTempPath(), "DeskChatUpdate_" + Guid.NewGuid().ToString("N"));
                string zipPath = Path.Combine(tempRoot, "update.zip");
                string extractDir = Path.Combine(tempRoot, "extracted");
                Directory.CreateDirectory(tempRoot);

                using (WebClient client = new WebClient())
                {
                    client.Headers.Add("User-Agent", "DeskChat/" + CurrentVersionText);
                    client.DownloadFile(info.DownloadUrl, zipPath);
                }

                ZipFile.ExtractToDirectory(zipPath, extractDir);

                string extractedExe = Path.Combine(extractDir, "DeskChat.exe");
                if (!File.Exists(extractedExe))
                {
                    throw new InvalidOperationException("O pacote baixado não contém DeskChat.exe.");
                }

                string targetDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                int currentPid = Process.GetCurrentProcess().Id;
                string newVer = info.Version.ToString();

                string scriptPath = Path.Combine(tempRoot, "apply_update.ps1");
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
                sb.AppendLine("Wait-Process -Id " + currentPid + " -Timeout 15");
                sb.AppendLine("Start-Sleep -Milliseconds 600");
                sb.AppendLine("$src = '" + EscapePs(extractDir) + "'");
                sb.AppendLine("$dst = '" + EscapePs(targetDir) + "'");
                sb.AppendLine("$files = @('DeskChat.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','uninstall.ps1')");
                sb.AppendLine("foreach ($f in $files) {");
                sb.AppendLine("  $s = Join-Path $src $f");
                sb.AppendLine("  if (Test-Path $s) { Copy-Item $s (Join-Path $dst $f) -Force }");
                sb.AppendLine("}");
                sb.AppendLine("$reg = 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\DeskChat'");
                sb.AppendLine("if (Test-Path $reg) { Set-ItemProperty -Path $reg -Name 'DisplayVersion' -Value '" + EscapePs(newVer) + "' }");
                sb.AppendLine("Start-Process -FilePath (Join-Path $dst 'DeskChat.exe') -WorkingDirectory $dst");
                sb.AppendLine("Start-Sleep -Seconds 2");
                sb.AppendLine("Remove-Item '" + EscapePs(tempRoot) + "' -Recurse -Force");

                File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(false));

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            });
        }

        private static Version ParseVersion(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string clean = tag.TrimStart('v', 'V');
            int dash = clean.IndexOf('-');
            if (dash > 0) clean = clean.Substring(0, dash);

            Version parsed;
            if (Version.TryParse(clean, out parsed))
            {
                return parsed;
            }
            return null;
        }

        private static string EscapePs(string value)
        {
            return (value ?? "").Replace("'", "''");
        }
    }
}
