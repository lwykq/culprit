// Decides who did it. Only numbers go in and only a verdict comes out, so the tests can try every case.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Culprit
{
    /// <summary>What one app used during one second.</summary>
    public class Use
    {
        public string Key = "";
        /// <summary>Percent of the whole processor and of the graphics card.</summary>
        public double Cpu, Gpu;
        /// <summary>Bytes per second read and written, and bytes of memory.</summary>
        public double Io, Memory;
    }

    /// <summary>One look at the whole PC. There is one every second.</summary>
    public class Sample
    {
        public DateTime Time;
        public double Seconds = 1;
        /// <summary>In percent. -1 means this PC doesn't say.</summary>
        public double Cpu, Gpu = -1, Disk = -1;
        /// <summary>How long the disk took for one thing, in milliseconds.</summary>
        public double DiskWait;
        public double MemoryTotal = 1, MemoryFree = 1;
        /// <summary>How often per second something had to be fetched back from the disk, because the memory was full.</summary>
        public double PagesIn;
        /// <summary>The app in front, and if it stopped answering.</summary>
        public string Front = "";
        public bool Frozen;
        /// <summary>Milliseconds until the router answered. -1: it didn't. null: not asked.</summary>
        public double? Router;
        public List<Use> Uses = new List<Use>();
    }

    /// <summary>Crowd: no single app took much, but all of them together filled the PC.</summary>
    public enum Kind { Nobody, App, Itself, Network, Crowd }
    public enum Part { None, Processor, Graphics, Disk, Memory, Frozen, Router }

    public class Suspect
    {
        public string Key = "";
        /// <summary>0 to 100, how tall it stands in the line-up.</summary>
        public double Percent;
    }

    public class Verdict
    {
        public Kind Kind = Kind.Nobody;
        public Part Part = Part.None;
        public string Key = "";
        /// <summary>False means "probably".</summary>
        public bool Sure;
        public double Percent;
        /// <summary>Bytes of memory, or bytes per second on the disk.</summary>
        public double Amount;
        public int Seconds, SecondsAgo;
        /// <summary>How often the router didn't answer.</summary>
        public int Missed;
        /// <summary>Everybody in the line-up, the guilty one included.</summary>
        public List<Suspect> Lineup = new List<Suspect>();
    }

    public static class Judge
    {
        /// <summary>First the last minute. If that was quiet, everything it still remembers.</summary>
        public static Verdict Decide(IList<Sample> samples, DateTime now)
        {
            var minute = samples.Where(s => (now - s.Time).TotalSeconds <= 60).ToList();
            var verdict = Look(minute, now);
            if (verdict.Kind != Kind.Nobody || samples.Count == minute.Count) return verdict;
            var before = Look(samples, now);
            // Something from minutes ago only counts when it's clear.
            return before.Kind != Kind.Nobody && before.Sure ? before : verdict;
        }

        class Trouble
        {
            public Part Part;
            public bool Bad;
            public List<Sample> When;
            public Func<Use, double> Used;
            /// <summary>The number that's shown, 0 to 100.</summary>
            public Func<Use, Sample, double> Percent;
        }

        static Verdict Look(IList<Sample> samples, DateTime now)
        {
            var found = new List<Verdict>();
            foreach (var trouble in Troubles(samples))
            {
                var verdict = Blame(trouble, now);
                if (verdict != null) found.Add(verdict);
            }
            // The clear ones first. After that, the one that went on for longest and took the most.
            var best = found.OrderByDescending(v => v.Sure).ThenByDescending(v => v.Kind == Kind.App).ThenByDescending(v => v.Seconds * v.Percent).FirstOrDefault();
            if (best != null && best.Sure) return best;

            var frozen = samples.Where(s => s.Frozen && s.Front != "").GroupBy(s => s.Front).OrderByDescending(g => g.Sum(s => s.Seconds)).FirstOrDefault();
            if (frozen != null && frozen.Sum(s => s.Seconds) >= 2)
            {
                var verdict = new Verdict { Kind = Kind.Itself, Part = Part.Frozen, Key = frozen.Key, Sure = true, Percent = 100 };
                Times(verdict, frozen.ToList(), now);
                verdict.Lineup.Add(new Suspect { Key = frozen.Key, Percent = 100 });
                return verdict;
            }

            var network = Network(samples, now);
            if (network != null && (network.Sure || best == null)) return network;
            return best ?? Quiet(samples);
        }

        static IEnumerable<Trouble> Troubles(IList<Sample> all)
        {
            // Each part of the PC has a "bad" (everything has to wait) and a "busy" (maybe that was it).
            foreach (bool bad in new[] { true, false })
            {
                yield return new Trouble { Part = Part.Processor, Bad = bad, When = all.Where(s => s.Cpu >= (bad ? 88 : 65)).ToList(), Used = u => u.Cpu, Percent = (u, s) => u.Cpu };
                yield return new Trouble { Part = Part.Graphics, Bad = bad, When = all.Where(s => s.Gpu >= (bad ? 96 : 85)).ToList(), Used = u => u.Gpu, Percent = (u, s) => u.Gpu };
                // Fast disks say "100% busy" without being slow. So it's only bad if things also had to wait.
                yield return new Trouble { Part = Part.Disk, Bad = bad, When = all.Where(s => s.Disk >= 90 && s.DiskWait >= (bad ? 15 : 5)).ToList(), Used = u => u.Io, Percent = (u, s) => { double sum = s.Uses.Sum(x => x.Io); return sum <= 0 ? 0 : 100 * u.Io / sum; } };
                yield return new Trouble { Part = Part.Memory, Bad = bad, When = all.Where(s => s.MemoryFree / s.MemoryTotal < (bad ? .06 : .10) && s.PagesIn >= (bad ? 1000 : 300)).ToList(), Used = u => u.Memory, Percent = (u, s) => 100 * u.Memory / s.MemoryTotal };
            }
        }

        /// <summary>Who used the most while something was in trouble.</summary>
        static Verdict Blame(Trouble trouble, DateTime now)
        {
            double seconds = trouble.When.Sum(s => s.Seconds);
            if (seconds < (trouble.Bad ? 1.5 : 5)) return null;

            var used = new Dictionary<string, double>();
            var percent = new Dictionary<string, double>();
            var front = new Dictionary<string, double>();
            foreach (var sample in trouble.When)
            {
                double old;
                front.TryGetValue(sample.Front, out old);
                front[sample.Front] = old + sample.Seconds;
                foreach (var use in sample.Uses)
                {
                    used.TryGetValue(use.Key, out old);
                    used[use.Key] = old + trouble.Used(use) * sample.Seconds;
                    percent.TryGetValue(use.Key, out old);
                    percent[use.Key] = old + trouble.Percent(use, sample) * sample.Seconds;
                }
            }
            var order = percent.OrderByDescending(p => p.Value).Select(p => new Suspect { Key = p.Key, Percent = Math.Min(100, p.Value / seconds) }).Where(s => s.Percent >= .5).ToList();
            if (order.Count == 0) return null;

            string playing = front.OrderByDescending(f => f.Value).First().Key;
            // What's in front is what you were doing, so it only did it if nobody else took a real share.
            double enough = trouble.Part == Part.Processor ? 15 : trouble.Part == Part.Graphics ? 12 : trouble.Part == Part.Memory ? 15 : 30;
            var self = order.FirstOrDefault(s => s.Key == playing);
            var other = order.FirstOrDefault(s => s.Key != playing);
            Suspect guilty;
            if (other != null && other.Percent >= enough) guilty = other;
            else if (self != null && self.Percent >= 40) guilty = self;
            else if (!trouble.Bad || trouble.Part == Part.Disk || trouble.Part == Part.Memory) return null;
            else
            {
                var crowd = new Verdict { Kind = Kind.Crowd, Part = trouble.Part, Sure = true, Percent = order[0].Percent };
                Times(crowd, trouble.When, now);
                crowd.Lineup.AddRange(order.Take(4));
                return crowd;
            }

            var verdict = new Verdict
            {
                Kind = guilty.Key == playing ? Kind.Itself : Kind.App,
                Part = trouble.Part,
                Key = guilty.Key,
                Percent = guilty.Percent,
                Amount = used[guilty.Key] / seconds,
                Sure = trouble.Bad
            };
            Times(verdict, trouble.When, now);
            verdict.Lineup.Add(guilty);
            verdict.Lineup.AddRange(order.Where(s => s != guilty && s.Percent >= 1).Take(3));
            return verdict;
        }

        static Verdict Network(IList<Sample> samples, DateTime now)
        {
            var asked = samples.Where(s => s.Router.HasValue).ToList();
            // A router that never answers isn't broken, it just doesn't talk to anybody.
            if (asked.Count(s => s.Router >= 0) < 5) return null;
            var slow = asked.Where(s => s.Router < 0 || s.Router >= 250).ToList();
            int missed = slow.Count(s => s.Router < 0);
            if (missed < 2 && slow.Count < 3) return null;
            var verdict = new Verdict { Kind = Kind.Network, Part = Part.Router, Key = "router", Sure = missed >= 3, Percent = 100.0 * slow.Count / asked.Count, Missed = slow.Count };
            Times(verdict, slow, now);
            verdict.Lineup.Add(new Suspect { Key = "router", Percent = 100 });
            return verdict;
        }

        /// <summary>Nobody did it. The busiest ones still stand there, so you see that they were small.</summary>
        static Verdict Quiet(IList<Sample> samples)
        {
            var verdict = new Verdict();
            double seconds = samples.Sum(s => s.Seconds);
            if (seconds <= 0) return verdict;
            verdict.Seconds = (int)Math.Round(seconds);
            verdict.Lineup.AddRange(samples.SelectMany(s => s.Uses.Select(u => new { u.Key, Used = u.Cpu * s.Seconds })).GroupBy(u => u.Key)
                .Select(g => new Suspect { Key = g.Key, Percent = g.Sum(u => u.Used) / seconds }).Where(s => s.Percent >= .5).OrderByDescending(s => s.Percent).Take(4));
            return verdict;
        }

        static void Times(Verdict verdict, List<Sample> when, DateTime now)
        {
            verdict.Seconds = Math.Max(1, (int)Math.Round(when.Sum(s => s.Seconds)));
            verdict.SecondsAgo = Math.Max(0, (int)Math.Round((now - when.Max(s => s.Time)).TotalSeconds));
        }
    }
}
