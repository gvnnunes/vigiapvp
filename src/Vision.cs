using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Vigia
{
    // Referências na escala das capturas. As coordenadas sempre pertencem à área cliente.
    internal static class Vision
    {
        private static readonly Gray Hud = Resource("hud.png");
        private static readonly Gray Panel = Resource("panel.png");
        private static readonly Gray Combat = Resource("combat.png",true);
        private static readonly Gray MapSymbols = DrawMapSymbols();
        private static readonly Scale[] Scales = CreateScales();

        // Modelos geométricos do marcador e do X. O cenário e o nome da região variam.
        private static Gray DrawMapSymbols()
        {
            using (var symbols = new Bitmap(48, 32))
            {
                using (var g = Graphics.FromImage(symbols))
                using (var pen = new Pen(Color.White, 1.35f))
                {
                    g.Clear(Color.Black);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillPolygon(Brushes.White, new[] {new Point(12,15),new Point(19,15),new Point(16,22)});
                    g.FillEllipse(Brushes.White, 11.5f, 10, 8, 8);
                    g.FillEllipse(Brushes.Black, 14, 12.5f, 3, 3);
                    g.DrawLine(pen, 33, 13, 38, 18);
                    g.DrawLine(pen, 33, 18, 38, 13);
                }
                return new Gray(symbols);
            }
        }

        private static Gray Resource(string name, bool peak=false)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new InvalidDataException("Imagem ausente: " + name);
                using (Bitmap b = new Bitmap(s)) return new Gray(b,peak);
            }
        }

        private sealed class Gray
        {
            internal readonly byte[] Values;
            internal readonly int Width, Height;

            internal Gray(Bitmap b, bool peak=false)
            {
                Width = b.Width;
                Height = b.Height;
                Values = new byte[Width * Height];
                BitmapData data = b.LockBits(new Rectangle(0, 0, Width, Height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try
                {
                    byte[] row = new byte[Width * 4];
                    int k = 0;
                    for (int y = 0; y < Height; y++)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                        for (int i = 0; i < row.Length; i += 4)
                            Values[k++] = peak ? Math.Max(row[i],Math.Max(row[i+1],row[i+2])) :
                                (byte)((row[i] + row[i+1] * 2 + row[i+2]) >> 2);
                    }
                }
                finally { b.UnlockBits(data); }
            }

            internal byte Interpolate(double x, double y)
            {
                int i = (int)y * Width + (int)x;
                double dx = x - (int)x, dy = y - (int)y;
                return (byte)((Values[i] * (1 - dx) + Values[i+1] * dx) * (1 - dy)
                    + (Values[i+Width] * (1 - dx) + Values[i+Width+1] * dx) * dy);
            }
        }

        private static int Round(double d) { return (int)Math.Round(d); }

        private sealed class Patch
        {
            private readonly byte[] pattern;
            private readonly int w, h, sum;
            private readonly double variance;

            internal Patch(Gray src, int x, int y, int width, int height, double s)
            {
                w = Round(width * s);
                h = Round(height * s);
                pattern = new byte[w * h];
                int n = 0, squares = 0;
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                    {
                        byte p = src.Interpolate(x + (i + .5) * width / w - .5,
                                                 y + (j + .5) * height / h - .5);
                        pattern[n++] = p;
                        sum += p;
                        squares += p * p;
                    }
                variance = squares - (double)sum * sum / n;
            }

            // Correlação normalizada. Preserva o desenho com mudanças de luminosidade.
            internal double Score(Gray frame, int cx, int cy)
            {
                int x = cx - w/2, y = cy - h/2;
                if (x < 0 || y < 0 || x+w > frame.Width || y+h > frame.Height) return 0;
                int total = 0, squares = 0, product = 0, n = 0;
                for (int j = 0; j < h; j++)
                {
                    int offset = (y+j) * frame.Width + x;
                    for (int i = 0; i < w; i++)
                    {
                        int p = frame.Values[offset+i];
                        total += p;
                        squares += p*p;
                        product += p*pattern[n++];
                    }
                }
                double energy = squares - (double)total * total / n;
                if (energy < 14 * 14 * n) return 0;
                return (product - (double)total * sum / n) / Math.Sqrt(variance * energy);
            }

            internal double Best(Gray frame, int cx, int cy, int dx, int dy, out Point center)
            {
                center = new Point(cx, cy);
                double best = Score(frame, cx, cy);
                if (best > .99) return best;
                for (int y = cy-dy; y <= cy+dy; y++)
                    for (int x = cx-dx; x <= cx+dx; x++)
                    {
                        double score = Score(frame, x, y);
                        if (score > best)
                        {
                            center = new Point(x, y);
                            best = score;
                        }
                    }
                return best;
            }
        }

        private sealed class Scale
        {
            internal readonly double S;
            internal readonly Patch HudIcon, Horn, PanelIcon, Title, Close, MapPin, MapClose;
            internal readonly int X, Y, Other, Above, Below;
            internal Scale(double s)
            {
                S = s;
                HudIcon = new Patch(Hud, 85, 32, 22, 22, s);
                Horn = new Patch(Hud, 42, 33, 22, 22, s);
                PanelIcon = new Patch(Panel, 33, 32, 22, 22, s);
                Title = new Patch(Panel, 75, 40, 80, 18, s);
                Close = new Patch(Panel, 333, 28, 30, 30, s);
                MapPin = new Patch(MapSymbols, 5, 5, 22, 22, s);
                MapClose = new Patch(MapSymbols, 29, 9, 14, 14, s);
                // Da guarda da espada esquerda até o centro e a outra guarda.
                X = Round(5*s);
                Y = Round(4*s);
                Other = Round(10*s);
                Above = Round(10*s);
                Below = Round(6*s);
            }
        }

        private static Scale[] CreateScales()
        {
            double[] steps = { 1, 1.25, 1.5, 2, .75, .80, .85, .90, .95, 1.05, 1.10,
                1.15, 1.20, 1.30, 1.35, 1.40, 1.45, 1.55, 1.60, 1.65, 1.70, 1.75,
                1.80, 1.85, 1.90, 1.95 };
            return Array.ConvertAll(steps, delegate(double s) { return new Scale(s); });
        }

        public static Rectangle FindHud(Bitmap image)
        {
            // O HUD padrão fica junto do canto inferior direito em janelas de tamanhos diferentes.
            if (image != null && image.Width >= 200 && image.Height >= 288)
            {
                Rectangle corner = new Rectangle(image.Width-200, image.Height-288, 120, 72);
                using (Bitmap crop = image.Clone(corner, PixelFormat.Format32bppRgb))
                {
                    Gray frame = new Gray(crop);
                    Scale normal = Scales[0];
                    if (normal.HudIcon.Score(frame, 80, 32) >= .68 &&
                        normal.Horn.Score(frame, 37, 33) >= .62)
                        return new Rectangle(image.Width-136, image.Height-272, 32, 32);
                    Rectangle found = Locate(crop, false);
                    if (!found.IsEmpty)
                    {
                        found.Offset(corner.Location);
                        return found;
                    }
                }
            }
            return Locate(image, false);
        }
        public static Rectangle FindPanel(Bitmap image) { return Locate(image, true); }

        public static bool IsMapExpanded(Bitmap image)
        {
            if (image == null || image.Width < 250 || image.Height < 285) return false;
            // Cabeçalho do mapa de Midgard, ancorado no canto inferior direito.
            // Somente a região que pode conter o cabeçalho nas escalas de 75% a 200%.
            int left = Math.Max(0, image.Width-690), top = Math.Max(0, image.Height-800);
            var area = new Rectangle(left,top,image.Width-left,image.Height-220-top);
            Gray frame;
            using (var crop = image.Clone(area,PixelFormat.Format32bppRgb)) frame = new Gray(crop);
            foreach (Scale scale in Scales)
            {
                double s = scale.S;
                int px = frame.Width-Round(315*s), py = image.Height-top-Round(364*s);
                if (px < 0 || py < 0) continue;
                // A grade de escalas tem passo de 5%. Tolerar o arredondamento
                // da posição e refinar a distância pelo X à direita do marcador.
                for (int y = Math.Max(Round(16*s),py-12); y <= py+12; y++)
                for (int x = Math.Max(0,px-12); x <= px+12; x++)
                {
                    if (frame.Values[(y+Round(2*s))*frame.Width+x] < 100 ||
                        scale.MapPin.Score(frame,x,y) < .66) continue;
                    Point close;
                    if (scale.MapClose.Best(frame,x+Round(284*s),y,10,2,out close) < .60) continue;
                    if (MapHeader(frame,x,y,(close.X-x)/284.0)) return true;
                }
            }
            return false;
        }

        private static bool MapHeader(Gray frame, int x, int y, double s)
        {
            // Letras claras do título acima do nome da região e linha horizontal
            // que separa o cabeçalho do mapa. Os dois símbolos sozinhos não bastam.
            int w = frame.Width, letters = 0;
            for (int i = x+Round(42*s); i < x+Round(175*s); i++)
                for (int j = y-Round(14*s); j <= y-Round(5*s); j++)
                    if (frame.Values[j*w+i] >= 108) { letters++; break; }
            if (letters < 25*s) return false;
            int line = y+Round(24*s);
            for (int j = line-2; j <= line+2; j++)
            {
                int hits = 0;
                for (int k = 0; k < 16; k++)
                {
                    int i = j*w+x+Round(k*18*s);
                    if (frame.Values[i] > frame.Values[i-4*w]+30 &&
                        frame.Values[i] > frame.Values[i+4*w]+30) hits++;
                }
                if (hits >= 13) return true;
            }
            return false;
        }

        private static Rectangle Locate(Bitmap image, bool panel)
        {
            if (image == null || image.Width < 48 || image.Height < 25) return Rectangle.Empty;
            Gray frame = new Gray(image);
            byte[] values = frame.Values;
            int w = frame.Width;
            Rectangle result = Rectangle.Empty;
            double quality = 0;
            // A guarda aparece como uma faixa clara sobre fundo escuro. Filtrá-la
            // uma vez por linha evita varrer a imagem inteira para cada escala.
            int[] candidates = new int[w];
            for (int y = 13; y < frame.Height - 7; y++)
            {
                int count = 0;
                for (int x = 18, i = y*w+x; x < w-12; x++, i++)
                {
                    if (values[i] >= 114 && (values[i-1] > 93 || values[i+1] > 93)
                        && (values[i+6*w] < 92 || values[i+7*w] < 92))
                        candidates[count++] = x;
                }
                if (count == 0) continue;
                foreach (Scale scale in Scales)
                {
                    double s = scale.S;
                    if (y < Round((panel ? 30 : 17)*s) || y >= frame.Height - Round((panel ? 24 : 9)*s))
                        continue;
                    int left = panel ? Round(24*s) : Round(49*s);
                    int right = w - Round((panel ? 95 : 17)*s);
                    int below = scale.Below*w, above = scale.X - scale.Above*w;
                    int side = Round(6*s), tip = Round(11*s)*w, middle = scale.X - Round(12*s)*w;
                    int leftTip = -Round(2*s) - tip, rightTip = Round(11*s) - tip;
                    int outer = scale.Other + side;
                    Patch icon = panel ? scale.PanelIcon : scale.HudIcon;
                    for (int i = 0; i < count; i++)
                    {
                        int x = candidates[i], k = y*w+x;
                        if (x < left || x >= right || values[k+below] > 91 ||
                            values[k+scale.Other] < 96 || values[k+above] > 91 ||
                            values[k+scale.Other+below] > 91 || values[k-side] > 91 ||
                            values[k+outer] > 91 || values[k+middle] > 91 ||
                            (values[k+leftTip] < 93 && values[k+rightTip] < 93)) continue;
                        int cx = x + scale.X, cy = y - scale.Y;
                        double a = icon.Score(frame, cx, cy);
                        if (a < .63 || a + 1 < quality) continue;
                        Point mark;
                        double b = panel
                            ? scale.Title.Best(frame, cx+Round(71*s), cy+Round(6*s), 3, 2, out mark)
                            : scale.Horn.Best(frame, cx-Round(43*s), cy+Round(s), 3, 2, out mark);
                        if (b < .64 || a+b <= quality) continue;
                        if (panel)
                        {
                            // O X à direita, quando visível, refina a escala do painel.
                            Point close;
                            double c = scale.Close.Best(frame, cx+Round(304*s), cy, 10, 3, out close);
                            double size = c >= .71 ? (close.X - cx) / 304.0 : s;
                            result = new Rectangle(cx-Round(32*size), cy-Round(29*size),
                                                   Round(360*size), Round(432*size));
                        }
                        else
                        {
                            result = new Rectangle(cx-Round(16*s), cy-Round(16*s),
                                                   Round(32*s), Round(32*s));
                        }
                        quality = a+b;
                        if (quality > 1.96) return result;
                    }
                }
            }
            return result;
        }

        public static bool InCombat(Bitmap image, Rectangle panel)
        {
            if (image == null || panel.Width < 252 || panel.Width > 738 ||
                Math.Abs(panel.Height - panel.Width * 1.2) > 4) return false;
            double s = panel.Width / 360.0;
            Rectangle area = new Rectangle(panel.X+Round(30*s),panel.Y+Round(337*s),
                                           Round(209*s),Round(85*s));
            if (!new Rectangle(Point.Empty,image.Size).Contains(area)) return false;
            Gray local;
            // O canal mais intenso preserva a escrita vermelha sobre o fundo escuro.
            using (Bitmap crop = image.Clone(area,PixelFormat.Format32bppRgb)) local = new Gray(crop,true);
            // Somente os trechos fixos "Em combate PvP" e "Desativar em".
            // Os dígitos e o círculo do relógio ficam fora dos dois modelos.
            var notice = new Patch(Combat, 69, 363, 88, 14, s);
            var locked = new Patch(Combat, 165, 409, 72, 14, s);
            Point mark;
            if (notice.Best(local,Round(61*s),Round(18*s),5,6,out mark)<.65) return false;
            return locked.Best(local,mark.X+Round(88*s),mark.Y+Round(46*s),Round(8*s)+2,3,out mark)>=.65;
        }

        public static Rectangle FindDisable(Bitmap image, Rectangle panel)
        {
            if (image == null || panel.Width < 252 || panel.Width > 738 ||
                Math.Abs(panel.Height - panel.Width * 1.2) > 4) return Rectangle.Empty;
            double s = panel.Width / 360.0;
            int cx = panel.X + Round(180*s), cy = panel.Y + Round(401*s);
            Rectangle area = new Rectangle(cx-Round(95*s), cy-Round(31*s),
                                           Round(190*s), Round(62*s));
            if (!new Rectangle(Point.Empty, image.Size).Contains(area)) return Rectangle.Empty;
            Gray local;
            using (Bitmap crop = image.Clone(area, PixelFormat.Format32bppRgb)) local = new Gray(crop);
            // Validar o prefixo "Des" de modo independente do resto do texto.
            // "Ativar Modo PvP" compartilha os últimos caracteres.
            Patch prefix = new Patch(Panel, 144, 408, 22, 14, s);
            Patch label = new Patch(Panel, 144, 408, 112, 14, s);
            int x0 = cx - area.Left - Round(37*s);
            int y0 = cy - area.Top;
            Point p;
            // O texto pode ficar alguns pixels fora do centro durante o redesenho.
            // Ampliar a busca sem reduzir a confiança exigida nos dois modelos.
            double score = prefix.Best(local, x0, y0, Math.Max(6,Round(11*s)), Math.Max(7,Round(7*s)), out p);
            if (score < .75) return Rectangle.Empty;
            Point text;
            if (label.Best(local, p.X+Round(45*s), p.Y, 1, 1, out text) < .73)
                return Rectangle.Empty;
            Rectangle button = new Rectangle(area.Left+text.X-Round(176*s), area.Top+text.Y-Round(21*s),
                                             Round(336*s), Round(40*s));
            return new Rectangle(Point.Empty, image.Size).Contains(button) ? button : Rectangle.Empty;
        }
    }
}
