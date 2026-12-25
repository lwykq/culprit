// The tests. Tests.exe judge | names | shots <folder>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Culprit;

namespace Tests
{
    static class Run
    {
        static int good, bad;

        public static void Check(bool ok, string what)
        {
            if (ok) { good++; return; }
            bad++;
            Console.WriteLine("WRONG: " + what);
        }

        public static void Same(object got, object want, string what) { Check(Equals(got, want), what + ": got " + got + ", expected " + want); }

        [STAThread]
        static int Main(string[] args)
        {
            string part = args.Length > 0 ? args[0] : "";
            Environment.SetEnvironmentVariable("CULPRIT_DATA", Path.Combine(Path.GetTempPath(), "culprit-tests-" + System.Diagnostics.Process.GetCurrentProcess().Id));
            if (part == "" || part == "judge") JudgeTests.All();
            if (part == "" || part == "names") NameTests.All();
            if (part == "" || part == "store") StoreTests.All();
            if (part == "" || part == "shots") Shots.All(args.Length > 1 ? args[1] : "out\\shots");
            try { Directory.Delete(Store.Folder, true); } catch { }
            Console.WriteLine(bad == 0 ? "All " + good + " checks passed." : bad + " of " + (good + bad) + " checks failed.");
            return bad == 0 ? 0 : 1;
        }
    }

    static class JudgeTests
    {
        static readonly DateTime now = new DateTime(2026, 12, 25, 20, 0, 0);

        static Use U(string key, double cpu = 0, double gpu = 0, double io = 0, double memory = 0) { return new Use { Key = key, Cpu = cpu, Gpu = gpu, Io = io, Memory = memory }; }

        /// <summary>A quiet PC with a game in front, one sample a second. Then something changes it.</summary>
        static List<Sample> Day(int seconds, Action<Sample, int> change)
        {
            var all = new List<Sample>();
            for (int ago = seconds; ago >= 1; ago--)
            {
                var s = new Sample { Time = now.AddSeconds(-ago), Cpu = 20, Gpu = 60, Disk = 3, DiskWait = .3, MemoryTotal = 32e9, MemoryFree = 14e9, Front = "game", Uses = { U("game", 14, 58, 1e6, 6e9), U("chrome", 3, 1, 1e5, 3e9), U("discord", 1, 1, 0, 5e8) } };
                change(s, ago);
                all.Add(s);
            }
            return all;
        }

        static Verdict Ask(Action<Sample, int> change, int seconds = 120) { return Judge.Decide(Day(seconds, change), now); }

        static void Is(string what, Verdict v, Kind kind, Part part, string key, bool sure)
        {
            Run.Check(v.Kind == kind && v.Part == part && v.Key == key && v.Sure == sure, what + ": " + v.Kind + " " + v.Part + " " + v.Key + (v.Sure ? " sure" : " maybe") + " " + Math.Round(v.Percent) + "%");
            if (kind != Kind.Nobody) Run.Check(v.Lineup.Count > 0 && (kind == Kind.Crowd || v.Lineup.Any(s => s.Key == key)), what + ": the guilty one stands in the line-up");
            Run.Check(v.Lineup.Select(s => s.Key).Distinct().Count() == v.Lineup.Count && v.Lineup.Count <= 4, what + ": nobody stands there twice, and there's room");
        }

