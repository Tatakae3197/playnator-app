using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Playnator.Core;

namespace Playnator;

/// <summary>Frequência do monitor: troca temporária, sem gravar no Windows, e volta garantida.</summary>
public static class Tela
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string dev, int modo, ref DevMode dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string dev, ref DevMode dm, nint h, int flags, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string dev, nint dm, nint h, int flags, nint l);

    const int Atual = -1, CampoFrequencia = 0x400000, CampoLargura = 0x80000, CampoAltura = 0x100000, CampoBits = 0x40000, Temporario = 4;

    public sealed record Original(string Dispositivo, int Hz);
    static readonly string Caminho = Pastas.Arquivo("frequencia-original.json");
    static readonly Lock Trava = new();
    static Original? _original;

    static DevMode Novo() => new() { dmDeviceName = "", dmFormName = "", dmSize = (short)Marshal.SizeOf<DevMode>() };

    static DevMode? Ler(string dev)
    {
        var dm = Novo();
        return EnumDisplaySettingsW(dev, Atual, ref dm) ? dm : null;
    }

    public static (int Largura, int Altura, int Hz)? Modo(string dev) =>
        Ler(dev) is { } d ? (d.dmPelsWidth, d.dmPelsHeight, d.dmDisplayFrequency) : null;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Aparelho
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nome;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Descricao;
        public int Estado;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Chave;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string dev, int i, ref Aparelho a, int flags);

    /// <summary>Brilho máximo em HDR que o próprio monitor declara, em nits.</summary>
    public static double? BrilhoDeclarado(string dev)
    {
        var a = new Aparelho { cb = Marshal.SizeOf<Aparelho>(), Nome = "", Descricao = "", Id = "", Chave = "" };
        if (!EnumDisplayDevicesW(dev, 0, ref a, 1)) return null;
        // \\?\DISPLAY#MODELO#INSTANCIA#{guid}
        var p = a.Id.Split('#');
        if (p.Length < 3) return null;
        using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{p[1]}\{p[2]}\Device Parameters");
        return k?.GetValue("EDID") is byte[] e ? Edid.BrilhoMaximo(e) : null;
    }

    /// <summary>Frequências oferecidas na resolução que a tela já usa.</summary>
    public static List<int> Frequencias(string dev)
    {
        var lista = new SortedSet<int>();
        if (Ler(dev) is not { } atual) return [];
        var dm = Novo();
        for (var i = 0; EnumDisplaySettingsW(dev, i, ref dm); i++)
            if (dm.dmPelsWidth == atual.dmPelsWidth && dm.dmPelsHeight == atual.dmPelsHeight && dm.dmBitsPerPel == atual.dmBitsPerPel
                && (dm.dmDisplayFlags & 2) == 0) lista.Add(dm.dmDisplayFrequency); // 2 = entrelaçado
        return [.. lista];
    }

    /// <summary>Ajusta a tela ao filme. Devolve true se a frequência mudou.</summary>
    public static bool Ajustar(string dev, double fps)
    {
        lock (Trava)
        {
            if (_original is not null && _original.Dispositivo != dev) RestaurarSemTrava();
            if (Ler(dev) is not { } atual) return false;
            var alvo = Frequencia.Escolher(fps, Frequencias(dev));
            Log.Escrever($"tela {dev}: atual {atual.dmDisplayFrequency} Hz, filme {fps:0.###}, escolhida {alvo}, opções {string.Join(",", Frequencias(dev))}");
            if (alvo is null || alvo == atual.dmDisplayFrequency) return false;

            // Grava antes de trocar: se o app travar, a próxima abertura desfaz.
            _original ??= new(dev, atual.dmDisplayFrequency);
            File.WriteAllText(Caminho, JsonSerializer.Serialize(_original));
            var r = Aplicar(dev, atual, alvo.Value);
            if (r == 0) return true;
            Log.Escrever($"troca de frequência recusada: {r}");
            RestaurarSemTrava();
            return false;
        }
    }

    static int Aplicar(string dev, DevMode dm, int hz)
    {
        dm.dmDisplayFrequency = hz;
        dm.dmFields = CampoFrequencia | CampoLargura | CampoAltura | CampoBits;
        return ChangeDisplaySettingsExW(dev, ref dm, 0, Temporario, 0);
    }

    public static void Restaurar() { lock (Trava) RestaurarSemTrava(); }

    static void RestaurarSemTrava()
    {
        if (_original is not { } o) return;
        // Null volta ao modo gravado no Windows, que nunca alteramos.
        ChangeDisplaySettingsExW(o.Dispositivo, 0, 0, 0, 0);
        if (Ler(o.Dispositivo) is { } agora && agora.dmDisplayFrequency != o.Hz) Aplicar(o.Dispositivo, agora, o.Hz);
        Log.Escrever($"tela {o.Dispositivo} de volta a {Modo(o.Dispositivo)?.Hz} Hz");
        _original = null;
        try { File.Delete(Caminho); } catch (IOException) { }
    }

    /// <summary>Desfaz uma troca que ficou para trás porque o app travou.</summary>
    public static void RecuperarDeFalha()
    {
        try
        {
            if (!File.Exists(Caminho)) return;
            _original = JsonSerializer.Deserialize<Original>(File.ReadAllText(Caminho));
            Log.Escrever("recuperando a frequência após fechamento inesperado");
            Restaurar();
        }
        catch (Exception e) when (e is IOException or JsonException) { Log.Escrever("recuperação: " + e.Message); }
    }
}
