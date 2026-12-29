using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Vigia
{
    internal static class IconTests
    {
        delegate bool EnumName(IntPtr module,IntPtr type,IntPtr name,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern bool EnumResourceNames(IntPtr module,IntPtr type,EnumName callback,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr FindResource(IntPtr module,IntPtr name,IntPtr type);
        [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr module,IntPtr info);
        [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr resource);
        [DllImport("kernel32.dll")] static extern uint SizeofResource(IntPtr module,IntPtr info);

        static byte[] Resource(IntPtr module,IntPtr name,int type)
        {
            var info=FindResource(module,name,(IntPtr)type);
            if(info==IntPtr.Zero) throw new InvalidDataException("Recurso de ícone ausente.");
            var bytes=new byte[SizeofResource(module,info)];
            var address=LockResource(LoadResource(module,info));
            if(address==IntPtr.Zero || bytes.Length==0) throw new InvalidDataException("Recurso vazio.");
            Marshal.Copy(address,bytes,0,bytes.Length);
            return bytes;
        }
        static int Entry(byte[] bytes,int size,int stride)
        {
            if(BitConverter.ToUInt16(bytes,0)!=0 || BitConverter.ToUInt16(bytes,2)!=1)
                throw new InvalidDataException("Cabeçalho ICO inválido.");
            int count=BitConverter.ToUInt16(bytes,4);
            for(int i=0;i<count;i++) {
                int offset=6+i*stride;
                if(bytes[offset]==size%256 && bytes[offset+1]==size%256) return offset;
            }
            throw new InvalidDataException("Tamanho ausente no ícone: "+size);
        }
        static int Main(string[] args)
        {
            IntPtr module=IntPtr.Zero;
            try {
                string assets=Path.GetDirectoryName(Path.GetFullPath(args[0]));
                byte[] ico=File.ReadAllBytes(Path.Combine(assets,"vigia.ico"));
                string exe=args.Length>1?args[1]:Path.Combine(Directory.GetParent(assets).FullName,"VigiaPvP.exe");
                // LOAD_LIBRARY_AS_DATAFILE lê recursos sem iniciar o aplicativo.
                module=LoadLibraryEx(exe,IntPtr.Zero,2);
                if(module==IntPtr.Zero) throw new IOException("Não foi possível ler o VigiaPvP.exe.");
                IntPtr id=IntPtr.Zero;
                EnumResourceNames(module,(IntPtr)14,delegate(IntPtr m,IntPtr t,IntPtr n,IntPtr d) {
                    // O compilador usa ID numérico. Um ponteiro de nome só vale nesta chamada.
                    if(n.ToInt64()<1 || n.ToInt64()>65535) return true;
                    id=n;
                    return false;
                },IntPtr.Zero);
                if(id==IntPtr.Zero) throw new InvalidDataException("Executável sem RT_GROUP_ICON.");
                var group=Resource(module,id,14);
                int[] sizes={16,20,24,32,40,48,64,96,128,256};
                foreach(int size in sizes) {
                    int src=Entry(ico,size,16), dest=Entry(group,size,14);
                    int offset=BitConverter.ToInt32(ico,src+12), length=BitConverter.ToInt32(ico,src+8);
                    var data=Resource(module,(IntPtr)BitConverter.ToUInt16(group,dest+12),3);
                    if(offset<0 || data.Length!=length || !data.SequenceEqual(ico.Skip(offset).Take(length)))
                        throw new InvalidDataException("RT_ICON diferente do ICO em "+size+" px.");
                }
                // Conferir também o caminho de leitura do WinForms no .NET Framework.
                using(var icon=new Icon(typeof(MainForm),"vigia.ico"))
                foreach(int size in sizes.Where(n=>n<=64))
                using(var frame=new Icon(icon,size,size))
                using(var image=frame.ToBitmap()) {
                    var brow=image.GetPixel(size/4,size/5);
                    if(image.Width!=size || image.GetPixel(0,size-1).A!=0 ||
                        brow.A<220 || brow.G<=brow.R || brow.G<150)
                        throw new InvalidDataException("Miniatura do Vigia inválida em "+size+" px.");
                }
                Console.WriteLine("Icon: 10 tamanhos no executável e 7 miniaturas do WinForms OK.");
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
            finally { if(module!=IntPtr.Zero) FreeLibrary(module); }
        }
    }
}
