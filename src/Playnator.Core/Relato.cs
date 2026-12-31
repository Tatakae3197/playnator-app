using System.Text.RegularExpressions;

namespace Playnator.Core;

/// <summary>
/// Prepara o relato de um problema. Ele vai para uma página pública, então sai sem nome de filme, de pasta, de pessoa,
/// sem endereço de internet e sem link de convite.
/// </summary>
public static partial class Relato
{
    [GeneratedRegex(@"\b[a-z][a-z0-9+.\-]{1,20}://\S+", RegexOptions.IgnoreCase)] private static partial Regex Links();
    [GeneratedRegex(@"\b[a-z0-9\-]+(\.[a-z0-9\-]+)*\.(com|net|org|link|io|br|computer|dev|app)\b(/\S*)?", RegexOptions.IgnoreCase)] private static partial Regex Sites();
    [GeneratedRegex(@"[\w.+\-]+@[\w\-]+(\.[\w\-]+)+")] private static partial Regex Correios();
    [GeneratedRegex(@"(\b[a-z]:[\\/]|\\\\)[^""<>|:*?\r\n]*", RegexOptions.IgnoreCase)] private static partial Regex Pastas();
    [GeneratedRegex(@"\b\d{1,3}(\.\d{1,3}){3}(:\d+)?\b")] private static partial Regex Ip4();
    [GeneratedRegex(@"(?<![\w:])(?=[0-9a-f:]*(::|(:[0-9a-f]{1,4}){4}))[0-9a-f:]{4,}(%\w+)?", RegexOptions.IgnoreCase)] private static partial Regex Ip6();
    [GeneratedRegex(@"\b[A-Za-z0-9_\-]{24,}\b")] private static partial Regex Codigos();
    [GeneratedRegex("\"[^\"\r\n]*\"")] private static partial Regex Aspas();
    [GeneratedRegex(@"^(legenda \d+) \(.*\):")] private static partial Regex Lancamento();
    [GeneratedRegex(@"^\d{4}-\d\d-\d\d (\d\d:\d\d:\d\d)(\.\d+)? ")] private static partial Regex Hora();

    /// <param name="nomes">O que mais não pode aparecer: títulos e arquivos da estante, nome da pessoa e do computador.</param>
    public static string Limpar(string linha, IEnumerable<string> nomes)
    {
        var hora = "";
        if (Hora().Match(linha) is { Success: true } h) (hora, linha) = (h.Groups[1].Value + " ", linha[h.Length..]);
        linha = Lancamento().Replace(linha, "$1:");
        linha = Links().Replace(linha, "[link]");
        linha = Correios().Replace(linha, "[e-mail]");
        linha = Pastas().Replace(linha, "[arquivo]");
        linha = Aspas().Replace(linha, "[texto]");
        foreach (var n in nomes) linha = linha.Replace(n, "[nome]", StringComparison.CurrentCultureIgnoreCase);
        linha = Sites().Replace(linha, "[site]");
        linha = Ip4().Replace(linha, "[ip]");
        linha = Ip6().Replace(linha, "[ip]");
        linha = Codigos().Replace(linha, "[código]");
        return hora + linha;
    }

    /// <summary>As últimas linhas do registro, já limpas.</summary>
    public static string Registro(IEnumerable<string> linhas, IEnumerable<string> nomes, int maximo = 60)
    {
        // Os mais longos primeiro: "Duna Parte 2" tem de sair antes de "Duna". Pedaços curtos demais apagariam o texto todo.
        var l = nomes.Where(n => n.Trim().Length > 2).Select(n => n.Trim()).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderByDescending(n => n.Length).ToList();
        return string.Join("\n", linhas.TakeLast(maximo).Select(x => Limpar(x, l) is { Length: > 260 } c ? c[..260] + "..." : Limpar(x, l)));
    }

    /// <summary>A parte técnica, no formato da página do GitHub.</summary>
    public static string Tecnico(string computador, string registro) =>
        // Três crases no meio do registro fechariam o quadro antes da hora.
        computador.Trim() + "\n\n### Últimos registros\n\n```text\n" + registro.Replace("```", "'''").Trim() + "\n```";
}
