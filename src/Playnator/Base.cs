using System.IO;
using System.Text.Json.Serialization;
using Playnator.Core;

namespace Playnator;

public static class Pastas
{
    public static readonly string Dados = Directory.CreateDirectory(Environment.GetEnvironmentVariable("PLAYNATOR_DADOS") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Playnator")).FullName;
    public static string Arquivo(string nome) => Path.Combine(Dados, nome);
}

/// <summary>Registro local simples. Nada sai do computador.</summary>
public static class Log
{
    static readonly Lock Trava = new();
    static readonly string Caminho = Pastas.Arquivo("playnator.log");

    public static void Iniciar()
    {
        // O registro anterior fica guardado, para um problema de ontem não sumir hoje.
        try { if (File.Exists(Caminho) && new FileInfo(Caminho).Length > 1_000_000) File.Move(Caminho, Caminho + ".antes", true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Escrever("---- Playnator " + typeof(Log).Assembly.GetName().Version!.ToString(3));
    }

    /// <summary>Um programa pode repetir o mesmo erro milhares de vezes.</summary>
    public static string Curto(string t) => t.Trim() is { Length: > 300 } x ? x[..300] + "..." : t.Trim();

    public static void Escrever(string texto)
    {
        lock (Trava)
            try { File.AppendAllText(Caminho, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {texto}{Environment.NewLine}"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Onde a pessoa ouve o filme.</summary>
public enum Onde { Fone, Caixas, Receiver }

public sealed class Config
{
    public double Volume { get; set; } = 100;
    public bool PerfilLeve { get; set; }
    /// <summary>Null até a pessoa responder pela primeira vez.</summary>
    public Onde? Onde { get; set; }
    /// <summary>Som do disco intacto, para o receiver decodificar.</summary>
    [JsonIgnore] public bool AudioDireto => Onde == Playnator.Onde.Receiver;
    public bool Suavizar { get; set; }
    /// <summary>Junta os canais do filme em dois. Sem isso, num Windows configurado como 7.1, o fone perde o diálogo.</summary>
    [JsonIgnore] public bool DoisCanais => Onde is null or Playnator.Onde.Fone;
    public EstiloLegenda Legenda { get; set; } = new();
    /// <summary>Últimas escolhas ao transmitir a tela. Quadros 0 ainda não foi escolhido.</summary>
    public int Quadros { get; set; }
    public int AlturaTransmitida { get; set; }
    public bool TransmitirHdr { get; set; } = true;
    /// <summary>Este computador não decodifica AV1 na placa: melhor receber H.265.</summary>
    public bool SemAv1 { get; set; }
    public Ordem Ordem { get; set; }
    /// <summary>De que jeito as coleções aparecem na estante.</summary>
    public Agrupar Colecoes { get; set; }
    /// <summary>Tamanho e lugar da janela: esquerda, alto, largura, altura e se estava maximizada.</summary>
    public double[]? Janela { get; set; }
    /// <summary>Largura e canto da janelinha, em pontos da tela.</summary>
    public int[]? Janelinha { get; set; }
    /// <summary>Já passou pelas boas-vindas.</summary>
    public bool Apresentado { get; set; }
    /// <summary>Última versão que mostrou as novidades.</summary>
    public string Novidades { get; set; } = "";
    /// <summary>Nome que os outros veem ao assistir junto. O do Windows costuma ser o nome completo, e não cabe ao app contar.</summary>
    public string Nome { get; set; } = "Alguém " + Random.Shared.Next(10, 100);
    /// <summary>Identifica este computador para quem já mediu a conexão com ele.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    static readonly string Caminho = Pastas.Arquivo("config.json");

    public static Config Ler() => Guarda.Ler<Config>(Caminho) ?? new();

    public void Salvar()
    {
        try { Guarda.Salvar(Caminho, this); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Escrever("config: " + e.Message); }
    }
}

public static class Qualidade
{
    /// <summary>
    /// Regra do projeto: fiel ao original. Só entra o que é necessário para caber na tela, sem nitidez, contraste ou IA.
    /// As duas listas têm as mesmas chaves, para a troca durante o filme não deixar restos.
    /// </summary>
    public static Dictionary<string, string> Perfil(bool leve) => leve
        ? new()
        {
            ["scale"] = "bilinear", ["cscale"] = "bilinear", ["dscale"] = "bilinear", ["scale-antiring"] = "0", ["cscale-antiring"] = "0",
            ["correct-downscaling"] = "no", ["linear-downscaling"] = "no", ["sigmoid-upscaling"] = "no",
            ["hdr-compute-peak"] = "no", ["hdr-peak-percentile"] = "100", ["hdr-contrast-recovery"] = "0", ["dither-depth"] = "auto",
        }
        : new()
        {
            ["scale"] = "ewa_lanczossharp", ["cscale"] = "ewa_lanczossharp", ["dscale"] = "catmull_rom", ["scale-antiring"] = "0.6", ["cscale-antiring"] = "0.6",
            ["correct-downscaling"] = "yes", ["linear-downscaling"] = "no", ["sigmoid-upscaling"] = "yes",
            ["hdr-compute-peak"] = "yes", ["hdr-peak-percentile"] = "100", ["hdr-contrast-recovery"] = "0", ["dither-depth"] = "auto",
        };

    /// <summary>
    /// Áudio direto não pode ser reamostrado, por isso muda também a sincronia. Quando a frequência da tela é
    /// exatamente múltipla da taxa do filme, o áudio decodificado também não precisa de ajuste nenhum.
    /// </summary>
    public static Dictionary<string, string> Sincronia(Config c, bool exata = false) => new()
    {
        ["audio-spdif"] = c.AudioDireto ? "ac3,eac3,dts-hd,truehd" : "",
        ["video-sync"] = c.AudioDireto ? "audio" : exata && !c.Suavizar ? "display-vdrop" : "display-resample",
        // Sempre pelo Windows, nunca exclusivo: quem assiste em ligação com outras pessoas ficaria sem ouvi-las.
        ["audio-channels"] = c.DoisCanais && !c.AudioDireto ? "stereo" : "auto-safe",
        ["interpolation"] = c.Suavizar && !c.AudioDireto ? "yes" : "no",
    };

    public static Dictionary<string, string> Iniciais(nint janela, Config c)
    {
        var o = new Dictionary<string, string>
        {
            ["wid"] = ((uint)janela).ToString(), ["vo"] = "gpu-next", ["gpu-api"] = "d3d11", ["hwdec"] = "auto-safe",
            ["config"] = "no", ["load-scripts"] = "no", ["ytdl"] = "no", ["osc"] = "no", ["osd-level"] = "0",
            ["idle"] = "yes", ["force-window"] = "yes", ["keep-open"] = "no", ["input-default-bindings"] = "no",
            ["input-vo-keyboard"] = "no", ["input-cursor"] = "no", ["cursor-autohide"] = "no", ["input-media-keys"] = "no",
            ["target-colorspace-hint"] = "auto", ["target-colorspace-hint-mode"] = "target",
            // A soma dos canais não pode estourar, e quem junta é o mpv, não o decodificador.
            ["audio-normalize-downmix"] = "yes", ["ad-lavc-downmix"] = "no",
            ["audio-fallback-to-null"] = "yes",
            ["video-sync-max-factor"] = "10", ["hwdec-extra-frames"] = "8",
            ["sub-auto"] = "exact", ["media-controls"] = "no",
            // A foto sai com as cores certas em qualquer tela, mesmo de um filme em HDR.
            ["screenshot-tag-colorspace"] = "no", ["screenshot-high-bit-depth"] = "no", ["screenshot-png-compression"] = "4",
            ["volume-max"] = "100", ["volume"] = c.Volume.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["gpu-shader-cache-dir"] = Pastas.Arquivo("shaders"), ["log-file"] = Pastas.Arquivo("mpv.log"),
        };
        foreach (var (k, v) in Perfil(c.PerfilLeve).Concat(Sincronia(c)).Concat(c.Legenda.ParaMotor())) o[k] = v;
        return o;
    }
}
