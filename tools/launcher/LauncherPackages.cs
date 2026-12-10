using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;

namespace LarpZhLauncher
{
    internal sealed class LauncherPackage
    {
        public string Tag, Url, Digest;

        // GitHub's latest redirect excludes drafts and prereleases. Read the digest from
        // the official asset row even when the actual download goes through a mirror.
        public static LauncherPackage Latest(string repo, bool launcher)
        {
            string baseUrl = "https://github.com/" + repo + "/releases/";
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(baseUrl + "latest");
            request.UserAgent = "larp-launcher/" + AppInfo.Version;
            request.Method = "HEAD";
            request.AllowAutoRedirect = false;
            request.Timeout = 15000;
            string location;
            using (var response = (HttpWebResponse)request.GetResponse())
                location = response.Headers["Location"];
            Uri tagUri;
            if (!Uri.TryCreate(new Uri(baseUrl), location, out tagUri) ||
                !tagUri.AbsoluteUri.StartsWith(baseUrl + "tag/", StringComparison.Ordinal))
                throw new IOException("无法识别 GitHub 正式发行版");
            string tag = tagUri.Segments[tagUri.Segments.Length - 1];
            if (!Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+$")) throw new IOException("最新发行标签：" + tag);
            string html = Updater.GetText(baseUrl + "expanded_assets/" + tag, 20000);
            string filenamePattern = launcher ? @"^GTA6-Launcher-.*\.exe$" : @"^Menyoo.*Windows.*x64.*\.zip$";
            foreach (Match row in Regex.Matches(html, @"<li\b[^>]*>.*?</li>", RegexOptions.Singleline))
            {
                Match href = Regex.Match(row.Value, "href=\"/" + Regex.Escape(repo + "/releases/download/" + tag + "/") + "([A-Za-z0-9._-]+)\"");
                if (!href.Success || !Regex.IsMatch(href.Groups[1].Value, filenamePattern, RegexOptions.IgnoreCase)) continue;
                Match hash = Regex.Match(row.Value, @"\bsha256:([a-fA-F0-9]{64})\b");
                if (!hash.Success) throw new IOException("发行文件缺少 SHA256");
                return new LauncherPackage { Tag = tag, Url = baseUrl + "download/" + tag + "/" + href.Groups[1].Value, Digest = hash.Groups[1].Value };
            }
            throw new IOException("此发行版没有匹配的 Windows 文件：" + tag);
        }
    }

    internal static class Menyoo
    {
        public const string Repo = "joeplenty/menyoo-dx12";
        public const string Dll = "MenyooDX12.dll";
        const string Parked = "worldsmith.dll.gbt-menyoo-off";

