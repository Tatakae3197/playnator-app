using System.Text.Json;

namespace Playnator.Core;

/// <summary>Problema explicado para a pessoa. O texto pode ser mostrado como está.</summary>
public sealed class AvisoException(string mensagem) : Exception(mensagem);

/// <summary>
/// Lê e grava os arquivos do app sem risco de perda. A gravação vai para um arquivo novo e só depois troca de lugar
/// com o antigo, que vira cópia. Se a luz cair no meio, a leitura usa a cópia.
/// </summary>
public static class Guarda
{
    const string Copia = ".antes", Novo = ".novo";

    public static T? Ler<T>(string caminho) where T : class
    {
        foreach (var c in new[] { caminho, caminho + Copia })
            try { if (JsonSerializer.Deserialize<T>(File.ReadAllBytes(c)) is { } v) return v; }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return null;
    }

    public static void Salvar<T>(string caminho, T valor)
    {
        using (var f = new FileStream(caminho + Novo, FileMode.Create))
        {
            JsonSerializer.Serialize(f, valor);
            f.Flush(true); // garante que saiu da memória e chegou ao disco
        }
        // Um arquivo estragado nunca toma o lugar da cópia boa.
        if (File.Exists(caminho) && Inteiro(caminho)) File.Replace(caminho + Novo, caminho, caminho + Copia, true);
        else File.Move(caminho + Novo, caminho, true);
    }

    static bool Inteiro(string caminho)
    {
        try { using var d = JsonDocument.Parse(File.ReadAllBytes(caminho)); return true; }
        catch (Exception e) when (e is IOException or JsonException) { return false; }
    }
}
