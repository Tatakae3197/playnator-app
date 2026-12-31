using System.Globalization;
using System.Runtime.InteropServices;
using Playnator.Core;

namespace Playnator;

/// <summary>Camada fina sobre o libmpv. Os eventos chegam em uma thread própria.</summary>
public sealed unsafe class Mpv : IDisposable
{
    const string Dll = "libmpv-2.dll";
    [DllImport(Dll)] static extern nint mpv_create();
    [DllImport(Dll)] static extern int mpv_initialize(nint h);
    [DllImport(Dll)] static extern void mpv_terminate_destroy(nint h);
    [DllImport(Dll)] static extern void mpv_free(nint p);
    [DllImport(Dll)] static extern nint mpv_error_string(int e);
    [DllImport(Dll)] static extern int mpv_set_option_string(nint h, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, [MarshalAs(UnmanagedType.LPUTF8Str)] string v);
    [DllImport(Dll)] static extern int mpv_set_property_string(nint h, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, [MarshalAs(UnmanagedType.LPUTF8Str)] string v);
    [DllImport(Dll)] static extern nint mpv_get_property_string(nint h, [MarshalAs(UnmanagedType.LPUTF8Str)] string n);
    [DllImport(Dll)] static extern int mpv_observe_property(nint h, ulong id, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, int formato);
    [DllImport(Dll)] static extern int mpv_command_async(nint h, ulong id, nint* args);
    [DllImport(Dll)] static extern int mpv_command(nint h, nint* args);
    [DllImport(Dll)] static extern Evento* mpv_wait_event(nint h, double t);
    [DllImport(Dll)] static extern void mpv_wakeup(nint h);
    [DllImport(Dll)] static extern int mpv_hook_add(nint h, ulong id, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, int prioridade);
    [DllImport(Dll)] static extern int mpv_hook_continue(nint h, ulong id);
    [DllImport(Dll)] static extern int mpv_request_log_messages(nint h, [MarshalAs(UnmanagedType.LPUTF8Str)] string nivel);

    [StructLayout(LayoutKind.Sequential)] struct Evento { public int Id; public int Erro; public ulong Usuario; public nint Dados; }
    [StructLayout(LayoutKind.Sequential)] struct Propriedade { public nint Nome; public int Formato; public nint Dados; }
    [StructLayout(LayoutKind.Sequential)] struct Fim { public int Motivo; public int Erro; }
    [StructLayout(LayoutKind.Sequential)] struct Gancho { public nint Nome; public ulong Id; }
    [StructLayout(LayoutKind.Sequential)] struct Aviso { public nint Parte, Nivel, Texto; public int Grau; }

    const int Texto = 1;
    nint _h;
    Thread? _thread;
    volatile bool _fechando;

    public event Action<string, string?>? Mudou;
    public event Action? Carregado;
    public event Action? AudioReconfigurado;
    /// <summary>Achou um buraco no arquivo e começou a procurar, daí em diante, onde o filme continua.</summary>
    public event Action? Buraco;
    /// <summary>Recebe a mensagem de erro, ou null quando o filme terminou normalmente.</summary>
    public event Action<string?>? Terminou;
    /// <summary>Chamado antes de o mpv escolher as faixas, na thread de eventos.</summary>
    public event Action? AntesDasFaixas;

    public Mpv(IEnumerable<KeyValuePair<string, string>> opcoes, IEnumerable<string> observar)
    {
        _h = mpv_create();
        if (_h == 0) throw new InvalidOperationException("O motor de vídeo não iniciou.");
        foreach (var (n, v) in opcoes)
        {
            var e = mpv_set_option_string(_h, n, v);
            if (e < 0) Log.Escrever($"opção recusada {n}={v}: {Erro(e)}");
        }
        var r = mpv_initialize(_h);
        if (r < 0) throw new InvalidOperationException("O motor de vídeo não iniciou: " + Erro(r));
        foreach (var p in observar) mpv_observe_property(_h, 0, p, Texto);
        mpv_hook_add(_h, 0, "on_preloaded", 0);
        mpv_request_log_messages(_h, "warn");
    }

    /// <summary>Começa a entregar eventos. Chamar depois de assinar todos eles.</summary>
    public void Iniciar()
    {
        _thread = new Thread(Laco) { IsBackground = true, Name = "mpv" };
        _thread.Start();
    }

    static string Erro(int e) => Marshal.PtrToStringUTF8(mpv_error_string(e)) ?? e.ToString();

