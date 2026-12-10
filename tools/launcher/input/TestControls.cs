// Run against the compiled release with Windows PowerShell (see test.ps1).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public static class TestControls
{
    const BindingFlags Flags =
        BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    static object Call(object target, string method, params object[] args)
    {
        Type t = target as Type ?? target.GetType();
        return t.GetMethod(method, Flags).Invoke(target is Type ? null : target, args);
    }
    static T Field<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, Flags).GetValue(target);
    }
    static void Require(bool result, string check)
    {
        if (!result)
            throw new Exception(check);
    }
    [DllImport("SDL3.dll")]
    static extern uint SDL_AttachVirtualJoystick(byte[] desc);
    [DllImport("SDL3.dll")]
    static extern IntPtr SDL_GetJoystickFromID(uint id);
    [DllImport("SDL3.dll")]
    static extern byte SDL_SetJoystickVirtualButton(IntPtr joystick, int button, byte pressed);
    [DllImport("SDL3.dll")]
    static extern byte SDL_DetachVirtualJoystick(uint id);
    [DllImport("SDL3.dll")]
    static extern int SDL_AddGamepadMapping(string map);
    [DllImport("SDL3.dll")]
    static extern IntPtr SDL_OpenGamepad(uint id);
    [DllImport("SDL3.dll")]
    static extern byte SDL_GetGamepadButton(IntPtr pad, int button);
    [DllImport("SDL3.dll")]
    static extern void SDL_CloseGamepad(IntPtr pad);

    static void TestConsoleMode(Assembly asm, string tmp)
    {
        var config = Path.Combine(tmp, "config.ini");
        File.WriteAllLines(config, new[] { "# existing configuration", "track=amd" });
        var main = Enum.Parse(asm.GetType("LarpZhLauncher.Page", true), "Main");
        var type = asm.GetType("LarpZhLauncher.LauncherForm", true);
        var activate = type.GetMethod("Activate", Flags, null, new[] { typeof(string) }, null);
        var planType = asm.GetType("LarpZhLauncher.LaunchPlan", true);
        bool[] expectedModes = { false, true, false };
        for (int visit = 0; visit < expectedModes.Length; visit++)
        {
            bool expectedS = expectedModes[visit];
            using (var form = (Form)Activator.CreateInstance(type, Flags, null, new[] { main, config }, null))
            {
                var row = Field<IEnumerable>(form, "_rows").Cast<object>().Single(r => Field<string>(r, "Action") == "series");
                string model = expectedS ? "S" : "X";
                Require(Field<string>(row, "Value").StartsWith("Xbox Series " + model), "restore displayed Series " + model);
                var plan = Call(planType, "Build", tmp, tmp, Field<bool>(form, "_seriesS"));
                var args = Field<string>(plan, "Arguments").Split(' ').ToList();
                Require(args.Count(a => a == "--console") == 1 && args[args.IndexOf("--console") + 1] ==
                        (expectedS ? "series-s" : "series-x"), "launch restored Series " + model);
                if (visit + 1 < expectedModes.Length)
                    activate.Invoke(form, new object[] { "series" });
            }
        }
        Require(File.ReadAllLines(config).SequenceEqual(new[] { "# existing configuration", "track=amd", "console=series-x" }),
                "mode switches preserve existing preferences");
    }

    public static void Run(string exe, string tmp)
    {
        var asm = Assembly.LoadFile(exe);
        TestConsoleMode(asm, tmp);
        var garage = asm.GetType("LarpZhLauncher.GarageAddon", true);
        var profile = asm.GetType("LarpZhLauncher.InputProfile", true);
        var mods = Path.Combine(tmp, "mods");
        var data = Path.Combine(mods, "menyooStuff");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(mods, "MenyooDX12.dll"), "fixture");
        File.WriteAllText(Path.Combine(data, "names.json"), "{}");
        File.WriteAllText(Path.Combine(data, "install_mode.txt"), "trainer");
        Require((int)Call(garage, "Sync", tmp) == 1, "MOD detection");
        var plugin = Path.Combine(data, "plugins", "GBTGarage.dll");
        var original = File.GetLastWriteTimeUtc(plugin);
        Call(garage, "Sync", tmp);
        Require(original == File.GetLastWriteTimeUtc(plugin), "unnecessary rewrite");
        File.WriteAllText(plugin, "old");
        Call(garage, "Sync", tmp);
        Require(new FileInfo(plugin).Length > 1024, "plugin repair");
        var bin = Directory.CreateDirectory(Path.Combine(tmp, "bin")).FullName;
        File.WriteAllText(Path.Combine(bin, "larp.exe"), "fixture");
        File.WriteAllText(Path.Combine(tmp, ".gbt-track"), "nvidia");
        File.Delete(Path.Combine(mods, "MenyooDX12.dll"));
        Directory.Move(data, Path.Combine(bin, "menyooStuff"));
        data = Path.Combine(bin, "menyooStuff");
        File.Delete(Path.Combine(data, "plugins", "GBTGarage.dll"));
        var proxy = Path.Combine(bin, "dxgi.dll");
        File.WriteAllText(proxy, new string('a', 4096));
        Require((int)Call(garage, "Sync", tmp) == 0, "third-party proxy");
        File.AppendAllText(proxy, "MenyooDX12ProxyMarker");
        Require((int)Call(garage, "Sync", tmp) == 1 && File.Exists(Path.Combine(data, "plugins", "GBTGarage.dll")),
                "proxy repair");
        File.WriteAllText(Path.Combine(data, "install_mode.txt"), "online");
        Require((int)Call(garage, "Sync", tmp) == 0, "online detection");

        var keys = Path.Combine(tmp, "controls.ini");
        File.WriteAllText(keys, "move_up = W, I  # preserve me\r\nsensitivity = 0.8\r\n");
        var editor = (Form)Activator.CreateInstance(asm.GetType("LarpZhLauncher.BindingEditor", true), Flags, null,
                                                    new object[] { tmp, "Test" }, null);
        using (editor)
        {
            editor.Opacity = 0;
            editor.ShowInTaskbar = false;
            editor.Show();
            var grid = Field<DataGridView>(editor, "grid");
            var diagram = Field<Control>(editor, "diagram");
            grid.CurrentCell = grid.Rows[0].Cells[0];
            var bound = Field<Dictionary<string, List<string>>>(diagram, "Bound");
            Require(bound.ContainsKey("W") && bound.ContainsKey("I") && bound.ContainsKey("S"), "all keycaps mapped");
            using (var picture = new Bitmap(diagram.Width, diagram.Height))
                diagram.DrawToBitmap(picture, diagram.ClientRectangle);
            var zones = Field<Dictionary<string, Rectangle>>(diagram, "zones");
            Require(bound.Keys.All(k => zones.ContainsKey(k)), "all bound keys have hit targets");
            var keyW = zones["W"];
            Call(diagram, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, keyW.Left + 2, keyW.Top + 2, 0));
            Require(Field<bool>(editor, "capture"), "single click begins capture");
            Call(editor, "SetKey", "U");
            Require(!bound.ContainsKey("W") && bound.ContainsKey("U") && bound.ContainsKey("I"), "alternate preserved");
            Call(editor, "ClickDiagram", "G");
            Require(Field<ContextMenuStrip>(editor, "choices").Items.Count >= 2 && !Field<bool>(editor, "capture"),
                    "shared key choice");
            Field<ContextMenuStrip>(editor, "choices").Close();
            Field<ComboBox>(editor, "prompts").SelectedIndex = 2;
            Require((bool)Call(editor, "Save"), "save keyboard");
            string saved = File.ReadAllText(keys);
            Require(saved.Contains("move_up = U, I  # preserve me") && saved.Contains("sensitivity = 0.8"),
                    "key round-trip");
            using (var bitmap = new Bitmap(editor.Width, editor.Height))
                editor.DrawToBitmap(bitmap, editor.ClientRectangle);
            Field<Button>(editor, "padTab").PerformClick();
            object reader = Field<object>(editor, "device");
            Require(reader != null, "SDL init");
            var desc = new byte[136];
            desc[0] = 136;
            desc[4] = 1;
            desc[12] = 6;
            desc[14] = 16;
            uint id = SDL_AttachVirtualJoystick(desc);
            Require(id != 0, "virtual device");
            try
            {
                Call(editor, "Rescan");
                Field<ComboBox>(editor, "devices").SelectedIndex = Field<List<uint>>(editor, "ids").IndexOf(id);
                var guid = Field<string>(reader, "Guid");
                Require(guid.Length == 32 && guid != "00000000000000000000000000000000", "device GUID");
                grid.CurrentCell = grid.Rows[0].Cells[0];
                Call(editor, "ClickDiagram", "a");
                Require(Field<bool>(editor, "capture"), "controller diagram capture");
                Call(editor, "ApplyPadInput", new List<string>());
                Require(SDL_SetJoystickVirtualButton(SDL_GetJoystickFromID(id), 2, 1) != 0, "press button");
                var pressed = (List<string>)Call(reader, "Pressed");
                Require(pressed.Contains("b2"), "physical poll");
                Call(editor, "ApplyPadInput", pressed);
                Require((bool)Call(editor, "Save"), "save controller");
                string map = File.ReadAllText(Path.Combine(tmp, "gbt-gamepads.txt")).Trim();
                Require(map.StartsWith(guid + ",") && map.Contains(",a:b2,"), "mapping round-trip");
                Require(SDL_AddGamepadMapping(map) >= 0, "SDL accepts mapping");
                var pad = SDL_OpenGamepad(id);
                Require(pad != IntPtr.Zero, "open remapped device");
                try
                {
                    Call(reader, "Pressed");
                    Require(SDL_GetGamepadButton(pad, 0) != 0, "game receives A from button 2");
                }
                finally
                {
                    SDL_CloseGamepad(pad);
                }
                Call(editor, "Rescan");
                Field<ComboBox>(editor, "devices").SelectedIndex = Field<List<uint>>(editor, "ids").IndexOf(id);
                Require(Convert.ToString(grid.Rows[0].Cells[1].Value) == "b2", "editor reload");
                using (var bitmap = new Bitmap(editor.Width, editor.Height))
                    editor.DrawToBitmap(bitmap, editor.ClientRectangle);
                var env = new Dictionary<string, string>();
                Call(profile, "EnvironmentFor", tmp, env);
                Require(env["LARP_PROMPTS"] == "xbox" && env["SDL_GAMECONTROLLERCONFIG"].Contains(map) &&
                            env["LARP_CONTROLS_INI"] == keys,
                        "launch environment");
            }
            finally
            {
                SDL_DetachVirtualJoystick(id);
                editor.Close();
            }
        }
    }
}
