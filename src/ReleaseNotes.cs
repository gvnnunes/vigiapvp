using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Vigia
{
    internal static class ReleaseNotes
    {
        // Os instaladores anteriores já gravam as duas versões no recibo.
        // O executável novo traz as notas intermediárias, inclusive sem conexão.
        internal static List<KeyValuePair<Version,string>> Installed(string previous,string current,string latest)
        {
            string history="";
            using(var stream=typeof(ReleaseNotes).Assembly.GetManifestResourceStream("Vigia.NOTAS.md"))
                if(stream!=null) using(var reader=new StreamReader(stream,Encoding.UTF8))
                    history=reader.ReadToEnd();
            return Between(previous,current,latest,history);
        }

        internal static List<KeyValuePair<Version,string>> Between(string previous,string current,
            string latest,string history)
        {
            Version from,to;
            if(!Version.TryParse(previous,out from) || !Version.TryParse(current,out to) ||
                from.Build<0 || to.Build<0 || from>=to) return new List<KeyValuePair<Version,string>>();

            var versions=new SortedDictionary<Version,string>();
            foreach(string section in Regex.Split(history??"", @"(?m)^##[ \t]+").Skip(1)) {
                int end=section.IndexOf('\n');
                Version version;
                if(end<0 || !Version.TryParse(section.Substring(0,end).Trim(),out version) ||
                    version.Build<0 || version.Revision>=0 || version<=from || version>to ||
                    versions.ContainsKey(version)) continue;
                versions.Add(version,section.Substring(end+1).Trim());
            }
            // Preferir a nota publicada para a versão instalada, sem repeti-la.
            if(!String.IsNullOrWhiteSpace(latest) || !versions.ContainsKey(to)) versions[to]=latest;
            return versions.Reverse().ToList();
        }
    }
}
