// 上游版本检测与更新：官方地址 + 多个 GitHub 代理测速，选最快的那个。
//
// 只用 releases.atom（api.github.com 在国内经常被拦或限流，atom 一般是通的），
// 从中解析 tag / 标题 / 渠道，再拼出更新包的下载地址。
//
// 汉化 / 整合：A-FEI-     网盘：https://pan.gbtgame.me
// 许可：GPL-3.0-or-later（上游 https://github.com/gamingwithhomie/larp）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LarpZhLauncher
{
    /// <summary>一个下载源：官方直连或某个代理前缀。</summary>
    internal sealed class Endpoint
    {
        public string Name;
        public string Prefix;
        public int ElapsedMs = -1;
        public long Bytes;
        public string Error;

        public bool Ok { get { return ElapsedMs >= 0; } }
    }

    /// <summary>上游的一个发行版。</summary>
    internal sealed class UpstreamRelease
    {
        public string Tag;          // v1.1.11
        public string Version;      // 1.1.11
        public string Title;        // v1.1.11 - Windows (NVIDIA) + Linux/Proton [Stable]
        public bool Amd;
        public bool Linux;
        public bool Stable;
        public DateTime Updated;
        public string PageUrl;

        public string ChannelName
        {
            get
            {
                if (Linux) return "Linux / Proton";
                return Amd ? "AMD Radeon" : "Windows NVIDIA";
            }
        }

        /// <summary>更新包的资产名，例如 larp-v1.1.11-windows-nvidia-UPDATE.zip。</summary>
        public string UpdateAssetName
        {
            get
            {
                string suffix = Linux ? "linux-proton" : (Amd ? "windows-amd" : "windows-nvidia");
                return "larp-v" + Version + "-" + suffix + "-UPDATE.zip";
            }
        }

        public string UpdateUrl
        {
            get
            {
                return "https://github.com/" + Updater.Repo + "/releases/download/" + Tag + "/" + UpdateAssetName;
            }
        }
    }

    internal static class Updater
    {
        public const string Repo = "gamingwithhomie/larp";
        public const string AtomUrl = "https://github.com/" + Repo + "/releases.atom";
        public const string ReleasesPage = "https://github.com/" + Repo + "/releases";

        static Updater()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            try { ServicePointManager.DefaultConnectionLimit = 16; } catch { }
        }

        /// <summary>候选下载源：官方在最前，其余是常用 GitHub 代理。</summary>
        public static List<Endpoint> Endpoints(string customPrefix)
        {
            var list = new List<Endpoint>();
            list.Add(new Endpoint { Name = "GitHub 官方直连", Prefix = "" });
            list.Add(new Endpoint { Name = "ghproxy.net", Prefix = "https://ghproxy.net/" });
            list.Add(new Endpoint { Name = "gh-proxy.com", Prefix = "https://gh-proxy.com/" });
            list.Add(new Endpoint { Name = "ghfast.top", Prefix = "https://ghfast.top/" });
            list.Add(new Endpoint { Name = "github.moeyy.xyz", Prefix = "https://github.moeyy.xyz/" });
            list.Add(new Endpoint { Name = "hub.gitmirror.com", Prefix = "https://hub.gitmirror.com/" });
            if (!string.IsNullOrEmpty(customPrefix))
                list.Add(new Endpoint { Name = "自定义代理", Prefix = customPrefix });
            return list;
        }

        /// <summary>并发测速：每个源拉一次 atom，用时最短且成功的胜出。</summary>
        public static Endpoint SpeedTest(List<Endpoint> endpoints, int timeoutMs)
        {
            var threads = new List<Thread>();
            foreach (Endpoint endpoint in endpoints)
            {
                Endpoint captured = endpoint;
                var worker = new Thread(delegate()
                {
                    var watch = Stopwatch.StartNew();
                    try
                    {
                        byte[] body = GetBytes(captured.Prefix + AtomUrl, timeoutMs);
                        captured.ElapsedMs = (int)watch.ElapsedMilliseconds;
                        captured.Bytes = body == null ? 0 : body.Length;
                    }
                    catch (Exception ex)
                    {
                        captured.ElapsedMs = -1;
                        captured.Error = Short(ex);
                    }
                });
                worker.IsBackground = true;
                worker.Name = "speed-" + captured.Name;
                worker.Start();
                threads.Add(worker);
            }

            foreach (Thread thread in threads)
            {
                try { thread.Join(timeoutMs + 3000); } catch { }
            }

            Endpoint best = null;
            foreach (Endpoint endpoint in endpoints)
            {
                if (!endpoint.Ok) continue;
                if (best == null || endpoint.ElapsedMs < best.ElapsedMs) best = endpoint;
            }
            return best;
        }

        /// <summary>读 atom，解析成发行版列表（新的在前）。</summary>
        public static List<UpstreamRelease> FetchReleases(Endpoint endpoint, int timeoutMs)
        {
            string xml;
            try { xml = GetText(endpoint.Prefix + AtomUrl, timeoutMs); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("拉取发行版列表失败（" + endpoint.Name + "）：" + Short(ex));
            }
            return ParseAtom(xml);
        }

        public static List<UpstreamRelease> ParseAtom(string xml)
        {
            var list = new List<UpstreamRelease>();
            if (string.IsNullOrEmpty(xml)) return list;

            foreach (Match entry in Regex.Matches(xml, "<entry>(.*?)</entry>", RegexOptions.Singleline))
            {
                string body = entry.Groups[1].Value;
                Match title = Regex.Match(body, "<title>(.*?)</title>", RegexOptions.Singleline);
                Match link = Regex.Match(body, "href=\"([^\"]*releases/tag/[^\"]+)\"");
                Match updated = Regex.Match(body, "<updated>(.*?)</updated>");

                string tag = "";
                if (link.Success)
                {
                    string href = link.Groups[1].Value;
                    int at = href.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                    if (at >= 0) tag = href.Substring(at + "/releases/tag/".Length).TrimEnd('/');
                }
                if (tag.Length == 0) continue;
                // 只要语义化版本（v1.1.11 / v1.1.11-amd / v1.1.11-linux），
                // 日期型或实验标签（v2026.12.05-ps-dualsense、v1c2a608-stock-original）跳过
                if (!Regex.IsMatch(tag, @"^v?\d+(?:\.\d+){1,2}(?:-(?:amd|linux))?$", RegexOptions.IgnoreCase)) continue;

                var release = new UpstreamRelease();
                release.Tag = tag;
                release.Title = title.Success ? Unescape(title.Groups[1].Value) : tag;
                release.Linux = tag.EndsWith("-linux", StringComparison.OrdinalIgnoreCase);
                release.Amd = tag.EndsWith("-amd", StringComparison.OrdinalIgnoreCase);

                string version = tag.TrimStart('v', 'V');
                if (release.Linux) version = version.Substring(0, version.Length - "-linux".Length);
                if (release.Amd) version = version.Substring(0, version.Length - "-amd".Length);
                release.Version = version;

                release.Stable = release.Title.IndexOf("[Stable]", StringComparison.OrdinalIgnoreCase) >= 0
                    || (!release.Amd && !release.Linux && release.Title.IndexOf("Test", StringComparison.OrdinalIgnoreCase) < 0);
                if (updated.Success) DateTime.TryParse(updated.Groups[1].Value, out release.Updated);
                release.PageUrl = link.Success ? link.Groups[1].Value : ReleasesPage;
                list.Add(release);
            }
            return list;
        }

        /// <summary>按渠道挑出最新的：AMD 构建跟 AMD 线，其余跟 Stable 线。</summary>
        public static UpstreamRelease Newest(List<UpstreamRelease> list, bool wantAmd, bool wantLinux)
        {
            UpstreamRelease best = null;
            foreach (UpstreamRelease release in list)
            {
                if (release.Amd != wantAmd || release.Linux != wantLinux) continue;
                if (best == null || CompareVersion(release.Version, best.Version) > 0) best = release;
            }
            return best;
        }

        public static int CompareVersion(string a, string b)
        {
            string[] left = (a ?? "").Split('.');
            string[] right = (b ?? "").Split('.');
            int length = Math.Max(left.Length, right.Length);
            for (int i = 0; i < length; i++)
            {
                int x = 0;
                int y = 0;
                if (i < left.Length) int.TryParse(left[i], out x);
                if (i < right.Length) int.TryParse(right[i], out y);
                if (x != y) return x < y ? -1 : 1;
            }
            return 0;
        }

        /// <summary>从 Larp\BUILD.txt 读当前版本与渠道。</summary>
        public static string CurrentVersion(string larpRoot, out string channel)
        {
            channel = "";
            if (string.IsNullOrEmpty(larpRoot)) return "";
            string file = Path.Combine(larpRoot, "BUILD.txt");
            try
            {
                if (!File.Exists(file)) return "";
                string text = File.ReadAllText(file, Encoding.UTF8);
                // 两种格式都认：
                //   v1.1.9  : larp v1.1.9 [Windows NVIDIA / Stable] - main 1c44a1e - ...
                //   v1.1.11 : LARP v1.1.11 - Windows (NVIDIA) [Stable]
                Match match = Regex.Match(text, @"(?im)^\s*larp\s+(v[\d.]+)[^\n]*\[([^\]]+)\]", RegexOptions.IgnoreCase);
                if (!match.Success) return "";
                channel = match.Groups[2].Value.Trim();
                return match.Groups[1].Value;
            }
            catch { return ""; }
        }

        /// <summary>下载到文件，回调 (已下载字节, 总字节)。</summary>
        public static void Download(Endpoint endpoint, string url, string file, int timeoutMs,
            Action<long, long> progress)
        {
            string target = endpoint.Prefix + url;
            var request = (HttpWebRequest)WebRequest.Create(target);
            request.UserAgent = "larp-launcher/" + AppInfo.Version;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AllowAutoRedirect = true;

            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var response = (HttpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (var output = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                long total = response.ContentLength;
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    done += read;
                    if (progress != null) progress(done, total);
                }
            }
        }

        /// <summary>
        /// 把 UPDATE 包解压覆盖到 Larp 目录（只动包里带的文件，cache/data/zh-cn 不碰），
        /// 并用包内 BUILD.txt 里的 SHA-256 校验新的 bin\larp.exe。
        /// </summary>
        public static string ApplyZip(string zipPath, string larpRoot)
        {
            if (!File.Exists(zipPath)) throw new InvalidOperationException("找不到更新包：" + zipPath);

            var notes = new StringBuilder();
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                string prefix = "";
                foreach (ZipArchiveEntry probe in archive.Entries)
                {
                    if (probe.FullName.IndexOf("bin/larp.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        prefix = probe.FullName.Substring(0, probe.FullName.Length - "bin/larp.exe".Length);
                        break;
                    }
                }

                // 包内 BUILD.txt 记着 larp.exe 的 SHA-256，先核对再覆盖
                string expected = "";
                ZipArchiveEntry buildEntry = archive.GetEntry(prefix + "BUILD.txt");
                if (buildEntry != null)
                {
                    using (var reader = new StreamReader(buildEntry.Open(), Encoding.UTF8))
                    {
                        string text = reader.ReadToEnd();
                        // "bin\larp.exe SHA-256 4102..." 与 "larp.exe SHA-256: F033..." 都认
                        Match hash = Regex.Match(text, "SHA-256\\s*:?\\s*([0-9A-Fa-f]{64})");
                        if (hash.Success) expected = hash.Groups[1].Value.ToUpperInvariant();
                    }
                }

                ZipArchiveEntry exeEntry = archive.GetEntry(prefix + "bin/larp.exe");
                if (exeEntry == null) throw new InvalidOperationException("包里没有 bin/larp.exe，可能下错了文件。");

                string tempExe = Path.Combine(Path.GetTempPath(), "larp-update-check.exe");
                exeEntry.ExtractToFile(tempExe, true);
                string actual = Hash(tempExe);
                try { File.Delete(tempExe); } catch { }

                if (expected.Length > 0 && !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("larp.exe 校验不符，已中止。\n包内记录：" + expected + "\n实际：" + actual);

                int extracted = 0;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                    if (!entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

                    string relative = entry.FullName.Substring(prefix.Length).Replace('/', '\\');
                    if (relative.Length == 0) continue;

                    string destination = Path.Combine(larpRoot, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    entry.ExtractToFile(destination, true);
                    extracted++;
                }

                notes.Append("已更新 ").Append(extracted).Append(" 个文件。");
                if (expected.Length > 0) notes.Append("\nlarp.exe 校验通过：").Append(actual.Substring(0, 16)).Append("…");
            }
            return notes.ToString();
        }

        public static string Hash(string file)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var stream = File.OpenRead(file))
            {
                byte[] hash = sha.ComputeHash(stream);
                var builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("X2"));
                return builder.ToString();
            }
        }

        // ---------------------------------------------------------------- HTTP

        static byte[] GetBytes(string url, int timeoutMs)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "larp-launcher/" + AppInfo.Version;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AllowAutoRedirect = true;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (var memory = new MemoryStream())
            {
                stream.ReadTimeout = timeoutMs;
                var buffer = new byte[16384];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) memory.Write(buffer, 0, read);
                return memory.ToArray();
            }
        }

        static string GetText(string url, int timeoutMs)
        {
            byte[] bytes = GetBytes(url, timeoutMs);
            return Encoding.UTF8.GetString(bytes);
        }

        static string Short(Exception ex)
        {
            string message = ex.Message;
            if (message.Length > 120) message = message.Substring(0, 117) + "…";
            return message;
        }

        static string Unescape(string text)
        {
            try { return WebUtility.HtmlDecode(text); } catch { return text; }
        }
    }
}
