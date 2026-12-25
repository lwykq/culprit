// Everything you see: the verdict, the window, and the icon next to the clock.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Culprit
{
    public static class Look
    {
        static readonly string[] names = { "Page", "Paper", "Hover", "Line", "Edge", "Off", "Ink", "Muted" };
        static readonly string[] light = { "#F3F5F7", "#FFFFFF", "#E9EDF0", "#DDE3E8", "#C4CDD5", "#B3BEC8", "#1C2127", "#5F6B76" };
        static readonly string[] dark = { "#15191E", "#1E242A", "#2A323A", "#2C343C", "#434E59", "#4C5864", "#EFF2F5", "#9DAAB6" };

        public static bool Dark { get; private set; }

        public static void Apply(ResourceDictionary into, bool night)
        {
            Dark = night;
            for (int i = 0; i < names.Length; i++)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString((night ? dark : light)[i]));
                brush.Freeze();
                into[names[i]] = brush;
            }
        }

        public static object Load(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) return XamlReader.Load(stream);
        }

        public static void Frame(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int on = Dark ? 1 : 0, colour = Dark ? 0x1E1915 : 0xF7F5F3;
            Native.DwmSetWindowAttribute(handle, 20, ref on, 4);
            Native.DwmSetWindowAttribute(handle, 35, ref colour, 4); // Windows 11 only, 10 ignores it
        }

        public static TextBlock Words(string text, double size, bool bold, string colour)
        {
            var words = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
            words.SetResourceReference(TextBlock.ForegroundProperty, colour);
            return words;
        }
    }

    /// <summary>What's inside the verdict window. On its own, so it can also be drawn without a window.</summary>
    public class Card : Border
    {
        public const double Wide = 460;
        public readonly Lineup Lineup;
        readonly StackPanel words;
        public Action Close = () => { }, Ask;

        public Card(Verdict verdict, Names names, bool canClose)
        {
            var who = names.Of(verdict.Key);
            Width = Wide;
            CornerRadius = new CornerRadius(12);
            BorderThickness = new Thickness(1);
            SetResourceReference(BackgroundProperty, "Paper");
            SetResourceReference(BorderBrushProperty, "Edge");
            TextElement(this);
            Lineup = new Lineup { Verdict = verdict, Who = names.Of, Clip = null };
            var picture = new Border { Child = Lineup, CornerRadius = new CornerRadius(11, 11, 0, 0) };
            picture.SizeChanged += (s, e) => picture.Clip = Rounded(e.NewSize);

            words = new StackPanel { Margin = new Thickness(22, 16, 22, 18) };
            words.Children.Add(Look.Words(Say.Title(verdict, who), 23, true, "Ink"));
            var story = Look.Words(Say.Story(verdict), 14.5, false, "Ink");
            story.Margin = new Thickness(0, 5, 0, 0);
            words.Children.Add(story);
            string tip = Say.Tip(verdict, who);
            if (tip != "")
            {
                var help = Look.Words(tip, 14.5, false, "Muted");
                help.Margin = new Thickness(0, 7, 0, 0);
                words.Children.Add(help);
            }
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            var ok = new Button { Content = "OK", MinWidth = 74 };
            ok.Click += (s, e) => Close();
            buttons.Children.Add(ok);
            if (canClose)
            {
                var ask = new Button { Content = "Ask it to close", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Like clicking its X. It can still ask you to save first." };
                ask.Click += (s, e) => { if (Ask != null) Ask(); };
                buttons.Children.Add(ask);
            }
            words.Children.Add(buttons);
            AutomationProperties.SetName(this, Say.Title(verdict, who) + " " + Say.Story(verdict));

            var all = new DockPanel();
            DockPanel.SetDock(picture, Dock.Top);
            all.Children.Add(picture);
            all.Children.Add(words);
            Child = all;
            Show(0);
        }

        static void TextElement(DependencyObject on) { System.Windows.Documents.TextElement.SetFontFamily(on, new FontFamily("Segoe UI")); }

        static Geometry Rounded(Size size)
        {
            // Only the two corners at the top.
            return new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(new Rect(size), 11, 11), new RectangleGeometry(new Rect(0, 20, size.Width, Math.Max(0, size.Height - 20))));
        }

        /// <summary>The picture at one moment of the animation. The words wait until the light has found somebody.</summary>
        public void Show(double seconds)
        {
            Lineup.Clock = seconds;
            double visible = Math.Min(1, Math.Max(0, (seconds - Lineup.Found) / .2));
            words.Opacity = visible;
            words.IsHitTestVisible = visible > .5;
        }
    }

    /// <summary>The verdict on the screen. It never takes the keyboard away from your game.</summary>
    class CardWindow : Window
    {
        readonly Stopwatch clock = new Stopwatch();
        readonly DispatcherTimer leave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(16) };

        public CardWindow(Verdict verdict, Names names, Action ask, IntPtr near)
        {
            Title = "Culprit verdict";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            var card = new Card(verdict, names, ask != null) { Margin = new Thickness(14) };
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = .35 };
            card.Close = Close;
            card.Ask = () => { ask(); Close(); };
            Content = card;
            SourceInitialized += (s, e) =>
            {
                var handle = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(handle, -20, new IntPtr((long)Native.GetWindowLong(handle, -20) | 0x08000000 | 0x80)); // no focus, not in Alt+Tab
            };
            ContentRendered += (s, e) => Place(near);
            SizeChanged += (s, e) => Place(near);

            EventHandler frame = null;
            frame = (s, e) =>
            {
                double time = clock.Elapsed.TotalSeconds;
                card.Show(time);
                if (time > Lineup.Done + .1) CompositionTarget.Rendering -= frame;
            };
            Loaded += (s, e) =>
            {
                if (!SystemParameters.ClientAreaAnimation) { card.Show(99); return; }
                clock.Start();
                CompositionTarget.Rendering += frame;
            };
            Closed += (s, e) => { CompositionTarget.Rendering -= frame; leave.Stop(); };
            leave.Tick += (s, e) => Close();
            var last = PointerNow();
            MouseMove += (s, e) =>
            {
                // It stays while you're reading it with the mouse. In a game the pointer is hidden in the middle of the screen, that doesn't count.
                var now = PointerNow();
                if (now.Flags != 1 || Math.Abs(now.X - last.X) + Math.Abs(now.Y - last.Y) < 4) return;
                last = now;
                leave.Stop();
                leave.Start();
            };
            leave.Start();
        }

        static Native.Pointer PointerNow()
        {
            var pointer = new Native.Pointer { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Pointer)) };
            Native.GetCursorInfo(ref pointer);
            return pointer;
        }

        /// <summary>In the middle of the screen you were looking at, a bit above the centre.</summary>
        void Place(IntPtr near)
        {
            var handle = new WindowInteropHelper(this).Handle;
            var screen = new Native.MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MonitorInfo)) };
            if (handle == IntPtr.Zero || !Native.GetMonitorInfo(Native.MonitorFromWindow(near, 1), ref screen)) return;
            var source = PresentationSource.FromVisual(this);
            if (source == null) return;
            double scale = source.CompositionTarget.TransformToDevice.M11;
            int width = (int)(ActualWidth * scale), height = (int)(ActualHeight * scale);
            int x = (screen.Work.Left + screen.Work.Right - width) / 2, y = screen.Work.Top + Math.Max(0, (screen.Work.Bottom - screen.Work.Top - height) * 2 / 5);
            Native.SetWindowPos(handle, new IntPtr(-1), x, y, 0, 0, 0x0001 | 0x0010); // keep the size, don't activate
        }
    }

    /// <summary>The normal window: the button, who did it most often, and three settings.</summary>
    public class MainWindow
    {
        public readonly Window Window;
        /// <summary>Everything inside, so the pictures can be made without opening it.</summary>
        public readonly Border Inside;
        readonly Main main;
        readonly StackPanel list = new StackPanel();
        readonly TextBlock keys, keysNote;
        readonly Button change, clear;
        bool listening, sure;

        public MainWindow(Main main)
        {
            this.main = main;
            var all = new StackPanel { Margin = new Thickness(30, 26, 30, 22) };

            var ask = new Button { Content = "Who was it?", HorizontalAlignment = HorizontalAlignment.Left };
            ask.SetResourceReference(FrameworkElement.StyleProperty, "Main");
            ask.Click += (s, e) => main.Ask();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(ask);
            keys = Look.Words("", 14, false, "Muted");
            keys.VerticalAlignment = VerticalAlignment.Center;
            keys.Margin = new Thickness(16, 0, 0, 0);
            top.Children.Add(keys);
            all.Children.Add(top);

            all.Children.Add(Heading("Most wanted"));
            all.Children.Add(list);

            all.Children.Add(Heading("Settings"));
            all.Children.Add(Row("Start with Windows", "It can only see lag while it's running.", Switch("Start with Windows", Startup.On, on => Startup.On = on)));
            all.Children.Add(Row("Say it out loud", "Good for games that fill the whole screen.", Switch("Say it out loud", main.Store.Get("loud") == "yes", on => main.Store.Set("loud", on ? "yes" : ""))));
            change = new Button { Content = "Change" };
            change.Click += (s, e) => Listen(!listening);
            var row = Row("Shortcut", "", change);
            keysNote = (TextBlock)((StackPanel)((DockPanel)row).Children[1]).Children[1];
            all.Children.Add(row);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 0) };
            clear = Link("Clear the list", () => { if (!sure) { sure = true; Refresh(); return; } sure = false; main.Store.Cases.Clear(); main.Store.SaveCases(); Refresh(); });
            bottom.Children.Add(clear);
            var page = Link("Culprit " + Main.Version + " on GitHub", () => Process.Start(Main.Site));
            clear.Margin = new Thickness(0, 0, 20, 0);
            bottom.Children.Add(page);
            all.Children.Add(bottom);

            Inside = new Border { Child = new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } };
            Inside.SetResourceReference(Border.BackgroundProperty, "Page");
            System.Windows.Documents.TextElement.SetFontFamily(Inside, new FontFamily("Segoe UI"));
            Window = new Window { Title = "Culprit", Width = 520, Height = 640, MinWidth = 420, MinHeight = 380, WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = Inside };
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")) Window.Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Window.SourceInitialized += (s, e) => Look.Frame(Window);
            Window.PreviewKeyDown += Pressed;
            Window.Deactivated += (s, e) => { if (listening) Listen(false); };
            Refresh();
        }

        static TextBlock Heading(string text) { var words = Look.Words(text, 18, true, "Ink"); words.SetResourceReference(FrameworkElement.StyleProperty, "Title"); return words; }

        static Button Link(string text, Action click)
        {
            var link = new Button { Content = text };
            link.SetResourceReference(FrameworkElement.StyleProperty, "Link");
            link.Click += (s, e) => { try { click(); } catch (Exception problem) { Log.Write("Link: " + problem.Message); } };
            return link;
        }

        static CheckBox Switch(string name, bool on, Action<bool> changed)
        {
            var box = new CheckBox { IsChecked = on };
            box.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            AutomationProperties.SetName(box, name);
            box.Click += (s, e) => changed(box.IsChecked == true);
            return box;
        }

        static FrameworkElement Row(string title, string note, FrameworkElement right)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            DockPanel.SetDock(right, Dock.Right);
            right.VerticalAlignment = VerticalAlignment.Center;
            var words = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            words.Children.Add(Look.Words(title, 14, false, "Ink"));
            words.Children.Add(Look.Words(note, 13, false, "Muted"));
            row.Children.Add(right);
            row.Children.Add(words);
            return row;
        }

        public void Show()
        {
            Refresh();
            Window.Show();
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            Window.Activate();
        }

        public void Refresh()
        {
            string shortcut = main.Keys.Text;
            keys.Text = "or press " + shortcut;
            keysNote.Text = listening ? "Press the new shortcut now. Esc keeps the old one." : main.KeysWork ? shortcut : shortcut + " is taken by another program. Pick another one.";
            change.Content = listening ? "Cancel" : "Change";
            clear.Content = sure ? "Click again to clear it" : "Clear the list";
            clear.Visibility = main.Store.Cases.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            list.Children.Clear();
            var most = main.Store.Cases.GroupBy(c => c.Key).Select(g => new { Count = g.Count(), Last = g.OrderBy(c => c.Time).Last() }).OrderByDescending(g => g.Count).ThenByDescending(g => g.Last.Time).Take(8).ToList();
            if (most.Count == 0) list.Children.Add(Look.Words("Nobody yet. The next time your PC lags, press " + shortcut + ".", 14, false, "Muted"));
            foreach (var one in most)
            {
                main.Names.Remember(new Person { Key = one.Last.Key, Name = one.Last.Name, Path = one.Last.Path, Windows = one.Last.Path == "" });
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                var face = new Image { Width = 30, Height = 30, Source = Faces.Of(one.Last.Path), VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
                FrameworkElement icon = face;
                if (face.Source == null)
                {
                    var box = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(7), Child = new TextBlock { Text = one.Last.Path == "" ? "\u229E" : "?", FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                    box.SetResourceReference(Border.BackgroundProperty, "Line");
                    ((TextBlock)box.Child).SetResourceReference(TextBlock.ForegroundProperty, "Ink");
                    icon = box;
                }
                icon.Margin = new Thickness(0, 0, 13, 0);
                DockPanel.SetDock(icon, Dock.Left);
                var count = Look.Words(one.Count == 1 ? "once" : one.Count + " times", 14, true, "Ink");
                count.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(count, Dock.Right);
                var words = new StackPanel();
                string name = one.Last.Name.Length > 0 ? char.ToUpperInvariant(one.Last.Name[0]) + one.Last.Name.Substring(1) : one.Last.Key;
                words.Children.Add(Look.Words(name, 14, true, "Ink"));
                words.Children.Add(Look.Words("Last time " + Day(one.Last.Time) + ", " + one.Last.What, 13, false, "Muted"));
                row.Children.Add(icon);
                row.Children.Add(count);
                row.Children.Add(words);
                list.Children.Add(row);
            }
        }

        static string Day(DateTime time)
        {
            string clock = time.ToString("HH:mm");
            if (time.Date == DateTime.Today) return "today at " + clock;
            if (time.Date == DateTime.Today.AddDays(-1)) return "yesterday at " + clock;
            return time.ToString("d MMMM", CultureInfo.InvariantCulture);
        }

        void Listen(bool on)
        {
            listening = on;
            main.HoldKeys(on);
            Refresh();
        }

        void Pressed(object sender, KeyEventArgs e)
        {
            if (!listening) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;
            if (key == Key.Escape) { Listen(false); return; }
            if (new[] { Key.LeftCtrl, Key.RightCtrl, Key.LeftShift, Key.RightShift, Key.LeftAlt, Key.RightAlt, Key.LWin, Key.RWin, Key.None, Key.DeadCharProcessed, Key.ImeProcessed }.Contains(key)) return;
            var held = Keyboard.Modifiers;
            bool function = key >= Key.F1 && key <= Key.F24 || key == Key.Pause || key == Key.Scroll;
            // A normal letter alone would be gone everywhere else.
            if (!function && (held & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) { keysNote.Text = "Hold Ctrl or Alt too, so you can still type that key."; return; }
            main.UseKeys(new Shortcut { Held = held & ~ModifierKeys.Windows, Key = key });
            Listen(false);
        }
    }

    public class Shortcut
    {
        public ModifierKeys Held;
        public Key Key;

        public string Text
        {
            get
            {
                string name = Key >= Key.D0 && Key <= Key.D9 ? ((int)(Key - Key.D0)).ToString() : Key == Key.Scroll ? "Scroll Lock" : Key.ToString();
                return ((Held & ModifierKeys.Control) != 0 ? "Ctrl+" : "") + ((Held & ModifierKeys.Alt) != 0 ? "Alt+" : "") + ((Held & ModifierKeys.Shift) != 0 ? "Shift+" : "") + name;
            }
        }

        public string Saved { get { return (int)Held + " " + Key; } }

        public static Shortcut Read(string saved)
        {
            var parts = (saved ?? "").Split(' ');
            int held;
            Key key;
            if (parts.Length == 2 && int.TryParse(parts[0], out held) && Enum.TryParse(parts[1], out key) && key != Key.None) return new Shortcut { Held = (ModifierKeys)held & (ModifierKeys)7, Key = key };
            return new Shortcut { Held = ModifierKeys.Control | ModifierKeys.Shift, Key = Key.F9 };
        }
    }

    class Tray : IDisposable
    {
        readonly Forms.NotifyIcon icon;
        readonly Forms.ToolStripItem first;

        public Tray(Action ask, Action open, Action quit)
        {
            var menu = new Forms.ContextMenuStrip();
            first = menu.Items.Add("Who was it?", null, (s, e) => ask());
            first.Font = new System.Drawing.Font(first.Font, System.Drawing.FontStyle.Bold);
            menu.Items.Add("Open Culprit", null, (s, e) => open());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit", null, (s, e) => quit());
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                icon = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize), Text = "Culprit", ContextMenuStrip = menu, Visible = true };
            icon.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
        }

        public void Update(string shortcut) { icon.Text = "Culprit, " + shortcut; }
        public void Tell(string words) { icon.ShowBalloonTip(6000, "Culprit", words, Forms.ToolTipIcon.None); }
        public void Dispose() { icon.Visible = false; icon.Dispose(); }
    }
}