        public static void All()
        {
            Is("quiet", Ask((s, ago) => { }), Kind.Nobody, Part.None, "", false);
            Is("nothing seen yet", Judge.Decide(new List<Sample>(), now), Kind.Nobody, Part.None, "", false);

            Action<Sample, int> scan = (s, ago) => { if (ago > 10 && ago <= 40) { s.Cpu = 96; s.Uses.Add(U("msmpeng", 71)); } };
            var v = Ask(scan);
            Is("a virus scan", v, Kind.App, Part.Processor, "msmpeng", true);
            Run.Same(v.Seconds, 30, "how long the scan took");
            Run.Same(v.SecondsAgo, 11, "when the scan stopped");
            Run.Same(Math.Round(v.Percent), 71.0, "how much the scan took");
            Run.Same(v.Lineup[0].Key, "msmpeng", "the tallest one is first");

            Is("one single second isn't lag", Ask((s, ago) => { if (ago == 5) { s.Cpu = 99; s.Uses.Add(U("blip", 80)); } }), Kind.Nobody, Part.None, "", false);
            Is("the game needs the whole graphics card", Ask((s, ago) => { s.Gpu = 99; s.Uses[0].Gpu = 96; }), Kind.Itself, Part.Graphics, "game", true);
            Is("somebody else is on the graphics card too", Ask((s, ago) => { if (ago < 30) { s.Gpu = 99; s.Uses[0].Gpu = 60; s.Uses.Add(U("wallpaper32", 2, 37)); } }), Kind.App, Part.Graphics, "wallpaper32", true);
            Is("the game needs the whole processor", Ask((s, ago) => { s.Cpu = 95; s.Uses[0].Cpu = 88; }), Kind.Itself, Part.Processor, "game", true);
            Is("a small one next to a big game isn't guilty", Ask((s, ago) => { s.Cpu = 95; s.Uses[0].Cpu = 84; s.Uses[1].Cpu = 9; }), Kind.Itself, Part.Processor, "game", true);
            Is("lots of small ones", Ask((s, ago) => { s.Cpu = 95; for (int i = 0; i < 12; i++) s.Uses.Add(U("small" + i, 5 + i * .1)); }), Kind.Crowd, Part.Processor, "", true);

            Is("a slow disk", Ask((s, ago) => { if (ago < 20) { s.Disk = 100; s.DiskWait = 80; s.Uses.Add(U("steam", 4, 0, 90e6)); } }), Kind.App, Part.Disk, "steam", true);
            Is("a fast disk that's only busy", Ask((s, ago) => { if (ago < 20) { s.Disk = 100; s.DiskWait = .2; s.Uses.Add(U("steam", 4, 0, 900e6)); } }), Kind.Nobody, Part.None, "", false);
            Is("a disk that's a bit slow", Ask((s, ago) => { if (ago < 20) { s.Disk = 95; s.DiskWait = 8; s.Uses.Add(U("steam", 4, 0, 90e6)); } }), Kind.App, Part.Disk, "steam", false);

            v = Ask((s, ago) => { if (ago < 25) { s.MemoryFree = 1e9; s.PagesIn = 6000; s.Uses[1].Memory = 15e9; } });
            Is("no memory left", v, Kind.App, Part.Memory, "chrome", true);
            Run.Same(v.Amount, 15e9, "how much memory");
            Is("full memory alone isn't lag", Ask((s, ago) => { s.MemoryFree = 1e9; s.Uses[1].Memory = 15e9; }), Kind.Nobody, Part.None, "", false);

            Is("frozen", Ask((s, ago) => s.Frozen = ago > 3 && ago < 12), Kind.Itself, Part.Frozen, "game", true);
            Is("frozen because of somebody else", Ask((s, ago) => { s.Frozen = ago > 3 && ago < 12; if (ago < 12) { s.Cpu = 99; s.Uses.Add(U("handbrake", 85)); } }), Kind.App, Part.Processor, "handbrake", true);

            Is("the router is gone for a moment", Ask((s, ago) => { if (ago % 2 == 0) s.Router = ago > 10 && ago < 20 ? -1 : 3; }), Kind.Network, Part.Router, "router", true);
            Is("a router that never answers", Ask((s, ago) => { if (ago % 2 == 0) s.Router = -1; }), Kind.Nobody, Part.None, "", false);
            Is("one lost question is normal", Ask((s, ago) => { if (ago % 2 == 0) s.Router = ago == 14 ? -1 : 3; }), Kind.Nobody, Part.None, "", false);
            Is("a virus scan beats the router", Ask((s, ago) => { scan(s, ago); if (ago % 2 == 0) s.Router = ago > 10 && ago < 20 ? -1 : 3; }), Kind.App, Part.Processor, "msmpeng", true);

            v = Ask((s, ago) => { if (ago > 150 && ago <= 180) { s.Cpu = 97; s.Uses.Add(U("msmpeng", 71)); } }, 300);
            Is("three minutes ago", v, Kind.App, Part.Processor, "msmpeng", true);
            Run.Same(v.SecondsAgo, 151, "when that was");
            Is("something unclear from minutes ago doesn't count", Ask((s, ago) => { if (ago > 150) { s.Cpu = 70; s.Uses.Add(U("msmpeng", 50)); } }, 300), Kind.Nobody, Part.None, "", false);
            Is("busy, but not full", Ask((s, ago) => { if (ago < 30) { s.Cpu = 75; s.Uses.Add(U("blender", 55)); } }), Kind.App, Part.Processor, "blender", false);
            Is("slow looks count with their real length", Judge.Decide(new List<Sample> { new Sample { Time = now.AddSeconds(-2), Seconds = 6, Cpu = 100, Front = "game", Uses = { U("game", 10), U("hog", 88) } } }, now), Kind.App, Part.Processor, "hog", true);

            // Whatever comes in, something sensible has to come out.
            var random = new Random(7);
            for (int i = 0; i < 3000; i++)
            {
                v = Ask((s, ago) =>
                {
                    s.Cpu = random.NextDouble() * 100; s.Gpu = random.Next(3) == 0 ? -1 : random.NextDouble() * 100; s.Disk = random.NextDouble() * 100; s.DiskWait = random.NextDouble() * 40;
                    s.MemoryFree = random.NextDouble() * 4e9; s.PagesIn = random.NextDouble() * 3000; s.Frozen = random.Next(9) == 0; s.Front = random.Next(4) == 0 ? "" : "game";
                    if (random.Next(2) == 0) s.Router = random.Next(5) == 0 ? -1 : random.NextDouble() * 400;
                    if (random.Next(6) == 0) s.Uses.Clear();
                    for (int k = random.Next(6); k > 0; k--) s.Uses.Add(U("app" + random.Next(9), random.NextDouble() * 100, random.NextDouble() * 100, random.NextDouble() * 1e9, random.NextDouble() * 3e10));
                }, 20);
                bool fine = v.Percent >= 0 && v.Percent <= 100 && v.Lineup.Count <= 4 && (v.Kind == Kind.Nobody || v.Kind == Kind.Crowd) == (v.Key == "") && v.Seconds >= 0 && v.Lineup.All(s => s.Percent >= 0 && s.Percent <= 100) && Say.Story(v).Length > 10;
                if (!fine) { Run.Check(false, "random " + i + ": " + v.Kind + " " + v.Part + " " + v.Key + " " + v.Percent); break; }
            }
            Run.Check(true, "random");
        }
    }