        public static string InstalledTag(string mods)
        {
            try { return File.ReadAllText(Path.Combine(mods, "menyooStuff", "version.txt")).Trim(); }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        public static string WorldSmithPath(string mods)
        {
            return Path.Combine(mods, File.Exists(Path.Combine(mods, Dll)) || File.Exists(Path.Combine(mods,Parked)) ? Parked : "worldsmith.dll");
        }

        public static bool WorldSmithParked(string mods) { return File.Exists(Path.Combine(mods,Parked)); }

        public static void SetWorldSmithParked(string mods, bool park)
        {
            using (LockMods(mods))
                File.Move(Path.Combine(mods, park ? "worldsmith.dll" : Parked), Path.Combine(mods, park ? Parked : "worldsmith.dll"));
        }

        // Switching only touches the selected track's two known DLLs.
        public static void Switch(string mods, bool enable)
        {
            using (LockMods(mods)) SwitchFiles(mods, enable);
        }

        static FileStream LockMods(string mods)
        {
            return new FileStream(Path.Combine(mods, ".gbt-menyoo.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }

        static void SwitchFiles(string mods, bool enable)
        {
            string active = Path.Combine(mods, Dll);
            string inactive = active + ".disabled";
            string world = Path.Combine(mods, "worldsmith.dll");
            string parked = Path.Combine(mods, Parked);
            string source = enable ? world : parked;
            string dest = enable ? parked : world;
            bool moved = File.Exists(source);
            if (moved) File.Move(source, dest);
            try { File.Move(enable ? inactive : active, enable ? active : inactive); }
            catch { if (moved) File.Move(dest, source); throw; }
        }

        public static void Install(string root, string archive, string tag)
        {
            string mods = Path.Combine(root, "mods");
            Directory.CreateDirectory(mods);
            using (LockMods(mods)) InstallLocked(mods, archive, tag);
        }

        static void InstallLocked(string mods, string archive, string tag)
        {
            string temp = Path.Combine(mods, ".gbt-menyoo-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            var added = new List<string>();
            var backups = new Dictionary<string, string>();
            bool committed = false;
            try
            {
                using (var zip = ZipFile.OpenRead(archive))
                {
                    const string trainer = "bins/trainer/dxgi.dll";
                    ZipArchiveEntry binary = null;
                    foreach (var entry in zip.Entries)
                        if (entry.FullName == trainer || entry.FullName.EndsWith("/" + trainer, StringComparison.Ordinal))
                        {
                            if (binary != null) throw new IOException("包中包含多个单人修改器");
                            binary = entry;
                        }
                    if (binary == null) throw new IOException("包里没有单人版修改器");
                    string prefix = binary.FullName.Substring(0, binary.FullName.Length - trainer.Length) + "menyooStuff/";
                    if (zip.GetEntry(prefix + "names.json") == null) throw new IOException("修改器数据不完整");
                    string payload = Path.Combine(temp, "payload");
                    Directory.CreateDirectory(payload);
                    binary.ExtractToFile(Path.Combine(payload, Dll));
                    Updater.VerifyPe(Path.Combine(payload, Dll));
                    foreach (var entry in zip.Entries)
                    {
                        if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || entry.Name.Length == 0) continue;
                        string relative = entry.FullName.Substring(prefix.Length);
                        foreach (string part in relative.Split('/'))
                            if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" ") ||
                                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new IOException("包内路径无效");
                        string target = Path.Combine(payload, "menyooStuff", relative.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        entry.ExtractToFile(target);
                    }
                    string data = Path.Combine(payload, "menyooStuff");
                    File.WriteAllText(Path.Combine(data, "version.txt"), tag);
                    File.WriteAllText(Path.Combine(data, "install_mode.txt"), "trainer");
                    GarageAddon.Stage(data);
                    foreach (string file in Directory.GetFiles(data, "*", SearchOption.AllDirectories))
                    {
                        string relative = file.Substring(data.Length + 1);
                        string dest = Path.Combine(mods, "menyooStuff", relative);
                        // Keep saves, settings, edited translations and plugin files on upgrades.
                        if (File.Exists(dest) && !IsBundledData(relative)) continue;
                        Put(file, dest, temp, backups, added);
                    }
                    string active = Path.Combine(mods, Dll);
                    bool enabled = File.Exists(active);
                    Put(Path.Combine(payload, Dll), enabled ? active : active + ".disabled", temp, backups, added);
                    if (!enabled) SwitchFiles(mods, true);
                    committed = true;
                }
            }
            catch
            {
                foreach (string file in added) File.Delete(file);
                foreach (var pair in backups) File.Replace(pair.Value, pair.Key, null);
                throw;
            }
            finally
            {
                // Keep remaining backups if a rollback itself encountered an I/O error.
                if (committed || !ContainsBackup(backups))
                    try { Directory.Delete(temp, true); } catch (IOException) { }
            }
        }

        static bool ContainsBackup(Dictionary<string, string> backups)
        {
            foreach (string path in backups.Values) if (File.Exists(path)) return true;
            return false;
        }

        static bool IsBundledData(string path)
        {
            return GarageAddon.IsAddonFile(path) || path == "names.json" || path == "version.txt" || path == "install_mode.txt" ||
                path.StartsWith(@"Cards\", StringComparison.OrdinalIgnoreCase);
        }

        static void Put(string source, string target, string temp, Dictionary<string, string> backups, List<string> added)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (File.Exists(target))
            {
                string backup = Path.Combine(temp, Guid.NewGuid().ToString("N"));
                File.Replace(source, target, backup);
                backups.Add(target, backup);
            }
            else { File.Move(source, target); added.Add(target); }
        }
    }
}
