// Turns MsMpEng.exe into "Windows' virus scanner", and says what you can do about it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Culprit
{
    public class Person
    {
        public string Key = "", Name = "", Path = "";
        /// <summary>What you can do. Empty when there's nothing useful to say.</summary>
        public string Tip = "";
        /// <summary>A part of Windows. Those are never closed from here.</summary>
        public bool Windows;
    }

    public class Names
    {
        // process names (without .exe) = name | what you can do
        static readonly string[] windows =
        {
            "msmpeng mpdefendercoreservice mpcmdrun nissrv = Windows' virus scanner | It's checking your files. Let it finish, it stops by itself.",
            "tiworker trustedinstaller mousocoreworker usoclient setuphost musnotification service:wuauserv service:usosvc = Windows Update | It's getting an update ready. It stops by itself, sometimes only after a restart.",
            "service:dosvc = Windows Update | It's downloading an update.",
            "searchindexer searchprotocolhost searchfilterhost = Windows Search | It's making a list of your files, so searching is fast. It stops when it's done.",
            "compattelrunner devicecensus = Windows' data collection | It looks at your PC for Microsoft. It stops by itself.",
            "service:sysmain = Windows' app preloader | It loads apps you use a lot before you open them. It stops by itself.",
            "wmiprvse service:winmgmt = a Windows helper | Another program keeps asking it about your PC. Often that's a fan, light or monitoring app.",
            "dwm = the Windows desktop | It draws everything on your screens. Lots of windows or a moving wallpaper make it work harder.",
            "system registry memcompression = Windows itself | Drivers run in here too, so a driver update can help.",
            "explorer = Windows Explorer | Close the folder windows you don't need.",
            "audiodg service:audiosrv = Windows' sound | Sound effects make it work harder. You can turn them off in the sound settings.",
            "searchhost startmenuexperiencehost shellexperiencehost textinputhost = the Start menu | ",
            "cleanmgr dismhost defrag = Windows' cleaner | It stops when it's done.",
            "msiexec = an installer | It's installing or updating an app. Let it finish.",
            "vmmem vmmemwsl vmwp = a virtual machine | Something like WSL, Docker or an emulator is running in it.",
            "werfault = Windows' crash report | An app just crashed. It stops by itself.",
            "csrss lsass services wininit winlogon smss fontdrvhost sihost taskhostw runtimebroker ctfmon conhost dllhost rundll32 svchost secure = a part of Windows | "
        };

        static readonly string[] apps =
        {
            "chrome = Chrome | Close some tabs. Shift+Esc in Chrome shows which tab it is.",
            "msedge msedgewebview2 = Edge | Close some tabs. Shift+Esc in Edge shows which tab it is.",
            "firefox = Firefox | Close some tabs. Type about:processes at the top to see which one it is.",
            "brave = Brave | Close some tabs. Shift+Esc in Brave shows which tab it is.",
            "opera = Opera | Close some tabs.",
            "discord = Discord | ",
            "steam steamwebhelper steamservice = Steam | It could be updating a game. Look under Downloads.",
            "epicgameslauncher epicwebhelper = Epic Games | It could be updating a game. Look under Downloads.",
            "battle.net agent = Battle.net | It could be updating a game.",
            "onedrive filecoauth = OneDrive | It's syncing files. Click the cloud next to the clock to pause it.",
            "dropbox = Dropbox | It's syncing files. You can pause it from its icon next to the clock.",
            "googledrivefs = Google Drive | It's syncing files. You can pause it from its icon next to the clock.",
            "javaw java = Minecraft or another Java app | ",
            "obs64 obs32 = OBS | Recording and streaming take a lot. A lower resolution helps.",
            "wallpaper32 wallpaper64 = Wallpaper Engine | You can make it pause while you play, in its settings.",
            "nvcontainer nvidia nvidia-app nvsphelper64 = the NVIDIA app | ",
            "ms-teams teams = Teams | ",
            "spotify = Spotify | ",
            "fortniteclient-win64-shipping fortnitelauncher = Fortnite | ",
            "robloxplayerbeta = Roblox | ",
            "valorant-win64-shipping = VALORANT | ",
            "culprit = Culprit | That's this app. Please tell me on GitHub, it should never need that much."
        };

        class Known { public string Name, Tip, Id; public bool Windows; }
        static readonly Dictionary<string, Known> known = Read();

        static Dictionary<string, Known> Read()
        {
            var all = new Dictionary<string, Known>();
            foreach (var part in new[] { new { Lines = windows, Windows = true }, new { Lines = apps, Windows = false } })
                foreach (string line in part.Lines)
                {
                    int equals = line.IndexOf(" = ", StringComparison.Ordinal), bar = line.IndexOf(" | ", StringComparison.Ordinal);
                    var names = line.Substring(0, equals).Split(' ');
                    var one = new Known { Name = line.Substring(equals + 3, bar - equals - 3), Tip = line.Substring(bar + 3).Trim(), Windows = part.Windows };
                    // The same words mean the same person, no matter how many programs it's made of.
                    one.Id = all.Values.Where(k => k.Name == one.Name).Select(k => k.Id).FirstOrDefault() ?? names[0];
                    foreach (string name in names) all[name] = one;
                }
            return all;
        }

        readonly Dictionary<string, Person> people = new Dictionary<string, Person>();
        readonly object gate = new object();

        /// <summary>The name to count under. All the Chromes are one Chrome.</summary>
        public string KeyFor(string process, string service, string path)
        {
            string name = process.ToLowerInvariant();
            if (name.EndsWith(".exe")) name = name.Substring(0, name.Length - 4);
            name = name.Replace("memory compression", "memcompression");
            if (name == "svchost" && !string.IsNullOrEmpty(service)) name = "service:" + service.ToLowerInvariant();
            Known who;
            string key = known.TryGetValue(name, out who) ? who.Id : name;
            lock (gate)
            {
                Person person;
                if (!people.TryGetValue(key, out person)) people[key] = person = Make(key, process, who);
                if (person.Path == "" && !string.IsNullOrEmpty(path))
                {
                    person.Path = path;
                    if (who == null && !key.StartsWith("service:")) person.Name = Described(path) ?? person.Name;
                }
            }
            return key;
        }

        static Person Make(string key, string process, Known who)
        {
            if (who != null) return new Person { Key = key, Name = who.Name, Tip = who.Tip, Windows = who.Windows };
            if (key.StartsWith("service:")) return new Person { Key = key, Name = "a Windows service (" + key.Substring(8) + ")", Windows = true };
            string name = process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? process.Substring(0, process.Length - 4) : process;
            foreach (string engine in new[] { "-Win64-Shipping", "-WinGDK-Shipping" }) if (name.EndsWith(engine, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - engine.Length); // games made with Unreal
            return new Person { Key = key, Name = name.Length == 0 ? "something without a name" : char.ToUpperInvariant(name[0]) + name.Substring(1) };
        }

        /// <summary>The name the app gave itself. Some write nonsense or a whole sentence in there, those don't count.</summary>
        static string Described(string path)
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                foreach (string name in new[] { info.FileDescription, info.ProductName })
                {
                    string clean = (name ?? "").Trim();
                    if (clean.Length > 1 && clean.Length <= 32 && !clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && clean.Any(char.IsLetter)) return clean;
                }
            }
            catch { }
            return null;
        }

        public Person Of(string key)
        {
            lock (gate)
            {
                Person person;
                if (people.TryGetValue(key, out person)) return person;
                if (key == "router") return new Person { Key = key, Name = "your connection", Windows = true };
                Known who;
                known.TryGetValue(key, out who);
                return people[key] = Make(key, key, who);
            }
        }

        /// <summary>For the list of old verdicts: the app may not be running anymore, but its name and icon are known.</summary>
        public void Remember(Person person)
        {
            lock (gate) if (!people.ContainsKey(person.Key)) people[person.Key] = person;
        }
    }

    /// <summary>The words of a verdict.</summary>
    public static class Say
    {
        public static string Title(Verdict v, Person who)
        {
            if (v.Kind == Kind.Nobody) return "Nobody did it.";
            if (v.Kind == Kind.Crowd) return "They did it together.";
            string it = v.Kind == Kind.Itself ? who.Name + " itself" : who.Name;
            return (v.Sure ? "It was " : "Probably ") + it + ".";
        }

        public static string Story(Verdict v)
        {
            string time = Long(v.Seconds), ago = v.SecondsAgo <= 3 ? "It's still going on." : "It stopped " + Ago(v.SecondsAgo) + ".";
            string percent = Math.Round(v.Percent) + "%";
            if (v.Kind == Kind.Crowd) return "No single app took much, but all of them together filled your " + (v.Part == Part.Graphics ? "graphics card" : "processor") + " for " + time + ". " + ago.Replace("It stopped", "That stopped");
            switch (v.Part)
            {
                case Part.Processor: return "It used " + percent + " of your processor for " + time + ". " + ago;
                case Part.Graphics: return "It used " + percent + " of your graphics card for " + time + ". " + ago;
                case Part.Disk: return "It kept your disk busy for " + time + ", with " + Size(v.Amount) + " a second. " + ago;
                case Part.Memory: return "It had " + Size(v.Amount) + " of your memory, and there was almost nothing left. " + (v.SecondsAgo <= 3 ? ago : "That was " + Ago(v.SecondsAgo) + ".");
                case Part.Frozen: return "It stopped answering for " + time + ". Nothing else was in its way.";
                case Part.Router: return "Your router was slow or didn't answer, " + (v.Missed == 1 ? "once" : v.Missed + " times") + ". The last time was " + (v.SecondsAgo <= 3 ? "just now" : Ago(v.SecondsAgo)) + ".";
            }
            return v.Seconds < 10 ? "I've only been watching for " + Long(Math.Max(1, v.Seconds)) + ". Ask me again in a minute." : "Nothing on your PC was struggling. If it was an online game, it was probably the internet or their server.";
        }

        public static string Tip(Verdict v, Person who)
        {
            if (v.Kind == Kind.Nobody) return "";
            if (v.Kind == Kind.Crowd) return "Close a few apps you don't need. Right after you turn the PC on, this is normal.";
            if (v.Part == Part.Router) return Router.Wireless ? "Move closer to the router, or use a cable if you can." : "If this keeps happening, restart the router.";
            if (v.Kind == Kind.Itself && v.Part == Part.Graphics) return "Nothing else was in its way. Lower graphics settings help.";
            if (v.Kind == Kind.Itself && v.Part == Part.Frozen) return "Wait a bit. If it doesn't come back, close it.";
            return who.Tip;
        }

        /// <summary>For the list: "71% of your processor".</summary>
        public static string Short(Part part, double percent, double amount)
        {
            switch (part)
            {
                case Part.Processor: return Math.Round(percent) + "% of your processor";
                case Part.Graphics: return Math.Round(percent) + "% of your graphics card";
                case Part.Disk: return Size(amount) + " a second on your disk";
                case Part.Memory: return Size(amount) + " of your memory";
                case Part.Frozen: return "stopped answering";
                case Part.Router: return "slow or gone";
            }
            return "";
        }

        public static string Long(int seconds)
        {
            if (seconds < 100) return seconds == 1 ? "a second" : seconds + " seconds";
            return (int)Math.Round(seconds / 60.0) + " minutes";
        }

        public static string Ago(int seconds) { return seconds < 100 ? Long(seconds) + " ago" : "about " + Long(seconds) + " ago"; }

        public static string Size(double bytes)
        {
            if (bytes >= 1e9) return (bytes / 1073741824).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
            return Math.Max(1, Math.Round(bytes / 1048576)) + " MB";
        }
    }
}
