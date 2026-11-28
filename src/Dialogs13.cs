// Hallow Files 1.3 - two small dialogs: "a file with this name is already there" when copying off a phone (Replace / Skip / Keep
// both, optionally for every clash), and a one-line name prompt (saving a workspace).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HallowFiles
{
    public class ClashDialog : Window
    {
        public MtpBrowse.Clash Choice = MtpBrowse.Clash.Skip; readonly CheckBox all;
        public ClashDialog(string name, string dest, int count, Window owner)
        {
            Title = "Hallow Files - Already there"; Width = 520; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            sp.Children.Add(Ui.Heading("\"" + name + "\" is already in " + Places.Pretty(dest)));
            sp.Children.Add(Ui.Small("Replace it with the one from the device, skip it, or keep both (the copy gets a new name like \"" + MtpBrowse.FreeName(dest, name, null) + "\")."));
            all = Ui.Switch("Do this for every name that's already there (" + count + ")", false, null); all.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed; all.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(all);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            Func<string, MtpBrowse.Clash, bool, Button> b = (text, ch, accent) => { var x = new Button { Content = text, Style = Ui.St(accent ? "Accent" : "Btn"), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 6, 14, 6) }; x.Click += (s, e) => { Choice = ch; DialogResult = true; }; return x; };
            btns.Children.Add(b("Keep both", MtpBrowse.Clash.KeepBoth, true)); btns.Children.Add(b("Replace", MtpBrowse.Clash.Replace, false)); btns.Children.Add(b("Skip", MtpBrowse.Clash.Skip, false));
            sp.Children.Add(btns);
            Content = sp;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { Choice = MtpBrowse.Clash.Skip; DialogResult = false; } };
        }
        public bool ForAll { get { return all.IsChecked == true; } }
        public static MtpBrowse.Clash Ask(Window owner, string name, string dest, int count, out bool forAll)
        {
            forAll = false; if (Snap.On || Paths.TestMode) return MtpBrowse.Clash.Skip;
            var d = new ClashDialog(name, dest, count, owner);
            if (d.ShowDialog() != true) { forAll = true; return MtpBrowse.Clash.Skip; }   // closed: skip the rest too
            forAll = d.ForAll; return d.Choice;
        }
    }

    public class TextPrompt : Window
    {
        public readonly TextBox Box = new TextBox();
        public TextPrompt(string title, string label, string text, string okText, Window owner)
        {
            Title = title; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            sp.Children.Add(Ui.Label(label));
            Box.Style = Ui.St("Field"); Box.Text = text ?? ""; Box.Height = 32; sp.Children.Add(Box);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var ok = new Button { Content = okText, Style = Ui.St("Accent"), Padding = new Thickness(14, 6, 14, 6), IsDefault = true }; ok.Click += (s, e) => { if (Box.Text.Trim().Length > 0) DialogResult = true; };
            var cancel = new Button { Content = "Cancel", Style = Ui.St("Btn"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            btns.Children.Add(ok); btns.Children.Add(cancel); sp.Children.Add(btns);
            Content = sp;
            Loaded += (s, e) => { Box.Focus(); Box.SelectAll(); };
        }
        public static string Ask(Window owner, string title, string label, string text, string okText)
        {
            if (Snap.On || Paths.TestMode) return null;
            var d = new TextPrompt(title, label, text, okText, owner);
            return d.ShowDialog() == true ? d.Box.Text.Trim() : null;
        }
    }
}