    static class NameTests
    {
        public static void All()
        {
            var names = new Names();
            string defender = names.KeyFor("MsMpEng.exe", null, "");
            Run.Same(names.Of(defender).Name, "Windows' virus scanner", "Defender");
            Run.Check(names.Of(defender).Windows, "Defender is a part of Windows");
            Run.Same(names.KeyFor("svchost.exe", "wuauserv", ""), names.KeyFor("TiWorker.exe", null, ""), "both halves of Windows Update");
            Run.Same(names.KeyFor("svchost.exe", "DoSvc", ""), names.KeyFor("TiWorker.exe", null, ""), "the downloading half too");
            Run.Same(names.Of(names.KeyFor("svchost.exe", "FancySvc", "")).Name, "a Windows service (fancysvc)", "a service nobody knows");
            Run.Same(names.Of(names.KeyFor("svchost.exe", null, "")).Name, "a part of Windows", "a service without a name");
            Run.Same(names.KeyFor("chrome.exe", null, ""), names.KeyFor("Chrome.EXE", null, @"C:\x\chrome.exe"), "big and small letters");
            Run.Same(names.KeyFor("Memory Compression", null, ""), names.KeyFor("System", null, ""), "packed memory belongs to Windows");
            Run.Same(names.Of(names.KeyFor("superGame.exe", null, "")).Name, "SuperGame", "an app nobody knows");
            Run.Same(names.Of(names.KeyFor("CoolGame-Win64-Shipping.exe", null, "")).Name, "CoolGame", "a game made with Unreal");
            Run.Same(names.Of(names.KeyFor("FortniteClient-Win64-Shipping.exe", null, "")).Name, "Fortnite", "Fortnite");
            Run.Same(names.Of(names.KeyFor("", null, "")).Name, "something without a name", "no name at all");
            Run.Check(!names.Of("chrome").Windows && names.Of("chrome").Tip.Contains("Shift+Esc"), "Chrome has a tip");
            if (File.Exists("out\\Hog.exe")) Run.Same(names.Of(names.KeyFor("Hog.exe", null, Path.GetFullPath("out\\Hog.exe"))).Name, "Hungry Hog", "the name an app gives itself");

            var scan = new Verdict { Kind = Kind.App, Part = Part.Processor, Key = defender, Sure = true, Percent = 71.4, Seconds = 40, SecondsAgo = 12 };
            Run.Same(Say.Title(scan, names.Of(defender)), "It was Windows' virus scanner.", "title");
            Run.Same(Say.Story(scan), "It used 71% of your processor for 40 seconds. It stopped 12 seconds ago.", "story");
            scan.Sure = false; scan.SecondsAgo = 1; scan.Seconds = 1;
            Run.Same(Say.Title(scan, names.Of(defender)), "Probably Windows' virus scanner.", "title when it's not sure");
            Run.Same(Say.Story(scan), "It used 71% of your processor for a second. It's still going on.", "story while it's still there");
            Run.Same(Say.Size(15.2 * 1073741824), "15.2 GB", "gigabytes");
            Run.Same(Say.Size(90 * 1048576), "90 MB", "megabytes");
            Run.Same(Say.Ago(180), "about 3 minutes ago", "minutes");
            Run.Check(Say.Story(new Verdict { Seconds = 3 }).Contains("only been watching"), "right after the start");
        }
    }

