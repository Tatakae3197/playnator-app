static class Temporario
{
    /// <summary>No Windows, um envio que ainda está terminando segura o arquivo por um instante. Sobrar um temporário não é defeito do app.</summary>
    public static void Apagar(string caminho) { try { File.Delete(caminho); } catch (IOException) { } }
}
