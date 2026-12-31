using System;
using System.Collections.Generic;
using System.Reflection;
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

        static void CheckSituation(DataGridView grid,PlayerRow item,string detail,string meaning)
        {
            item.Detail=detail;
            Tables.Rows(grid,new List<PlayerRow>{item});
            var cell=grid.Rows[0].Cells[3];
            Check((string)cell.Value==detail && cell.ToolTipText.StartsWith(detail+"\n") &&
                cell.ToolTipText.Contains(meaning),"explicação de "+detail);
            Check(cell.AccessibilityObject.Description==cell.ToolTipText.Replace('\n',' '),
                "descrição acessível de "+detail);
        }

        static void Hover(DataGridView grid,int column,int row=0)
        {
            grid.GetType().GetMethod("EnterCell",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(grid,new object[]{grid,new DataGridViewCellEventArgs(column,row)});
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
                CheckSituation(grid,item,"Painel lido","contador de mortes");
                Hover(grid,3);
                Check(!grid.ShowCellToolTips && grid.Cursor==Cursors.Default,
                    "dica personalizada da situação sem sugerir clique");
                CheckSituation(grid,item,"Painel já lido","leitura recente");
                CheckSituation(grid,item,"Nome pendente","Ler personagens");
                CheckSituation(grid,item,"Nova tentativa às 23:59:58","horário indicado");
                CheckSituation(grid,item,"Personagem não confirmado","bloqueou o comando");
                CheckSituation(grid,item,"Mudança detectada","Duas leituras");
                CheckSituation(grid,item,"Aguardando fim do combate","liberar o botão");
                CheckSituation(grid,item,"Sem confirmação","resultado");
                CheckSituation(grid,item,"Sem foco na janela","trazer o jogo");
                CheckSituation(grid,item,"Situação futura","Atividade do bot");
                Hover(grid,5);
                Check(!grid.ShowCellToolTips && grid.Cursor==Cursors.Hand,"ação preserva cursor de clique");
                Hover(grid,3,-1);
                Check(grid.ShowCellToolTips && grid.Cursor==Cursors.Default,"cabeçalho sem dica de personagem");
                Hover(grid,1);
                Check(grid.ShowCellToolTips,"outras colunas preservam dicas nativas");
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
