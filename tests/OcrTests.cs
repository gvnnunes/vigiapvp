using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using Vigia;

internal static class OcrTests
{
    [MTAThread]
    static void Main(string[] args)
    {
        var ocr = new ScreenText();
        Console.WriteLine(ocr.Status);
        if (!ocr.Ready) throw new Exception("O Windows precisa de um idioma de OCR instalado.");
        using (var test = new Bitmap(800, 600))
        using (var g = Graphics.FromImage(test))
        using (var font = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            g.Clear(Color.FromArgb(35, 38, 52));
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawString("Fulano derrotou ArrobaTodos", font, Brushes.White, 190, 80);
            g.DrawString("Deseja desativar Modo PvP ?", font, Brushes.Gold, 220, 255);
            g.DrawString("Sim", font, Brushes.White, 250, 292);
            g.DrawString("Não", font, Brushes.White, 365, 292);
            bool notice = false, dialog = false, button = false;
            foreach (bool contrast in new[] { false, true })
            {
                var lines = ocr.Read(test, new Rectangle(110, 40, 465, 320), 2.5, contrast);
                foreach (var line in lines)
                    Console.WriteLine("{0} {1}", line.Text, line.Bounds);
                notice |= lines.Any(l => l.Text.Contains("Fulano derrotou ArrobaTodos"));
                dialog |= lines.Any(l => l.Text.Contains("Deseja desativar Modo"));
                button |= lines.SelectMany(l => l.Words).Any(
                    w => w.Text == "Sim" && w.Bounds.Contains(263, 303));
            }
            if (!notice || !dialog || !button) throw new Exception("Falha no teste sintético. " + ocr.Status);
            if (ocr.Read(test, new Rectangle(800, 600, 32, 32), 2, false).Count != 0)
                throw new Exception("Recorte fora da imagem retornou texto.");
            g.Clear(Color.FromArgb(40, 52, 68));
            using (var small = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                float x = 290;
                g.DrawString("Fulano", small, Brushes.Cyan, x, 98);
                x += g.MeasureString("Fulano", small).Width;
                g.DrawString("derrotou", small, Brushes.White, x, 98);
                x += g.MeasureString("derrotou", small).Width;
                g.DrawString("ArrobaTodos", small, Brushes.OrangeRed, x, 98);
                var colored = ocr.Read(test, new Rectangle(0, 0, 800, 600), 2.5, false);
                if (!colored.Any(l => l.Text == "Fulano derrotou ArrobaTodos" && l.Words.Count == 3))
                    throw new Exception("Falha ao reconhecer o aviso com cores diferentes.");
            }
        }
        if (args.Length > 0)
        using (var panel = new Bitmap(args[0]))
        {
            bool recognized = false;
            foreach (bool contrast in new[] { false, true })
            {
                var lines = ocr.Read(panel, new Rectangle(0, 0, panel.Width, panel.Height), 3, contrast);
                foreach (var line in lines)
                    Console.WriteLine("{0} {1}", line.Text, line.Bounds);
                recognized |= lines.Any(l => l.Text.Contains("Desativar Modo"));
            }
            if (!recognized) throw new Exception("O texto do botão de desativar não foi reconhecido.");
        }
        Console.WriteLine("OCR OK.");
    }
}
