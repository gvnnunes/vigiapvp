using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Vigia
{
    internal sealed class TextLine
    {
        public string Text;
        public Rectangle Bounds;
        // Uma linha pode conter os dois botões "Sim" e "Não".
        public List<TextLine> Words = new List<TextLine>();
    }

    // Uma instância por thread de trabalho MTA. Nada é salvo ou enviado pela rede.
    internal sealed class ScreenText
    {
        private readonly OcrEngine engine;
        private readonly string language;
        private const int Margin = 10;
        public string Status { get; private set; }
        public bool Ready { get { return engine != null; } }

        public ScreenText()
        {
            try
            {
                engine = OcrEngine.TryCreateFromLanguage(new Language("pt-BR")) ??
                    OcrEngine.TryCreateFromUserProfileLanguages();
                if (engine == null && OcrEngine.AvailableRecognizerLanguages.Count > 0)
                    engine = OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);
                if (engine == null)
                {
                    Status = "Instale o reconhecimento óptico de caracteres de Português (Brasil) no Windows.";
                    return;
                }
                language = "OCR local " + engine.RecognizerLanguage.LanguageTag;
                Status = language;
            }
            catch (Exception ex)
            {
                engine = null;
                Status = "OCR indisponível. " + ex.Message;
            }
        }

        public List<TextLine> Read(Bitmap image, Rectangle region, double zoom, bool contrast)
        {
            var lines = new List<TextLine>();
            if (!Ready || image == null || zoom <= 0 || Double.IsNaN(zoom)) return lines;
            region.Intersect(new Rectangle(0, 0, image.Width, image.Height));
            if (region.Width < 1 || region.Height < 1) return lines;
            try
            {
                double limit = (double)OcrEngine.MaxImageDimension - 2 * Margin;
                zoom = Math.Min(zoom, limit / Math.Max(region.Width, region.Height));
                // Evitar multiplicar o consumo de memória ao ler várias janelas 4K.
                zoom = Math.Min(zoom, Math.Sqrt((3840.0 * 2160) / region.Width / region.Height));
                int w = Math.Max(1, (int)Math.Round(region.Width * zoom));
                int h = Math.Max(1, (int)Math.Round(region.Height * zoom));
                double sx = (double)region.Width / w, sy = (double)region.Height / h;
                using (SoftwareBitmap pixels = Prepare(image, region, w, h, contrast))
                {
                    var operation = engine.RecognizeAsync(pixels);
                    var timer = Stopwatch.StartNew();
                    // A projeção do WinRT no Framework usa metadados separados do Windows.
                    // Esperar no worker evita precisar do SDK unificado para usar AsTask.
                    while (operation.Status == AsyncStatus.Started)
                    {
                        if (timer.ElapsedMilliseconds >= 6000)
                        {
                            operation.Cancel();
                            throw new TimeoutException("O reconhecimento de texto demorou mais de 6 s.");
                        }
                        Thread.Sleep(4);
                    }
                    OcrResult result = operation.GetResults();
                    foreach (OcrLine source in result.Lines)
                    {
                        var line = new TextLine { Text = source.Text };
                        foreach (OcrWord word in source.Words)
                        {
                            var r = word.BoundingRect;
                            var rect = Rectangle.FromLTRB(
                                region.X + (int)Math.Floor((r.Left - Margin) * sx),
                                region.Y + (int)Math.Floor((r.Top - Margin) * sy),
                                region.X + (int)Math.Ceiling((r.Right - Margin) * sx),
                                region.Y + (int)Math.Ceiling((r.Bottom - Margin) * sy));
                            rect.Intersect(region);
                            if (rect.Width < 1 || rect.Height < 1) continue;
                            line.Bounds = line.Words.Count == 0 ? rect : Rectangle.Union(line.Bounds, rect);
                            line.Words.Add(new TextLine { Text = word.Text, Bounds = rect });
                        }
                        if (line.Words.Count > 0) lines.Add(line);
                    }
                }
                JoinNoticeFragments(lines);
                Status = language;
            }
            catch (Exception ex)
            {
                // Nunca reaproveitar uma leitura anterior nem fornecer uma linha parcial.
                lines.Clear();
                Status = "Falha no OCR. " + ex.Message;
            }
            return lines;
        }

        // O Windows às vezes separa os nomes coloridos do verbo em blocos distintos.
        // Juntar apenas fragmentos próximos na mesma linha, nunca linhas de chat vizinhas.
        private static void JoinNoticeFragments(List<TextLine> lines)
        {
            foreach (var line in lines.ToArray())
            {
                if (line.Text.IndexOf("derrotou", StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool before = String.Equals(line.Words[0].Text, "derrotou", StringComparison.OrdinalIgnoreCase);
                bool after = String.Equals(line.Words[line.Words.Count - 1].Text, "derrotou", StringComparison.OrdinalIgnoreCase);
                if (!before && !after) continue;
                Rectangle a = line.Bounds;
                TextLine left = null, right = null;
                foreach (var candidate in lines)
                {
                    if (candidate == line || candidate.Words.Count != 1) continue;
                    Rectangle b = candidate.Bounds;
                    int overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
                    int height = Math.Min(a.Height, b.Height);
                    if (overlap * 3 < height * 2 || Math.Max(a.Height, b.Height) > 2 * height) continue;
                    if (before && b.Right <= a.Left && a.Left - b.Right <= height + 2 &&
                        (left == null || left.Bounds.Right < b.Right)) left = candidate;
                    if (after && b.Left >= a.Right && b.Left - a.Right <= height + 2 &&
                        (right == null || right.Bounds.Left > b.Left)) right = candidate;
                }
                if (left != null)
                {
                    line.Text = left.Text + " " + line.Text;
                    line.Bounds = Rectangle.Union(line.Bounds, left.Bounds);
                    line.Words.InsertRange(0, left.Words);
                    lines.Remove(left);
                }
                if (right != null)
                {
                    line.Text += " " + right.Text;
                    line.Bounds = Rectangle.Union(line.Bounds, right.Bounds);
                    line.Words.AddRange(right.Words);
                    lines.Remove(right);
                }
            }
        }

        private static SoftwareBitmap Prepare(Bitmap original, Rectangle region, int w, int h, bool contrast)
        {
            int width = w + 2 * Margin, height = h + 2 * Margin;
            byte[] bytes = new byte[width * height * 4];
            using (var scaled = new Bitmap(width, height, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.Clear(Color.Black);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(original, new Rectangle(Margin, Margin, w, h), region, GraphicsUnit.Pixel);
                }
                var data = scaled.LockBits(new Rectangle(0, 0, width, height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try { Marshal.Copy(data.Scan0, bytes, 0, bytes.Length); }
                finally { scaled.UnlockBits(data); }
            }

            if (contrast)
            {
                // Letras coloridas no chat também precisam ficar legíveis em fundo escuro.
                for (int i = 0; i < bytes.Length; i += 4)
                {
                    int strongest = Math.Max(bytes[i], Math.Max(bytes[i + 1], bytes[i + 2]));
                    int level = 255 - Math.Min(255, Math.Max(0, (strongest - 85) * 3));
                    bytes[i] = bytes[i + 1] = bytes[i + 2] = (byte)level;
                }
            }
            using (var writer = new DataWriter())
            {
                writer.WriteBytes(bytes);
                return SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), BitmapPixelFormat.Bgra8,
                    width, height, BitmapAlphaMode.Ignore);
            }
        }
    }
}
