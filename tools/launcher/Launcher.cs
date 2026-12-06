// GTA6 中文启动器 —— larp 简体中文整合包
//
// 独立 exe：不需要 .cmd / .ps1 / Python，也不需要安装 .NET 运行时
// （Windows 10/11 自带的 .NET Framework 4.8 就够，编出来只有几十 KB）。
//
// 界面刻意与「游戏内 F10 设置菜单」保持同一套视觉：
//   · 同一个像素网格：单元格 12px、字形 18px、行高 26、标题行 34、分隔行 12、边距 20
//   · 同一套配色：底 #101218、描边 #3A4A66、标题条 #1A202E、选中条 #243656
//   · 同一套字形：ASCII 用上游那套 5x9 点阵（Scale2x 到 10x18），中文用 GDI 微软雅黑
//   · 同一套交互：↑↓ 移动、Enter 确认、Esc 关闭，底部一行键位提示
// 这些参数都取自上游 crates/larp-gpu/src/overlay.rs 与 overlay/font.rs。
//
// 它做了三件事（兼容层本身一行没改）：
//   1. 找到同目录 / Larp 子目录 / 上一级里的 Larp 运行时
//   2. 记住游戏目录（写进 Larp\game-dir.txt，与上游 configure.cmd 同一份约定）
//   3. 按上游 bin\launch.ps1 完全相同的规则设 LARP_* 并启动 bin\larp.exe
//
// 汉化 / 整合：A-FEI-     网盘：https://pan.gbtgame.me
// 许可：GPL-3.0-or-later（上游 https://github.com/gamingwithhomie/larp）
//
// 构建：powershell -File tools\launcher\build.ps1

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("GTA6 中文启动器")]
[assembly: AssemblyDescription("larp 简体中文整合包 - 独立启动器（GPL-3.0-or-later）")]
[assembly: AssemblyProduct("larp 简体中文整合包")]
[assembly: AssemblyCompany("A-FEI-")]
[assembly: AssemblyCopyright("GPL-3.0-or-later | 上游 github.com/gamingwithhomie/larp | 网盘 pan.gbtgame.me")]
[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]

namespace LarpZhLauncher
{
    internal static class AppInfo
    {
        public const string Title = "LARP 启动器";
        public const string Author = "A-FEI-";
        public const string NetDisk = "https://pan.gbtgame.me";
        public const string NetDiskText = "pan.gbtgame.me";
        public const string Upstream = "https://github.com/gamingwithhomie/larp";
        public const string DocsUrl = "https://github.com/nodesire7/larp/blob/zh-cn/zh-cn/README.md";
        public const string Version = "1.1.1";
        public const string GameExe = "game_scarlett_master.exe";
        public const string LarpExe = "larp.exe";
    }

    /// <summary>与游戏内 F10 菜单完全一致的配色、网格与字距。</summary>
    internal static class Ui
    {
        // 一格的尺寸（未缩放），取自 overlay.rs
        public const int CellW = 12;
        public const int GlyphH = 18;
        public const int RowH = 26;
        public const int TitleH = 34;
        public const int RuleH = 12;
        public const int Margin = 20;
        public const int Border = 1;

        public const int Columns = 64;

        /// <summary>整块画面的缩放倍数，按 DPI 取整（与上游按输出高度取整同理）。</summary>
        public static int S = 1;

        public static int Px(int value) { return value * S; }

        public static readonly Color Background = Color.FromArgb(16, 18, 24);
        public static readonly Color BorderColor = Color.FromArgb(58, 74, 102);
        public static readonly Color TitleBand = Color.FromArgb(26, 32, 46);
        public static readonly Color SelectedBand = Color.FromArgb(36, 54, 86);
        public static readonly Color RuleColor = Color.FromArgb(46, 54, 70);
        public static readonly Color Mark = Color.FromArgb(238, 241, 246);
        public static readonly Color Heading = Color.FromArgb(238, 241, 246);
        public static readonly Color Text = Color.FromArgb(214, 220, 230);
        public static readonly Color Dim = Color.FromArgb(128, 138, 152);
        public static readonly Color Value = Color.FromArgb(146, 210, 255);
        public static readonly Color FixedTone = Color.FromArgb(228, 182, 100);
        public static readonly Color Now = Color.FromArgb(132, 204, 148);
        public static readonly Color Later = Color.FromArgb(212, 170, 112);
    }

    /// <summary>字符宽度：中文（含全角标点）占两格，其余一格 —— 与上游 i18n::char_width 一致。</summary>
    internal static class Glyphs
    {
        public static int Cells(char c)
        {
            int cp = c;
            bool wide =
                (cp >= 0x1100 && cp <= 0x115F) ||
                (cp >= 0x2E80 && cp <= 0x303E) ||
                (cp >= 0x3040 && cp <= 0xA4CF) ||
                (cp >= 0xAC00 && cp <= 0xD7A3) ||
                (cp >= 0xF900 && cp <= 0xFAFF) ||
                (cp >= 0xFE10 && cp <= 0xFE6F) ||
                (cp >= 0xFF00 && cp <= 0xFF60) ||
                (cp >= 0xFFE0 && cp <= 0xFFE6) ||
                (cp >= 0x20000 && cp <= 0x2FFFD) ||
                (cp >= 0x30000 && cp <= 0x3FFFD);
            return wide ? 2 : 1;
        }

        public static int Cells(string text)
        {
            int total = 0;
            foreach (char c in text) total += Cells(c);
            return total;
        }

        /// <summary>按格数把文字切成两段（第二段可能是空串），用于把长路径换行显示完整。</summary>
        public static void Split(string text, int firstCells, out string head, out string rest)
        {
            var headBuilder = new StringBuilder();
            var restBuilder = new StringBuilder();
            int used = 0;
            bool inRest = false;
            foreach (char c in text)
            {
                int width = Cells(c);
                if (!inRest && used + width > firstCells)
                {
                    inRest = true;
                }
                if (inRest) restBuilder.Append(c);
                else { headBuilder.Append(c); used += width; }
            }
            head = headBuilder.ToString();
            rest = restBuilder.ToString();
        }

        /// <summary>按格数截断，尾部换成 ".."。</summary>
        public static string Fit(string text, int maxCells)
        {
            if (maxCells <= 0) return "";
            if (Cells(text) <= maxCells) return text;
            var builder = new StringBuilder();
            int used = 0;
            foreach (char c in text)
            {
                int w = Cells(c);
                if (used + w > maxCells - 2) break;
                builder.Append(c);
                used += w;
            }
            return builder.ToString() + "..";
        }
    }

    /// <summary>把一段文字画成位图并缓存：ASCII 用上游点阵，中文用 GDI 雅黑。</summary>
    internal static class TextCache
    {
        /// <summary>文字画布上下各留的像素（未缩放）：20px 的字，18px 高的位图会切掉笔锋。</summary>
        public const int PadY = 4;

