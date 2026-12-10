using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LarpZhLauncher
{
internal sealed class InputDiagram : Control
{
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    public bool Pad;
    public string Selected = "";
    public HashSet<string> Live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public event Action<string> InputClick;
    readonly Dictionary<string, Rectangle> zones = new Dictionary<string, Rectangle>(StringComparer.OrdinalIgnoreCase);
    readonly Image padArt;
    static readonly string[] padNames = ("leftstick rightstick lefttrigger righttrigger leftshoulder rightshoulder " +
                                         "guide a y b x start back dpup dpdown dpleft dpright").Split();
    static readonly string[] padLabels = "LS RS LT RT LB RB ◎ A Y B X Menu View ↑ ↓ ← →".Split();
    static readonly int[] coords = { 271, 410, 694, 578, 287, 89,  813, 89,  278, 236, 821, 236,
                                     550, 289, 831, 480, 831, 331, 905, 405, 757, 405, 631, 411,
                                     472, 411, 408, 533, 408, 643, 353, 588, 463, 588 };
    static readonly string[][] keyboard = { "Esc F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12".Split(),
                                            "~ 1 2 3 4 5 6 7 8 9 0 - = Backspace".Split(),
                                            "Tab Q W E R T Y U I O P [ ] \\".Split(),
                                            "CapsLock A S D F G H J K L ; ' Enter".Split(),
                                            "Shift Z X C V B N M , . / Up".Split(),
                                            "Ctrl Alt Space Left Down Right".Split(),
                                            "Mouse1 Mouse2 Mouse3 Mouse4 Mouse5".Split(),
                                            "Num7 Num8 Num9 NumAdd Num4 Num5 Num6".Split(),
                                            "Num1 Num2 Num3 Num0 NumSubtract".Split() };
    static readonly Dictionary<string, Keys> named = new Dictionary<string, Keys>(StringComparer.OrdinalIgnoreCase) {
        { "Esc", Keys.Escape },         { "Backspace", Keys.Back },  { "Ctrl", Keys.ControlKey },
        { "Shift", Keys.ShiftKey },     { "Alt", Keys.Menu },        { "CapsLock", Keys.CapsLock },
        { "Mouse1", Keys.LButton },     { "Mouse2", Keys.RButton },  { "Mouse3", Keys.MButton },
        { "Mouse4", Keys.XButton1 },    { "Mouse5", Keys.XButton2 }, { "~", Keys.Oemtilde },
        { "-", Keys.OemMinus },         { "=", Keys.Oemplus },       { "[", Keys.OemOpenBrackets },
        { "]", Keys.OemCloseBrackets }, { "\\", Keys.OemPipe },      { ";", Keys.OemSemicolon },
        { "'", Keys.OemQuotes },        { ",", Keys.Oemcomma },      { ".", Keys.OemPeriod },
        { "/", Keys.OemQuestion },      { "NumAdd", Keys.Add },      { "NumSubtract", Keys.Subtract }
    };
    public InputDiagram()
    {
        DoubleBuffered = true;
        TabStop = true;
        BackColor = Color.FromArgb(25, 31, 39);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PadDiagram")) using (
            var im = Image.FromStream(stream)) padArt = new Bitmap(im);
    }
    static Keys Code(string s)
    {
        Keys k;
        if (named.TryGetValue(s, out k))
            return k;
        if (s.Length == 1 && char.IsDigit(s[0]))
            return (Keys)s[0];
        if (s.StartsWith("Num") && s.Length == 4)
            return (Keys)((int)Keys.NumPad0 + s[3] - '0');
        return Enum.TryParse<Keys>(s, true, out k) ? k : Keys.None;
    }
    public static string Token(Keys key)
    {
        if (key >= Keys.A && key <= Keys.Z || key >= Keys.F1 && key <= Keys.F12)
            return key.ToString();
        if (key >= Keys.D0 && key <= Keys.D9)
            return ((int)key - (int)Keys.D0).ToString();
        if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            return "Num" + ((int)key - (int)Keys.NumPad0);
        foreach (var pair in named)
            if (pair.Value == key)
                return pair.Key.Length == 1 ? "0x" + ((int)key).ToString("X2") : pair.Key;
        switch (key)
        {
        case Keys.Space:
        case Keys.Enter:
        case Keys.Tab:
        case Keys.Up:
        case Keys.Down:
        case Keys.Left:
        case Keys.Right:
            return key.ToString();
        }
        return "0x" + ((int)key).ToString("X2");
    }
    public void PollKeyboard()
    {
        Live.Clear();
        foreach (string s in keyboard.SelectMany(row => row))
        {
            var k = Code(s);
            if ((GetAsyncKeyState((int)k) & 0x8000) != 0)
                Live.Add(Token(k));
        }
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        zones.Clear();
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Pad)
        {
            int w = Math.Min(Width - 16, (int)((Height - 85) * 1100 / 925f));
            if (w <= 0)
                return;
            int h = w * 925 / 1100, x = (Width - w) / 2, y = 12;
            g.DrawImage(padArt, x, y, w, h);
            for (int i = 0; i < padNames.Length; i++)
            {
                string id = padNames[i];
                int cx = x + w * coords[2 * i] / 1100, cy = y + h * coords[2 * i + 1] / 925;
                var rect = new Rectangle(cx - 15, cy - 10, 30, 20);
                zones[id] = rect;
                bool axis = (id == "leftstick" && (Selected == "leftx" || Selected == "lefty")) ||
                            (id == "rightstick" && (Selected == "rightx" || Selected == "righty"));
                DrawKey(g, rect, id, padLabels[i], axis);
            }
        }
        else
        {
            int y = 16;
            foreach (var row in keyboard)
            {
                int total = row.Sum(s => Units(s));
                float unit = (Width - 12f) / total;
                float x = 6;
                foreach (var key in row)
                {
                    float width = unit * Units(key);
                    var rect = new Rectangle((int)x, y, Math.Max(4, (int)width - 2), 29);
                    string token = Token(Code(key));
                    zones[token] = rect;
                    DrawKey(g, rect, token, key, false);
                    x += width;
                }
                y += 35;
            }
        }
        var footer = new Rectangle(8, Height - 54, Width - 16, 50);
        TextRenderer.DrawText(g,
                              "选中：" + Selected + "\n当前按下：" + (Live.Count == 0 ? "—" : string.Join(" + ", Live)),
                              Font, footer, Color.White, TextFormatFlags.WordBreak);
    }
    static int Units(string k)
    {
        return k == "Space" ? 5 : k.Length >= 5 ? 3 : 2;
    }
    void DrawKey(Graphics g, Rectangle r, string token, string label, bool extra)
    {
        bool sel =
            extra ||
            (Selected ?? "").Split(',').Any(s => string.Equals(s.Trim(), token, StringComparison.OrdinalIgnoreCase));
        bool live = Live.Contains(token) ||
                    (token == "leftstick" && (Live.Contains("leftx") || Live.Contains("lefty"))) ||
                    (token == "rightstick" && (Live.Contains("rightx") || Live.Contains("righty")));
        using (var b = new SolidBrush(live  ? Color.FromArgb(28, 133, 78)
                                      : sel ? Color.FromArgb(44, 99, 160)
                                            : Color.FromArgb(53, 62, 72))) g.FillRectangle(b, r);
        TextRenderer.DrawText(g, label, Font, r, Color.White,
                              TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                  TextFormatFlags.NoPadding);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (InputClick == null)
            return;
        if (!Pad && e.Button != MouseButtons.Left)
        {
            InputClick(e.Button == MouseButtons.Right      ? "Mouse2"
                       : e.Button == MouseButtons.Middle   ? "Mouse3"
                       : e.Button == MouseButtons.XButton1 ? "Mouse4"
                                                           : "Mouse5");
            return;
        }
        foreach (var p in zones)
            if (p.Value.Contains(e.Location))
            {
                InputClick(p.Key);
                return;
            }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            padArt.Dispose();
        base.Dispose(disposing);
    }
}
}
