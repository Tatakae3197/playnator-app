namespace Playnator.Core;

/// <summary>O que quem transmite escolheu. Vai junto com a sessão para quem assiste.</summary>
public sealed record Transmissao(double Quadros, int Largura, int Altura, bool Hdr, double Teto)
{
    /// <summary>Taxa em que o AV1 fica praticamente idêntico à tela, em Mbps. Mais que isso não se vê.</summary>
    public static double Taxa(int largura, int altura, double quadros) =>
        Math.Round(Math.Clamp(28 * Math.Pow(largura * (double)altura / (1920 * 1080), 0.75) * Math.Pow(quadros / 60, 0.6), 8, 160));

    /// <summary>O máximo que a conexão leva com folga. Com pouca banda, menos pontos bem feitos ficam melhores.</summary>
    public Qualidades Escolher(double velocidade)
    {
        var taxa = velocidade <= 0 ? Math.Min(Teto, 20) : Math.Max(2, Math.Min(Teto, velocidade * 0.6));
        return Conexao.ComTaxa(taxa, Altura);
    }

    /// <summary>
    /// A conexão não aguentou. Vai de uma vez para perto do que está chegando, em vez de descer degrau por degrau: cada
    /// troca custa alguns segundos de imagem parada. Nunca cai mais que a um quarto, porque tela parada também manda pouco.
    /// </summary>
    public static double Baixar(double taxa, double chegando) => Math.Max(2, Math.Clamp(chegando * 0.75, taxa * 0.25, taxa * 0.7));
}

/// <summary>Pedido de quem assiste a uma transmissão ao vivo.</summary>
public sealed record PedidoVivo(double Taxa, int Altura, string Codecs, bool Hdr, string Som)
{
    /// <summary>Quem pediu, para mostrar a quem transmite como vai cada pessoa.</summary>
    public string Quem { get; init; } = "";
    static readonly string[] Formatos = ["av1", "hevc", "avc"], Sons = ["flac", "opus", "aac"];
    /// <summary>Só passa adiante o que é conhecido: isto vira argumento de um programa.</summary>
    public static PedidoVivo Criar(double taxa, double altura, string? codecs, bool hdr, string? som)
    {
        var c = (codecs ?? "").Split(',').Where(Formatos.Contains).Distinct().ToArray();
        return new(Math.Clamp(taxa, 1, 200), (int)Math.Clamp(altura, 0, 4320), c.Length > 0 ? string.Join(',', c) : "avc", hdr, Sons.Contains(som) ? som! : "aac");
    }
}

/// <summary>
/// Mantém quem assiste perto do ao vivo. Guarda só o necessário: se a conexão engasga, passa a guardar mais; se acumula,
/// acelera um tico, sem dar para ouvir. A mesma conta existe na página do navegador.
/// </summary>
public sealed class RelogioVivo(double alvo = 0.25)
{
    public double Alvo { get; private set; } = alvo;
    double _menor = double.MaxValue, _desde = -1, _parou = -99;

    /// <summary>A imagem parou por falta de dados.</summary>
    public void Travou() => Alvo = Math.Min(2, Alvo + 0.15);

    /// <summary>fim é o instante mais novo que já chegou; tempo, o que está na tela. Salto não nulo pede para ir direto ao ponto.</summary>
    /// <param name="parado">A imagem está parada agora, à espera de dados.</param>
    public (double Velocidade, double? Salto, bool Baixar) Passo(double agora, double fim, double tempo, bool parado = false)
    {
        var guardado = fim - tempo;
        if (parado && agora > 3) _parou = agora; // a espera da abertura é normal
        // Se o que chega vai ficando para trás do relógio, a conexão não está dando conta.
        var atraso = agora - fim;
        _menor = Math.Min(_menor, atraso);
        // Atraso sem a imagem parar é só diferença de relógio: trocar a qualidade aí pioraria o que estava bom.
        if (atraso - _menor < 0.6 || agora - _parou > 4) _desde = -1;
        else if (_desde < 0) _desde = agora;
        var baixar = _desde >= 0 && agora - _desde > 2 && agora > 5; // a abertura é irregular e não conta
        if (baixar) (_desde, _menor) = (-1, atraso);
        if (guardado > Alvo + 1.5) return (1, fim - Alvo, baixar);
        return (guardado > Alvo + 0.15 ? 1.02 : guardado > Alvo + 0.06 ? 1.01 : guardado < Alvo - 0.12 ? 0.985 : 1, null, baixar);
    }
}
