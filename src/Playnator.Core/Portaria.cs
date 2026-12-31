using System.Security.Cryptography;

namespace Playnator.Core;

/// <summary>Alguém com o link, à espera de quem convidou deixar entrar.</summary>
public sealed record Visitante(string Passe, string Nome);

/// <summary>
/// A porta da sessão. Ter o link só deixa bater: quem convidou aprova cada pessoa, e aí o passe dela, um número secreto
/// que só ela tem, vale até a sessão acabar. Assim um link que vazou não mostra nada a ninguém.
/// </summary>
public sealed class Portaria
{
    public const int MaximoEsperando = 5, MaximoDeRecusas = 3;
    /// <summary>Segundos sem perguntar de novo até o pedido sumir. Quem espera pergunta a cada segundo.</summary>
    public double Paciencia { get; init; } = 12;

    sealed class Ficha(string nome) { public readonly string Nome = nome; public bool? Entra; public DateTime Visto = DateTime.UtcNow; public readonly DateTime Chegou = DateTime.UtcNow; }
    readonly Dictionary<string, Ficha> _fichas = [];
    int _recusas;

    /// <summary>Alguém bateu ou foi respondido.</summary>
    public event Action? Mudou;

    public static string NovoPasse() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    /// <summary>Depois de algumas recusas ninguém novo incomoda mais. Quem já entrou continua.</summary>
    public bool Fechada { get { lock (_fichas) return _recusas >= MaximoDeRecusas; } }

    public IReadOnlyList<Visitante> Esperando
    {
        get { lock (_fichas) return [.. _fichas.Where(f => f.Value.Entra is null && Presente(f.Value)).OrderBy(f => f.Value.Chegou).Select(f => new Visitante(f.Key, f.Value.Nome))]; }
    }

    bool Presente(Ficha f) => (DateTime.UtcNow - f.Visto).TotalSeconds < Paciencia;

    /// <summary>Nome de quem já foi aprovado, ou null. Vale este, e não o que a pessoa disser depois.</summary>
    public string? Nome(string? passe) { lock (_fichas) return passe is not null && _fichas.TryGetValue(passe, out var f) && f.Entra == true ? f.Nome : null; }

    public Vaga Bater(string? passe, string nome)
    {
        if (passe is not { Length: 32 } || !passe.All(char.IsAsciiLetterOrDigit)) return new(false, "Atualize o Playnator para entrar nesta sessão.");
        if (nome == "") nome = "Convidado";
        lock (_fichas)
        {
            foreach (var (p, f) in _fichas.ToList()) if (p != passe && f.Entra != true && !Presente(f)) _fichas.Remove(p);
            if (_fichas.TryGetValue(passe, out var eu))
            {
                eu.Visto = DateTime.UtcNow;
                if (eu.Entra == true) return new(true, "", false, eu.Nome);
                if (eu.Entra is null) return new(false, "", true, eu.Nome);
                // A recusa já foi contada. Se foi engano, a pessoa pode pedir de novo.
                _fichas.Remove(passe);
                return new(false, "Quem convidou não deixou entrar.");
            }
            if (_recusas >= MaximoDeRecusas) return new(false, "Esta sessão não aceita mais gente. Peça um link novo.");
            if (_fichas.Values.Count(f => f.Entra is null) >= MaximoEsperando) return new(false, "Há muita gente pedindo para entrar. Tente daqui a pouco.");
            // Dois nomes iguais confundiriam quem aprova, e um deles passaria pelo outro.
            var unico = nome;
            for (var i = 2; _fichas.Values.Any(f => string.Equals(f.Nome, unico, StringComparison.CurrentCultureIgnoreCase)); i++) unico = $"{nome} {i}";
            _fichas[passe] = new(nome = unico);
        }
        Mudou?.Invoke();
        return new(false, "", true, nome);
    }

    public void Responder(string passe, bool entra)
    {
        lock (_fichas)
        {
            if (!_fichas.TryGetValue(passe, out var f) || f.Entra is not null) return;
            f.Entra = entra;
            if (!entra) _recusas++;
        }
        Mudou?.Invoke();
    }
}