        /// <summary>ASCII 点阵的基线：9 行里第 7 行，Scale2x 后距字形顶端 14 像素。</summary>
        public const int AsciiBaseline = 14;

        /// <summary>中文墨迹的目标高度（未缩放）。和 18px 的字形带、14px 的大写高搭配起来最接近游戏内观感。</summary>
        const int CjkInk = 17;

        static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();
        static Font _cjkFont;
        static int _cjkTop;
        static int _cjkAdvance;

        /// <summary>
        /// 量一次「国」的字形，定下中文的字号和基线位置：
        ///   · 字号让它墨迹高 ≈ CjkInk
        ///   · 画的时候整体上移到「墨迹底边 = ASCII 基线」，这样中英文坐在同一条基线上
        /// 只量一次、只建一个 Font，所有字共用，粗细笔画（比如破折号）不会被单独放大。
        /// </summary>
        static void EnsureCjkMetrics()
        {
            if (_cjkFont != null) return;

            int probeEm = Ui.Px(32);
            Rectangle reference = RenderReference('国', probeEm);
            if (reference.Height <= 0)
            {
                _cjkFont = new Font("Microsoft YaHei UI", CjkInk, FontStyle.Regular, GraphicsUnit.Pixel);
                _cjkTop = PadY;
                _cjkAdvance = CjkInk;
                return;
            }

            float size = probeEm * ((float)Ui.Px(CjkInk) / reference.Height);
            size = Math.Max(6f, Math.Min(size, probeEm * 2f));
            _cjkFont = new Font("Microsoft YaHei UI", size, FontStyle.Regular, GraphicsUnit.Pixel);

            Rectangle scaled = RenderReference('国', _cjkFont);
            int baseline = Ui.Px(PadY + AsciiBaseline);
            _cjkTop = scaled.Height > 0 ? baseline - scaled.Bottom - 1 : PadY;
            _cjkAdvance = scaled.Width;
        }

