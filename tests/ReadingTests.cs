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
                var reader=new Reading(new ScreenText());
                using(var image=new Bitmap(args[0])) {
                    var panel=Vision.FindPanel(image);
                    TestNames(reader,image,panel);
                    var active=reader.Panel(image,panel);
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
