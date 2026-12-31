using System.Runtime.InteropServices;

namespace Playnator;

/// <summary>Pergunta ao Windows quantos canais tem a saída de som em uso.</summary>
static class SomDoWindows
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerador { [PreserveSig] int Listar(int fluxo, int estado, out nint lista); [PreserveSig] int Padrao(int fluxo, int papel, out ISaida saida); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISaida { [PreserveSig] int Ativar(in Guid iid, int contexto, nint parametros, [MarshalAs(UnmanagedType.IUnknown)] out object cliente); }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICliente
    {
        [PreserveSig] int Iniciar(int modo, int opcoes, long duracao, long periodo, nint formato, nint sessao);
        [PreserveSig] int Tamanho(out uint quadros);
        [PreserveSig] int Atraso(out long atraso);
        [PreserveSig] int Pendente(out uint quadros);
        [PreserveSig] int Aceita(int modo, nint formato, out nint proximo);
        [PreserveSig] int Formato(out nint formato);
    }

    /// <summary>Null quando não há saída de som.</summary>
    public static (int Canais, uint Mascara)? Canais()
    {
        try
        {
            var e = (IEnumerador)Activator.CreateInstance(Type.GetTypeFromCLSID(new("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;
            if (e.Padrao(0, 1, out var s) != 0 || s.Ativar(typeof(ICliente).GUID, 23, 0, out var o) != 0 || ((ICliente)o).Formato(out var f) != 0) return null;
            try
            {
                int n = (ushort)Marshal.ReadInt16(f, 2);
                var completo = (ushort)Marshal.ReadInt16(f) == 0xFFFE;
                return (n, completo ? (uint)Marshal.ReadInt32(f, 20) : n == 1 ? 4u : 3u);
            }
            finally { Marshal.FreeCoTaskMem(f); }
        }
        catch (Exception x) when (x is COMException or InvalidCastException) { Log.Escrever("saída de som: " + x.Message); return null; }
    }
}
