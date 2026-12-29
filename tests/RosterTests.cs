using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Vigia
{
    internal static class RosterTests
    {
        static int checks;
        static void Check(bool ok,string description)
        {
            if(!ok) throw new InvalidOperationException("Falha na lista de personagens • "+description);
            checks++;
        }

        static void CheckAction(DataGridView grid,PlayerRow item,Ring mode,string expected,string hint)
        {
            item.Mode=mode;
            Tables.Rows(grid,new List<PlayerRow>{item});
            var cell=grid.Rows[0].Cells[5];
            Check(Tables.PlayerAction(item)==expected && (string)cell.Value==expected,expected);
            Check(cell.ToolTipText.Contains(hint) && cell.ToolTipText.Contains("PvP"),"dica de "+expected);
            if(!String.IsNullOrWhiteSpace(item.Name))
                Check(cell.ToolTipText.Contains(item.Name),"personagem na dica de "+expected);
        }

        [STAThread] static void Main()
        {
            using(var grid=Tables.Characters()) {
                grid.SetBounds(0,0,862,198);
                var item=new PlayerRow {Key="123/456",Pid=123,Name="Águia",Detail="Painel lido"};
                CheckAction(grid,item,Ring.Blue,"Ativar","Ativa o PvP apenas para");
                CheckAction(grid,item,Ring.Red,"Desativar","Desativa o PvP apenas para");
                CheckAction(grid,item,Ring.Unknown,"Conferir","não altera o PvP");
                var row=grid.Rows[0];
                Check(row.Cells[3].ToolTipText==item.Detail,"preservar dica da situação");
                var remove=row.Cells[6];
                Check((string)remove.Value=="Retirar" && remove.ToolTipText.Contains("Águia") &&
                    remove.ToolTipText.Contains("nome fica salvo") && remove.ToolTipText.Contains("Reincluir"),
                    "retirada permanente pelo nome");

                item.Name="";
                foreach(var mode in new[]{Ring.Unknown,Ring.Red,Ring.Blue})
                    CheckAction(grid,item,mode,"Ler nomes","sem alterar o PvP");
                Check((string)remove.Value=="Só janela" && remove.ToolTipText.Contains("até fechar o jogo") &&
                    remove.ToolTipText.Contains("Ler nomes"),"retirada temporária da janela");
                Check(!row.Cells[5].ToolTipText.Contains("Águia") && !remove.ToolTipText.Contains("Águia"),
                    "não manter nome de leitura antiga");
                Tables.Rows(grid,new List<PlayerRow>());
                Check(grid.RowCount==0,"limpar ao fechar o jogo");
            }
            Console.WriteLine("Roster: {0} testes OK.",checks);
        }
    }
}
