// Hallow Files 1.8.1 tests: Hallow's own dialog (Ask) instead of Windows' MessageBox - none left in src, verb buttons, the safe choice
// focused, Esc / Enter, a destructive verb in red, narrow windows, light and dark, and the duplicates' confirmation through it.
// Nothing is shown: Ask.Answer answers instead, and the cards are only measured.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static void New181()
        {
            // no MessageBox.Show anywhere in src (Hallow's own Ask instead) - fails if one comes back
            var src = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "..", "src"));
            var hits = Directory.Exists(src) ? Directory.GetFiles(src, "*.cs").Where(f => File.ReadAllText(f).Contains("MessageBox" + ".Show")).Select(Path.GetFileName).ToList() : null;
            Ok(hits != null && hits.Count == 0, "1.8.1: no Windows MessageBox in src (" + (hits == null ? "src not found" : string.Join(", ", hits)) + ")");
            var keepLight = Look.IsLight;
            try
            {
                foreach (var light in new[] { false, true })
                {
                    Look.IsLight = light; Program.LoadTheme(Application.Current);
                    var mode = light ? "light" : "dark";
                    var a = new Ask("Permanently delete 12 items in the Recycle Bin?", "This can't be undone.", "Delete for good", "Cancel", true);
                    Ok(a.Safe == a.Cancel && (string)a.Verb.Content == "Delete for good" && (string)a.Cancel.Content == "Cancel", "1.8.1: verb buttons, the safe one focused first (" + mode + ")");
                    var red = ((SolidColorBrush)a.Verb.Background).Color;
                    Ok(red.R > 0xB0 && red.G < 0x60 && Look.Contrast(Look.H(red), "#FFFFFF") >= 4.5, "1.8.1: the destructive verb is red with readable white text (" + mode + ")");
                    Ok(a.Press(Key.Escape) && !a.Result, "1.8.1: Esc = the safe choice (" + mode + ")");
                    a.Result = true; Ok(a.Press(Key.Enter) && !a.Result, "1.8.1: Enter on the safe button = the safe choice (" + mode + ")");
                    Ok(!a.Press(Key.Delete), "1.8.1: other keys are left alone");
                    a.Card.Measure(new Size(360, double.PositiveInfinity));
                    Ok(a.Card.DesiredSize.Width <= 360 && a.Card.DesiredSize.Height < 400, "1.8.1: the card fits a narrow window (" + Math.Round(a.Card.DesiredSize.Width) + " x " + Math.Round(a.Card.DesiredSize.Height) + ", " + mode + ")");
                    var bg = ((SolidColorBrush)Ui.Res("Panel")).Color; var txt = ((SolidColorBrush)Ui.Res("Text")).Color;
                    Ok(Look.Contrast(Look.H(bg), Look.H(txt)) >= 4.5, "1.8.1: the card's text is readable (" + mode + ")");
                    var u = new Ask("Install Hallow Files v1.9 now?", "x", "Install update", "Not now", false);
                    Ok(u.Verb.Style == Ui.St("Accent") && u.Safe == u.Cancel, "1.8.1: a plain question's verb is the accent button, Not now keeps the focus");
                    var t = new Ask("Pick another folder name", "That isn't a folder name Windows allows.", "Close", null, false);
                    Ok(t.Cancel == null && t.Safe == t.Verb && t.Press(Key.Escape) && !t.Result, "1.8.1: a message has one button and Esc closes it");
                    a.Close(); u.Close(); t.Close();
                }
            }
            finally { Look.IsLight = keepLight; Program.LoadTheme(Application.Current); }
            Ask asked = null;
            Ask.Answer = q => { asked = q; return true; };
            try
            {
                Ok(Ask.Confirm(null, "Q?", "words", "Do it", "Cancel", false) && asked.Heading == "Q?" && asked.Text == "words", "1.8.1: Confirm is true for the verb (like MessageBox's Yes / OK)");
                Ask.Tell(null, "Default file manager", "Windows said no.");
                Ok(asked.Heading == "Default file manager" && asked.Cancel == null, "1.8.1: Tell asks with one button");
                Ask.Answer = q => false;
                Ok(!Ask.Confirm(null, "Q?", "words", "Do it", "Cancel", false), "1.8.1: Confirm is false for the safe choice");
                // the duplicates' confirmation: the same words, the question as the heading
                var msg = Dupes.ConfirmText(new System.Collections.Generic.List<DupFile> { new DupFile { Size = 2048 }, new DupFile { Size = 1024 } });
                var parts = msg.Split(new[] { "\n\n" }, 2, StringSplitOptions.None);
                Ok(parts.Length == 2 && parts[0].EndsWith("?") && parts[0].StartsWith("Move 2 duplicate files"), "1.8.1: the duplicates' question splits into a heading and the details (" + parts[0] + ")");
            }
            finally { Ask.Answer = null; }
        }
    }
}