    static class StoreTests
    {
        public static void All()
        {
            var store = new Store();
            store.Set("keys", "6 F9");
            for (int i = 0; i < 510; i++) store.Cases.Add(new Case { Time = new DateTime(2026, 12, 1).AddMinutes(i), Key = "chrome", Name = "Chrome \"x\" \u00fc", Path = @"C:\a b\chrome.exe", What = "71% of your processor" });
            store.SaveCases();
            store.SaveCases();
            var again = new Store();
            again.Load();
            Run.Same(again.Cases.Count, 500, "keeps the newest 500");
            Run.Check(again.Cases[499].Name == "Chrome \"x\" \u00fc" && again.Cases[499].Time == new DateTime(2026, 12, 1).AddMinutes(509), "everything comes back");
            Run.Same(again.Get("keys"), "6 F9", "the settings come back");
            File.WriteAllText(Path.Combine(Store.Folder, "cases.json"), "[{\"time\": oh no");
            again = new Store();
            again.Load();
            Run.Same(again.Cases.Count, 500, "a broken file: the one from before is used");
            var keys = Shortcut.Read("6 F9");
            Run.Same(keys.Text, "Ctrl+Shift+F9", "the shortcut in words");
            Run.Same(Shortcut.Read(Shortcut.Read("3 D4").Saved).Text, "Ctrl+Alt+4", "a number key");
            Run.Same(Shortcut.Read("nonsense").Text, "Ctrl+Shift+F9", "nonsense gives the normal one");
        }
    }

