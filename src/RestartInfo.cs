using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace Vigia
{
    // O estado passa apenas para a nova instância. Uma abertura normal continua com o bot parado.
    internal sealed class RestartInfo
    {
        const string Variable="VIGIAPVP_RESTART_SESSION";
        public readonly bool Monitor;
        public readonly List<PlayerRow> Removed;

        public RestartInfo(bool monitor,List<PlayerRow> removed)
        {
            Monitor=monitor;
            Removed=removed;
        }

        public ProcessStartInfo StartInfo(string executable)
        {
            var start=new ProcessStartInfo(executable) {
                UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(executable)
            };
            var data=new StringBuilder(Monitor?"1":"0");
            foreach(var row in Removed)
                data.Append('\n').Append(row.Key??"Nome").Append('\t').Append(row.Name);
            start.EnvironmentVariables[Variable]=data.ToString();
            return start;
        }

        internal static void WaitForPrevious(string instance)
        {
            // Apenas um reinício solicitado recebe a sessão. A abertura manual de
            // uma segunda cópia continua restaurando a janela existente de imediato.
            if(String.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable))) return;
            var watch=Stopwatch.StartNew();
            while(watch.ElapsedMilliseconds<10000) {
                Mutex previous;
                if(!Mutex.TryOpenExisting(instance,out previous)) return;
                previous.Dispose();
                Thread.Sleep(40);
            }
        }

        public static RestartInfo Take()
        {
            string data=Environment.GetEnvironmentVariable(Variable);
            if(String.IsNullOrEmpty(data)) return null;
            Environment.SetEnvironmentVariable(Variable,null);
            return Parse(data);
        }

        internal static RestartInfo Parse(string data)
        {
            var lines=data.Split('\n');
            if(lines[0]!="0" && lines[0]!="1") return null;
            var rows=new List<PlayerRow>();
            for(int i=1;i<lines.Length;i++) {
                var row=ParseRow(lines[i]);
                if(row==null) return null;
                rows.Add(row);
            }
            return new RestartInfo(lines[0]=="1",rows);
        }

        internal static PlayerRow ParseRow(string line)
        {
            var pair=line.Split('\t');
            if(pair.Length!=2 || (pair[1].Length>0 && !Reading.ValidName(pair[1]))) return null;
            if(pair[0]=="Nome" && pair[1].Length>0) return new PlayerRow { Name=pair[1] };
            var ids=pair[0].Split('/');
            int pid;
            long window;
            if(ids.Length!=2 || !Int32.TryParse(ids[0],out pid) || pid<=0 ||
                !Int64.TryParse(ids[1],out window) || window==0) return null;
            return new PlayerRow { Key=pair[0], Pid=pid, Name=pair[1] };
        }
    }
}
