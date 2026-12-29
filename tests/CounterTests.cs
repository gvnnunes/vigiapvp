using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using Vigia;

internal static class CounterTests
{
    static int count, failed;
    static void Check(Bitmap image, Rectangle panel, int? expected)
    {
        int? actual = Counter.Read(image, panel);
        count++;
        if (actual == expected) return;
        failed++;
        Console.WriteLine("Esperado {0}, recebido {1}, escala {2}", expected, actual, panel.Width / 360.0);
    }

    public static void Main(string[] args)
    {
        string sample = args.Length > 0 ? args[0] : @"assets\panel.png";
        var panel = new Rectangle(12, 14, 360, 432);
        using (var original = new Bitmap(sample))
        {
            Check(original, panel, 21);
            Check(original, Rectangle.Empty, null);
            Check(original, new Rectangle(200, 0, 360, 432), null);
            foreach (double scale in new[] { .75, .8, .85, 1.25, 1.5, 2 })
            using (var copy = new Bitmap(1000, 1000))
            using (var g = Graphics.FromImage(copy))
            {
                var moved = new Rectangle(75, 65, (int)(360*scale), (int)(432*scale));
                g.DrawImage(original, moved, panel, GraphicsUnit.Pixel);
                Check(copy, moved, 21);
            }
        }
        using (var fonts = new PrivateFontCollection())
        {
            fonts.AddFontFile(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sample)),
                "fonts", "PlusJakartaSans-ExtraBold.ttf"));
            using (var family = fonts.Families[0])
            using (var canvas = new Bitmap(380, 460))
            using (var g = Graphics.FromImage(canvas))
            using (var format = StringFormat.GenericTypographic)
            {
                var style = family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.Black);
                Check(canvas, panel, null);
                g.FillRectangle(Brushes.White, 253, 227, 8, 11);
                Check(canvas, panel, null);
                foreach (int size in new[] { 15, 16 })
                using (var font = new Font(family, size, style, GraphicsUnit.Pixel))
                foreach (string value in new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10",
                                                  "11", "19", "20", "21", "22", "23", "36", "44", "88", "99",
                                                  "100", "123", "321", "1234", "4321", "5678", "9090", "9999",
                                                  "10000", "X", "01", "?" })
                {
                    g.Clear(Color.FromArgb(30, 34, 42));
                    g.DrawString(value, font, Brushes.AliceBlue, 253, 223, format);
                    int parsed;
                    int? expected = int.TryParse(value, out parsed) && parsed <= 9999 && value != "01"
                                    ? (int?)parsed : null;
                    Check(canvas, panel, expected);
                }
            }
        }
        Console.WriteLine("Counter: {0}/{1} OK", count - failed, count);
        if (failed > 0) Environment.ExitCode = 1;
    }
}
