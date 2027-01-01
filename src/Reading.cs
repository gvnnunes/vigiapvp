using System;
using System.Text;
using System.Drawing;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Vigia
{
    internal enum Ring { Unknown, Red, Blue }
    internal sealed class PanelInfo
    {
        public string Name="";
        public int? Deaths;
        public Rectangle Enable, Disable;
        public bool Inactive, Queued, InCombat;
        // Evidência só para exibição. Não autoriza cliques nem confirmação de pedidos.
        public Ring Display;
    }

    internal sealed class Reading
    {
        readonly ScreenText ocr;
        public Reading(ScreenText engine) { ocr=engine; }
        public static Point Center(Rectangle r) { return new Point(r.X+r.Width/2,r.Y+r.Height/2); }
        public static Rectangle Inside(Rectangle p,int x,int y,int width,int height)
        {
            double s=p.Width/360.0;
            return new Rectangle(p.Left+(int)Math.Round(x*s),p.Top+(int)Math.Round(y*s),
                (int)Math.Round(width*s),(int)Math.Round(height*s));
        }
        public static bool SameContent(Bitmap old, Rectangle r, Bitmap recent)
        {
            if(r.Width<4 || r.Height<4 || recent.Size!=r.Size) return false;
            int changed=0, n=0;
            for (int y=0;y<r.Height;y++)
            for (int x=0;x<r.Width;x+=2) {
                Color a=old.GetPixel(x+r.X,y+r.Y), b=recent.GetPixel(x,y);
                if (Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>105) changed++;
                n++;
            }
            return changed*6<n;
        }
        public static Ring ColorOf(Bitmap b,Rectangle hud)
        {
            if(hud.IsEmpty || !new Rectangle(Point.Empty,b.Size).Contains(hud)) return Ring.Unknown;
            Point middle=Center(hud);
            int red=0,blue=0;
            for(int x=hud.Left;x<hud.Right;x++)
            for(int y=hud.Top;y<hud.Bottom;y++) {
                double d=Math.Sqrt(Math.Pow(x-middle.X+.5,2)+Math.Pow(y-middle.Y+.5,2))/hud.Width;
                if(d<.41 || d>.51) continue;
                Color c=b.GetPixel(x,y);
                if(c.R>105 && c.R-c.B>35 && c.R-c.G>35) red++;
                if(c.B>110 && c.B-c.R>28 && c.G>c.R+10) blue++;
            }
            double threshold=hud.Width*hud.Width*.025;
            if(red>threshold && red>blue*2) return Ring.Red;
            if(blue>threshold && blue>red*2) return Ring.Blue;
            return Ring.Unknown;
        }
        public static Ring Resolve(Ring hud,PanelInfo info)
        {
            if(info==null) return hud;
            if(info.InCombat || !info.Disable.IsEmpty) return Ring.Red;
            if(info.Inactive || !info.Enable.IsEmpty) return Ring.Blue;
            return info.Display==Ring.Unknown ? hud : info.Display;
        }
        internal static string Words(string input)
        {
            string n=input.Normalize(NormalizationForm.FormD).ToLowerInvariant();
            var sb=new StringBuilder();
            foreach(char c in n)
                if (CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)
                    sb.Append(char.IsLetterOrDigit(c)?c:' ');
            return Regex.Replace(sb.ToString(),@"\s+"," ").Trim();
        }
        internal static bool ValidName(string name)
        {
            return !String.IsNullOrEmpty(name) && Regex.IsMatch(name,@"\A[\p{L}\p{N}_-]{2,25}\z");
        }
        internal static string GetName(IEnumerable<TextLine> lines,Rectangle p)
        {
            Rectangle box=Inside(p,118,80,222,22);
            var parts=lines.SelectMany(l=>l.Words)
                .Where(w=>box.Contains(Center(w.Bounds))).OrderBy(w=>w.Bounds.X).ToList();
            // Na escala de 360 px, o nome começa junto de x=126. Um símbolo
            // da margem pode vir separado ou já unido à primeira palavra pelo OCR.
            var start=Inside(p,124,80,11,22);
            if(parts.Count==0 || parts[0].Bounds.Left<start.Left || parts[0].Bounds.Left>=start.Right) return "";
            // Nomes com letras de caixa alternada às vezes viram dois fragmentos de OCR.
            for(int i=1;i<parts.Count;i++) {
                Rectangle a=parts[i-1].Bounds, b=parts[i].Bounds;
                if(b.Left-a.Right>p.Width*.018 || Math.Abs(Center(a).Y-Center(b).Y)>p.Width*.012)
                    return "";
            }
            string value=String.Concat(parts.Select(w=>w.Text));
            return ValidName(value) ? value : "";
        }
        internal static string ConfirmName(string panel,string strip,Func<string> retry)
        {
            // Só aceitar duas leituras concordantes. Sem consenso, o monitor
            // tenta outro quadro, sem adivinhar nem remover um prefixo legítimo.
            if(panel.Length>0 && String.Equals(panel,strip,StringComparison.OrdinalIgnoreCase)) return panel;
            if(panel.Length==0 && strip.Length==0) return "";
            string contrast=retry();
            if(contrast.Length>0 && String.Equals(contrast,strip,StringComparison.OrdinalIgnoreCase)) return strip;
            if(contrast.Length>0 && String.Equals(contrast,panel,StringComparison.OrdinalIgnoreCase)) return panel;
            return "";
        }
        string ReadName(Bitmap frame, Rectangle p,List<TextLine> lines)
        {
            var strip=Inside(p,123,78,224,26);
            string panel=GetName(lines,p);
            string isolated=GetName(ocr.Read(frame,strip,1440.0/p.Width,false),p);
            return ConfirmName(panel,isolated,()=>GetName(ocr.Read(frame,strip,1800.0/p.Width,true),p));
        }
        static string TextIn(IEnumerable<TextLine> lines,Rectangle area)
        {
            var parts=lines.SelectMany(l=>l.Words).Where(w=>area.Contains(Center(w.Bounds)))
                .OrderBy(w=>w.Bounds.Left).Select(w=>w.Text);
            return Words(String.Join(" ",parts)).Replace(" ","");
        }
        static Ring Badge(string text)
        {
            // "inativo" contém "ativo". O sufixo inteiro deve concordar com o selo.
            if(text.EndsWith("modopvpinativo",StringComparison.Ordinal)) return Ring.Blue;
            if(text.EndsWith("modopvpativo",StringComparison.Ordinal)) return Ring.Red;
            return Ring.Unknown;
        }
        Ring DisplayState(Bitmap frame,Rectangle p,List<TextLine> lines)
        {
            Rectangle seal=Inside(p,119,142,196,27);
            Ring state=Badge(TextIn(lines,seal));
            if(state!=Ring.Unknown) return state;
            // As letras vermelhas no selo sobre fundo escuro podem sumir na leitura geral.
            foreach(bool contrast in new[]{true,false}) {
                var crop=ocr.Read(frame,seal,(contrast?1800.0:1440.0)/p.Width,contrast);
                state=Badge(TextIn(crop,seal));
                if(state!=Ring.Unknown) return state;
            }
            string label=TextIn(lines,Inside(p,18,382,324,36));
            if(Regex.IsMatch(label,@"^[ocqi0]?desativarmodopvp$")) return Ring.Red;
            if(Regex.IsMatch(label,@"^[ocqi0]?ativarmodopvp$")) return Ring.Blue;
            return Ring.Unknown;
        }
        static void ReadAlerts(PanelInfo info,Rectangle p,IEnumerable<TextLine> lines)
        {
            foreach(var l in lines) {
                if(l.Bounds.Top<p.Y+p.Height*.78) continue;
                string label=Words(l.Text);
                if (label.Contains("desliga ao sair de combate") || label.Contains("aguardando o servidor")
                    || label.Contains("pedido guardado") || label.Contains("pedido enviado")) info.Queued=true;
                if (label.Contains("em combate pvp") || label.Contains("pode desligar em")
                    || Regex.IsMatch(label,@"\bdesativar em \d")) info.InCombat=true;
            }
        }

        // Após o combate, se o modelo reconhece o botão inteiro, reler só o nome
        // e a área de avisos. Uma leitura incompleta volta à análise do painel.
        internal PanelInfo AfterCombat(Bitmap frame,Rectangle p)
        {
            var button=Vision.FindDisable(frame,p);
            if(button.IsEmpty || !new Rectangle(Point.Empty,frame.Size).Contains(p)) return Panel(frame,p);
            var nameArea=Inside(p,118,77,230,28);
            var name=ReadName(frame,p,ocr.Read(frame,nameArea,1080.0/p.Width,false));
            if(name.Length==0) return Panel(frame,p);
            var lines=ocr.Read(frame,Inside(p,10,332,340,92),1080.0/p.Width,false);
            if(lines.Count==0) return Panel(frame,p);
            var info=new PanelInfo {Name=name};
            ReadAlerts(info,p,lines);
            info.InCombat=!info.Queued && (info.InCombat || Vision.InCombat(frame,p));
            if(!info.InCombat && !info.Queued) info.Disable=button;
            return info;
        }
        public PanelInfo Panel(Bitmap frame, Rectangle p)
        {
            var info=new PanelInfo();
            if (p.IsEmpty || !new Rectangle(Point.Empty,frame.Size).Contains(p)) return info;
            var lines=ocr.Read(frame,p,1080.0/p.Width,false);
            info.Name=ReadName(frame,p,lines);
            int? count=Counter.Read(frame,p);
            Rectangle digits=Inside(p,234,206,88,25);
            int? fromOcr=null;
            foreach(TextLine l in lines) foreach(TextLine word in l.Words) {
                int n;
                if(digits.Contains(Center(word.Bounds)) && word.Bounds.Left<p.X+p.Width*.70 &&
                    Int32.TryParse(word.Text,NumberStyles.None,CultureInfo.InvariantCulture,out n) && n<=9999)
                    fromOcr=n;
            }
            if (!count.HasValue && !fromOcr.HasValue) {
                foreach (var l in ocr.Read(frame,digits,4,true)) {
                    int n;
                    if(Int32.TryParse(l.Text.Trim(), NumberStyles.None,CultureInfo.InvariantCulture,out n)
                        && n<=9999) fromOcr=n;
                }
            }
            if (!count.HasValue || !fromOcr.HasValue || count==fromOcr)
                info.Deaths=count ?? fromOcr;
            ReadAlerts(info,p,lines);
            // Um pedido já guardado pelo servidor não precisa de um segundo clique.
            info.InCombat=!info.Queued && (info.InCombat || Vision.InCombat(frame,p));
            if(info.InCombat) return info;
            if(!info.Queued) {
                info.Disable=Vision.FindDisable(frame,p);
                if(info.Disable.IsEmpty) {
                    ReadButton(frame,p,lines,info);
                    info.Inactive=!info.Enable.IsEmpty;
                }
            }
            if(info.Enable.IsEmpty && info.Disable.IsEmpty)
                info.Display=DisplayState(frame,p,lines);
            return info;
        }

        // O ícone de energia pode ser lido como uma única letra. A palavra "Ativar"
        // precisa iniciar o rótulo inteiro, nunca ser o fim de "Desativar".
        internal static int ReadAction(IEnumerable<TextLine> lines,Rectangle p,out bool hasPrefix)
        {
            bool exact;
            return ReadAction(lines,p,out hasPrefix,out exact);
        }
        static int ReadAction(IEnumerable<TextLine> lines,Rectangle p,out bool hasPrefix,out bool exact)
        {
            Rectangle band=Inside(p,18,382,324,36);
            Rectangle middle=Inside(p,158,390,48,22);
            var text=lines.Where(l=>band.Contains(Center(l.Bounds)))
                          .OrderBy(l=>l.Bounds.Left).ToList();
            string words=Words(String.Join(" ",text.Select(l=>l.Text)));
            string label=words.Replace(" ","");
            exact=false;
            hasPrefix=label.Contains("desativar");
            if(text.Count==0) return 0;
            // O Windows pode separar o ícone, o verbo e o restante em blocos.
            // A linha inteira precisa estar centralizada, próxima e alinhada.
            Rectangle bounds=text[0].Bounds;
            foreach(var part in text.Skip(1)) {
                if(part.Bounds.Left-bounds.Right>p.Width*.045 ||
                    Math.Abs(Center(part.Bounds).Y-Center(bounds).Y)>p.Width*.015) return 0;
                bounds=Rectangle.Union(bounds,part.Bounds);
            }
            if(!middle.Contains(Center(bounds))) return 0;
            if(Regex.IsMatch(label,@"^[ocqi0]?desativarmodopvp$")) return -1;
            exact=text.Any(l=>middle.Contains(Center(l.Bounds))) &&
                Regex.IsMatch(words,@"^(?:[ocqi0] )?ativar ?modo ?pvp$");
            return Regex.IsMatch(label,@"^[ocqi0]?ativarmodopvp$")?1:0;
        }
        internal static int ButtonAction(Rectangle p,Func<int,IEnumerable<TextLine>> read)
        {
            int on=0,off=0;
            bool anyPrefix=false,clear=false;
            // Como na 1.0.9, basta um rótulo exato nas três primeiras leituras
            // sem sinal de "Desativar". Para fragmentos e zoom extra, exigir duas.
            for(int i=0;i<5;i++) {
                bool prefix,exact;
                int action=ReadAction(read(i),p,out prefix,out exact);
                anyPrefix|=prefix;
                if(i<3 && exact) clear=true;
                if(action>0) on++;
                if(action<0) off++;
                if(on>0 && anyPrefix) return 0;
                if(i<2) continue;
                if(off>=2) return -1;
                if(clear || on>=2) return 1;
            }
            return 0;
        }
        void ReadButton(Bitmap frame,Rectangle p,List<TextLine> panelLines,PanelInfo info)
        {
            int action=ButtonAction(p,i=>{
                if(i==0) return panelLines;
                var area=i==4?Inside(p,60,387,240,27):Inside(p,18,382,324,36);
                double zoom=i==4?1800.0:i==3?1980.0:1440.0;
                return ocr.Read(frame,area,zoom/p.Width,i==2 || i==4);
            });
            Rectangle button=Inside(p,12,380,336,40);
            if(action<0) info.Disable=button;
            else if(action>0) info.Enable=button;
        }

        // Um nome no grupo, um abate do próprio personagem ou uma frase no chat não são uma morte.
        static readonly Regex Kill = new Regex(
            @"^\s*(?:(?:\[?\d{1,2}:\d{2}(?::\d{2})?\]?)\s*)?(?:\[?pvp\]?\s*[>•\-]?\s*)?([\p{L}\p{N}_-]{2,25})\s+derrotou\s+([\p{L}\p{N}_-]{2,25})\s*[!.]?\s*$",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        public static string Notice(string line)
        {
            Match m=Kill.Match(line);
            return m.Success ? (m.Groups[1].Value+">"+m.Groups[2].Value).ToUpperInvariant() : null;
        }
        public HashSet<string> Notices(Bitmap frame, bool thorough)
        {
            var seen=new HashSet<string>();
            int w=frame.Width,h=frame.Height;
            // Chat centralizado à esquerda das poções, alertas sobre o HUD e no topo.
            var areas=new List<Rectangle> {
                new Rectangle(Math.Max(0,w/2-445),h-315,430,300),
                new Rectangle(w/2-380,0,760,225)
            };
            if(thorough) {
                areas.Add(new Rectangle(Math.Max(0,w-610),0,610,Math.Min(560,h)));
                areas.Add(new Rectangle(0,Math.Max(0,h-385),Math.Min(550,w),385));
            }
            foreach(Rectangle box in areas) {
                foreach(var line in ocr.Read(frame,box,2.4,false)) {
                    string entry=Notice(line.Text);
                    if(entry!=null) seen.Add(entry);
                }
            }
            return seen;
        }

        public static Rectangle Confirmation(List<TextLine> lines, Size size, bool enable=false)
        {
            string expected=enable?@"^deseja ativar (?:o )?modo pvp$":@"^deseja desativar (?:o )?modo pvp$";
            foreach (var line in lines) {
                string question=Words(line.Text);
                if(!Regex.IsMatch(question,expected)) continue;
                Point p=Center(line.Bounds);
                if (Math.Abs(p.X-size.Width/2)>Math.Min(265,size.Width*.32)
                    || Math.Abs(p.Y-size.Height/2)>Math.Min(190,size.Height*.32)) continue;
                var choices=lines.SelectMany(l=>l.Words).Where(z=>
                    z.Bounds.Top>=line.Bounds.Bottom-2 && z.Bounds.Top-line.Bounds.Bottom<155 &&
                    Math.Abs(Center(z.Bounds).X-p.X)<210).ToList();
                var yes=choices.Where(z=>Regex.IsMatch(Words(z.Text),@"^(sim|confirmar|ok|yes)$")).ToList();
                if (yes.Count!=1) continue;
                var confirm=yes[0].Bounds;
                if (choices.Any(z=>Regex.IsMatch(Words(z.Text),@"^(nao|cancelar|no)$") &&
                    Math.Abs(Center(z.Bounds).Y-Center(confirm).Y)<15 &&
                    Math.Abs(Center(z.Bounds).X-Center(confirm).X)>30)) return confirm;
            }
            return Rectangle.Empty;
        }
        public Rectangle FindYes(Bitmap frame,bool enable=false)
        {
            var area=new Rectangle(frame.Width/2-375,frame.Height/2-240,750,480);
            foreach(bool contrast in new[]{false,true}) {
                var candidate=Confirmation(ocr.Read(frame,area,2.5,contrast),frame.Size,enable);
                if(!candidate.IsEmpty) return candidate;
            }
            return Rectangle.Empty;
        }
    }
}
