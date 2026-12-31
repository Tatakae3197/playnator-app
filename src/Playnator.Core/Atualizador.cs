using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace Playnator.Core;

/// <summary>O que foi assinado na publicação. O app só instala se tudo conferir.</summary>
public sealed record Manifesto(string Versao, string Arquivo, long Tamanho, string Sha256);

public sealed record NovaVersao(Manifesto Manifesto, string Endereco, string Notas);

/// <summary>
/// Atualização pelas Releases do GitHub, com instalador assinado. O repositório é público e dispensa chave; quem ainda
/// tem uma, da época em que ele era privado, segue atualizando mesmo depois de ela vencer.
/// </summary>
public sealed class Atualizador(HttpClient http, string? chaveDeLeitura, string? chavePublica = null)
{
    /// <summary>Par da chave privada guardada no segredo PLAYNATOR_SIGNING_PRIVATE_KEY.</summary>
    const string ChavePublica = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEI9w0AzTS3RbKO8oOURVhA5YyCYlbp+3FUpJcnpfX6wnUXhsdkbxqe7frGpfqm4TlLh6BGcG4ts4SkxuiLjLysA==";
    public const string Repositorio = "Tatakae3197/playnator-app";
    const string Releases = "https://api.github.com/repos/" + Repositorio + "/releases/latest";

    async Task<HttpResponseMessage> Pedir(string url, string tipo, CancellationToken ct)
    {
        async Task<HttpResponseMessage> Com(string? chave)
        {
            using var p = new HttpRequestMessage(HttpMethod.Get, url);
            if (chave is not null) p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chave);
            p.Headers.UserAgent.ParseAdd("Playnator");
            p.Headers.Accept.ParseAdd(tipo);
            return await http.SendAsync(p, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        var r = await Com(chaveDeLeitura);
        if (r.IsSuccessStatusCode) return r;
        var codigo = r.StatusCode;
        r.Dispose();
        if (chaveDeLeitura is null)
            throw new AvisoException(codigo == HttpStatusCode.NotFound ? "Não achei nenhuma versão publicada. Tente mais tarde." : $"O GitHub respondeu com erro {(int)codigo}. Tente mais tarde.");
        if (codigo is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            r = await Com(null);
            if (r.IsSuccessStatusCode) return r;
            r.Dispose();
        }
        throw new AvisoException(codigo switch
        {
            HttpStatusCode.Unauthorized => "A chave de atualização venceu ou está errada. Crie outra em Ajustes.",
            HttpStatusCode.Forbidden or HttpStatusCode.NotFound => "A chave de atualização não tem acesso ao repositório playnator.",
            _ => $"O GitHub respondeu com erro {(int)codigo}.",
        });
    }

    /// <summary>Devolve a versão nova, ou null quando esta já é a última.</summary>
    public async Task<NovaVersao?> Verificar(Version atual, CancellationToken ct)
    {
        using var r = await Pedir(Releases, "application/vnd.github+json", ct);
        var j = await r.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (!Version.TryParse((j.GetProperty("tag_name").GetString() ?? "").TrimStart('v'), out var v) || v <= Normal(atual)) return null;
        var arquivos = j.GetProperty("assets").EnumerateArray().ToDictionary(a => a.GetProperty("name").GetString()!, a => a.GetProperty("url").GetString()!);
        if (!arquivos.TryGetValue("latest.json", out var urlManifesto) || !arquivos.TryGetValue("latest.json.sig", out var urlAssinatura))
            throw new AvisoException("A versão nova não está assinada, então não vou instalar.");
        var manifesto = await Bytes(urlManifesto, ct);
        var m = Conferir(manifesto, await Bytes(urlAssinatura, ct));
        // A versão vem do manifesto assinado, e não do nome da Release.
        if (Version.Parse(m.Versao) != v || !arquivos.TryGetValue(m.Arquivo, out var url)) throw new AvisoException("A versão nova está incompleta. Tente mais tarde.");
        return new(m, url, j.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
    }

    static Version Normal(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    async Task<byte[]> Bytes(string url, CancellationToken ct)
    {
        using var r = await Pedir(url, "application/octet-stream", ct);
        return await r.Content.ReadAsByteArrayAsync(ct);
    }

    public Manifesto Conferir(byte[] manifesto, byte[] assinatura)
    {
        using var k = ECDsa.Create();
        k.ImportSubjectPublicKeyInfo(Convert.FromBase64String(chavePublica ?? ChavePublica), out _);
        bool ok;
        try { ok = k.VerifyData(manifesto, Convert.FromBase64String(System.Text.Encoding.ASCII.GetString(assinatura).Trim()), HashAlgorithmName.SHA256); }
        catch (FormatException) { ok = false; }
        if (!ok) throw new AvisoException("A assinatura da versão nova não confere, então não vou instalar.");
        return JsonSerializer.Deserialize<Manifesto>(manifesto, JsonSerializerOptions.Web)!;
    }

    /// <summary>
    /// Confere de novo na hora de instalar e deixa o arquivo preso até lá. Entre baixar e instalar podem passar horas, e
    /// outro programa poderia trocar o instalador nesse meio tempo. Null se ele mudou.
    /// </summary>
    public static FileStream? Travar(string caminho, Manifesto m)
    {
        var f = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (f.Length == m.Tamanho && Convert.ToHexStringLower(SHA256.HashData(f)) == m.Sha256) return f;
        f.Dispose();
        return null;
    }

    public async Task Baixar(NovaVersao n, string destino, Action<double> progresso, CancellationToken ct)
    {
        using var r = await Pedir(n.Endereco, "application/octet-stream", ct);
        long ja = 0;
        using var soma = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var de = await r.Content.ReadAsStreamAsync(ct))
        await using (var para = File.Create(destino))
        {
            var b = new byte[1 << 18];
            int lidos;
            // Nunca grava mais do que o manifesto assinado promete.
            while (ja <= n.Manifesto.Tamanho && (lidos = await de.ReadAsync(b, ct)) > 0)
            {
                soma.AppendData(b, 0, lidos);
                await para.WriteAsync(b.AsMemory(0, lidos), ct);
                progresso((double)(ja += lidos) / n.Manifesto.Tamanho);
            }
        }
        if (ja == n.Manifesto.Tamanho && Convert.ToHexStringLower(soma.GetHashAndReset()) == n.Manifesto.Sha256) return;
        File.Delete(destino);
        throw new AvisoException("O download da versão nova veio com defeito. Tente de novo.");
    }
}