        /// <summary>把一个字画到临时位图上，返回它的墨迹包围盒（坐标相对位图左上角）。</summary>
        static Rectangle RenderReference(char c, int em)
        {
            using (var font = new Font("Microsoft YaHei UI", em, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                return RenderReference(c, font);
            }
        }

        static Rectangle RenderReference(char c, Font font)
        {
            int side = (int)Math.Ceiling(font.Size * 3) + 8;
            using (var probe = new Bitmap(side, side, PixelFormat.Format32bppPArgb))
            {
                using (Graphics scratch = Graphics.FromImage(probe))
                {
                    scratch.Clear(Color.Transparent);
                    scratch.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    TextRenderer.DrawText(scratch, c.ToString(), font, new Point(0, 0), Color.White,
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
                return InkBounds(probe);
            }
        }

        /// <summary>墨迹包围盒：alpha 大于阈值的最小矩形。</summary>
        static Rectangle InkBounds(Bitmap bitmap)
        {
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bitmap.GetPixel(x, y).A <= 8) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < 0) return Rectangle.Empty;
            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        /// <summary>文字画布高度：18 的行高 + 上下留白。</summary>
        public static int CanvasHeight
        {
            get { return Ui.Px(Ui.GlyphH + PadY * 2); }
        }

        public static void Reset()
        {
            Cache.Clear();
            _cjkFont = null;
        }

        public static int Width(string text)
        {
            return Math.Max(1, Glyphs.Cells(text) * Ui.Px(Ui.CellW));
        }

        public static Bitmap Render(string text, Color color)
        {
            string key = color.ToArgb().ToString("X8", CultureInfo.InvariantCulture) + "|" + Ui.S + "|" + text;
            Bitmap cached;
            if (Cache.TryGetValue(key, out cached)) return cached;

            EnsureCjkMetrics();

            var bmp = new Bitmap(Width(text), CanvasHeight, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.None;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var brush = new SolidBrush(color))
                {
                    int column = 0;
                    foreach (char c in text)
                    {
                        int width = Glyphs.Cells(c);
                        if (c != ' ')
                        {
                            if (c < 128) DrawAscii(g, brush, c, column);
                            else DrawCjk(g, color, c, column, width);
                        }
                        column += width;
                    }
                }
            }
            Cache[key] = bmp;
            return bmp;
        }

        /// <summary>ASCII：10x18 点阵，左偏 1 像素居中于 12 像素的格子。</summary>
        static void DrawAscii(Graphics g, Brush brush, char c, int column)
        {
            bool[,] pixels = Font5x9.Expand(c);
            int left = Ui.Px(column * Ui.CellW + 1);
            int top = Ui.Px(PadY);
            int size = Ui.S;
            for (int y = 0; y < pixels.GetLength(0); y++)
            {
                for (int x = 0; x < pixels.GetLength(1); x++)
                {
                    if (!pixels[y, x]) continue;
                    g.FillRectangle(brush, left + x * size, top + y * size, size, size);
                }
            }
        }

        /// <summary>
        /// 中文：GDI 雅黑，单一字号、单一基线（见 EnsureCjkMetrics），水平居中于自己的格子。
        /// 上游同样是「一个字体 + 固定顶边」画过去（windows_gdi::rasterize 里 lfWidth = 0 不拉伸），
        /// 所以标点、破折号这些细笔画不会被单独放大，也不会比汉字低一截。
        /// </summary>
        static void DrawCjk(Graphics g, Color color, char c, int column, int cells)
        {
            string text = c.ToString();
            int advance = TextRenderer.MeasureText(g, text, _cjkFont, new Size(int.MaxValue, CanvasHeight),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            if (advance <= 0) advance = _cjkAdvance;

            int cellWidth = Ui.Px(cells * Ui.CellW);
            int left = Ui.Px(column * Ui.CellW) + Math.Max(0, (cellWidth - advance) / 2);
            TextRenderer.DrawText(g, text, _cjkFont, new Point(left, _cjkTop), color,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>路径解析与配置读写。除上游约定的 game-dir.txt 外，不往游戏目录写任何东西。</summary>
    internal static class Paths
    {
        public static string ExeDir
        {
            get { return Path.GetDirectoryName(Application.ExecutablePath); }
        }

        public static string ConfigFile
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "larp-launcher", "config.ini");
            }
        }

        public static string FindLarpRoot()
        {
            string configured = ReadConfig("larp_root");
            if (!string.IsNullOrEmpty(configured) && IsLarpRoot(configured)) return configured;

            string exeDir = ExeDir;
            var candidates = new List<string>();
            candidates.Add(exeDir);
            candidates.Add(Path.Combine(exeDir, "Larp"));
            string up1 = SafeParent(exeDir);
            if (up1 != null)
            {
                candidates.Add(up1);
                candidates.Add(Path.Combine(up1, "Larp"));
                string up2 = SafeParent(up1);
                if (up2 != null) candidates.Add(up2);
            }

            foreach (string candidate in candidates)
            {
                if (IsLarpRoot(candidate)) return candidate;
            }
            return null;
        }

        static string SafeParent(string dir)
        {
            try
            {
                DirectoryInfo info = Directory.GetParent(dir);
                return info == null ? null : info.FullName;
            }
            catch { return null; }
        }

        public static bool IsLarpRoot(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try { return File.Exists(Path.Combine(dir, "bin\\" + AppInfo.LarpExe)); }
            catch { return false; }
        }

        public static bool HasGame(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try { return File.Exists(Path.Combine(dir, AppInfo.GameExe)); }
            catch { return false; }
        }

        public static string ReadGameDir(string root)
        {
            try
            {
                string file = Path.Combine(root, "game-dir.txt");
                if (File.Exists(file))
                {
                    string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                    if (lines.Length > 0)
                    {
                        string value = lines[0].Trim().Trim('"');
                        if (value.Length > 0) return value;
                    }
                }
            }
            catch { }

            string configured = ReadConfig("game_dir");
            if (!string.IsNullOrEmpty(configured) && HasGame(configured)) return configured;
            return null;
        }

        public static void SaveGameDir(string root, string gameDir)
        {
            try { File.WriteAllText(Path.Combine(root, "game-dir.txt"), gameDir + "\r\n", new UTF8Encoding(false)); }
            catch { }
            WriteConfig("game_dir", gameDir);
        }

        public static void SaveLarpRoot(string root) { WriteConfig("larp_root", root); }

        public static string ReadConfig(string key)
        {
            try
            {
                if (!File.Exists(ConfigFile)) return null;
                foreach (string line in File.ReadAllLines(ConfigFile, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    if (string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                        return line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return null;
        }

        public static void WriteConfig(string key, string value)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile));
                var keep = new List<string>();
                if (File.Exists(ConfigFile))
                {
                    foreach (string line in File.ReadAllLines(ConfigFile, Encoding.UTF8))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        if (string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase)) continue;
                        keep.Add(line);
                    }
                }
                keep.Add(key + "=" + value);
                File.WriteAllText(ConfigFile, string.Join("\r\n", keep.ToArray()) + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }
    }

    internal static class Options
    {
        public static Dictionary<string, string> Read(string root)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string file = Path.Combine(root, "options.ini");
            if (!File.Exists(file)) return map;
            try
            {
                foreach (string raw in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string line = raw;
                    int comment = line.IndexOf(';');
                    if (comment >= 0) line = line.Substring(0, comment);
                    int hash = line.IndexOf('#');
                    if (hash >= 0) line = line.Substring(0, hash);
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    map[line.Substring(0, eq).Trim().ToLowerInvariant()] = line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return map;
        }

        public static string FrameRate(Dictionary<string, string> options, out bool valid)
        {
            string value = "60";
            if (options.ContainsKey("frame_rate") && options["frame_rate"].Length > 0) value = options["frame_rate"];
            valid = value == "30" || value == "40" || value == "60";
            return valid ? value : "60";
        }

        public static string StreamBudget(Dictionary<string, string> options, out bool valid)
        {
            string value = "default";
            if (options.ContainsKey("stream_budget") && options["stream_budget"].Length > 0)
                value = options["stream_budget"].ToLowerInvariant();
            if (string.Equals(value, "default", StringComparison.OrdinalIgnoreCase))
            {
                valid = true;
                return "default";
            }
            int number;
            valid = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number > 0;
            return valid ? value : "default";
        }
    }

    /// <summary>一次启动要设的环境变量、参数和日志路径，与上游 bin\launch.ps1 逐项一致。</summary>
    internal sealed class LaunchPlan
    {
        public string LarpRoot;
        public string GameDir;
        public string GameExe;
        public string Arguments;
        public string LogPath;
        public string FrameRate;
        public string StreamBudget;
        public bool FrameRateValid;
        public bool StreamBudgetValid;
        public readonly SortedDictionary<string, string> Env = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static LaunchPlan Build(string root, string gameDir, bool seriesS)
        {
            var plan = new LaunchPlan();
            plan.LarpRoot = root;
            plan.GameDir = gameDir;
            plan.GameExe = Path.Combine(gameDir, AppInfo.GameExe);
            plan.LogPath = Path.Combine(root, "logs\\play.log");

            Dictionary<string, string> options = Options.Read(root);
            plan.FrameRate = Options.FrameRate(options, out plan.FrameRateValid);
            plan.StreamBudget = Options.StreamBudget(options, out plan.StreamBudgetValid);

            plan.Env["LARP_CACHE_DIR"] = Path.Combine(root, "cache");
            plan.Env["LARP_DATA_DIR"] = Path.Combine(root, "data");
            plan.Env["LARP_FRAME_RATE"] = plan.FrameRate;
            plan.Env["LARP_DLSS_PATH"] = Path.Combine(root, "bin\\dlss");
            plan.Env["LARP_FSR_PATH"] = Path.Combine(root, "bin\\fsr");
            plan.Env["LARP_DS_TRIGGERS"] = "1";
            plan.Env["LARP_PROMPTS"] = "auto";
            plan.Env["LARP_TRAINER"] = "1";

            var args = new StringBuilder();
            args.Append("run \"").Append(plan.GameExe).Append("\" --execute");
            if (seriesS) args.Append(" --console series-s");
            if (!string.Equals(plan.StreamBudget, "default", StringComparison.OrdinalIgnoreCase))
                args.Append(" --stream-budget ").Append(plan.StreamBudget);
            args.Append(" -- -skipToIIS");
            plan.Arguments = args.ToString();
            return plan;
        }
    }

    internal static class Hints
    {
        public static string For(int code)
        {
            if (code == 0) return "游戏已正常退出。";
            string hex = unchecked((uint)code).ToString("X8", CultureInfo.InvariantCulture);
            switch (hex)
            {
                case "887A0005":
                    return "GPU 设备移除（0x887A0005）。先把着色器堆设为 2048（8G 显存用 1024），再用 Series S 启动，并把 stream_budget 调到 2000 左右。";
                case "C0000005":
                    return "访问冲突（0xC0000005）。AMD 常见于 amdxc64 编译器崩溃：换最新 larp.exe，删掉整个 Larp\\cache 再启动。";
                case "C0000904":
                    return "栈溢出（0xC0000904）。多为内存/显存不足，降低分辨率或改用 Series S 启动。";
                case "80000003":
                    return "资源缺失或断言（0x80000003）。检查游戏文件完整性，特别是 data\\ttdb\\graphics\\ttdb_graphics.ttpf（34,411,776 字节）。";
                case "C0000409":
                    return "栈缓冲溢出（0xC0000409）。先删 Larp\\cache 再试，并更新显卡驱动。";
                case "C0000006":
                    return "内存映射失败（0xC0000006）。检查页面文件是否足够、游戏是否在掉线的移动硬盘上。";
            }
            return "异常退出（0x" + hex + "）。可到「运行日志」页查看 Larp\\logs\\play.log。";
        }
    }

    internal static class Native
    {
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }

    internal static class Elevation
    {
        public static bool IsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        public static bool Relaunch(string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, arguments);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                return true;
            }
            catch
            {
                MessageBox.Show("提权被取消或失败。请右键本程序，选择「以管理员身份运行」。",
                    AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }
    }

    internal enum RowKind { Title, Info, Item, Rule, Hint, Spacer, Image, TextLine }

    internal sealed class Row
    {
        public RowKind Kind;
        public string Label = "";
        public string Value = "";
        public string Action = "";
        public Color Tone = Ui.Text;
        public int Height;

        public static Row Title(string text) { return new Row { Kind = RowKind.Title, Label = text }; }
        public static Row Info(string label, string value) { return new Row { Kind = RowKind.Info, Label = label, Value = value }; }
        public static Row Item(string label, string value, string action)
        {
            return new Row { Kind = RowKind.Item, Label = label, Value = value, Action = action };
        }
        public static Row Line() { return new Row { Kind = RowKind.Rule }; }
        public static Row Spacer() { return new Row { Kind = RowKind.Spacer, Height = Ui.RowH }; }
        public static Row Hint(string text) { return new Row { Kind = RowKind.Hint, Label = text }; }
        public static Row Picture(int height) { return new Row { Kind = RowKind.Image, Height = height }; }
        public static Row LogLine(string text, Color tone) { return new Row { Kind = RowKind.TextLine, Label = text, Tone = tone }; }

        public int HeightPx
        {
            get
            {
                switch (Kind)
                {
                    case RowKind.Title: return Ui.TitleH;
                    case RowKind.Rule: return Ui.RuleH;
                    case RowKind.Image: return Height;
                    case RowKind.Spacer: return Height;
                    default: return Ui.RowH;
                }
            }
        }
    }

    internal enum Page { Main, Log, About }

    /// <summary>整块画面就是游戏内那套面板：自绘、无系统标题栏、Esc 关闭。</summary>
    internal sealed class LauncherForm : Form
    {
        readonly List<Row> _rows = new List<Row>();
        readonly List<string> _log = new List<string>();
        readonly List<Rectangle> _rects = new List<Rectangle>();

        Page _page = Page.Main;
        int _cursor;             // 当前高亮的动作行
        int _logOffset;          // 日志页向上滚动的行数
        string _status = "准备就绪";
        Color _statusTone = Ui.Dim;

        string _larpRoot;
        string _gameDir;
        Process _process;
        StreamWriter _logWriter;
        Bitmap _qr;
        Rectangle _closeBox;
        Point _dragStart;
        bool _draggingTitle;
        int _pressedItem = -1;

        public LauncherForm(Page page)
        {
            _page = page;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Ui.Background;
            DoubleBuffered = true;
            KeyPreview = true;
            Text = AppInfo.Title;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            ResizeWindow();
            Detect();
            Rebuild();
        }

        int Columns { get { return Ui.Columns; } }
        int ContentWidth { get { return Ui.Px(2 * Ui.Margin + Columns * Ui.CellW); } }

        void ResizeWindow()
        {
            int rowsHeight = 0;
            foreach (Row row in _rows) rowsHeight += Ui.Px(row.HeightPx);
            int height = Ui.Px(Ui.Border) + rowsHeight + Ui.Px(Ui.Margin);
            ClientSize = new Size(ContentWidth, Math.Max(Ui.Px(Ui.TitleH + Ui.RowH * 8), height));
        }

        // ------------------------------------------------------------ 数据

        void Detect()
        {
            if (_larpRoot == null) _larpRoot = Paths.FindLarpRoot();
            if (_larpRoot == null) return;
            _gameDir = Paths.ReadGameDir(_larpRoot);
        }

        void Rebuild()
        {
            _rows.Clear();
            _rects.Clear();

            if (_page == Page.Log) BuildLogPage();
            else if (_page == Page.About) BuildAboutPage();
            else BuildMainPage();

            int height = Ui.Px(Ui.Border) + Ui.Px(Ui.Margin);
            foreach (Row row in _rows) height += Ui.Px(row.HeightPx);
            if (ClientSize.Height != Math.Max(height, Ui.Px(Ui.TitleH + Ui.RowH * 8)))
                ClientSize = new Size(ContentWidth, Math.Max(height, Ui.Px(Ui.TitleH + Ui.RowH * 8)));

            ClampCursor();
            LayoutRows();
            Invalidate();
        }

        /// <summary>
        /// 算好每一行的矩形。绘制和点击命中都用这一份，避免"画的位置"和"点得到的位置"错开。
        /// </summary>
        void LayoutRows()
        {
            _rects.Clear();
            int width = ClientSize.Width;
            int y = Ui.Px(Ui.Border);
            foreach (Row row in _rows)
            {
                int height = Ui.Px(row.HeightPx);
                _rects.Add(new Rectangle(0, y, width, height));
                y += height;
            }

            int box = Ui.Px(Ui.GlyphH);
            int titleTop = Ui.Px(Ui.Border);
            _closeBox = new Rectangle(
                width - Ui.Px(Ui.Margin) - box,
                titleTop + (Ui.Px(Ui.TitleH) - box) / 2,
                box, box);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutRows();
            Invalidate();
        }

        void BuildMainPage()
        {
            Dictionary<string, string> options = _larpRoot == null
                ? new Dictionary<string, string>()
                : Options.Read(_larpRoot);
            bool frameOk;
            bool budgetOk;
            string frame = Options.FrameRate(options, out frameOk);
            string budget = Options.StreamBudget(options, out budgetOk);

            int ValueCells = Math.Max(8, Columns - 22);
            _rows.Add(Row.Title("LARP 启动器   GTA6 简体中文整合包"));
            AddPathRows("游戏目录", _gameDir == null ? "（还没选）" : _gameDir, ValueCells);
            AddPathRows("兼容层", _larpRoot == null ? "（没找到 bin\\larp.exe）" : _larpRoot, ValueCells);
            _rows.Add(Row.Info("帧率上限", frame + " 帧/秒" + (frameOk ? "" : "（options.ini 不合法，按 60）")));
            _rows.Add(Row.Info("流式预算", budget + (budgetOk ? "" : "（不合法，按默认）")));
            _rows.Add(Row.Line());

            bool ready = _larpRoot != null && _gameDir != null && Paths.HasGame(_gameDir);
            _rows.Add(Row.Item("启动游戏（Xbox Series X）", "16 GB 及以上显存", "launch-x"));
            _rows.Add(Row.Item("启动游戏（Xbox Series S）", "8–12 GB 显存", "launch-s"));
            _rows.Add(Row.Line());
            _rows.Add(Row.Item("选择游戏目录", "含 " + AppInfo.GameExe, "choose"));
            _rows.Add(Row.Item("重新定位兼容层", "含 bin\\larp.exe", "relocate"));
            _rows.Add(Row.Item("修复 NVIDIA 着色器堆", "0x887A0005", "heap"));
            _rows.Add(Row.Item("Defender 白名单", "可选，编译更快", "defender"));
            _rows.Add(Row.Line());
            _rows.Add(Row.Item("运行日志", _process == null ? "" : "运行中", "log"));
            _rows.Add(Row.Item("中文说明", "在线", "docs"));
            _rows.Add(Row.Item("关于与二维码", AppInfo.NetDiskText, "about"));
            _rows.Add(Row.Hint("↑↓ 移动   Enter 确认   Esc 关闭"));

            _status = _process != null ? "游戏运行中" : (ready ? "准备就绪" : "先选游戏目录");
            _statusTone = _process != null ? Ui.Now : (ready ? Ui.Dim : Ui.Later);
        }

        /// <summary>
        /// 一行信息：值放得下就一行，放不下就换行显示完整（第二行从值的列开始，缩进 18 格）。
        /// 不截断成 ".."，路径不会被藏掉。
        /// </summary>
        void AddPathRows(string label, string value, int valueCells)
        {
            string head;
            string rest;
            Glyphs.Split(value, valueCells, out head, out rest);
            _rows.Add(Row.Info(label, head));
            if (rest.Length == 0) return;

            const int indent = 18;
            int cellsPerLine = Math.Max(8, Columns - 2 - indent - 2);
            while (rest.Length > 0)
            {
                string part;
                string tail;
                Glyphs.Split(rest, cellsPerLine, out part, out tail);
                bool last = tail.Length == 0;
                if (!last && Glyphs.Cells(tail) > cellsPerLine)
                {
                    // 极少见（路径超过两行），第二行截断并标注
                    part = Glyphs.Fit(rest, cellsPerLine);
                    tail = "";
                }
                _rows.Add(Row.LogLine(new string(' ', indent) + part, Ui.Dim));
                rest = tail;
                if (tail.Length == 0) break;
            }
        }

        void BuildLogPage()
        {
            _rows.Add(Row.Title("运行日志"));

            int lines = 14;
            int total = _log.Count;
            int start = Math.Max(0, total - lines - _logOffset);
            for (int i = 0; i < lines; i++)
            {
                int index = start + i;
                if (index >= 0 && index < total)
                {
                    _rows.Add(Row.LogLine(_log[index], Ui.Text));
                }
                else
                {
                    _rows.Add(Row.LogLine("", Ui.Dim));
                }
            }
            _rows.Add(Row.Hint("↑↓ 滚动   Esc 返回主菜单"));
            _status = total == 0 ? "还没有输出" : (total + " 行");
            _statusTone = Ui.Dim;
        }

        void BuildAboutPage()
        {
            _rows.Add(Row.Title("关于"));
            _rows.Add(Row.Picture(Ui.RowH * 9));
            _rows.Add(Row.Line());
            _rows.Add(Row.Info("汉化 / 整合", AppInfo.Author));
            _rows.Add(Row.Info("资源网盘", AppInfo.NetDiskText));
            _rows.Add(Row.Info("上游项目", "github.com/gamingwithhomie/larp"));
            _rows.Add(Row.Info("许可", "GPL-3.0-or-later"));
            _rows.Add(Row.Info("版本", "v" + AppInfo.Version + "（界面与游戏内 F10 菜单同款）"));
            _rows.Add(Row.Hint("本程序不含任何游戏文件   Esc 返回"));
            _status = "";
            _statusTone = Ui.Dim;
        }

        void ClampCursor()
        {
            var items = new List<int>();
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Kind == RowKind.Item) items.Add(i);
            }
            if (items.Count == 0) { _cursor = -1; return; }
            if (!items.Contains(_cursor)) _cursor = items[0];
        }

        List<int> ItemIndices()
        {
            var items = new List<int>();
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Kind == RowKind.Item) items.Add(i);
            }
            return items;
        }

