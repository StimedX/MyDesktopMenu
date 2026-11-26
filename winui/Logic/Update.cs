using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;

namespace DesktopOrganizer
{
    [DataContract]
    public class UpdateInfo
    {
        [DataMember] public string version = "";
        [DataMember] public string url = "";
        [DataMember] public string sha256 = "";
        [DataMember] public string notes = "";
    }

    [DataContract]
    internal class GitHubAsset
    {
        [DataMember] public string name = "";
        [DataMember] public string browser_download_url = "";
    }

    [DataContract]
    internal class GitHubRelease
    {
        [DataMember] public string tag_name = "";
        [DataMember] public string body = "";
        [DataMember] public GitHubAsset[] assets = new GitHubAsset[0];
    }

    internal static class UpdateService
    {
        public const string GitHubRepo = "StimedX/MyDesktopMenu";
        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All });
            c.Timeout = Timeout.InfiniteTimeSpan;
            c.DefaultRequestHeaders.UserAgent.ParseAdd("MyDesktopMenu");
            c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return c;
        }

        // Default channel: the project's GitHub Releases (latest release's setup asset).
        public static UpdateInfo FetchGitHub()
        {
            using (var cts = new CancellationTokenSource(10000))
            using (var stream = Http.GetStreamAsync("https://api.github.com/repos/" + GitHubRepo + "/releases/latest", cts.Token).GetAwaiter().GetResult())
            {
                var ser = new DataContractJsonSerializer(typeof(GitHubRelease));
                var rel = (GitHubRelease)ser.ReadObject(stream);
                if (rel == null || string.IsNullOrEmpty(rel.tag_name)) throw new Exception("GitHub 仓库暂无 Release");
                string exe = null;
                if (rel.assets != null)
                    foreach (var a in rel.assets)
                        if (a != null && a.name != null && a.name.StartsWith("MyDesktopMenu-Setup", StringComparison.OrdinalIgnoreCase) && a.name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        { exe = a.browser_download_url; break; }
                if (string.IsNullOrEmpty(exe)) throw new Exception("最新 Release 未附带安装包资产");
                string ver = rel.tag_name.TrimStart('v', 'V');
                return new UpdateInfo { version = ver, url = exe, sha256 = "", notes = rel.body ?? "" };
            }
        }

        public static UpdateInfo Fetch(string url)
        {
            using (var cts = new CancellationTokenSource(10000))
            using (var stream = Http.GetStreamAsync(url, cts.Token).GetAwaiter().GetResult())
            {
                var ser = new DataContractJsonSerializer(typeof(UpdateInfo));
                var info = (UpdateInfo)ser.ReadObject(stream);
                if (info == null || string.IsNullOrEmpty(info.version) || string.IsNullOrEmpty(info.url))
                    throw new Exception("更新源格式不正确");
                return info;
            }
        }

        public static void Download(string url, string dest, Action<double> progress)
        {
            using (var cts = new CancellationTokenSource(30000))
            using (var resp = Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token).GetAwaiter().GetResult())
            {
                resp.EnsureSuccessStatusCode();
                using (var src = resp.Content.ReadAsStream(cts.Token))
                using (var fs = File.Create(dest))
                {
                    long total = resp.Content.Headers.ContentLength ?? -1;
                    long done = 0;
                    var buf = new byte[64 * 1024];
                    int n;
                    while (true)
                    {
                        cts.CancelAfter(30000);
                        n = src.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        fs.Write(buf, 0, n);
                        done += n;
                        if (progress != null && total > 0) progress((double)done / total);
                    }
                }
            }
        }

        public static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new System.Text.StringBuilder();
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}