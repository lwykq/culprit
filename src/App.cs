// Starts everything and holds it together.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Speech.Synthesis;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

[assembly: AssemblyTitle("Culprit")]
[assembly: AssemblyProduct("Culprit")]
[assembly: AssemblyDescription("Your PC lags, you press a key, and it tells you who did it.")]
[assembly: AssemblyCompany("lwykq")]
[assembly: AssemblyCopyright("Copyright (c) 2026 lwykq")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: ComVisible(false)]
[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

namespace Culprit
{
    public class Main
    {
        public const string Site = "https://github.com/lwykq/culprit";
        public static string Version { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; } }

        public readonly Store Store = new Store();
        public readonly Names Names = new Names();
        public Shortcut Keys { get; private set; }
        public bool KeysWork { get; private set; }
        readonly Sampler sampler;
        readonly Tray tray;
        readonly Application app;
        readonly HwndSource ears;
        MainWindow window;
        CardWindow card;
        SpeechSynthesizer voice;
        Case lastCase;
        bool leaving;

        /// <summary>Only the settings and the window, for the pictures and the tests.</summary>
        public Main(Store store) { Store = store; Keys = Shortcut.Read(store.Get("keys")); KeysWork = true; }

        public Main(Application app, bool quiet)
        {
            this.app = app;
            Look.Apply(app.Resources, Night());
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Look.Load("Look.xaml"));
            Store.Load();
            sampler = new Sampler(Names);
            sampler.Start();

            ears = new HwndSource(new HwndSourceParameters("Culprit keys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            ears.AddHook((IntPtr w, int message, IntPtr a, IntPtr b, ref bool handled) => { if (message == 0x0312) Press(); return IntPtr.Zero; });
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (Night() == Look.Dark) return;
                Look.Apply(app.Resources, Night());
                if (window != null) Look.Frame(window.Window);
            };
            tray = new Tray(Ask, Open, Leave);
            UseKeys(Shortcut.Read(Store.Get("keys")));
            Startup.Refresh();
            if (!quiet) Open();
        }

        static bool Night()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return key != null && Equals(key.GetValue("AppsUseLightTheme"), 0);
        }

        // -- the shortcut --

        public void UseKeys(Shortcut keys)
        {
            Keys = keys;
            Store.Set("keys", keys.Saved);
            HoldKeys(false);
            tray.Update(keys.Text);
        }

        /// <summary>While you pick a new shortcut, the old one must not do anything.</summary>
        public void HoldKeys(bool on)
        {
            if (ears == null) return;
            Native.UnregisterHotKey(ears.Handle, 1);
            uint held = ((Keys.Held & ModifierKeys.Alt) != 0 ? 1u : 0) | ((Keys.Held & ModifierKeys.Control) != 0 ? 2u : 0) | ((Keys.Held & ModifierKeys.Shift) != 0 ? 4u : 0) | 0x4000;
            if (!on) KeysWork = Native.RegisterHotKey(ears.Handle, 1, held, (uint)KeyInterop.VirtualKeyFromKey(Keys.Key));
        }

        // -- who was it --

        /// <summary>The shortcut. While a verdict is on the screen, it takes it away again, because in a game there's no mouse to click OK.</summary>
        void Press()
        {
            if (card != null) card.Close(); else Ask();
        }

        public void Ask()
        {
            var near = Native.GetForegroundWindow();
            var verdict = Judge.Decide(sampler.All(), DateTime.Now);
            var who = Names.Of(verdict.Key);
            Write(verdict, who);
            if (card != null) card.Close();
            bool canClose = (verdict.Kind == Kind.App || verdict.Kind == Kind.Itself) && !who.Windows && who.Key != "culprit" && WindowsOf(verdict.Key).Count > 0;
            card = new CardWindow(verdict, Names, canClose ? () => AskToClose(verdict.Key) : (Action)null, near);
            card.Closed += (s, e) => { if (ReferenceEquals(card, s)) card = null; };
            card.Show();
            if (Store.Get("loud") == "yes") Speak(Say.Title(verdict, who));
        }

        /// <summary>Pressing twice for the same lag counts once.</summary>
        void Write(Verdict verdict, Person who)
        {
            if (verdict.Kind == Kind.Nobody || verdict.Kind == Kind.Crowd) return;
            string what = Say.Short(verdict.Part, verdict.Percent, verdict.Amount);
            if (lastCase != null && lastCase.Key == verdict.Key && (DateTime.Now - lastCase.Time).TotalSeconds < 90) { lastCase.What = what; lastCase.Time = DateTime.Now; }
            else Store.Cases.Add(lastCase = new Case { Time = DateTime.Now, Key = verdict.Key, Name = who.Name, Path = who.Windows ? "" : who.Path, What = what });
            Store.SaveCases();
            if (window != null) window.Refresh();
        }

        void Speak(string words)
        {
            try
            {
                if (voice == null) { voice = new SpeechSynthesizer(); voice.SetOutputToDefaultAudioDevice(); }
                voice.SpeakAsyncCancelAll();
                voice.SpeakAsync(words);
            }
            catch (Exception e) { Log.Write("Voice: " + e.Message); }
        }

        List<IntPtr> WindowsOf(string key)
        {
            var found = new List<IntPtr>();
            var ids = new HashSet<uint>();
            foreach (var process in Process.GetProcesses())
                using (process) if (Names.KeyFor(process.ProcessName, null, null) == key) ids.Add((uint)process.Id);
            Native.EnumWindows((window, extra) =>
            {
                uint id;
                Native.GetWindowThreadProcessId(window, out id);
                if (ids.Contains(id) && Native.IsWindowVisible(window) && Native.GetWindow(window, 4) == IntPtr.Zero && Native.GetWindowTextLength(window) > 0) found.Add(window);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>Like clicking the X of each of its windows. Nothing is ever forced.</summary>
        void AskToClose(string key) { foreach (var one in WindowsOf(key)) Native.PostMessage(one, 0x0010, IntPtr.Zero, IntPtr.Zero); }

        // -- open and close --

        public void Open()
        {
            if (window == null)
            {
                window = new MainWindow(this);
                window.Window.Closing += (s, e) =>
                {
                    if (leaving) return;
                    e.Cancel = true;
                    window.Window.Hide();
                    if (Store.Get("told") == "") { Store.Set("told", "yes"); tray.Tell("I keep watching from down here. Right-click the icon to quit."); }
                };
            }
            window.Show();
        }

        public void Leave()
        {
            if (leaving) return;
            leaving = true;
            sampler.Stop();
            Native.UnregisterHotKey(ears.Handle, 1);
            tray.Dispose();
            app.Shutdown();
        }
    }

    /// <summary>Starting with Windows: one line in the registry, the same place other apps use.</summary>
    public static class Startup
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        static string Command { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray"; } }

        public static bool On
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Run))
                using (var approved = Registry.CurrentUser.OpenSubKey(Approved))
                {
                    if (key == null || key.GetValue("Culprit") == null) return false;
                    var state = approved == null ? null : approved.GetValue("Culprit") as byte[]; // the switch in the Task Manager
                    return state == null || state.Length == 0 || (state[0] & 1) == 0;
                }
            }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Run))
                {
                    if (value) key.SetValue("Culprit", Command); else key.DeleteValue("Culprit", false);
                }
                if (value) using (var approved = Registry.CurrentUser.OpenSubKey(Approved, true)) if (approved != null) approved.DeleteValue("Culprit", false);
            }
        }

        /// <summary>If the app was moved to another folder, the line has to follow.</summary>
        public static void Refresh()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Run, true))
                    if (key != null && key.GetValue("Culprit") != null && !Equals(key.GetValue("Culprit"), Command)) key.SetValue("Culprit", Command);
            }
            catch (Exception e) { Log.Write("Startup: " + e.Message); }
        }
    }

    static class Program
    {
        /// <summary>
        ///   --tray              start without the window
        ///   --ask               the same as pressing the shortcut, for a Stream Deck or a mouse button
        ///   --quit              close the one that's running
        ///   --watch 20 file     look for 20 seconds, write the verdict into a file and end. The tests use it.
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "--watch") return Watch(int.Parse(args[1]), args[2]);

            // One Culprit for each data folder. A second start only shows the first one.
            string name = "Culprit-" + BitConverter.ToString(new System.Security.Cryptography.SHA256CryptoServiceProvider().ComputeHash(System.Text.Encoding.UTF8.GetBytes(Store.Folder.ToLowerInvariant()))).Replace("-", "").Substring(0, 16);
            bool first;
            using (var one = new Mutex(true, name, out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-show"))
            using (var ask = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-ask"))
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-quit"))
            {
                bool quitting = args.Contains("--quit");
                if (!first)
                {
                    if (args.Contains("--ask")) { ask.Set(); return 0; }
                    if (!quitting) { if (!args.Contains("--tray")) show.Set(); return 0; }
                    quit.Set();
                    try { if (!one.WaitOne(10000)) return 1; } catch (AbandonedMutexException) { }
                    one.ReleaseMutex();
                    return 0;
                }
                if (quitting) return 0;

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (s, e) => { Log.Write("Window: " + e.Exception); e.Handled = true; };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Crash: " + e.ExceptionObject);
                Main main = null;
                app.Startup += (s, e) =>
                {
                    try { main = new Main(app, args.Contains("--tray") || args.Contains("--ask")); }
                    catch (Exception problem)
                    {
                        Log.Write("Start: " + problem);
                        MessageBox.Show("Culprit couldn't start:\n\n" + problem.Message, "Culprit");
                        app.Shutdown(1);
                    }
                };
                var ears = new Thread(() =>
                {
                    while (true)
                    {
                        int which = WaitHandle.WaitAny(new WaitHandle[] { show, ask, quit });
                        app.Dispatcher.BeginInvoke(new Action(() => { if (main == null) return; if (which == 0) main.Open(); else if (which == 1) main.Ask(); else main.Leave(); }));
                        if (which == 2) return;
                    }
                }) { IsBackground = true };
                ears.Start();
                int code = app.Run();
                one.ReleaseMutex();
                return code;
            }
        }

        static int Watch(int seconds, string file)
        {
            var names = new Names();
            var sampler = new Sampler(names);
            sampler.Start();
            Thread.Sleep(seconds * 1000);
            var samples = sampler.All();
            var v = Judge.Decide(samples, DateTime.Now);
            var who = names.Of(v.Key);
            File.WriteAllText(file, new JavaScriptSerializer().Serialize(new Dictionary<string, object>
            {
                { "title", Say.Title(v, who) }, { "story", Say.Story(v) }, { "tip", Say.Tip(v, who) }, { "kind", v.Kind.ToString() }, { "part", v.Part.ToString() }, { "key", v.Key }, { "sure", v.Sure }, { "percent", v.Percent }, { "seconds", v.Seconds },
                { "lineup", v.Lineup.Select(s => names.Of(s.Key).Name + " " + Math.Round(s.Percent, 1)).ToArray() },
                { "samples", samples.Select(s => new Dictionary<string, object> { { "cpu", Math.Round(s.Cpu, 1) }, { "gpu", Math.Round(s.Gpu, 1) }, { "disk", Math.Round(s.Disk, 1) }, { "wait", Math.Round(s.DiskWait, 2) }, { "free", Math.Round(s.MemoryFree / 1073741824, 1) }, { "pages", Math.Round(s.PagesIn) }, { "router", s.Router }, { "front", s.Front }, { "frozen", s.Frozen }, { "seconds", Math.Round(s.Seconds, 2) }, { "sum", Math.Round(s.Uses.Sum(u => u.Cpu), 1) } }).ToArray() }
            }));
            return 0;
        }
    }
}
