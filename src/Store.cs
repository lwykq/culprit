// Settings and old verdicts, as normal files in %APPDATA%\Culprit.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace Culprit
{
    /// <summary>One verdict from before.</summary>
    public class Case
    {
        public DateTime Time;
        public string Key = "", Name = "", Path = "", What = "";
    }

    public class Store
    {
        static string folder;

        public static string Folder
        {
            get
            {
                if (folder != null) return folder;
                string other = Environment.GetEnvironmentVariable("CULPRIT_DATA");
                folder = string.IsNullOrEmpty(other) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Culprit") : Path.GetFullPath(other);
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        public List<Case> Cases = new List<Case>();
        Dictionary<string, object> settings = new Dictionary<string, object>();

        public void Load()
        {
            settings = Open("settings.json") as Dictionary<string, object> ?? new Dictionary<string, object>();
            foreach (var item in (Open("cases.json") as object[] ?? new object[0]).OfType<Dictionary<string, object>>())
            {
                DateTime time;
                if (!DateTime.TryParse(Text(item, "time"), out time) || Text(item, "key") == "") continue;
                Cases.Add(new Case { Time = time, Key = Text(item, "key"), Name = Text(item, "name"), Path = Text(item, "path"), What = Text(item, "what") });
            }
        }

        static string Text(Dictionary<string, object> from, string name) { object value; return from.TryGetValue(name, out value) ? value as string ?? "" : ""; }
        public string Get(string name) { return Text(settings, name); }
        public void Set(string name, string value) { settings[name] = value; Save("settings.json", settings); }

        public void SaveCases()
        {
            if (Cases.Count > 500) Cases.RemoveRange(0, Cases.Count - 500);
            Save("cases.json", Cases.Select(c => new Dictionary<string, object> { { "time", c.Time.ToString("s") }, { "key", c.Key }, { "name", c.Name }, { "path", c.Path }, { "what", c.What } }).ToList());
        }

        /// <summary>First into a new file, then swapped. So a crash can't leave half a file.</summary>
        public static void Save(string name, object what)
        {
            string file = Path.Combine(Folder, name), fresh = file + ".new";
            try
            {
                File.WriteAllText(fresh, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(what));
                if (File.Exists(file)) File.Replace(fresh, file, file + ".old"); else File.Move(fresh, file);
            }
            catch (Exception e) { Log.Write("Saving " + name + ": " + e.Message); }
        }

        /// <summary>When a file is broken, the one from before is used.</summary>
        static object Open(string name)
        {
            foreach (string file in new[] { Path.Combine(Folder, name), Path.Combine(Folder, name) + ".old" })
            {
                if (!File.Exists(file)) continue;
                try { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(file)); }
                catch (Exception e) { Log.Write(Path.GetFileName(file) + " is broken: " + e.Message); }
            }
            return null;
        }
    }

    public static class Log
    {
        static readonly object gate = new object();

        public static void Write(string line)
        {
            lock (gate)
            {
                try
                {
                    string file = Path.Combine(Store.Folder, "problems.log");
                    if (File.Exists(file) && new FileInfo(file).Length > 200000) File.Delete(file);
                    File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
