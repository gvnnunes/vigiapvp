using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace Vigia
{
    // Reconhece somente o valor sob MORTES em um painel já localizado por Vision.
    internal static class Counter
    {
        const int W = 12, H = 16;
        static readonly Lazy<List<Glyph>> Models = new Lazy<List<Glyph>>(BuildModels);
        static readonly int[] Levels = { 122, 152, 178 };

        sealed class Glyph
        {
            internal int Digit;
            internal double Aspect;
            internal double[] Pattern = new double[W * H];

            internal Glyph(byte[,] image, Rectangle box)
            {
                Aspect = box.Width / (double)box.Height;
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    double px = box.X + (x + .5) * box.Width / W - .5;
                    double py = box.Y + (y + .5) * box.Height / H - .5;
                    int i = (int)px, j = (int)py;
                    double dx = px - i, dy = py - j;
                    double light = (1-dy)*((1-dx)*image[i,j] + dx*image[i+1,j])
                                  + dy*((1-dx)*image[i,j+1] + dx*image[i+1,j+1]);
                    Pattern[y*W+x] = Math.Max(0, Math.Min(1, (light - 30) / 200));
                }
            }

            internal int Identify()
            {
                var scores = new double[10];
                for (int i = 0; i < scores.Length; i++) scores[i] = 1;
                foreach (Glyph model in Models.Value)
                {
                    double error = 0;
                    for (int i = 0; i < Pattern.Length; i++)
                        error += Math.Abs(Pattern[i] - model.Pattern[i]);
                    error = error/Pattern.Length + .22 * Math.Abs(Aspect - model.Aspect);
                    scores[model.Digit] = Math.Min(scores[model.Digit], error);
                }
                int best = 0;
                for (int i = 1; i < scores.Length; i++) if (scores[i] < scores[best]) best = i;
                if (scores[best] > .165) return -1;
                for (int i = 0; i < scores.Length; i++)
                    if (i != best && scores[i] - scores[best] < .028) return -1;
                return best;
            }
        }

        static List<Glyph> BuildModels()
        {
            var result = new List<Glyph>();
            GCHandle pinned=default(GCHandle);
            try
            {
                // A fonte permanece na memória somente enquanto os modelos são gerados.
                using(var stream=typeof(Counter).Assembly.GetManifestResourceStream("Vigia.digits.ttf"))
                using(var reader=new BinaryReader(stream)) {
                    var bytes=reader.ReadBytes(checked((int)stream.Length));
                    pinned=GCHandle.Alloc(bytes,GCHandleType.Pinned);
                }
                using (var fonts = new PrivateFontCollection())
                {
                    fonts.AddMemoryFont(pinned.AddrOfPinnedObject(),((byte[])pinned.Target).Length);
                    using (var family = fonts.Families[0])
                    using (var image = new Bitmap(48, 48))
                    using (var g = Graphics.FromImage(image))
                    using (var format = StringFormat.GenericTypographic)
                    {
                        FontStyle style = family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
                        g.TextRenderingHint = TextRenderingHint.AntiAlias;
                        foreach (int size in new[] { 10, 11, 12, 13, 14, 15, 16, 23 })
                        using (var font = new Font(family, size, style, GraphicsUnit.Pixel))
                        for (int n = 0; n <= 9; n++)
                        {
                            g.Clear(Color.FromArgb(30, 30, 30));
                            g.DrawString(n.ToString(), font, Brushes.White, 5, 3, format);
                            byte[,] pixels = Brightness(image, new Rectangle(Point.Empty, image.Size));
                            foreach (int threshold in Levels)
                            {
                                var boxes = Segment(pixels, threshold);
                                if (boxes.Count == 1)
                                    result.Add(new Glyph(pixels, boxes[0]) { Digit = n });
                            }
                        }
                    }
                }
            }
            catch (Exception) { result.Clear(); } // Arquivo ausente ou incompatível com GDI+.
            finally { if(pinned.IsAllocated) pinned.Free(); }
            return result;
        }

        static byte[,] Brightness(Bitmap image, Rectangle region)
        {
            var pixels = new byte[region.Width, region.Height];
            for (int y = 0; y < region.Height; y++)
            for (int x = 0; x < region.Width; x++)
            {
                Color color = image.GetPixel(x + region.X, y + region.Y);
                pixels[x,y] = (byte)((color.R + 2*color.G + color.B) / 4);
            }
            return pixels;
        }

        static List<Rectangle> Segment(byte[,] pixels, int threshold)
        {
            int w = pixels.GetLength(0), h = pixels.GetLength(1);
            var boxes = new List<Rectangle>();
            int start = -1, top = h, bottom = -1;
            for (int x = 0; x <= w; x++)
            {
                bool ink = false;
                if (x < w)
                for (int y = 0; y < h; y++)
                    if (pixels[x,y] >= threshold)
                    {
                        ink = true;
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }
                if (ink && start < 0) start = x;
                if (ink || start < 0) continue;
                if (start == 0 || x == w || top == 0 || bottom == h-1)
                    return new List<Rectangle>(); // Dígito possivelmente cortado.
                boxes.Add(Rectangle.FromLTRB(start, top, x, bottom+1));
                start = bottom = -1;
                top = h;
            }
            return boxes;
        }

        public static int? Read(Bitmap image, Rectangle panel)
        {
            if (image == null || panel.Width < 252 || panel.Width > 738 ||
                Math.Abs(panel.Width*1.2 - panel.Height) > 4) return null;
            double s = panel.Width / 360.0;
            var area = new Rectangle(panel.Left + (int)Math.Round(235*s), panel.Top + (int)Math.Round(207*s),
                                     (int)Math.Round(60*s), (int)Math.Round(22*s));
            if (!new Rectangle(Point.Empty, image.Size).Contains(area) || Models.Value.Count == 0) return null;
            byte[,] pixels = Brightness(image, area);
            int? answer = null;
            foreach (int threshold in Levels)
            {
                var boxes = Segment(pixels, threshold);
                if (boxes.Count == 0 || boxes.Count > 4 || Math.Abs(boxes[0].Left - 7*s) > 4*s) continue;
                int value = 0, previous = boxes[0].Left;
                foreach (Rectangle box in boxes)
                {
                    if (box.Height < 8*s || box.Height > 14*s || box.Width < 2.4*s || box.Width > 11*s ||
                        box.Left - previous > 5*s || Math.Abs(box.Bottom - 17*s) > 3*s)
                    { value = -1; break; }
                    int digit = new Glyph(pixels, box).Identify();
                    if (digit < 0 || (digit == 0 && value == 0 && boxes.Count > 1))
                    { value = -1; break; }
                    value = value*10 + digit;
                    previous = box.Right;
                }
                if (value < 0) continue;
                if (answer.HasValue && answer.Value != value) return null;
                answer = value;
            }
            return answer;
        }
    }
}