    /// <summary>Draws the app without opening a window: for looking at it, for the page on GitHub, and for the videos.</summary>
    public static class Shots
    {
        public static void Save(FrameworkElement what, double width, double height, double scale, string file)
        {
            what.Measure(new Size(width, double.IsNaN(height) ? double.PositiveInfinity : height));
            what.Arrange(new Rect(0, 0, width, double.IsNaN(height) ? what.DesiredSize.Height : height));
            what.UpdateLayout();
            var picture = new RenderTargetBitmap((int)Math.Ceiling(what.ActualWidth * scale), (int)Math.Ceiling(what.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(what);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
            using (var stream = File.Create(file)) png.Save(stream);
        }

        /// <summary>Real names and icons, if the apps are on this PC.</summary>
        public static Names People()
        {
            var names = new Names();
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            Func<string, string, string> newest = (folder, file) => { try { return Directory.GetFiles(folder, file, SearchOption.AllDirectories).OrderBy(f => f).LastOrDefault() ?? ""; } catch { return ""; } };
            names.KeyFor("chrome.exe", null, Path.Combine(programs, @"Google\Chrome\Application\chrome.exe"));
            names.KeyFor("Discord.exe", null, newest(Path.Combine(local, "Discord"), "Discord.exe"));
            names.KeyFor("Spotify.exe", null, Path.Combine(roaming, @"Spotify\Spotify.exe"));
            names.KeyFor("steam.exe", null, @"C:\Program Files (x86)\Steam\steam.exe");
            names.KeyFor("MsMpEng.exe", null, "");
            foreach (string key in new[] { "chrome", "discord", "spotify", "steam" }) if (!File.Exists(names.Of(key).Path)) names.Of(key).Path = "";
            return names;
        }

        public static Verdict Scan()
        {
            return new Verdict { Kind = Kind.App, Part = Part.Processor, Key = "msmpeng", Sure = true, Percent = 71, Seconds = 40, SecondsAgo = 12, Lineup = { new Suspect { Key = "msmpeng", Percent = 71 }, new Suspect { Key = "chrome", Percent = 9 }, new Suspect { Key = "discord", Percent = 4 }, new Suspect { Key = "spotify", Percent = 2 } } };
        }

        public static void All(string folder)
        {
            if (Application.Current == null) new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var names = People();
            var cases = new Dictionary<string, Verdict>
            {
                { "scan", Scan() },
                { "itself", new Verdict { Kind = Kind.Itself, Part = Part.Graphics, Key = "steam", Sure = true, Percent = 97, Seconds = 55, Lineup = { new Suspect { Key = "steam", Percent = 97 }, new Suspect { Key = "chrome", Percent = 2 } } } },
                { "memory", new Verdict { Kind = Kind.App, Part = Part.Memory, Key = "chrome", Sure = true, Percent = 47, Amount = 15.1 * 1073741824, Seconds = 25, SecondsAgo = 170, Lineup = { new Suspect { Key = "chrome", Percent = 47 }, new Suspect { Key = "discord", Percent = 6 }, new Suspect { Key = "somebody", Percent = 12 } } } },
                { "together", new Verdict { Kind = Kind.Crowd, Part = Part.Processor, Sure = true, Percent = 14, Seconds = 35, SecondsAgo = 8, Lineup = { new Suspect { Key = "steam", Percent = 14 }, new Suspect { Key = "chrome", Percent = 13 }, new Suspect { Key = "discord", Percent = 11 }, new Suspect { Key = "msmpeng", Percent = 10 } } } },
                { "nobody", new Verdict { Seconds = 60, Lineup = { new Suspect { Key = "chrome", Percent = 3 }, new Suspect { Key = "discord", Percent = 1 } } } },
                { "router", new Verdict { Kind = Kind.Network, Part = Part.Router, Key = "router", Sure = true, Missed = 4, Seconds = 4, SecondsAgo = 20, Percent = 20, Lineup = { new Suspect { Key = "router", Percent = 100 } } } }
            };
            foreach (bool night in new[] { false, true })
            {
                Look.Apply(Application.Current.Resources, night);
                Application.Current.Resources.MergedDictionaries.Clear();
                Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)Look.Load("Look.xaml"));
                string light = night ? "dark " : "light ";
                foreach (var one in cases)
                {
                    var card = new Card(one.Value, names, one.Key == "memory");
                    card.Show(99);
                    Save(card, Card.Wide, double.NaN, 2, Path.Combine(folder, light + one.Key + ".png"));
                    if (one.Key == "scan" && !night)
                        foreach (double time in new[] { .2, .6, .9, 1.2, 1.5 }) { card.Show(time); Save(card, Card.Wide, double.NaN, 1, Path.Combine(folder, "move " + time.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png")); }
                }
                var store = new Store();
                Save(new MainWindow(new Main(store)).Inside, 504, 600, 2, Path.Combine(folder, light + "window empty.png"));
                Action<string, int, string> add = (key, times, what) => { var who = names.Of(key); for (int i = times; i > 0; i--) store.Cases.Add(new Case { Time = DateTime.Today.AddHours(14.2).AddDays(-(i - 1) * 2 - (key == "steam" ? 1 : 0)), Key = key, Name = who.Name, Path = who.Windows ? "" : who.Path, What = what }); };
                add("msmpeng", 6, "71% of your processor"); add("chrome", 3, "15.1 GB of your memory"); add("steam", 1, "88 MB a second on your disk");
                Save(new MainWindow(new Main(store)).Inside, 504, 600, 2, Path.Combine(folder, light + "window.png"));
            }
        }
    }
}