        // ------------------------------------------------------------ 绘制

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            using (var back = new SolidBrush(Ui.Background)) g.FillRectangle(back, ClientRectangle);

            int width = ClientSize.Width;
            int one = Math.Max(1, Ui.Px(Ui.Border));
            using (var border = new SolidBrush(Ui.BorderColor))
            {
                g.FillRectangle(border, 0, 0, width, one);
                g.FillRectangle(border, 0, ClientSize.Height - one, width, one);
                g.FillRectangle(border, 0, 0, one, ClientSize.Height);
                g.FillRectangle(border, width - one, 0, one, ClientSize.Height);
            }

            for (int i = 0; i < _rows.Count && i < _rects.Count; i++)
            {
                var rect = new Rectangle(0, _rects[i].Y, width, _rects[i].Height);
                DrawRow(g, _rows[i], rect);
            }
        }

        void DrawRow(Graphics g, Row row, Rectangle rect)
        {
            switch (row.Kind)
            {
                case RowKind.Title:
                    FillBand(g, Ui.TitleBand, rect.X + Ui.Px(Ui.Border), rect.Y, rect.Width - 2 * Ui.Px(Ui.Border), rect.Height);
                    DrawText(g, row.Label, Ui.Px(Ui.Margin) + Ui.Px(2 * Ui.CellW), rect, Ui.Heading);
                    DrawCloseBox(g, rect);
                    break;

                case RowKind.Info:
                    DrawText(g, row.Label, Ui.Px(Ui.Margin) + Ui.Px(2 * Ui.CellW), rect, Ui.Dim);
                    DrawText(g, row.Value, Ui.Px(Ui.Margin) + Ui.Px(20 * Ui.CellW), rect, Ui.Value);
                    break;

                case RowKind.Item:
                {
                    bool selected = _rows.IndexOf(row) == _cursor;
                    if (selected)
                    {
                        FillBand(g, Ui.SelectedBand,
                            rect.X + Ui.Px(Ui.Margin / 2),
                            rect.Y,
                            rect.Width - Ui.Px(Ui.Margin),
                            rect.Height);
                    }
                    DrawText(g, row.Label, Ui.Px(Ui.Margin) + Ui.Px(2 * Ui.CellW), rect,
                        selected ? Ui.Heading : Ui.Text);
                    if (row.Value.Length > 0)
                    {
                        string value = Glyphs.Fit(row.Value, Columns - 6);
                        int cells = Glyphs.Cells(value);
                        int column = Math.Max(2, Columns - 3 - cells);
                        DrawText(g, value, Ui.Px(Ui.Margin) + Ui.Px(column * Ui.CellW), rect,
                            selected ? Ui.Text : Ui.Dim);
                    }
                    break;
                }

                case RowKind.Rule:
                    using (var brush = new SolidBrush(Ui.RuleColor))
                    {
                        g.FillRectangle(brush,
                            Ui.Px(Ui.Margin),
                            rect.Y + rect.Height / 2,
                            rect.Width - Ui.Px(2 * Ui.Margin),
                            Math.Max(1, Ui.Px(1)));
                    }
                    break;

                case RowKind.Hint:
                    DrawText(g, row.Label, Ui.Px(Ui.Margin) + Ui.Px(2 * Ui.CellW), rect, Ui.Dim);
                    if (_status.Length > 0)
                    {
                        string status = Glyphs.Fit(_status, Columns - 6);
                        int cells = Glyphs.Cells(status);
                        int column = Math.Max(2, Columns - 3 - cells);
                        DrawText(g, status, Ui.Px(Ui.Margin) + Ui.Px(column * Ui.CellW), rect, _statusTone);
                    }
                    break;

                case RowKind.TextLine:
                    if (row.Label.Length > 0)
                    {
                        DrawText(g, Glyphs.Fit(row.Label, Columns - 4),
                            Ui.Px(Ui.Margin) + Ui.Px(2 * Ui.CellW), rect, row.Tone);
                    }
                    break;

                case RowKind.Image:
                    DrawQr(g, rect);
                    break;
            }
        }

        void DrawCloseBox(Graphics g, Rectangle titleRect)
        {
            // _closeBox 已经在 LayoutRows 里算好，这里只负责画
            DrawText(g, "X", _closeBox.X - Ui.Px(3 * Ui.CellW), titleRect, Ui.Dim);
        }

        void DrawQr(Graphics g, Rectangle rect)
        {
            if (_qr == null)
            {
                try
                {
                    using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("GBTGameQr"))
                    {
                        if (stream != null) using (Image image = Image.FromStream(stream)) _qr = new Bitmap(image);
                    }
                }
                catch { }
            }
            if (_qr == null) return;

            int side = Math.Min(rect.Height - Ui.Px(Ui.Margin), rect.Width - Ui.Px(2 * Ui.Margin));
            side = Math.Max(Ui.Px(64), side);
            int x = rect.X + (rect.Width - side) / 2;
            int y = rect.Y + (rect.Height - side) / 2;
            using (var card = new SolidBrush(Color.White)) g.FillRectangle(card, x, y, side, side);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_qr, new Rectangle(x, y, side, side));
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
        }

        void FillBand(Graphics g, Color color, int x, int y, int width, int height)
        {
            using (var brush = new SolidBrush(color)) g.FillRectangle(brush, x, y, width, height);
        }

        /// <summary>文字在行内垂直居中：与上游 (行高 - 字形高) / 2 一致。</summary>
        void DrawText(Graphics g, string text, int x, Rectangle rect, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            Bitmap bitmap = TextCache.Render(text, color);
            int y = rect.Y + (rect.Height - bitmap.Height) / 2;
            g.DrawImageUnscaled(bitmap, x, y);
        }

        // ------------------------------------------------------------ 输入

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_draggingTitle && (e.Button & MouseButtons.Left) != 0)
            {
                Point delta = new Point(e.X - _dragStart.X, e.Y - _dragStart.Y);
                Location = new Point(Location.X + delta.X, Location.Y + delta.Y);
                return;
            }

            if (_page != Page.Main) return;
            int index = HitItem(e.Location);
            if (index >= 0 && index != _cursor)
            {
                _cursor = index;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            if (_closeBox.Contains(e.Location)) { RequestClose(); return; }

            if (e.Y < Ui.Px(Ui.Border) + Ui.Px(Ui.TitleH))
            {
                _draggingTitle = true;
                _dragStart = e.Location;
                return;
            }

            int index = HitItem(e.Location);
            if (index < 0) return;

            // 先记下按在哪个动作上，抬起时同一个位置才执行（按住拖走就取消）
            _cursor = index;
            _pressedItem = index;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (_draggingTitle)
            {
                _draggingTitle = false;
                int index = HitItem(e.Location);
                if (index >= 0) { _cursor = index; Invalidate(); }
                return;
            }

            if (_pressedItem < 0) return;

            int pressed = _pressedItem;
            _pressedItem = -1;

            int released = HitItem(e.Location);
            if (released < 0 || released != pressed) return;

            // 只有没拖动才当作点击
            if (_rows.Count > pressed)
            {
                _cursor = pressed;
                Activate(_rows[pressed].Action);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _draggingTitle = false;
            _pressedItem = -1;
        }

        int HitItem(Point point)
        {
            for (int i = 0; i < _rows.Count && i < _rects.Count; i++)
            {
                if (_rows[i].Kind != RowKind.Item) continue;
                if (_rects[i].Contains(point)) return i;
            }
            return -1;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape:
                    if (_page == Page.Main) RequestClose();
                    else { _page = Page.Main; Rebuild(); }
                    return true;

                case Keys.Up:
                    MoveCursor(-1);
                    return true;

                case Keys.Down:
                    MoveCursor(1);
                    return true;

                case Keys.Enter:
                case Keys.Space:
                    if (_page == Page.Main && _cursor >= 0 && _cursor < _rows.Count)
                        Activate(_rows[_cursor].Action);
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void MoveCursor(int direction)
        {
            if (_page == Page.Log)
            {
                _logOffset = Math.Max(0, Math.Min(Math.Max(0, _log.Count - 1), _logOffset - direction));
                Rebuild();
                return;
            }

            List<int> items = ItemIndices();
            if (items.Count == 0) return;
            int at = items.IndexOf(_cursor);
            at = (at + direction + items.Count) % items.Count;
            _cursor = items[at];
            Invalidate();
        }

        void Activate(string action)
        {
            switch (action)
            {
                case "launch-x": Launch(false); break;
                case "launch-s": Launch(true); break;
                case "choose": ChooseGameDir(); break;
                case "relocate": Relocate(); break;
                case "heap": FixShaderHeap(); break;
                case "defender": DefenderExclusion(); break;
                case "log": _page = Page.Log; Rebuild(); break;
                case "docs": Shell(AppInfo.DocsUrl); break;
                case "about": _page = Page.About; Rebuild(); break;
            }
        }

        void RequestClose()
        {
            if (_process != null)
            {
                WindowState = FormWindowState.Minimized;
                _status = "游戏运行中，已最小化";
                _statusTone = Ui.Now;
                Invalidate();
                return;
            }
            Close();
        }

        // ------------------------------------------------------------ 动作

        void ChooseGameDir()
        {
            if (_larpRoot == null)
            {
                MessageBox.Show("还没找到 Larp 运行时（bin\\larp.exe）。请先「重新定位兼容层」。",
                    AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "请选择包含 " + AppInfo.GameExe + " 的游戏文件夹";
                dialog.ShowNewFolderButton = false;
                if (_gameDir != null && Directory.Exists(_gameDir)) dialog.SelectedPath = _gameDir;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                string selected = dialog.SelectedPath.TrimEnd('\\');
                if (!Paths.HasGame(selected))
                {
                    MessageBox.Show("这个文件夹里没有 " + AppInfo.GameExe + "：\r\n\r\n" + selected
                        + "\r\n\r\n请选游戏本体的根目录（不是 Larp 文件夹，也不是 bin 文件夹）。",
                        AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                Paths.SaveGameDir(_larpRoot, selected);
                _gameDir = selected;
                _log.Add("[配置] 游戏目录已保存：" + selected);
                Rebuild();
            }
        }

        void Relocate()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "请选择 Larp 文件夹（里面要有 bin\\larp.exe）";
                dialog.ShowNewFolderButton = false;
                if (_larpRoot != null) dialog.SelectedPath = _larpRoot;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                string selected = dialog.SelectedPath.TrimEnd('\\');
                if (!Paths.IsLarpRoot(selected))
                {
                    MessageBox.Show("这个文件夹里没有 bin\\larp.exe：\r\n\r\n" + selected,
                        AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                Paths.SaveLarpRoot(selected);
                _larpRoot = selected;
                Detect();
                Rebuild();
            }
        }

        void Launch(bool seriesS)
        {
            if (_process != null) return;

            Detect();
            if (_larpRoot == null)
            {
                MessageBox.Show("还没找到 Larp 运行时（bin\\larp.exe）。", AppInfo.Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (_gameDir == null || !Paths.HasGame(_gameDir))
            {
                ChooseGameDir();
                if (_gameDir == null || !Paths.HasGame(_gameDir)) return;
            }

            LaunchPlan plan = LaunchPlan.Build(_larpRoot, _gameDir, seriesS);
            if (!plan.FrameRateValid)
            {
                MessageBox.Show("options.ini 里的 frame_rate 只能是 30、40 或 60。\r\n本次按 60 帧启动。",
                    AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            try
            {
                Directory.CreateDirectory(Path.Combine(_larpRoot, "cache"));
                Directory.CreateDirectory(Path.Combine(_larpRoot, "data"));
                Directory.CreateDirectory(Path.Combine(_larpRoot, "logs"));
            }
            catch { }

            _log.Clear();
            _log.Add("=== " + AppInfo.Title + " v" + AppInfo.Version + " ===");
            _log.Add("主机模拟：Xbox Series " + (seriesS ? "S" : "X") + "    帧率 " + plan.FrameRate
                + "    流式预算 " + plan.StreamBudget);
            _log.Add("游戏目录：" + plan.GameDir);
            _log.Add("日志文件：" + plan.LogPath);
            _log.Add("首次启动会编译着色器；进度到 100% 前键鼠手柄会被锁定，属正常现象。");
            _log.Add("");

            try { _logWriter = new StreamWriter(plan.LogPath, false, new UTF8Encoding(false)); }
            catch { _logWriter = null; }

            var psi = new ProcessStartInfo(Path.Combine(_larpRoot, "bin\\" + AppInfo.LarpExe), plan.Arguments);
            psi.WorkingDirectory = _larpRoot;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            var inherited = new List<string>();
            foreach (string key in psi.EnvironmentVariables.Keys) inherited.Add(key);
            foreach (string key in inherited)
            {
                if (key.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase))
                    psi.EnvironmentVariables.Remove(key);
            }
            foreach (KeyValuePair<string, string> pair in plan.Env)
                psi.EnvironmentVariables[pair.Key] = pair.Value;

            var process = new Process();
            process.StartInfo = psi;
            process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { OnOutput(e.Data); };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { OnOutput(e.Data); };
            process.EnableRaisingEvents = true;
            process.Exited += delegate { BeginInvoke(new MethodInvoker(OnExited)); };

            try
            {
                process.Start();
            }
            catch (Exception ex)
            {
                _log.Add("[错误] 启动失败：" + ex.Message);
                _page = Page.Log;
                Rebuild();
                return;
            }

            _process = process;
            _page = Page.Log;
            _logOffset = 0;
            Rebuild();

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        void OnOutput(string line)
        {
            if (line == null) return;
            _log.Add(line);
            try { if (_logWriter != null) { _logWriter.WriteLine(line); _logWriter.Flush(); } }
            catch { }

            if (_page == Page.Log && _logOffset == 0) Rebuild();
        }

        void OnExited()
        {
            int code = 0;
            try { if (_process != null) code = _process.ExitCode; }
            catch { }
            _process = null;

            try { if (_logWriter != null) { _logWriter.Dispose(); _logWriter = null; } }
            catch { }

            _log.Add("");
            _log.Add("=== 游戏已退出，退出码 " + code + " ===");
            _log.Add(Hints.For(code));

            _status = code == 0 ? "已退出" : "退出码 " + code;
            _statusTone = code == 0 ? Ui.Now : Ui.Later;
            _page = Page.Log;
            Rebuild();

            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
                Activate();
            }
        }

        void FixShaderHeap()
        {
            if (!Elevation.IsAdmin())
            {
                if (Elevation.Relaunch("--task nvheap --root \"" + (_larpRoot ?? "") + "\"")) Close();
                return;
            }
            Program.RunShaderHeapTask(_larpRoot, 0);
        }

        void DefenderExclusion()
        {
            if (_larpRoot == null) return;
            if (!Elevation.IsAdmin())
            {
                if (Elevation.Relaunch("--task defender --root \"" + _larpRoot + "\"")) Close();
                return;
            }
            Program.RunDefenderTask(_larpRoot);
        }

        internal static void Shell(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex)
            {
                MessageBox.Show("打开失败：" + ex.Message, AppInfo.Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); }
            catch { }

            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    Ui.S = Math.Max(1, (int)Math.Round(g.DpiX / 96.0));
                }
            }
            catch { Ui.S = 1; }

            if (args.Length > 0)
            {
                if (args[0] == "--task") { RunTask(args); return; }
                if (args[0] == "--selftest") { SelfTest(args.Length > 1 ? args[1] : null); return; }
                if (args[0] == "--dry-run") { DryRun(args.Length > 1 ? args[1] : null, args.Length > 2 && args[2] == "--series-s"); return; }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Page start = Page.Main;
            string pageArg = ArgValue(args, "--page");
            if (string.Equals(pageArg, "log", StringComparison.OrdinalIgnoreCase)) start = Page.Log;
            else if (string.Equals(pageArg, "about", StringComparison.OrdinalIgnoreCase)) start = Page.About;
            Application.Run(new LauncherForm(start));
        }

        static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return null;
        }

        static void RunTask(string[] args)
        {
            Application.EnableVisualStyles();
            string task = args.Length > 1 ? args[1] : "";
            string root = ArgValue(args, "--root");
            if (string.IsNullOrEmpty(root) || !Paths.IsLarpRoot(root)) root = Paths.FindLarpRoot();

            if (string.Equals(task, "nvheap", StringComparison.OrdinalIgnoreCase))
            {
                int mb = 0;
                string raw = ArgValue(args, "--mb");
                if (raw != null) int.TryParse(raw, out mb);
                RunShaderHeapTask(root, mb);
            }
            else if (string.Equals(task, "defender", StringComparison.OrdinalIgnoreCase))
            {
                RunDefenderTask(root);
            }
        }

        internal static void RunShaderHeapTask(string root, int presetMb)
        {
            if (root == null || !Paths.IsLarpRoot(root))
            {
                MessageBox.Show("找不到 Larp 运行时。", AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int mb = presetMb;
            if (mb != 1024 && mb != 2048)
            {
                DialogResult answer = MessageBox.Show(
                    "着色器堆是驱动给已编译着色器分配的内存。默认 512 MiB 时游戏可能因设备移除而闪退。\r\n\r\n"
                    + "是(Y) = 2048 MiB —— 12 GB 及以上显存（推荐）\r\n"
                    + "否(N) = 1024 MiB —— 8 GB 显存\r\n"
                    + "取消  = 什么都不做",
                    "选择着色器堆大小", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel) return;
                mb = answer == DialogResult.Yes ? 2048 : 1024;
            }

            var psi = new ProcessStartInfo(Path.Combine(root, "bin\\" + AppInfo.LarpExe), "nv-profile --mb " + mb);
            psi.WorkingDirectory = root;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            try
            {
                using (Process process = Process.Start(psi))
                {
                    string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    MessageBox.Show(
                        (process.ExitCode == 0
                            ? "已请求 " + mb + " MiB，游戏下次启动生效。"
                            : "设置失败（退出码 " + process.ExitCode + "）。请确认是 NVIDIA 显卡且驱动为最新。")
                        + "\r\n\r\nlarp.exe 输出：\r\n" + output.Trim(),
                        AppInfo.Title, MessageBoxButtons.OK,
                        process.ExitCode == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("调用 larp.exe 失败：" + ex.Message, AppInfo.Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal static void RunDefenderTask(string root)
        {
            if (root == null || !Paths.IsLarpRoot(root))
            {
                MessageBox.Show("找不到 Larp 运行时。", AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string pipelines = Path.Combine(root, "cache\\pipelines");
            string custom = Environment.GetEnvironmentVariable("LARP_PIPELINE_CACHE_DIR");
            if (!string.IsNullOrEmpty(custom)) pipelines = custom;

            DialogResult answer = MessageBox.Show(
                "即将把下面这个文件夹加入 Windows Defender 排除项：\r\n\r\n" + pipelines + "\r\n\r\n"
                + "首次启动会在里面写约 7.5 万个小文件（2.5 GB），排除后编译更快；"
                + "里面只有编译后的着色器数据，不含程序。\r\n\r\n"
                + "是(Y) = 添加排除项\r\n否(N) = 移除排除项\r\n取消  = 什么都不做",
                "Defender 白名单", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return;

            string verb = answer == DialogResult.Yes ? "Add-MpPreference" : "Remove-MpPreference";
            string script = verb + " -ExclusionPath \"" + pipelines.Replace("\"", "\"\"") + "\"";

            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            try
            {
                using (Process process = Process.Start(psi))
                {
                    string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    MessageBox.Show(
                        (process.ExitCode == 0
                            ? (answer == DialogResult.Yes ? "已添加排除项。" : "已移除排除项。")
                            : "操作失败（退出码 " + process.ExitCode + "）。")
                        + (output.Trim().Length > 0 ? "\r\n\r\n" + output.Trim() : ""),
                        AppInfo.Title, MessageBoxButtons.OK,
                        process.ExitCode == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("调用 PowerShell 失败：" + ex.Message, AppInfo.Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>自检：把检测结果写到文件（不弹窗），供自动化验证。</summary>
        static void SelfTest(string outFile)
        {
            string root = Paths.FindLarpRoot();
            string gameDir = root == null ? null : Paths.ReadGameDir(root);
            var lines = new List<string>();
            lines.Add("version=" + AppInfo.Version);
            lines.Add("ui_scale=" + Ui.S);
            lines.Add("exe=" + Application.ExecutablePath);
            lines.Add("larp_root=" + (root ?? "(not found)"));
            lines.Add("larp_exe_exists=" + (root != null && File.Exists(Path.Combine(root, "bin\\" + AppInfo.LarpExe))));
            lines.Add("game_dir=" + (gameDir ?? "(not set)"));
            lines.Add("game_exe_exists=" + (gameDir != null && Paths.HasGame(gameDir)));
            lines.Add("is_admin=" + Elevation.IsAdmin());

            bool qr = false;
            try { qr = Assembly.GetExecutingAssembly().GetManifestResourceStream("GBTGameQr") != null; }
            catch { }
            lines.Add("qr_resource=" + qr);

            if (root != null)
            {
                Dictionary<string, string> options = Options.Read(root);
                bool frameOk;
                bool budgetOk;
                lines.Add("frame_rate=" + Options.FrameRate(options, out frameOk) + " (valid=" + frameOk + ")");
                lines.Add("stream_budget=" + Options.StreamBudget(options, out budgetOk) + " (valid=" + budgetOk + ")");
            }

            string text = string.Join("\r\n", lines.ToArray()) + "\r\n";
            if (string.IsNullOrEmpty(outFile))
            {
                MessageBox.Show(text, "自检结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            File.WriteAllText(outFile, text, new UTF8Encoding(false));
        }

        /// <summary>干跑：只算环境变量与参数，不启动游戏，用来核对与上游 launch.ps1 是否一致。</summary>
        static void DryRun(string outFile, bool seriesS)
        {
            string root = Paths.FindLarpRoot();
            string gameDir = root == null ? null : Paths.ReadGameDir(root);
            var lines = new List<string>();
            if (root == null || gameDir == null)
            {
                lines.Add("error=missing root or game dir");
            }
            else
            {
                LaunchPlan plan = LaunchPlan.Build(root, gameDir, seriesS);
                lines.Add("larp_root=" + plan.LarpRoot);
                lines.Add("game_dir=" + plan.GameDir);
                lines.Add("game_exe=" + plan.GameExe);
                lines.Add("arguments=" + plan.Arguments);
                lines.Add("log=" + plan.LogPath);
                foreach (KeyValuePair<string, string> pair in plan.Env)
                    lines.Add("env." + pair.Key + "=" + pair.Value);
            }
            string text = string.Join("\r\n", lines.ToArray()) + "\r\n";
            string target = string.IsNullOrEmpty(outFile)
                ? Path.Combine(Path.GetTempPath(), "larp-dryrun.txt")
                : outFile;
            File.WriteAllText(target, text, new UTF8Encoding(false));
        }
    }
}
