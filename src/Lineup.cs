// The police line-up. Everybody is as tall as the share they used, so it's really a bar chart.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Culprit
{
    /// <summary>App icons, big enough for a face.</summary>
    public static class Faces
    {
        static readonly Dictionary<string, ImageSource> seen = new Dictionary<string, ImageSource>();

        public static ImageSource Of(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            ImageSource face;
            if (seen.TryGetValue(path, out face)) return face;
            var icons = new IntPtr[1];
            try
            {
                if (Native.PrivateExtractIconsW(path, 0, 128, 128, icons, new uint[1], 1, 0) == 1 && icons[0] != IntPtr.Zero)
                {
                    face = Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    face.Freeze();
                }
            }
            catch (Exception e) { Log.Write("Icon of " + path + ": " + e.Message); }
            finally { if (icons[0] != IntPtr.Zero) Native.DestroyIcon(icons[0]); }
            return seen[path] = face;
        }
    }

    public class Lineup : FrameworkElement
    {
        /// <summary>When the light has found somebody.</summary>
        public const double Found = 1.45, Done = 2.0;
        const double Floor = 226, Small = 88, Tall = 104, Head = 46;

        static readonly Brush wall = Paint("#D5DDE3"), wallDark = Paint("#C6D0D8"), floor = Paint("#8E9BA6"), ink = Paint("#1C2127"), line = Paint("#9FADB8"), words = Paint("#5F6E7A"),
            plain = Paint("#6F7E8B"), plainDark = Paint("#5D6B77"), guilty = Paint("#FF7A1A"), guiltyDark = Paint("#D95F06"), skin = Paint("#FFFFFF"), night = Paint("#10141A"), pale = Paint("#DCE4EA");

        public Verdict Verdict;
        public Func<string, Person> Who;
        double clock;
        /// <summary>Seconds since the start of the animation.</summary>
        public double Clock { get { return clock; } set { clock = value; InvalidateVisual(); } }

        public Lineup() { Height = 254; ClipToBounds = true; }

        static Brush Paint(string colour) { var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour)); brush.Freeze(); return brush; }
        static double Ease(double x) { x = Math.Min(1, Math.Max(0, x)); return 1 - Math.Pow(1 - x, 3); }

        FormattedText Text(string text, double size, Brush brush, bool bold, double width)
        {
            var made = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.SemiBold, FontStretches.Normal), size, brush, 1.0);
            if (width > 0) { made.MaxTextWidth = width; made.MaxLineCount = 1; made.Trimming = TextTrimming.CharacterEllipsis; made.TextAlignment = TextAlignment.Center; }
            return made;
        }

        protected override void OnRender(DrawingContext pen)
        {
            double width = ActualWidth, height = ActualHeight;
            if (width <= 0 || Verdict == null) return;
            pen.DrawRectangle(wall, null, new Rect(0, 0, width, height));
            for (int i = 0; i < 4; i += 2) pen.DrawRectangle(wallDark, null, new Rect(0, Floor - Small - Tall * (i + 1) / 4, width, Tall / 4));
            bool measured = Verdict.Part != Part.Router && Verdict.Part != Part.Frozen;
            for (int i = 0; i <= 4; i++)
            {
                double y = Floor - Small - Tall * i / 4;
                pen.DrawRectangle(line, null, new Rect(0, y - .75, width, 1.5));
            }
            pen.DrawRectangle(floor, null, new Rect(0, Floor, width, height - Floor));

            var people = Order();
            bool nobody = Verdict.Kind == Kind.Nobody;
            double step = Math.Min(98, (width - 90) / Math.Max(1, people.Count)), left = width / 2 - step * (people.Count - 1) / 2;
            int target = people.FindIndex(p => p.Key == Verdict.Key);
            bool crowd = Verdict.Kind == Kind.Crowd, found = clock >= Found && !nobody;

            for (int i = 0; i < people.Count; i++)
            {
                double up = Ease((clock - .08 * i) / .38);
                if (up <= 0) continue;
                Stand(pen, people[i], left + step * i, up, found && (i == target || crowd));
            }

            // The light goes over everybody, and stops at the one who did it.
            double lamp = -1000, dark = .62 * Ease((clock - .45) / .2);
            if (nobody || crowd) dark *= 1 - Ease((clock - Found) / .4);
            if (dark > 0 && people.Count > 0)
            {
                double sweep = (clock - .5) / (Found - .6), from = left - 30, to = left + step * (people.Count - 1) + 30, x;
                double goal = target >= 0 ? left + step * target : width / 2;
                if (sweep < .7) { double s = Math.Max(0, sweep) / .7; x = from + (to - from) * (.5 - .5 * Math.Cos(s * Math.PI)); }
                else x = to + (goal - to) * Ease((sweep - .7) / .3);
                lamp = x;
                double r = 62 + (found ? 8 * Ease((clock - Found) / .2) : 0);
                var light = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, width, height)), Light(x, r, height));
                pen.PushOpacity(dark);
                pen.DrawGeometry(night, null, light);
                pen.Pop();
            }

            // The words come last, so the dark doesn't swallow them.
            Brush quiet = dark > .3 ? pale : words;
            for (int i = 0; measured && i <= 4; i++)
            {
                var label = Text(i * 25 + "%", 11, quiet, false, 0);
                double y = Floor - Small - Tall * i / 4 - label.Height - 1;
                pen.DrawText(label, new Point(10, y));
                pen.DrawText(label, new Point(width - 10 - label.Width, y));
            }
            for (int i = 0; i < people.Count; i++)
            {
                if (clock < .08 * i) continue;
                bool guilt = found && (i == target || crowd), lit = guilt || Math.Abs(left + step * i - lamp) < 40;
                pen.DrawText(Text(Short(Who(people[i].Key).Name), 11.5, dark > .3 && !lit ? pale : ink, guilt, step - 6), new Point(left + step * i - (step - 6) / 2, Floor + 5));
            }
        }

        /// <summary>The lamp hangs above the middle of the room.</summary>
        static Geometry Light(double x, double r, double height)
        {
            var shape = new StreamGeometry();
            using (var draw = shape.Open())
            {
                draw.BeginFigure(new Point(x - r * .45, -4), true, true);
                draw.LineTo(new Point(x + r * .45, -4), false, false);
                draw.LineTo(new Point(x + r, height - 22), false, false);
                draw.ArcTo(new Point(x - r, height - 22), new Size(r, 14), 0, false, SweepDirection.Clockwise, false, false);
            }
            shape.Freeze();
            return shape;
        }

        /// <summary>Mixed up a bit, so the guilty one isn't always at the same place.</summary>
        List<Suspect> Order()
        {
            var list = Verdict.Lineup.OrderBy(s => s.Key, StringComparer.Ordinal).ToList();
            return list;
        }

        void Stand(DrawingContext pen, Suspect suspect, double x, double up, bool caught)
        {
            var who = Who(suspect.Key);
            double tall = (Small + Tall * Math.Min(100, Math.Max(0, suspect.Percent)) / 100) * up, top = Floor - tall;
            double hop = caught ? 5 * Math.Sin(Math.Min(1, (clock - Found) / .22) * Math.PI) : 0;
            top -= hop;
            Brush body = caught ? guilty : plain, shade = caught ? guiltyDark : plainDark;
            double legs = Math.Min(20, tall * .22), feet = Floor - hop;

            pen.DrawRoundedRectangle(shade, null, new Rect(x - 17, feet - legs - 6, 14, legs + 3), 3, 3);
            pen.DrawRoundedRectangle(shade, null, new Rect(x + 3, feet - legs - 6, 14, legs + 3), 3, 3);
            pen.DrawRoundedRectangle(ink, null, new Rect(x - 21, feet - 6, 18, 6), 3, 3);
            pen.DrawRoundedRectangle(ink, null, new Rect(x + 3, feet - 6, 18, 6), 3, 3);
            double shoulders = top + Head - 5, hips = feet - legs;
            if (hips > shoulders)
            {
                pen.DrawRoundedRectangle(shade, null, new Rect(x - 31, shoulders + 4, 12, Math.Max(8, (hips - shoulders) * .82)), 6, 6);
                pen.DrawRoundedRectangle(shade, null, new Rect(x + 19, shoulders + 4, 12, Math.Max(8, (hips - shoulders) * .82)), 6, 6);
                pen.DrawRoundedRectangle(body, null, new Rect(x - 22, shoulders, 44, hips - shoulders), 11, 11);
            }
            Face(pen, who, suspect.Key, new Rect(x - Head / 2, top, Head, Head));

            if (caught && Verdict.Part != Part.Router && Verdict.Part != Part.Frozen)
            {
                double show = Ease((clock - Found - .08) / .2);
                var number = Text(Math.Round(suspect.Percent) + "%", 15, ink, true, 0);
                double w = Math.Max(50, number.Width + 14), y = Math.Min(shoulders + 11, hips - 21);
                pen.PushOpacity(show);
                pen.DrawRoundedRectangle(skin, new Pen(ink, 2), new Rect(x - w / 2, y, w, 24), 3, 3);
                pen.DrawText(number, new Point(x - number.Width / 2, y + 12 - number.Height / 2));
                pen.Pop();
            }
        }

        /// <summary>"Windows' virus scanner" is too long to stand on the floor.</summary>
        static string Short(string name)
        {
            foreach (string small in new[] { "Windows' ", "the ", "a " }) if (name.StartsWith(small) && name.Length > small.Length) { name = name.Substring(small.Length); break; }
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        void Face(DrawingContext pen, Person who, string key, Rect box)
        {
            pen.DrawRoundedRectangle(skin, new Pen(ink, 2.5), box, 11, 11);
            var inside = Rect.Inflate(box, -6, -6);
            var icon = who.Windows ? null : Faces.Of(who.Path);
            if (icon != null) { RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); pen.DrawImage(icon, inside); return; }
            if (key == "router")
            {
                for (int i = 1; i <= 3; i++)
                {
                    double r = i * 6;
                    var arc = new StreamGeometry();
                    using (var draw = arc.Open()) { draw.BeginFigure(new Point(box.X + 23 - r, box.Y + 31 - r * .8), false, false); draw.ArcTo(new Point(box.X + 23 + r, box.Y + 31 - r * .8), new Size(r * 1.35, r * 1.35), 0, false, SweepDirection.Clockwise, true, false); }
                    pen.DrawGeometry(null, new Pen(ink, 3), arc);
                }
                pen.DrawEllipse(ink, null, new Point(box.X + 23, box.Y + 34), 3, 3);
                return;
            }
            if (who.Windows)
            {
                // four panes, for everything that belongs to Windows
                for (int i = 0; i < 4; i++) pen.DrawRectangle(plainDark, null, new Rect(box.X + 11 + (i % 2) * 13, box.Y + 11 + (i / 2) * 13, 11, 11));
                return;
            }
            var question = Text("?", 26, ink, true, 0);
            pen.DrawText(question, new Point(box.X + (box.Width - question.Width) / 2, box.Y + (box.Height - question.Height) / 2));
        }
    }
}
