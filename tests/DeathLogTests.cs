using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Vigia
{
    internal static class DeathLogTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 28, 0, 39, 8, DateTimeKind.Local);
        static int total;

        static string Event(int tick, int seconds)
        {
            return "[" + Now.AddSeconds(seconds).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                + "][Game][INFO] [sempre:passive_chamada] effect=39 geracao=30 estado=288 vida=0"
                + " pendente=0 morto_visto=0 tick=" + tick + "\r\n";
        }

        static void Check(DeathLog log, bool expected, string label)
        {
            if (log.Poll(Now) != expected) throw new Exception(label + " | " + log.Status);
            total++;
        }

        public static void Main()
        {
            string path = Path.Combine(Path.GetTempPath(), "vigia-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(path, Event(10, 0));
                var log = new DeathLog(path);
                Check(log, false, "Ignora arquivo inicial");
                File.AppendAllText(path, Event(11, -30) + Event(12, 60)
                    + Event(13, 0).Replace("vida=0", "vida=01")
                    + Event(14, 0).Replace("vida=0", "outra_vida=0")
                    + Event(15, 0).Replace("passive_chamada", "passive_geracao")
                    + Event(16, 0).Replace("vida=0", "vida=230")
                    + Event(17, 0).Replace("2026-12-28", "2026-13-28"));
                Check(log, false, "Rejeita sinais inválidos");
                string line = Event(18, -1);
                File.AppendAllText(path, line.Substring(0, 50));
                Check(log, false, "Primeira metade");
                File.AppendAllText(path, line.Substring(50).TrimEnd('\n'));
                Check(log, false, "Faltando o terminador LF");
                File.AppendAllText(path, "\n");
                Check(log, true, "Fim da linha");
                Check(log, false, "Uma vez por evento");
                File.AppendAllText(path, line);
                Check(log, false, "Duplicata");
                File.WriteAllText(path, Event(19, 0));
                Check(log, true, "Truncamento");
                File.WriteAllText(path, Event(20, 0));
                Check(log, true, "Conteúdo trocado com o mesmo comprimento");
                File.WriteAllText(path, "");
                Check(log, false, "Esvaziado");
                using (var f = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(Event(21, 0));
                    f.Write(bytes, 0, bytes.Length);
                    Check(log, false, "Em uso exclusivo");
                }
                Check(log, true, "Leitura após desbloqueio");
                File.Delete(path);
                log = new DeathLog(path);
                Check(log, false, "Ainda sem log");
                File.WriteAllText(path, Event(22, 0), new UTF8Encoding(true));
                Check(log, true, "Criação com BOM");
                File.AppendAllText(path, new string('x', 70000) + "\n" + Event(23, 0) + Event(24, 0));
                Check(log, true, "Rajada grande");
                Check(log, false, "Descarta duplicações no mesmo ciclo");
                using (var f = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(Event(25, 0));
                    f.Write(bytes, 0, bytes.Length);
                    f.Flush();
                    Check(log, true, "Concorrência com escritor");
                }
                Console.WriteLine("DeathLog: " + total + " testes OK");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}
