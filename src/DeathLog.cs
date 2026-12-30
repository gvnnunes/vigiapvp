using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Vigia
{
    // Sinal compartilhado pelos clientes. Este arquivo não identifica o agressor nem a janela.
    internal sealed class DeathLog
    {
        const int MaxRead = 65536;
        const int AnchorSize = 256;
        const string Watching = "Monitorando o log";
        readonly string path;
        readonly Queue<string> seen = new Queue<string>();
        static readonly Regex Death = new Regex(
            @"^\[(.{19})\](?:\[\w+\])*\s*\[sempre:passive_chamada\]\s+(?:\S+\s+)*?vida=0(?=\s|$)",
            RegexOptions.CultureInvariant);
        long position;
        byte[] anchor = new byte[0];
        bool started;
        public string Status { get; private set; }

        // Comparar a posição anterior à leitura do painel com o início do novo
        // monitor. Até eventos antigos (fora dos 12 s de Poll) invalidam a leitura.
        internal sealed class Checkpoint
        {
            readonly string file;
            readonly long offset;
            readonly byte[] tail;

            internal Checkpoint(DeathLog log)
            {
                file=log.path;
                offset=log.position;
                tail=log.anchor; // Remember substitui o vetor, nunca o modifica.
            }
            internal bool Matches(DeathLog log)
            {
                if(log==null || log.Status!=Watching || offset!=log.position ||
                    !String.Equals(file,log.path,StringComparison.OrdinalIgnoreCase) ||
                    tail.Length!=log.anchor.Length) return false;
                for(int i=0;i<tail.Length;i++) if(tail[i]!=log.anchor[i]) return false;
                return true;
            }
        }

        internal Checkpoint Mark()
        {
            return Status==Watching ? new Checkpoint(this) : null;
        }

        public DeathLog(string fullPath)
        {
            path = fullPath;
            // Ignora o histórico, mesmo se houver uma ocorrência recente no arquivo.
            Poll(DateTime.Now);
        }

        public bool Poll(DateTime nowLocal)
        {
            try
            {
                using (var log = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    long end = log.Length;
                    if (!started)
                    {
                        Remember(log, end);
                        started = true;
                        Status = Watching;
                        return false;
                    }

                    // Detecta inclusive substituição por outro arquivo de tamanho igual ou maior.
                    long from = position;
                    if (end < position || !MatchesAnchor(log)) from = 0;
                    if (end - from > MaxRead) from = end - MaxRead;
                    Status = Watching;
                    if (end == from && position == from) return false;

                    byte[] data = Read(log, from, (int)(end - from));
                    // Só avance até a última linha completa. Uma falha de leitura aqui
                    // precisa ocorrer antes de registrar eventos na fila de duplicatas.
                    int complete = Array.LastIndexOf(data, (byte)'\n') + 1;
                    Remember(log, from + complete);
                    int start = 0;
                    bool found = false;
                    for (int i = 0; i < complete; i++)
                    {
                        if (data[i] != '\n') continue;
                        if (i - start <= 2048)
                        {
                            string line = Encoding.UTF8.GetString(data, start, i - start)
                                .TrimStart('\uFEFF').TrimEnd('\r');
                            if (IsNewDeath(line, nowLocal)) found = true;
                        }
                        start = i + 1;
                    }
                    return found;
                }
            }
            catch (FileNotFoundException) { Missing(); }
            catch (DirectoryNotFoundException) { Missing(); }
            catch (UnauthorizedAccessException) { Status = "Sem permissão de leitura do log"; }
            catch (IOException) { Status = "Log ocupado, tentando novamente"; }
            return false;
        }

        bool IsNewDeath(string line, DateTime now)
        {
            Match match = Death.Match(line);
            DateTime time;
            if (!match.Success || !DateTime.TryParseExact(match.Groups[1].Value,
                "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
                return false;
            double age = (now - time).TotalSeconds;
            if (age < -2 || age > 12 || seen.Contains(line)) return false;
            seen.Enqueue(line);
            if (seen.Count > 64) seen.Dequeue();
            return true;
        }

        void Missing()
        {
            started = true;
            position = 0;
            anchor = new byte[0];
            Status = "Aguardando criação do log";
        }

        void Remember(FileStream log, long end)
        {
            int length = (int)Math.Min(AnchorSize, end);
            anchor = Read(log, end - length, length);
            position = end;
        }

        bool MatchesAnchor(FileStream log)
        {
            byte[] actual = Read(log, position - anchor.Length, anchor.Length);
            for (int i = 0; i < anchor.Length; i++)
                if (actual[i] != anchor[i]) return false;
            return true;
        }

        static byte[] Read(FileStream log, long offset, int length)
        {
            byte[] data = new byte[length];
            log.Position = offset;
            for (int i = 0; i < length; )
            {
                int count = log.Read(data, i, length - i);
                if (count == 0) throw new EndOfStreamException();
                i += count;
            }
            return data;
        }
    }
}
