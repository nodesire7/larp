using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LarpZhLauncher
{
internal sealed class BindingEditor : Form
{
    readonly string root;
    readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
    readonly DataGridView grid = new DataGridView();
    readonly ComboBox devices = new ComboBox(), prompts = new ComboBox();
    readonly Label status =
        new Label { AutoSize = false, Dock = DockStyle.Bottom, Height = 32, TextAlign = ContentAlignment.MiddleLeft };
    readonly Timer timer = new Timer { Interval = 36 };
    readonly InputDiagram diagram = new InputDiagram();
    readonly Dictionary<string, string> changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> padMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly List<uint> ids = new List<uint>();
    readonly CheckBox addKey = new CheckBox { Text = "追加备用键", AutoSize = true };
    PadDevice device;
    int openedIndex = -1;
    bool capture, armed, padDirty, promptDirty, loading;
    bool IsPad
    {
        get {
            return tabs.SelectedIndex == 1;
        }
    }
    string Key
    {
        get {
            return grid.CurrentRow == null ? null : (string)grid.CurrentRow.Tag;
        }
    }
    internal BindingEditor(string root, string title)
    {
        this.root = root;
        Text = "按键设置 · " + title;
        Font = new Font("Microsoft YaHei UI", 9);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(920, 640);
        MinimumSize = new Size(750, 550);
        KeyPreview = true;
        var head = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6) };
        head.Controls.Add(new Label { Text = "游戏内按键提示", AutoSize = true, Margin = new Padding(4, 6, 4, 0) });
        prompts.DropDownStyle = ComboBoxStyle.DropDownList;
        prompts.Items.AddRange(InputProfile.PromptNames);
        string val;
        InputProfile.Ini(Path.Combine(root, "options.ini")).TryGetValue("prompts", out val);
        prompts.SelectedIndex = Math.Max(0, Array.IndexOf(InputProfile.Prompts, val));
        head.Controls.Add(prompts);
        prompts.SelectedIndexChanged += delegate
        {
            promptDirty = true;
        };
        tabs.TabPages.Add("键盘和鼠标");
        tabs.TabPages.Add("手柄");
        var body = new Panel { Dock = DockStyle.Fill };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(4) };
        var record = Button("录入按键", delegate { StartCapture(); });
        top.Controls.Add(record);
        top.Controls.Add(addKey);
        devices.Width = 200;
        devices.DropDownStyle = ComboBoxStyle.DropDownList;
        top.Controls.Add(devices);
        var refresh = Button("刷新手柄", delegate { Rescan(); });
        top.Controls.Add(refresh);
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        grid.Dock = DockStyle.Fill;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.MultiSelect = false;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.Columns.Add("action", "游戏操作");
        grid.Columns.Add("binding", "当前按键");
        foreach (DataGridViewColumn c in grid.Columns)
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
        grid.SelectionChanged += delegate
        {
            capture = false;
            ShowSelection();
        };
        grid.CellDoubleClick += delegate
        {
            StartCapture();
        };
        panel.Controls.Add(grid, 0, 0);
        diagram.Dock = DockStyle.Fill;
        panel.Controls.Add(diagram, 1, 0);
        diagram.InputClick += delegate(string key)
        {
            if (IsPad)
            {
                foreach (DataGridViewRow r in grid.Rows)
                    if ((string)r.Tag == key)
                    {
                        grid.CurrentCell = r.Cells[0];
                        break;
                    }
            }
            else if (Key != null)
            {
                SetKey(key);
                status.Text = "已选择 " + key + "，保存后生效。";
            }
        };
        body.Controls.Add(panel);
        body.Controls.Add(top);
        tabs.TabPages[0].Controls.Add(body);
        var bottom =
            new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.RightToLeft };
        bottom.Controls.Add(Button("保存设置", delegate { Save(); }));
        bottom.Controls.Add(Button("关闭", delegate { Close(); }));
        bottom.Controls.Add(Button("取消录入", delegate {
            capture = false;
            status.Text = "已取消录入";
        }));
        Controls.Add(tabs);
        Controls.Add(head);
        Controls.Add(status);
        Controls.Add(bottom);
        tabs.SelectedIndexChanged += delegate
        {
            capture = false;
            tabs.SelectedTab.Controls.Add(body);
            devices.Visible = refresh.Visible = IsPad;
            addKey.Visible = !IsPad;
            if (IsPad && device == null)
                Rescan();
            ReloadGrid();
        };
        devices.SelectedIndexChanged += delegate
        {
            if (!loading && devices.SelectedIndex >= 0)
                OpenDevice();
        };
        devices.Visible = refresh.Visible = false;
        FormClosing += delegate(object o, FormClosingEventArgs e)
        {
            if ((changes.Count != 0 || padDirty || promptDirty) &&
                MessageBox.Show(this, "放弃尚未保存的改动？", Text, MessageBoxButtons.YesNo) != DialogResult.Yes)
                e.Cancel = true;
        };
        FormClosed += delegate
        {
            timer.Stop();
            timer.Dispose();
            if (device != null)
                device.Dispose();
        };
        timer.Tick += delegate
        {
            Poll();
        };
        timer.Start();
        ReloadGrid();
    }
    static Button Button(string text, Action click)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += delegate
        {
            click();
        };
        return b;
    }
    void Rescan()
    {
        if (padDirty && !Save())
            return;
        try
        {
            if (device == null)
                device = new PadDevice();
            loading = true;
            devices.Items.Clear();
            ids.Clear();
            foreach (var pair in device.Devices())
            {
                ids.Add(pair.Key);
                devices.Items.Add(pair.Value);
            }
            if (ids.Count > 0)
            {
                devices.SelectedIndex = 0;
                OpenDevice();
            }
            else
            {
                padMap.Clear();
                status.Text = "连接手柄后点“刷新手柄”；可先点图查看游戏按键。";
            }
        }
        catch (Exception ex)
        {
            status.Text = "读取手柄失败：" + ex.Message;
        }
        finally
        {
            loading = false;
            ReloadGrid();
        }
    }
    void OpenDevice()
    {
        try
        {
            if (padDirty && !Save())
            {
                loading = true;
                devices.SelectedIndex = openedIndex;
                loading = false;
                return;
            }
            openedIndex = -1;
            padMap.Clear();
            device.Open(ids[devices.SelectedIndex]);
            openedIndex = devices.SelectedIndex;
            string file = InputProfile.PadFile(root);
            string row =
                (File.Exists(file) ? File.ReadAllLines(file) : new string[0])
                    .LastOrDefault(x => x.StartsWith(device.Guid + ",", StringComparison.OrdinalIgnoreCase)) ??
                device.DefaultMap;
            foreach (string token in row.Split(',').Skip(2))
            {
                int p = token.IndexOf(':');
                if (p > 0)
                    padMap[token.Substring(0, p)] = token.Substring(p + 1);
            }
            status.Text = "按下手柄按钮可预览；双击一项可重新录入。";
            ReloadGrid();
        }
        catch (Exception ex)
        {
            status.Text = ex.Message;
        }
    }
    internal static string[] KeyRows(bool official)
    {
        if (!official)
            return ("MoveUp|向前|W;MoveDown|向后|S;MoveLeft|向左|A;MoveRight|向右|D;A|A／确认|Enter;B|B／返回|" +
                    "Backspace;X|X|Space;Y|Y／上下车|F;LB|LB|Tab;RB|RB|Q;LT|LT／瞄准|Mouse2;RT|RT／射击|Mouse1;LS|" +
                    "左摇杆按下|Ctrl;RS|右摇杆按下|Mouse3;Menu|菜单|Esc;View|视图|V;DpadUp|十字键上|Up;DpadDown|" +
                    "十字键下|Down;DpadLeft|十字键左|Left;DpadRight|十字键右|Right")
                .Split(';');
        return ("move_up|向前|W;move_down|向后|S;move_left|向左|A;move_right|向右|D;sprint|跳跃／A|Space;jump|" +
                "近战／X|B;crouch|冲刺／LS|Shift;reload|蹲下／B|Ctrl;enter_vehicle|上下车|F, " +
                "E;interact|互动|none;cover|掩体|Q, " +
                "Mouse3;weapon_wheel|武器轮盘|Tab;aim_key|瞄准|Z;shoot_key|射击|X;look_behind|回头|C;focus|特殊能力|" +
                "CapsLock;confirm|确认|Enter;cancel|返回|Backspace;view|视图|V, " +
                "M;menu|菜单|Esc;pause|暂停|P;map|地图|none;dpad_up|十字键上|Up, " +
                "T;dpad_down|十字键下|Down;dpad_left|十字键左|Left;dpad_right|十字键右|Right;handbrake|手刹|Space;" +
                "walk|行走|G;horn|鸣笛|G;radio_wheel|电台|Q;headlights|车灯|H;left_stick_drag|左摇杆拖动|Mouse4;" +
                "right_stick_drag|右摇杆拖动|R, Mouse5;right_stick_mouse|鼠标控制右摇杆|Alt")
            .Split(';');
    }
    void ReloadGrid()
    {
        grid.Rows.Clear();
        diagram.Live.Clear();
        diagram.Pad = IsPad;
        if (IsPad)
            for (int i = 0; i < InputProfile.Pad.Length; i++)
            {
                string key = InputProfile.Pad[i], val;
                padMap.TryGetValue(key, out val);
                Row(key, InputProfile.Caps[i] + " · " + InputProfile.Labels[i], val ?? "待录入");
            }
        else
        {
            var values = InputProfile.Ini(InputProfile.KeyFile(root));
            bool official = InputProfile.OfficialKeys(root);
            var entries = KeyRows(official).ToList();
            if (!official && Paths.TrackIdentity(root) == "lowvram")
                entries.AddRange(("Sprint|冲刺|Shift;LookUp|视角向上|none;LookDown|视角向下|none;LookLeft|视角向左|" +
                                  "none;LookRight|视角向右|none").Split(';'));
            foreach (var k in values.Keys.Where(x => x.StartsWith("flight_", StringComparison.OrdinalIgnoreCase) &&
                                                     x != "flight_mouse"))
                entries.Add(k + "|飞行 " + k.Substring(7) + "|none");
            foreach (string item in entries)
            {
                var a = item.Split('|');
                string val;
                if (!changes.TryGetValue(a[0], out val) && !values.TryGetValue(a[0], out val))
                    val = a[2];
                Row(a[0], a[1], val);
            }
            status.Text = "双击操作后按键，或先选操作再点键盘图；实际按键会亮起。";
        }
        ShowSelection();
    }
    void Row(string key, string name, string value)
    {
        int i = grid.Rows.Add(name, value);
        grid.Rows[i].Tag = key;
    }
    void ShowSelection()
    {
        diagram.Selected = Key == null ? "" : IsPad ? Key : Convert.ToString(grid.CurrentRow.Cells[1].Value);
        diagram.Invalidate();
    }
    void StartCapture()
    {
        if (Key == null)
            return;
        if (IsPad && (device == null || ids.Count == 0 || !device.Connected))
        {
            status.Text = "请连接手柄并点击刷新";
            return;
        }
        capture = true;
        armed = false;
        status.Text = IsPad ? "松开手柄按钮，再按目标键；摇杆横轴向右、纵轴向下推。"
                            : "请按键盘键或点击右侧键盘图，也可在图中按鼠标右键／中键。";
        diagram.Focus();
    }
    void SetKey(string value)
    {
        if (Key == null)
            return;
        string old = Convert.ToString(grid.CurrentRow.Cells[1].Value);
        if (addKey.Checked && old != "none" && old.Length > 0)
            value = string.Join(", ", old.Split(',')
                                          .Select(x => x.Trim())
                                          .Concat(new[] { value })
                                          .Distinct(StringComparer.OrdinalIgnoreCase));
        changes[Key] = value;
        grid.CurrentRow.Cells[1].Value = value;
        capture = false;
        ShowSelection();
    }
    protected override bool ProcessCmdKey(ref Message m, Keys data)
    {
        if (capture && !IsPad)
        {
            SetKey(InputDiagram.Token(data & Keys.KeyCode));
            return true;
        }
        return base.ProcessCmdKey(ref m, data);
    }
    void Poll()
    {
        if (!ContainsFocus || !Visible)
            return;
        if (!IsPad)
        {
            diagram.PollKeyboard();
            return;
        }
        if (device == null || ids.Count == 0)
            return;
        if (!device.Connected)
        {
            diagram.Live.Clear();
            diagram.Invalidate();
            capture = false;
            status.Text = "手柄已断开，请重连后刷新";
            return;
        }
        ApplyPadInput(device.Pressed());
    }
    void ApplyPadInput(List<string> inputs)
    {
        diagram.Live.Clear();
        foreach (var pair in padMap)
            if (inputs.Any(v => v == pair.Value || (v.StartsWith("+a") || v.StartsWith("-a")) &&
                                                       v.Substring(1) == pair.Value.TrimEnd('~')))
                diagram.Live.Add(pair.Key);
        if (capture && inputs.Count == 0)
            armed = true;
        if (capture && armed && inputs.Count == 1 && Key != null)
        {
            string v = inputs[0];
            bool stick = Key.EndsWith("x") && Key.Length > 1 || Key.EndsWith("y") && Key.Length > 1;
            if (stick && !(v.StartsWith("+a") || v.StartsWith("-a")))
                return;
            v = device.AxisBinding(v, stick, Key.EndsWith("trigger"));
            padMap[Key] = v;
            grid.CurrentRow.Cells[1].Value = v;
            padDirty = true;
            capture = false;
            ShowSelection();
            status.Text = "已录入 " + v + "，保存后生效。";
        }
        diagram.Invalidate();
    }
    bool Save()
    {
        try
        {
            var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (promptDirty)
                opts["prompts"] = InputProfile.Prompts[prompts.SelectedIndex];
            if (changes.Count > 0)
            {
                if (InputProfile.OfficialKeys(root))
                {
                    changes["profile"] = "custom";
                    changes["enabled"] = "1";
                }
                else if (Paths.TrackIdentity(root) == "amd")
                    opts["darner_mouse"] = "on";
                InputProfile.Patch(InputProfile.KeyFile(root), changes);
            }
            if (padDirty)
            {
                if (!padMap.ContainsKey("a"))
                    throw new IOException("请先设置手柄 A／确认键");
                string path = InputProfile.PadFile(root);
                var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
                lines.RemoveAll(x => x.StartsWith(device.Guid + ",", StringComparison.OrdinalIgnoreCase));
                padMap["platform"] = "Windows";
                lines.Add(device.Guid + "," + device.Name + "," +
                          string.Join(",", padMap.Select(p => p.Key + ":" + p.Value)) + ",");
                InputProfile.Write(path, string.Join("\r\n", lines) + "\r\n");
                padDirty = false;
            }
            InputProfile.Patch(Path.Combine(root, "options.ini"), opts);
            changes.Clear();
            promptDirty = false;
            status.Text = "已保存到 " + Path.GetFileName(root) + "，下次启动游戏生效。";
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "保存按键失败");
            return false;
        }
    }
}
}
