using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Vigia
{
    internal sealed class Preferences
    {
        public const int DefaultMinutes=15, MaxMinutes=1440;
        public bool Enabled { get; private set; }
        public bool Individual { get; private set; }
        public int Minutes { get; private set; }
        public string Error { get; private set; }
        public bool MinimizeToTray { get; private set; }
        readonly string path,trayPath,deathPath;
        readonly object gate=new object();
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);

        public Preferences(string folder)
        {
            Minutes=DefaultMinutes;
            Error="";
            try {
                if(String.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder) ||
                    Path.GetPathRoot(folder).Length<3)
                    throw new ArgumentException("Informe a pasta completa do Vigia.");
                folder=Path.GetFullPath(folder);
                path=Path.Combine(folder,"preferencias.ini");
                trayPath=Path.Combine(folder,"bandeja.ini");
                deathPath=Path.Combine(folder,"morte-pvp.ini");
                string[] lines=File.ReadAllLines(path,Utf8);
                int minutes;
                // Validar o arquivo inteiro antes de autorizar uma reativação.
                if(lines.Length!=3 || lines[0]!="[Reativacao]" ||
                    !lines[1].StartsWith("Minutos=",StringComparison.Ordinal) ||
                    !Int32.TryParse(lines[1].Substring(8),NumberStyles.None,
                        CultureInfo.InvariantCulture,out minutes) ||
                    minutes<1 || minutes>MaxMinutes ||
                    (lines[2]!="Ativada=0" && lines[2]!="Ativada=1"))
                    throw new InvalidDataException("Preferências de reativação inválidas.");
                Minutes=minutes;
                Enabled=lines[2]=="Ativada=1";
            } catch(FileNotFoundException) { }
              catch(DirectoryNotFoundException) { }
              catch(Exception e) { Error="Reativação desabilitada. "+e.Message; }

            // A 1.0.9 exige exatamente três linhas em preferencias.ini. Ler as
            // demais opções separadamente, mesmo sem reativação configurada.
            if(trayPath==null) return;
            try {
                string[] lines=File.ReadAllLines(deathPath,Utf8);
                Individual=lines.Length==2 && lines[0]=="[MortePvP]" && lines[1]=="Individual=1";
            } catch(Exception) { Individual=false; }
            try {
                string[] lines=File.ReadAllLines(trayPath,Utf8);
                MinimizeToTray=lines.Length==2 && lines[0]=="[Janela]" && lines[1]=="MinimizarParaBandeja=1";
            } catch(Exception) { MinimizeToTray=false; }
        }

        internal static void WriteAtomic(string destination,string text)
        {
            if(destination==null) throw new IOException("Pasta de preferências inválida.");
            string folder=Path.GetDirectoryName(destination);
            Directory.CreateDirectory(folder);
            // Mesmo volume para substituir o arquivo só após a gravação completa.
            string candidate=Path.Combine(folder,".preferencias-"+Guid.NewGuid().ToString("N")+".tmp");
            string temp=null;
            try {
                using(var stream=new FileStream(candidate,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    temp=candidate;
                    byte[] bytes=Utf8.GetBytes(text);
                    stream.Write(bytes,0,bytes.Length);
                    stream.Flush(true);
                }
                if(File.Exists(destination)) File.Replace(temp,destination,null);
                else File.Move(temp,destination);
                temp=null;
            } finally {
                if(temp!=null) try { File.Delete(temp); } catch(Exception) { }
            }
        }

        public bool SaveTray(bool enabled)
        {
            lock(gate) {
                try {
                    WriteAtomic(trayPath,"[Janela]\r\nMinimizarParaBandeja="+(enabled?"1":"0")+"\r\n");
                    MinimizeToTray=enabled;
                    return true;
                } catch(Exception) { return false; }
            }
        }

        public bool SaveIndividual(bool individual)
        {
            lock(gate) {
                try {
                    WriteAtomic(deathPath,"[MortePvP]\r\nIndividual="+(individual?"1":"0")+"\r\n");
                    Individual=individual;
                    return true;
                } catch(Exception) { return false; }
            }
        }

        public bool Save(bool enabled,int minutes)
        {
            lock(gate) {
                try {
                    if(minutes<1 || minutes>MaxMinutes)
                        throw new ArgumentException("Escolha de 1 a 1440 minutos.");
                    string text="[Reativacao]\r\nMinutos="+minutes.ToString(CultureInfo.InvariantCulture)+
                        "\r\nAtivada="+(enabled?"1":"0")+"\r\n";
                    WriteAtomic(path,text);
                    Enabled=enabled;
                    Minutes=minutes;
                    Error="";
                    return true;
                } catch(Exception e) {
                    Enabled=false;
                    Minutes=DefaultMinutes;
                    Error="Não foi possível salvar a reativação. "+e.Message;
                    return false;
                }
            }
        }
    }
}