    void Laco()
    {
        while (!_fechando)
        {
            var ev = mpv_wait_event(_h, -1);
            switch (ev->Id)
            {
                case 1: return;
                case 2 when Marshal.PtrToStringUTF8(((Aviso*)ev->Dados)->Texto)?.Contains("Corrupt file detected") == true: Buraco?.Invoke(); break;
                case 5 when ev->Erro < 0: Log.Escrever($"comando {ev->Usuario} falhou: {Erro(ev->Erro)}"); break;
                case 7:
                    var fim = (Fim*)ev->Dados;
                    // 0 = chegou ao fim, 4 = erro. Parada pedida pelo app (2) já foi tratada por ele.
                    if (fim->Motivo is 0 or 4) Terminou?.Invoke(fim->Motivo == 4 ? Erro(fim->Erro) : null);
                    break;
                case 8: Carregado?.Invoke(); break;
                case 18: AudioReconfigurado?.Invoke(); break;
                case 22:
                    var p = (Propriedade*)ev->Dados;
                    var valor = p->Formato == Texto ? Marshal.PtrToStringUTF8(*(nint*)p->Dados) : null;
                    Mudou?.Invoke(Marshal.PtrToStringUTF8(p->Nome)!, valor);
                    break;
                case 25:
                    var id = ((Gancho*)ev->Dados)->Id;
                    try { AntesDasFaixas?.Invoke(); }
                    catch (Exception e) { Log.Escrever("escolha de faixas: " + e); }
                    mpv_hook_continue(_h, id);
                    break;
            }
        }
    }

    public void Comando(params string[] args) => Comando(false, args);

    /// <summary>Executa e espera. Só fora da thread da interface.</summary>
    public void ComandoJa(params string[] args) => Comando(true, args);

    void Comando(bool esperar, string[] args)
    {
        if (_h == 0) return;
        var p = stackalloc nint[args.Length + 1];
        for (var i = 0; i < args.Length; i++) p[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
        p[args.Length] = 0;
        var e = esperar ? mpv_command(_h, p) : mpv_command_async(_h, 0, p);
        for (var i = 0; i < args.Length; i++) Marshal.FreeCoTaskMem(p[i]);
        if (e < 0) Log.Escrever($"{string.Join(' ', args)}: {Erro(e)}");
    }

    /// <summary>Muda sem esperar. Seguro na thread da interface.</summary>
    public void Definir(string nome, string valor) => Comando("set", nome, valor);

    /// <summary>Muda e espera. Só fora da thread da interface.</summary>
    public void DefinirJa(string nome, string valor)
    {
        var e = mpv_set_property_string(_h, nome, valor);
        if (e < 0) Log.Escrever($"{nome}={valor}: {Erro(e)}");
    }

    public string? Ler(string nome)
    {
        if (_h == 0) return null;
        var p = mpv_get_property_string(_h, nome);
        if (p == 0) return null;
        var s = Marshal.PtrToStringUTF8(p);
        mpv_free(p);
        return s;
    }

    public double LerNumero(string nome) => Numero(Ler(nome));

    public static double Numero(string? s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;

    public List<Faixa> LerFaixas()
    {
        var lista = new List<Faixa>();
        var n = (int)(double.IsNaN(LerNumero("track-list/count")) ? 0 : LerNumero("track-list/count"));
        for (var i = 0; i < n; i++)
        {
            string? P(string x) => Ler($"track-list/{i}/{x}");
            bool B(string x) => P(x) == "yes";
            int I(string x) => int.TryParse(P(x), out var v) ? v : 0;
            lista.Add(new Faixa
            {
                Id = I("id"), Tipo = P("type") ?? "", Idioma = P("lang"), Titulo = P("title"), Codec = P("codec"),
                Perfil = P("codec-profile"), Canais = I("demux-channel-count"), Layout = P("demux-channels"),
                Padrao = B("default"), Forcada = B("forced"), Externa = B("external"), ArquivoExterno = P("external-filename"), ParaSurdos = B("hearing-impaired"),
                Selecionada = B("selected"), IndiceNoArquivo = !B("external") && int.TryParse(P("ff-index"), out var ff) ? ff : null, DolbyVision = I("dolby-vision-profile") is > 0 and var d ? d : null,
            });
        }
        return lista;
    }

    public void Dispose()
    {
        if (_h == 0) return;
        _fechando = true;
        mpv_wakeup(_h);
        _thread?.Join(3000);
        var h = _h;
        _h = 0;
        mpv_terminate_destroy(h);
    }
}
