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

    internal static class UpdateService
    {
        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All });
            c.Timeout = Timeout.InfiniteTimeSpan;
            c.DefaultRequestHeaders.UserAgent.ParseAdd("MyDesktopMenu");
            return c;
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