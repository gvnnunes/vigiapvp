using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;

namespace Vigia
{
    internal static class ReadingTests
    {
        static int cases;
        static void Check(bool ok,string text)
        {
            if(!ok) throw new Exception("Falha na leitura de "+text);
            cases++;
        }
        static void TestActionLabels()
        {
            var panel=new Rectangle(120,96,360,432);
            bool prefix;
            var label=new TextLine { Bounds=Reading.Inside(panel,121,394,118,14) };
            var lines=new List<TextLine>{label};
            foreach(string value in new[]{"Ativar Modo PvP","oAtivar Modo PvP","Q AtivarModoPvP","⏻ Ativar Modo PvP"}) {
                label.Text=value;
                Check(Reading.ReadAction(lines,panel,out prefix)==1 && !prefix,"ativação com ícone • "+value);
            }
            foreach(string value in new[]{"Desativar Modo PvP","oDes ativar Modo PvP","DES ATIVAR MODO PVP"}) {
                label.Text=value;
                Check(Reading.ReadAction(lines,panel,out prefix)!=1 && prefix,"não inverter o verbo • "+value);
            }
            foreach(string value in new[]{"Ativar Modo PvP em 8 s","Ativar Modo PvE","Modo PvP inativo",
                "Ativar Modo PvP 5","Reativar Modo PvP","Ativar"}) {
                label.Text=value;
                Check(Reading.ReadAction(lines,panel,out prefix)==0,"rejeitar texto ambíguo • "+value);
            }
            label.Text="Ativar Modo";
            label.Bounds=Reading.Inside(panel,110,394,80,14);
            var end=new TextLine {Text="PvP",Bounds=Reading.Inside(panel,195,395,38,14)};
            lines.Insert(0,end);
            Check(Reading.ReadAction(lines,panel,out prefix)==1,"blocos alinhados com centro conjunto");
            end.Bounds=Reading.Inside(panel,195,404,38,14);
            Check(Reading.ReadAction(lines,panel,out prefix)==0,"não juntar linhas diferentes");
            end.Bounds=Reading.Inside(panel,222,394,38,14);
            Check(Reading.ReadAction(lines,panel,out prefix)==0,"não juntar blocos distantes");
            lines.Remove(end);
            label.Text="Ativar Modo PvP";
            label.Bounds=Reading.Inside(panel,35,394,118,14);
            Check(Reading.ReadAction(lines,panel,out prefix)==0,"rótulo fora do centro do botão");
            label.Bounds=Reading.Inside(panel,121,394,118,14);
            int reads=0;
            Func<string[],int> decide=values=>Reading.ButtonAction(panel,i=>{
                reads++;
                label.Text=values[i];
                return lines;
            });
            const string on="Ativar Modo PvP", off="Desativar Modo PvP";
            Check(decide(new[]{"",on,""})==1 && reads==3,"rótulo exato da 1.0.9 sem leituras extras");
            Check(decide(new[]{on,"","Des Ativar Modo PvP"})==0,"prefixo em outro recorte bloqueia ativação");
            Check(decide(new[]{"",off,"",off})==-1,"desligar somente com duas leituras concordantes");
            Check(decide(new[]{"oAtivar Modo PvP","","","",""})==0,"ícone unido isolado é ambíguo");
            Check(decide(new[]{"","","",on,on})==1,"últimos recortes concordam");
        }
        static void TestPowerIcon(Reading reader,Bitmap source)
        {
            foreach(var verb in new[]{"Ativar","Desativar"})
            using(var image=new Bitmap(source)) {
                using(var g=Graphics.FromImage(image))
                using(var font=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var background=new SolidBrush(Color.FromArgb(20,25,36)))
                using(var pen=new Pen(Color.AliceBlue,1.4f))
                using(var fmt=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}) {
                    g.FillRectangle(background,37,397,308,31);
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    string text=verb+" Modo PvP";
                    g.DrawString(text,font,Brushes.AliceBlue,new PointF(199,414),fmt);
                    int x=198-(int)(g.MeasureString(text,font).Width/2)-10;
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.DrawArc(pen,x,410,9,9,-60,300);
                    g.DrawLine(pen,x+4.5f,409,x+4.5f,414);
                }
                foreach(var scale in new[]{.8,1,1.25,1.5})
                using(var snap=new Bitmap((int)(image.Width*scale),(int)(image.Height*scale))) {
                    using(var g=Graphics.FromImage(snap)) {
                        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(image,new Rectangle(Point.Empty,snap.Size));
                    }
                    var p=new Rectangle((int)(12*scale),(int)(14*scale),(int)(360*scale),(int)(432*scale));
                    var info=reader.Panel(snap,p);
                    Check(verb=="Ativar"?!info.Enable.IsEmpty && info.Disable.IsEmpty:info.Enable.IsEmpty,
                        "botão com ícone de energia • "+verb+" • "+scale);
                }
            }
        }
        static void TestNames(Reading reader,Bitmap source,Rectangle panel)
        {
            const string shortName="VILANEVE",longName="XVILANEVE";
            Check(Reading.ConfirmName(longName,shortName,()=>shortName)==shortName,
                "recortes concordam, painel inclui símbolo");
            Check(Reading.ConfirmName(shortName,longName,()=>longName)==longName,
                "X legítimo mantido quando confirmado");
            Check(Reading.ConfirmName(longName,shortName,()=>"")=="" &&
                Reading.ConfirmName(shortName,longName,()=>"NILANEVE")=="",
                "divergência sem confirmação não identifica o personagem");
            Check(Reading.ConfirmName("",shortName,()=>"")=="","uma leitura isolada não basta");
            Check(Reading.ConfirmName(shortName,shortName,()=>{throw new Exception();})==shortName,
                "evitar terceira passagem quando o recorte confirma o nome");

            var a=new TextLine { Text="VILA",Bounds=Reading.Inside(panel,126,85,32,13) };
            var b=new TextLine { Text="NEVE",Bounds=Reading.Inside(panel,160,85,34,13) };
            var line=new TextLine { Words=new List<TextLine>{a,b} };
            Check(Reading.GetName(new[]{line},panel)==shortName,"fragmentos próximos do mesmo nome");
            line.Words.Insert(0,new TextLine {Text="X",Bounds=Reading.Inside(panel,116,85,8,11)});
            Check(Reading.GetName(new[]{line},panel)=="","símbolo separado antes do nome");
            line.Words.RemoveAt(0);
            b.Bounds=Reading.Inside(panel,180,85,34,13);
            Check(Reading.GetName(new[]{line},panel)=="","fragmentos distantes");

            foreach(string name in new[]{shortName,longName})
            using(var image=new Bitmap(source)) {
                using(var g=Graphics.FromImage(image))
                using(var font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var mark=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel)) {
                    g.FillRectangle(Brushes.Black,123,93,237,24);
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    if(name==shortName) g.DrawString("X",mark,Brushes.Gray,127,96);
                    g.DrawString(name,font,Brushes.White,136,95);
                }
                Check(reader.Panel(image,panel).Name==name,"OCR distingue marca na margem de X real em "+name);
            }
        }
        [MTAThread] static int Main(string[] args)
        {
            try {
                TestActionLabels();
                var reader=new Reading(new ScreenText());
                using(var image=new Bitmap(args[0])) {
                    var panel=Vision.FindPanel(image);
                    TestNames(reader,image,panel);
                    TestPowerIcon(reader,image);
                    var active=reader.Panel(image,panel);
                    var released=reader.AfterCombat(image,panel);
                    Check(released.Name=="ArrobaTodos" && !released.Disable.IsEmpty && !released.Deaths.HasValue,
                        "conferir nome e liberação sem reler o contador");
                    foreach(string alert in new[]{"Pedido enviado","Em combate PvP"}) {
                        using(var held=new Bitmap(image)) {
                            using(var g=Graphics.FromImage(held))
                            using(var font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel)) {
                                g.FillRectangle(Brushes.Black,24,354,335,28);
                                g.DrawString(alert,font,Brushes.White,52,358);
                            }
                            var locked=reader.AfterCombat(held,panel);
                            Check(locked.Disable.IsEmpty && (alert=="Pedido enviado"?locked.Queued:locked.InCombat),
                                "preservar o bloqueio com o botão ainda visível • "+alert);
                        }
                    }
                    Check(!active.Disable.IsEmpty && active.Enable.IsEmpty && !active.Inactive,"painel ativo");
                    Check(active.Name=="ArrobaTodos","nome da captura original");
                    Check(Reading.Resolve(Ring.Unknown,active)==Ring.Red,"painel sem leitura do anel");
                    Check(Reading.Resolve(Ring.Blue,active)==Ring.Red,"botão de desligar com anel divergente");
                    Check(Reading.Resolve(Ring.Blue,null)==Ring.Blue,"sem painel");
                    Check(Reading.Resolve(Ring.Red,new PanelInfo())==Ring.Red,"somente anel");
                    Check(Reading.Resolve(Ring.Unknown,new PanelInfo())==Ring.Unknown,"sem evidência");
                    Check(Reading.Resolve(Ring.Unknown,new PanelInfo{InCombat=true})==Ring.Red,"em combate");
                    foreach (string label in new[]{"Ativar Modo PvP","Desativar Modo PvP","Des Ativar Modo PvP",
                        "Ativar Modo PvP em 10 s","Ativar Modo PvE",""}) {
                        using(var g=Graphics.FromImage(image))
                        using(var font=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel))
                        using(var fmt=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}) {
                            g.FillRectangle(Brushes.Black,31,398,322,33);
                            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                            g.DrawString(label,font,Brushes.White,new PointF(192,414),fmt);
                        }
                        var info=reader.Panel(image,panel);
                        bool target=label=="Ativar Modo PvP";
                        if(label=="Desativar Modo PvP")
                            Check(Vision.FindDisable(image,panel).IsEmpty && info.Disable.Contains(192,414),
                                "OCR recupera botão legível fora do modelo");
                        if(!label.StartsWith("Des")) Check(info.Disable.IsEmpty,"não confundir "+label);
                        Check(info.Inactive==target && info.Enable.Contains(192,414)==target,label);
                        if(target) {
                            Check(info.Disable.IsEmpty,"desativação indevida");
                            Check(Reading.Resolve(Ring.Unknown,info)==Ring.Blue,"botão de ativar");
                        }
                    }
                    var sealOnly=reader.Panel(image,panel);
                    Check(Reading.Resolve(Ring.Unknown,sealOnly)==Ring.Red,"selo ativo sem botão");
                    foreach(string text in new[]{"Modo PvP inativo","Modo PvP ativo",""}) {
                        using(var g=Graphics.FromImage(image))
                        using(var font=new Font("Segoe UI",11,FontStyle.Bold,GraphicsUnit.Pixel)) {
                            g.FillRectangle(Brushes.Black,130,155,200,30);
                            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                            g.DrawString(text,font,Brushes.SkyBlue,149,161);
                        }
                        var info=reader.Panel(image,panel);
                        var expected=text==""?Ring.Unknown:text.Contains("inativo")?Ring.Blue:Ring.Red;
                        Check(Reading.Resolve(Ring.Unknown,info)==expected,"selo "+text);
                        Check(info.Enable.IsEmpty && info.Disable.IsEmpty && !info.Inactive,
                            "selo sem autorização de clique");
                    }
                    using(var g=Graphics.FromImage(image)) g.FillRectangle(Brushes.Black,130,90,230,29);
                    Check(reader.Panel(image,panel).Name=="","nome ausente");
                    using(var g=Graphics.FromImage(image))
                    using(var font=new Font("Segoe UI",9,FontStyle.Bold,GraphicsUnit.Pixel)) {
                        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                        g.DrawString("AnaMaria",font,Brushes.White,138,99);
                    }
                    Check(reader.Panel(image,panel).Name=="AnaMaria","nome em fonte pequena");
                }
                var question=new TextLine {Text="Deseja ativar Modo PvP ?",Bounds=new Rectangle(300,260,200,16)};
                var yes=new TextLine {Text="Sim",Bounds=new Rectangle(330,320,25,16)};
                var no=new TextLine {Text="Não",Bounds=new Rectangle(450,320,26,16)};
                var lines=new List<TextLine>{question,new TextLine{Text="Sim Não",Words=new List<TextLine>{yes,no}}};
                var size=new Size(800,600);
                Check(Reading.Confirmation(lines,size,true)==yes.Bounds,"confirmação de ativação");
                Check(Reading.Confirmation(lines,size,false).IsEmpty,"confirmação de ativação no desligamento");
                question.Text="Deseja desativar o Modo PvP?";
                Check(Reading.Confirmation(lines,size,true).IsEmpty,"confirmação de desativação ao ligar");
                Check(Reading.Confirmation(lines,size)==yes.Bounds,"confirmação de desativação");
                question.Text="Deseja des ativar Modo PvP?";
                Check(Reading.Confirmation(lines,size,true).IsEmpty,"palavra cortada na confirmação");
                Console.WriteLine("Reading: {0} testes OK.",cases);
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
