using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace Vigia
{
    internal static class VisionTests
    {
        static int failures;
        static void Check(bool ok, string description)
        {
            if (!ok) { Console.WriteLine("FALHA: " + description); failures++; }
        }

        static Bitmap Source(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var img = new Bitmap(stream)) return new Bitmap(img);
        }

        static void Paste(Bitmap canvas, Bitmap src, int x, int y, double s)
        {
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src, x, y, (int)Math.Round(src.Width*s), (int)Math.Round(src.Height*s));
            }
        }

        static void Scaled(Bitmap hud, Bitmap panel, double s)
        {
            using (var frame = new Bitmap(s <= 1.25 ? 800 : 1280, s <= 1.25 ? 600 : 1024))
            {
                Paste(frame, panel, 41, 15, s);
                Paste(frame, hud, frame.Width - 286, 266, s);
                var h = Vision.FindHud(frame);
                var p = Vision.FindPanel(frame);
                var d = Vision.FindDisable(frame, p);
                Console.WriteLine("{0} HUD={1}, Painel={2}, Desativar={3}", s, h, p, d);
                Check(h.Contains(frame.Width - 286 + (int)(96*s), 266 + (int)(43*s)), "ícone " + s);
                Check(Math.Abs(p.Width - 360*s) < 6, "painel " + s);
                Check(d.Contains(41 + (int)(192*s), 15 + (int)(414*s)), "desativar " + s);
            }
        }

        static void CheckCombat(Bitmap combat, Bitmap panel)
        {
            var p = Vision.FindPanel(combat);
            Check(Vision.InCombat(combat,p), "aviso de combate real");
            Check(!Vision.InCombat(panel,Vision.FindPanel(panel)), "modo já livre");
            Check(!Vision.InCombat(combat,Rectangle.Empty), "sem painel");
            Check(!Vision.InCombat(combat,new Rectangle(155,165,360,432)), "recorte parcial");
            using (var altered = new Bitmap(combat))
            {
                using(var g = Graphics.FromImage(altered))
                {
                    g.FillRectangle(Brushes.Black,248,359,33,20);
                    g.FillRectangle(Brushes.Black,238,407,25,17);
                    g.DrawString("1 s",SystemFonts.DefaultFont,Brushes.White,238,408);
                }
                Check(Vision.InCombat(altered,p), "contagem alterada");
                using(var g = Graphics.FromImage(altered))
                {
                    g.FillRectangle(Brushes.Black,65,360,210,20);
                    g.DrawString("Pedido guardado: desliga em 8 s",SystemFonts.DefaultFont,Brushes.Red,69,362);
                }
                Check(!Vision.InCombat(altered,p), "pedido guardado");
            }
            using (var altered = new Bitmap(combat))
            {
                // Aos dez segundos o rótulo pode ser centralizado alguns pixels à esquerda.
                using(var g = Graphics.FromImage(altered))
                {
                    g.FillRectangle(Brushes.Black,142,406,134,19);
                    g.DrawImage(combat,new Rectangle(147,408,87,16),new Rectangle(151,408,87,16),GraphicsUnit.Pixel);
                    g.DrawString("10 s",SystemFonts.DefaultFont,Brushes.Gray,235,408);
                }
                Check(Vision.InCombat(altered,p), "contagem de dois dígitos");
            }
            using (var altered = new Bitmap(combat))
            {
                using(var g = Graphics.FromImage(altered))
                    g.DrawImage(panel,new Rectangle(35,397,334,36),new Rectangle(25,396,334,36),GraphicsUnit.Pixel);
                Check(!Vision.InCombat(altered,p), "botão normal mesmo com aviso antigo");
                Check(!Vision.FindDisable(altered,p).IsEmpty, "botão liberado");
            }
            foreach(var s in new double[] { 1,.75,.8,.9,.95,1.05,1.1,1.125,1.2,1.25,1.33,1.5,1.75,2 })
            using(var frame = new Bitmap(1000,1000))
            {
                Paste(frame,combat,41,15,s);
                var box = Vision.FindPanel(frame);
                Check(Vision.InCombat(frame,box), "em combate "+s+" "+box);
                Check(Vision.FindDisable(frame,box).IsEmpty, "bloqueado "+s);
            }
            Console.WriteLine("Combate • painel {0}, falhas {1}", p, failures);
        }

        static int Main(string[] args)
        {
            using(var snow=new Bitmap(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(args[0]),"neve.png"))) {
                var swords=Vision.FindHud(snow);
                Check(swords.Contains(139,71) && Reading.ColorOf(snow,swords)==Ring.Red,"Vale Gallubia • espadas na neve");
            }
            using (var hud = Source("hud.png"))
            using (var panel = Source("panel.png"))
            using (var combat = Source("combat.png"))
            {
                CheckCombat(combat,panel);
                foreach(int dx in new[]{-9,9})
                using(var shifted=new Bitmap(panel)) {
                    using(var g=Graphics.FromImage(shifted)) {
                        g.FillRectangle(Brushes.Black,104,401,174,25);
                        g.DrawImage(panel,new Rectangle(124+dx,405,139,19),
                            new Rectangle(124,405,139,19),GraphicsUnit.Pixel);
                    }
                    var area=Vision.FindPanel(shifted);
                    Check(Vision.FindDisable(shifted,area).Contains(192,414),"texto deslocado "+dx);
                    using(var g=Graphics.FromImage(shifted)) g.FillRectangle(Brushes.Black,143+dx,406,23,17);
                    Check(Vision.FindDisable(shifted,area).IsEmpty,"texto deslocado sem o prefixo "+dx);
                }
                Check(Vision.FindPanel(hud).IsEmpty && Vision.FindHud(panel).IsEmpty, "ícones trocados");
                foreach (var s in new double[] { 1, .75, .8, .9, .95, 1.05, 1.1, 1.125,
                                                         1.2, 1.25, 1.33, 1.5, 1.75, 2 })
                    Scaled(hud, panel, s);
                using (var g = Graphics.FromImage(panel))
                    g.FillRectangle(Brushes.Black, 143, 406, 23, 17);
                Check(Vision.FindDisable(panel, Vision.FindPanel(panel)).IsEmpty, "prefixo apagado");
                using (var g = Graphics.FromImage(panel))
                {
                    g.FillRectangle(Brushes.Black, 112, 403, 159, 23);
                    g.DrawString("Ativar Modo PvP", SystemFonts.DefaultFont, Brushes.White, 144, 407);
                }
                for (int i = 0; i < panel.Width; i++) for (int j = 0; j < 75; j++)
                {
                    Color c = panel.GetPixel(i,j);
                    panel.SetPixel(i,j,Color.FromArgb(c.B * 4/5, c.G * 4/5, c.R * 4/5));
                }
                var inactive = Vision.FindPanel(panel);
                Check(inactive.Contains(192,414), "painel inativo");
                Check(Vision.FindDisable(panel, inactive).IsEmpty, "ativar");
                using (var empty = new Bitmap(1920, 1017, PixelFormat.Format32bppArgb))
                {
                    Check(Vision.FindPanel(empty).IsEmpty && Vision.FindHud(empty).IsEmpty, "frame preto");
                    using (var g = Graphics.FromImage(empty))
                    {
                        g.Clear(Color.Gray);
                        var r = new Random(8);
                        for (int i = 0; i < 800; i++)
                            g.DrawString("PvP! +1200 Guerrero Nome 12345", SystemFonts.DefaultFont,
                                (i%2 == 0 ? Brushes.Black : Brushes.White), r.Next(1900), r.Next(1010));
                    }
                    using (var g = Graphics.FromImage(hud))
                    {
                        g.FillEllipse(Brushes.Red, 55, 22, 19, 18);
                        g.DrawString("!", SystemFonts.DefaultFont, Brushes.White, 61, 23);
                    }
                    for (int i = 80; i < 112; i++) for (int j = 27; j < 59; j++)
                    {
                        Color c = hud.GetPixel(i,j);
                        hud.SetPixel(i, j, Color.FromArgb(c.B * 8/10, c.G * 8/10, c.R * 8/10));
                    }
                    Paste(empty, hud, 1704, 718, 1);
                    Check(Vision.FindHud(empty) == new Rectangle(1784,745,32,32), "HUD inativo com aviso");
                    Stopwatch sw = Stopwatch.StartNew();
                    for (int i = 0; i < 5; i++) Vision.FindHud(empty);
                    Console.WriteLine("HUD 1920x1017 {0} ms/frame", sw.ElapsedMilliseconds / 5.0);
                    sw.Restart();
                    for (int i = 0; i < 5; i++) Vision.FindPanel(empty);
                    Console.WriteLine("Sem painel 1920x1017 {0} ms/frame", sw.ElapsedMilliseconds / 5.0);
                }
            }
            return failures;
        }
    }
}
