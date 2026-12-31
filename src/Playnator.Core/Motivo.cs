using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;

namespace Playnator.Core;

/// <summary>O que está segurando o vídeo de quem assiste.</summary>
public enum Gargalo { Nada, PlacaDeLa, DiscoDeLa, EsteComputador, Caminho, Internet, InternetDaqui, InternetDeLa }

/// <summary>Os números de quem assiste. Zero ou null é o que não se sabe.</summary>
/// <param name="Aperto">O que o computador de quem convidou disse sobre ele mesmo: "placa", "disco" ou nada.</param>
/// <param name="Direto">Se os dois computadores se ligaram sem servidor no meio.</param>
/// <param name="Lento">Este computador está perdendo quadros.</param>
/// <param name="Entre">O que chega de um ao outro, em Mbps.</param>
/// <param name="Precisa">O que o vídeo pede, em Mbps.</param>
/// <param name="Minha">Velocidade da internet de quem assiste, medida fora da sessão.</param>
public sealed record Sinais(string? Aperto = null, bool? Direto = null, bool Lento = false, double Entre = 0, double Precisa = 0, double Minha = 0);

/// <summary>Diz em palavras simples por que o vídeo travou, e o que fazer.</summary>
public static partial class Motivo
{
    public static Gargalo Achar(Sinais s) =>
        s.Aperto == "placa" ? Gargalo.PlacaDeLa
        : s.Aperto == "disco" ? Gargalo.DiscoDeLa
        : s.Lento ? Gargalo.EsteComputador
        : s.Precisa > 0 && s.Entre >= s.Precisa * 1.15 ? Gargalo.Nada
        : s.Direto == false ? Gargalo.Caminho
        : s.Minha <= 0 || s.Entre <= 0 ? Gargalo.Internet
        // Se a internet daqui mal passa do que chega, é ela que está cheia; se sobra muito, o aperto vem de lá.
        : s.Minha < s.Entre * 1.5 ? Gargalo.InternetDaqui : Gargalo.InternetDeLa;

    /// <summary>Uma linha, para aparecer por cima do vídeo.</summary>
    public static string Curto(Gargalo g, string nome) => g switch
    {
        Gargalo.PlacaDeLa => $"A placa de vídeo de {nome} está no limite",
        Gargalo.DiscoDeLa => $"O disco de {nome} está no limite",
        Gargalo.EsteComputador => "Este computador não está dando conta do vídeo",
        Gargalo.Caminho => "Os dois computadores não conseguiram se ligar direto, e o caminho reserva é lento",
        Gargalo.InternetDaqui => "A sua internet é que está segurando",
        Gargalo.InternetDeLa => $"Parece ser a internet de {nome}",
        Gargalo.Internet => "A internet entre vocês não está dando conta",
        _ => "Está tudo certo agora",
    };

    static string N(double v) => v >= 10 ? v.ToString("0") : v.ToString("0.#");

    /// <summary>A explicação e o que fazer.</summary>
    public static string Longo(Gargalo g, string nome, Sinais s)
    {
        var chega = s.Entre > 0 && s.Precisa > 0 ? $"Chegam uns {N(s.Entre)} Mbps, e este vídeo pede {N(s.Precisa)}. " : "";
        return g switch
        {
            Gargalo.PlacaDeLa => $"Peça para {nome} transmitir com menos quadros por segundo ou em uma resolução menor.",
            Gargalo.DiscoDeLa => "O filme está em um disco lento. Copiado para o disco principal do computador, ele vai melhor.",
            Gargalo.EsteComputador => "No botão Assistir junto, escolha uma qualidade menor. Fechar outros programas também ajuda.",
            Gargalo.Caminho => chega + "O vídeo está passando por um servidor no meio do caminho. Costuma ser o roteador de um dos dois: reinicie os dois roteadores e ligue neles a opção UPnP. Se não resolver, abra o link no navegador, que usa outro caminho.",
            Gargalo.InternetDaqui => $"Ela baixa uns {N(s.Minha)} Mbps agora, e este vídeo pede {N(s.Precisa)}. Pare outros downloads e, se puder, use cabo no lugar do Wi-Fi.",
            Gargalo.InternetDeLa => $"A sua baixa uns {N(s.Minha)} Mbps, mas só chegam {N(s.Entre)}. Vale {nome} parar downloads e envios e, se puder, usar cabo no lugar do Wi-Fi.",
            Gargalo.Internet => chega + "Uma qualidade menor, no botão Assistir junto, costuma resolver.",
            _ => (chega == "" ? "" : chega) + "Se travar de novo, volte aqui na hora em que acontecer.",
        };
    }

    /// <summary>Para quem convidou: a internet dele leva o vídeo para quantas pessoas?</summary>
    public static string Envio(double minha, double precisa)
    {
        if (minha <= 0) return "Não consegui testar a sua internet agora. Tente de novo daqui a pouco.";
        var base_ = $"A sua internet envia uns {N(minha)} Mbps.";
        if (precisa <= 0) return base_;
        var cabem = (int)Math.Floor(minha * 0.85 / precisa);
        return base_ + (cabem == 0 ? $" É menos que os {N(precisa)} que este vídeo pede, então ele vai comprimido para não travar."
            : cabem == 1 ? $" Dá para uma pessoa na qualidade máxima, que pede {N(precisa)}." : $" Dá para {Math.Min(cabem, ServidorJunto.MaximoDeEnvios)} pessoas na qualidade máxima, que pede {N(precisa)} para cada uma.");
    }

