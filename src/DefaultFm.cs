// Hallow Files - "Open folders with Hallow Files" (optional, off until YOU press the button in Settings).
// It writes per-user keys only (HKCU\Software\Classes - no admin, nothing machine-wide):
//   Directory\shell            (Default) = "open"                     folders open with the "open" verb
//   Directory\shell\open\command (Default) = "<exe>" "%1", DelegateExecute = ""   -> Hallow Files
//   Drive\shell ...            the same for drive roots (C:\)
//   optional: CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow\command  (Win+E / "This PC")
// Folder\shell is deliberately NOT touched: "Folder" also covers the Recycle Bin, Control Panel, phones and other virtual folders
// Hallow Files can't show, and those must keep opening in Explorer. Whatever was in these values before is saved first, and Undo
// puts exactly that back (and removes only the keys Hallow Files created). The real registry is never touched in test mode or
// --snap: a fake registry (a JSON file in the test folder) stands in.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace HallowFiles
{
    public interface IRegistryLayer
    {
        string Get(string key, string name);              // null = no such value (name "" = the key's default value)
        bool KeyExists(string key);
        void Set(string key, string name, string value);  // creates the key
        void DeleteValue(string key, string name);
        bool DeleteKeyIfEmpty(string key);                // only empty keys (no values, no subkeys)
    }

    // HKCU only - every key given is relative to HKEY_CURRENT_USER
    public class RealRegistry : IRegistryLayer
    {
        public RealRegistry() { if (Paths.TestMode || Snap.On) throw new InvalidOperationException("The real registry is never used in test mode or --snap."); }
        public string Get(string key, string name) { using (var k = Registry.CurrentUser.OpenSubKey(key)) return k == null ? null : k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; }
        public bool KeyExists(string key) { using (var k = Registry.CurrentUser.OpenSubKey(key)) return k != null; }
        public void Set(string key, string name, string value) { using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, value, RegistryValueKind.String); }
        public void DeleteValue(string key, string name) { using (var k = Registry.CurrentUser.OpenSubKey(key, true)) if (k != null) k.DeleteValue(name, false); }
        public bool DeleteKeyIfEmpty(string key)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(key)) { if (k == null) return true; if (k.ValueCount > 0 || k.SubKeyCount > 0) return false; }
            Registry.CurrentUser.DeleteSubKey(key, false); return true;
        }
    }

    // in memory (tests), optionally kept in a JSON file (test mode, so the Settings page can be tried for real)
    public class FakeRegistry : IRegistryLayer
    {
        public readonly Dictionary<string, Dictionary<string, string>> Keys = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        readonly string file;
        public readonly List<string> Log = new List<string>();
        public FakeRegistry(string file)
        {
            this.file = file;
            if (file != null) { var d = JsonFile.Read<Dictionary<string, Dictionary<string, string>>>(file); if (d != null) foreach (var kv in d) Keys[kv.Key] = new Dictionary<string, string>(kv.Value, StringComparer.OrdinalIgnoreCase); }
        }
        void Save() { if (file != null) JsonFile.Write(file, Keys); }
        public string Get(string key, string name) { Dictionary<string, string> k; string v; return Keys.TryGetValue(key, out k) && k.TryGetValue(name, out v) ? v : null; }
        public bool KeyExists(string key) { return Keys.ContainsKey(key); }
        public void Set(string key, string name, string value)
        {
            // parents exist too, like the real thing
            var parts = key.Split('\\');
            for (int i = 1; i <= parts.Length; i++) { var p = string.Join("\\", parts.Take(i)); if (!Keys.ContainsKey(p)) Keys[p] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
            Keys[key][name] = value; Log.Add("set " + key + " [" + name + "]"); Save();
        }
        public void DeleteValue(string key, string name) { Dictionary<string, string> k; if (Keys.TryGetValue(key, out k)) k.Remove(name); Log.Add("del " + key + " [" + name + "]"); Save(); }
        public bool DeleteKeyIfEmpty(string key)
        {
            Dictionary<string, string> k; if (!Keys.TryGetValue(key, out k)) return true;
            if (k.Count > 0 || Keys.Keys.Any(x => x.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase))) return false;
            Keys.Remove(key); Log.Add("delkey " + key); Save(); return true;
        }
    }

    public class DefaultFileManager
    {
        public const string Classes = @"Software\Classes";
        public const string WinE = Classes + @"\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow\command";
        static readonly string[] Kinds = { "Directory", "Drive" };
        readonly IRegistryLayer reg; readonly string exe;
        readonly Dictionary<string, string> backup; readonly List<string> created;
        public DefaultFileManager(IRegistryLayer reg, string exe, Dictionary<string, string> backup, List<string> created) { this.reg = reg; this.exe = exe; this.backup = backup; this.created = created; }

        public string Command { get { return "\"" + exe + "\" \"%1\""; } }
        // every value it writes: key, name, value
        public List<string[]> Plan(bool winE)
        {
            var l = new List<string[]>();
            foreach (var k in Kinds)
            {
                l.Add(new[] { Classes + "\\" + k + @"\shell", "", "open" });
                l.Add(new[] { Classes + "\\" + k + @"\shell\open\command", "", Command });
                l.Add(new[] { Classes + "\\" + k + @"\shell\open\command", "DelegateExecute", "" });
            }
            if (winE) { l.Add(new[] { WinE, "", "\"" + exe + "\"" }); l.Add(new[] { WinE, "DelegateExecute", "" }); }
            return l;
        }
        static string Id(string key, string name) { return key + "|" + name; }
        const string Missing = "\u0000missing";

        public bool IsOn { get { var v = reg.Get(Classes + @"\Directory\shell\open\command", ""); return v != null && v.IndexOf(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase) >= 0; } }
        public bool WinEOn { get { var v = reg.Get(WinE, ""); return v != null && v.IndexOf(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase) >= 0; } }
        public bool PointsElsewhere
        {
            get { var v = reg.Get(Classes + @"\Directory\shell\open\command", ""); return v != null && v.IndexOf(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase) >= 0 && v.IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0; }
        }

        // the user pressed "Open folders with Hallow Files"
        public void TurnOn(bool winE)
        {
            foreach (var p in Plan(winE))
            {
                // remember what was there (once - a second "on" must not overwrite the original backup with our own value)
                var id = Id(p[0], p[1]);
                if (!backup.ContainsKey(id)) { var old = reg.Get(p[0], p[1]); backup[id] = old ?? Missing; }
                var parts = p[0].Split('\\');
                for (int i = 3; i <= parts.Length; i++) { var k = string.Join("\\", parts.Take(i)); if (!reg.KeyExists(k) && !created.Contains(k, StringComparer.OrdinalIgnoreCase)) created.Add(k); }
                reg.Set(p[0], p[1], p[2]);
            }
        }
        // "Undo - use Explorer again": exactly what was there before, keys Hallow Files made are removed (deepest first)
        public void TurnOff()
        {
            foreach (var p in Plan(true))
            {
                var id = Id(p[0], p[1]); string old;
                if (!backup.TryGetValue(id, out old)) continue;
                if (old == Missing) reg.DeleteValue(p[0], p[1]); else reg.Set(p[0], p[1], old);
                backup.Remove(id);
            }
            foreach (var k in created.OrderByDescending(x => x.Length).ToList()) if (reg.DeleteKeyIfEmpty(k)) created.Remove(k);
        }
    }
}
