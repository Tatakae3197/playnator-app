using System.Globalization;

namespace Playnator;

/// <summary>Aparência da legenda. Vale para legenda em texto; a do disco é uma imagem e só aceita altura e brilho.</summary>
public sealed class EstiloLegenda
{
    public string Fonte { get; set; } = "Segoe UI Semibold";
    public double Tamanho { get; set; } = 42;
    public string Cor { get; set; } = "#FFFFFF";
    public bool Negrito { get; set; }
    public double Contorno { get; set; } = 2;
    public double Sombra { get; set; }
    /// <summary>Opacidade da caixa escura atrás do texto, de 0 a 100.</summary>
    public double Fundo { get; set; }
    /// <summary>0 é o lugar normal, 40 é bem no alto e -4 encosta na borda de baixo, dentro da faixa preta.</summary>
    public double Altura { get; set; }
    /// <summary>Brilho em HDR, em nits. 203 é o branco de referência.</summary>
    public double Brilho { get; set; } = 203;

    static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Com os controles na tela, a legenda sobe para não ficar atrás deles.</summary>
    public string Posicao(bool controles) => N(Math.Min(100 - Math.Max(0, Altura), controles ? 86 : 100));

    public Dictionary<string, string> ParaMotor() => new()
    {
        ["sub-font"] = Fonte, ["sub-font-size"] = N(Tamanho), ["sub-color"] = Cor, ["sub-bold"] = Negrito ? "yes" : "no",
        ["sub-outline-size"] = N(Contorno),
        // Com caixa, este valor vira a margem em volta do texto.
        ["sub-shadow-offset"] = N(Fundo > 0 ? 6 : Sombra),
        ["sub-border-style"] = Fundo > 0 ? "background-box" : "outline-and-shadow",
        ["sub-back-color"] = "0/0/0/" + N(Fundo > 0 ? Fundo / 100 : 0.8),
        ["sub-margin-y"] = N(34 + Math.Min(0, Altura) * 7.2),
        ["sub-hdr-peak"] = N(Brilho), ["image-subs-hdr-peak"] = N(Brilho),
    };
}