    [GeneratedRegex(@"\x1b\[[0-9;]*m")] private static partial Regex Cores();
    [GeneratedRegex(@"path::selected\b.*?\bnetwork_path=(\w+)")] private static partial Regex Caminho();

    /// <summary>Lê o que o túnel conta sobre o caminho escolhido: true é direto, false passa por um servidor, null não diz nada.</summary>
    public static bool? Direto(string linha) => !linha.Contains("path::selected") ? null
        : Caminho().Match(Cores().Replace(linha, "")) is not { Success: true } m ? null
        : m.Groups[1].Value.StartsWith("Ip", StringComparison.OrdinalIgnoreCase) ? true : m.Groups[1].Value.StartsWith("Relay", StringComparison.OrdinalIgnoreCase) ? false : null;
}

/// <summary>Velocidade da internet deste computador, medida contra o serviço de teste da Cloudflare. Só quando a pessoa pede.</summary>
public static class Internet
{
    public const string Servico = "https://speed.cloudflare.com/";
    const int Ligacoes = 4;
    const long Bastante = 250_000_000;

    /// <summary>Quanto baixa, em Mbps. Zero se não deu para medir.</summary>
    public static Task<double> Baixar(HttpClient http, CancellationToken ct, double segundos = 4, string? de = null) => Medir(segundos, ct, async (somar, fim) =>
    {
        using var r = await http.GetAsync(de ?? Servico + "__down?bytes=50000000", HttpCompletionOption.ResponseHeadersRead, fim);
        r.EnsureSuccessStatusCode();
        await using var s = await r.Content.ReadAsStreamAsync(fim);
        var b = new byte[1 << 16];
        for (int n; (n = await s.ReadAsync(b, fim)) > 0;) somar(n);
    });

    /// <summary>Quanto envia, em Mbps. Zero se não deu para medir.</summary>
    public static Task<double> Enviar(HttpClient http, CancellationToken ct, double segundos = 4, string? para = null) => Medir(segundos, ct, async (somar, fim) =>
    {
        using var corpo = new Corpo(somar);
        using var r = await http.PostAsync(para ?? Servico + "__up", corpo, fim);
        r.EnsureSuccessStatusCode();
    });

    static async Task<double> Medir(double segundos, CancellationToken ct, Func<Action<int>, CancellationToken, Task> uma)
    {
        using var fim = CancellationTokenSource.CreateLinkedTokenSource(ct);
        long total = 0;
        var falhas = 0;
        var t = Stopwatch.StartNew();
        async Task Seguir()
        {
            while (!fim.IsCancellationRequested && Interlocked.Read(ref total) < Bastante)
                try { await uma(n => Interlocked.Add(ref total, n), fim.Token); }
                catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { if (fim.IsCancellationRequested || Interlocked.Increment(ref falhas) > 6) return; }
        }
        var todas = Task.WhenAll(Enumerable.Range(0, Ligacoes).Select(_ => Task.Run(Seguir)));
        // O começo não conta: a conexão ainda acelera, e o que fica na fila de saída parece já enviado.
        await Task.WhenAny(todas, Task.Delay(TimeSpan.FromSeconds(segundos * 0.35), ct));
        var (b0, t0) = (Interlocked.Read(ref total), t.Elapsed.TotalSeconds);
        await Task.WhenAny(todas, Task.Delay(TimeSpan.FromSeconds(segundos * 0.65), ct));
        var (b1, t1) = (Interlocked.Read(ref total), t.Elapsed.TotalSeconds);
        fim.Cancel();
        await todas;
        ct.ThrowIfCancellationRequested();
        // Rápida a ponto de acabar antes: vale a conta desde o começo.
        return b1 - b0 < 100_000 ? b1 < 1_000_000 ? 0 : b1 * 8 / t1 / 1e6 : (b1 - b0) * 8 / Math.Max(0.05, t1 - t0) / 1e6;
    }

    sealed class Corpo(Action<int> somar) : HttpContent
    {
        const int Tamanho = 25_000_000;
        protected override bool TryComputeLength(out long n) { n = Tamanho; return true; }
        protected override Task SerializeToStreamAsync(Stream s, TransportContext? c) => SerializeToStreamAsync(s, c, default);
        protected override async Task SerializeToStreamAsync(Stream s, TransportContext? c, CancellationToken ct)
        {
            var b = new byte[1 << 16];
            Random.Shared.NextBytes(b); // ninguém no caminho consegue encolher
            for (var falta = Tamanho; falta > 0;) { var n = Math.Min(b.Length, falta); await s.WriteAsync(b.AsMemory(0, n), ct); falta -= n; somar(n); }
        }
    }
}
