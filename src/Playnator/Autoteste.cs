using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Input;
using Agrupar = Playnator.Core.Agrupar;

namespace Playnator;

/// <summary>Roteiro usado na compilação para provar que o app toca um filme de verdade.</summary>
sealed partial class Autoteste(MainWindow j, string saida)
{
    readonly Dictionary<string, object?> _r = [];

    /// <summary>Monta uma estante com cópias do filme de teste e confere capas, filtros, ficha, coleção e filme que muda de nome.</summary>
    async Task Estante(string filme)
    {
        var pasta = Directory.CreateDirectory(Path.Combine(saida, "Filmes")).FullName;
        string[] nomes = ["Alvorada.2019.2160p.UHD.BluRay.REMUX.mkv", "O Longo Caminho (2021).mkv", "Zênite 1998 Remux.mkv", "Mar.Aberto.2023.mkv", "Mar Aberto Maré Alta (2025).mkv", "Mar Aberto O Farol (2026).mkv", "A Última Estação de Rádio (2016).mkv", "Norte (2011).mkv", "Serie Teste S01E02.mkv"];
        for (var i = 0; i < nomes.Length; i++)
        {
            // Tamanhos diferentes, como filmes de verdade.
            File.Copy(filme, Path.Combine(pasta, nomes[i]), true);
            await using var f = new FileStream(Path.Combine(pasta, nomes[i]), FileMode.Append);
            f.Write(new byte[i * 16]);
        }
        j.Estante_.Juntar(pasta);
        await j.Estante_.Atualizar();
        var l = j.Estante_.Filmes;
        Item Do(string nome) => l.First(i => i.Nome == nome);
        await Esperar(() => l.All(i => i.Capa is not null), "as capas");
        _r["estante"] = l.Select(i => $"{i.Nome} | {i.Detalhe} | {string.Join(", ", i.Ficha.Rotulos)} | {i.Ficha.Imagem} | {string.Join(", ", i.Ficha.Audios)} | {string.Join(", ", i.Ficha.Legendas)}").ToArray();
        if (l.Count != 9 || Do("Alvorada").Ficha.Ano != 2019 || Do("Alvorada").Ficha.Audios.Count != 2) throw new InvalidOperationException("A estante não ficou certa.");
        await Task.Delay(500);
        await Foto("16-estante-sem-chave");

        // Como o TMDB preencheria, com filmes e pessoas inventados.
        if (Environment.GetEnvironmentVariable("PLAYNATOR_ARTE") is { } arte)
        {
            foreach (var a in Directory.GetFiles(arte)) File.Copy(a, Path.Combine(Imagens.Pasta, Path.GetFileName(a)), true);
            void Encher(string nome, string base_, string genero, double nota, string sinopse, int? colecao = null)
            {
                var f = Do(nome).Ficha;
                (f.Capa, f.Fundo, f.Logo) = (base_ + "-capa.jpg", base_ + "-fundo.jpg", File.Exists(Path.Combine(arte, base_ + "-logo.png")) ? base_ + "-logo.png" : null);
                (f.Generos, f.Nota, f.Sinopse, f.Classificacao, f.Direcao, f.TituloOriginal) = ([.. genero.Split(", ")], nota, sinopse, nota > 8 ? "Livre" : "14 anos", nome.StartsWith("Mar") ? "Marina Torquato" : nota > 7.5 ? "Ivo Salgado" : "Rute Camargo, Ivo Salgado", nome == "Zênite" ? "Zenith" : "");
                (f.ColecaoId, f.ColecaoNome, f.Trailer, f.TmdbId, f.Detalhado) = (colecao, colecao is null ? "" : "Mar Aberto", "teste", 100 + nome.Sum(x => x), true);
                f.Elenco = [new("Davi Monteiro", "Capitão Ravi", "rosto0.jpg"), new("Lúcia Farias", "Teresa", "rosto1.jpg"), new("Caio Benevides", "O faroleiro", "rosto2.jpg"), new("Nina Aguiar", "Doutora Alencar", "rosto3.jpg"), new("Otto Prates", "Voz do rádio", "rosto4.jpg"), new("Helena Duarte", "A irmã", null)];
                if (nome != "Alvorada") f.Elenco = [.. f.Elenco.Where((_, i) => (nome.Length >> i & 1) == 0 || i == 1)];
                Do(nome).Mudou();
            }
            Encher("Alvorada", "alvorada", "Ficção científica, Aventura", 8.1, "No último verão antes da mudança do sol, uma cartógrafa atravessa o deserto atrás do rio que só existe nos mapas do pai. O que ela acha na nascente muda o que sobrou do mundo.");
            Encher("O Longo Caminho", "caminho", "Drama", 7.4, "Dois irmãos cruzam a serra a pé para levar uma carta que ninguém pediu.");
            Encher("Zênite", "zenite", "Suspense, Drama", 7.9, "Uma equipe de resgate sobe a montanha errada e encontra quem não queria ser encontrado.");
            Encher("Mar Aberto", "mar1", "Suspense", 7.2, "Um navio some do radar e volta três dias depois sem ninguém a bordo.", 9);
            Encher("Mar Aberto Maré Alta", "mar2", "Suspense", 6.8, "A maré traz de volta o que o navio levou.", 9);
            Encher("Mar Aberto O Farol", "mar3", "Suspense, Terror", 7.6, "O último farol da costa ainda responde.", 9);
            Encher("A Última Estação de Rádio", "radio", "Drama, Ficção científica", 8.4, "De madrugada, uma locutora percebe que o único ouvinte liga do futuro.");
            Encher("Norte", "norte", "Documentário", 7, "A vida de um projecionista na noite em que o cinema da cidade fecha.");
        }
        (Do("Alvorada").Ficha.Rotulos, Do("Zênite").Ficha.Rotulos, Do("A Última Estação de Rádio").Ficha.Rotulos) = (["4K", "Dolby Vision", "Atmos"], ["1080p"], ["4K", "HDR"]);
        foreach (var i in l) i.Ficha.Duracao = 6000 + i.Nome.Length * 130;
        j.Estante_.Lembrar(Do("Norte").Ficha.Caminho, 2000, 6650, false);
        await Task.Delay(30);
        j.Estante_.Lembrar(Do("O Longo Caminho").Ficha.Caminho, 5000, 7950, false);
        await Task.Delay(30);
        j.Estante_.Lembrar(Do("Alvorada").Ficha.Caminho, 3000, 7040, false);
        j.Estante_.MarcarVisto(Do("Zênite"), true);
        await Task.Delay(1500);
        await Foto("8-estante");
        if (j.Estante_.Continuar.Count != 2 || j.Estante_.Destaque?.Nome != "Alvorada" || Environment.GetEnvironmentVariable("PLAYNATOR_ARTE") is not null && j.Estante_.Colecoes.Count != 1) throw new InvalidOperationException("Faltou uma fileira da estante.");
        j.Rolagem.ScrollToVerticalOffset(560);
        await Task.Delay(500);
        await Foto("17-fileiras");
        if (Environment.GetEnvironmentVariable("PLAYNATOR_ARTE") is not null)
        {
            j.Rolagem.ScrollToVerticalOffset(980);
            // Todos os jeitos de juntar têm o que mostrar nesta estante.
            if (j.Estante_.Tipos.Count != Enum.GetValues<Agrupar>().Length) throw new InvalidOperationException("Faltou tipo de coleção: " + string.Join(", ", j.Estante_.Tipos));
            foreach (var t in j.Estante_.Tipos.ToArray())
            {
                j.EscolherTipo(t);
                await Task.Delay(350);
                _r["coleções " + t] = j.Estante_.Colecoes.Select(c => $"{c.Nome}: {string.Join(", ", c.Filmes.Select(i => i.Nome))}").ToArray();
                if (j.Estante_.Tipo != t || j.Estante_.Colecoes.Count == 0) throw new InvalidOperationException("Coleção vazia: " + t);
                if (t is Agrupar.Atores or Agrupar.Decadas or Agrupar.Duracao) await Foto("44-colecoes-" + t.ToString().ToLowerInvariant());
            }
            j.TodasAsColecoes.IsChecked = true;
            j.EscolherTipo(Agrupar.Atores);
            j.TodasAsColecoes.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(400);
            await Foto("45-colecoes-todas");
            j.TodasAsColecoes.IsChecked = false;
            j.TodasAsColecoes.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            j.EscolherTipo(Agrupar.Sagas);
        }
        j.Estante_.Filtrar(j.Estante_.Filtro with { Selos = new HashSet<string> { "4K" }, NaoVistos = true });
        await Task.Delay(500);
        await Foto("18-filtro");
        if (l.Count != 2) throw new InvalidOperationException("O filtro devia deixar 2 filmes, deixou " + l.Count);
        j.Estante_.Filtrar(new());
        j.Busca.Text = "lucia far";
        await Task.Delay(300);
        if (l.Count == 0 && Environment.GetEnvironmentVariable("PLAYNATOR_ARTE") is not null) throw new InvalidOperationException("A busca por ator não achou nada.");
        j.Busca.Text = "";

        j.MostrarFicha(Do("Alvorada"));
        await Task.Delay(1200);
        await Foto("9-ficha");
        j.FichaRolagem.ScrollToEnd();
        await Task.Delay(500);
        await Foto("19-ficha-fim");
        j.MostrarFicha(Do("Mar Aberto"));
        await Task.Delay(700);
        j.FichaRolagem.ScrollToEnd();
        await Task.Delay(400);
        await Foto("20-ficha-colecao");
        Tecla(Key.Escape);
        if (j.Estante_.Colecoes.Count > 0)
        {
            j.MostrarColecao(j.Estante_.Colecoes[0]);
            await Task.Delay(1000);
            await Foto("21-colecao");
            Tecla(Key.Escape);
        }
        var errado = new JanelaFilmeErrado(j, Do("Norte"));
        errado.Show();
        await Task.Delay(500);
        errado.Mostrar([new(1, "Norte", "North", 2011, "A vida de um projecionista na noite em que o cinema da cidade fecha. Entre um rolo e outro, ele conta a história de cada poltrona.", null, null, 7), new(2, "Rumo ao Norte", "Rumo ao Norte", 1994, "Uma família troca o litoral pela neve.", null, null, 6)]);
        await Task.Delay(400);
        await Foto("22-filme-errado");
        errado.Close();

        // Aberto pela estante, o player mostra o nome e a capa de verdade.
        j.Abrir(Do("Alvorada").Ficha.Caminho, true);
        await Esperar(() => j.Tocando && j.Motor!.LerNumero("time-pos") > 0.5, "o filme da estante");
        Tecla(Key.Space);
        j.Sobreposicao.MostrarBarras();
        await Task.Delay(1500);
        j.Sobreposicao.MostrarBarras();
        await Foto("31-player-com-capa");
        j.Sobreposicao.MostrarProcesso("Conferindo a sincronia da legenda");
        await Task.Delay(900);
        await Foto("38-andamento-filme");
        j.Sobreposicao.MostrarProcesso("Baixando a IA de tradução: 42%");
        await Task.Delay(300);
        await Foto("39-andamento-baixando");
        if (!j.Sobreposicao.Processo.Aberto || !j.Sobreposicao.IsVisible) throw new InvalidOperationException("O quadro de andamento não apareceu sobre o filme.");
        j.Sobreposicao.Processo.Recolher();
        j.Sobreposicao.MostrarProcesso("Baixando a IA de tradução: 43%");
        await Task.Delay(900);
        if (j.Sobreposicao.Processo.Aberto) throw new InvalidOperationException("O quadro voltou depois de escondido.");
        var sinais = new Core.Sinais(null, true, false, 11, 42, 180);
        j.Sobreposicao.Processo.Concluir(Core.Motivo.Curto(Core.Gargalo.InternetDeLa, "Ana"), Core.Motivo.Longo(Core.Gargalo.InternetDeLa, "Ana", sinais));
        await Task.Delay(500);
        await Foto("41-motivo");
        if (!j.Sobreposicao.Processo.Aberto) throw new InvalidOperationException("O motivo não apareceu.");
        j.Sobreposicao.MostrarProcesso(null);
        Tecla(Key.Back);
        await Esperar(() => !j.Tocando, "voltar para a estante");
        await Task.Delay(500);

        // O quadro do meio da tela, na estante e sobre o filme.
        j.Processo.Mostrar("Baixando o Playnator 9.9: 42%", "Quando terminar, ele instala e abre de novo sozinho.");
        await Task.Delay(900);
        await Foto("37-andamento-estante");
        if (!j.Processo.Aberto) throw new InvalidOperationException("O quadro de andamento não apareceu.");
        j.Processo.Fechar();

        // Duas pessoas batem na porta: uma entra, a outra não, e a janela some.
        var porta = new Core.Portaria { Paciencia = 120 };
        var (ana, caio) = (Core.Portaria.NovoPasse(), Core.Portaria.NovoPasse());
        porta.Bater(ana, "Ana");
        porta.Bater(caio, "Caio");
        var porteiro = new JanelaPorteiro(porta, "Com o seu link, para assistir junto com você. Só deixe se você conhece.", () => { });
        porteiro.Show();
        await Task.Delay(800);
        await Foto("40-porteiro");
        if (porteiro.IsActive) throw new InvalidOperationException("O aviso da porta tomou o teclado.");
        porteiro.Responder(true);
        porteiro.Atualizar();
        porteiro.Responder(false);
        porteiro.Atualizar();
        if (porta.Nome(ana) != "Ana" || porta.Nome(caio) is not null || porteiro.IsVisible) throw new InvalidOperationException("A porta não respondeu direito.");

        var relato = new JanelaRelato(j);
        relato.Show();
        await Esperar(() => relato.Pronto, "o relato ficar pronto");
        await Task.Delay(300);
        await Foto("42-relato");
        _r["relato"] = relato.Texto;
        if (relato.Texto.Contains(pasta, StringComparison.OrdinalIgnoreCase) || relato.Texto.Contains("Lagoa", StringComparison.OrdinalIgnoreCase) || relato.Texto.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("O relato conta o que não devia.");
        relato.Close();

        var convite = new JanelaJunto(j);
        convite.Show();
        convite.MostrarQr("https://palavra-outra-coisa-longa.trycloudflare.com/0123456789abcdef0123456789abcdef/");
        await Task.Delay(700);
        await Foto("43-qr");
        convite.Close();

        // Mudar o nome do arquivo não pode apagar o ponto do filme.
        var antes = Do("O Longo Caminho").Ficha.Posicao;
        File.Move(Path.Combine(pasta, nomes[1]), Path.Combine(Directory.CreateDirectory(Path.Combine(pasta, "Outra pasta")).FullName, "Longo Caminho Novo.mkv"));
        await j.Estante_.Atualizar();
        var mudou = l.FirstOrDefault(i => i.Ficha.Caminho.EndsWith("Longo Caminho Novo.mkv"))?.Ficha;
        _r["mudouDeLugar"] = $"{mudou?.Nome}, {mudou?.Posicao}";
        if (l.Count != 9 || mudou?.Posicao != antes || antes == 0) throw new InvalidOperationException("O filme perdeu o ponto ao mudar de lugar.");

        // O mesmo filme em outra pasta, com o tamanho certo e vazio por dentro, como um download que mal começou.
        var baixando = Path.Combine(Directory.CreateDirectory(Path.Combine(pasta, "Baixando")).FullName, "Lagoa.Seca.2020.2160p.mkv");
        var inteiro = Path.Combine(pasta, "Lagoa Seca (2020).mkv");
        void Vazia(long tamanho) { using var v = new FileStream(baixando, FileMode.Create); using (var o = File.OpenRead(filme)) { var b = new byte[Math.Min(200_000, (int)Math.Min(int.MaxValue, o.Length / 20))]; o.ReadExactly(b); v.Write(b); } v.SetLength(tamanho); }
        Vazia(new FileInfo(filme).Length + 5000);
        await j.Estante_.Atualizar();
        var lagoa = Do("Lagoa Seca");
        _r["incompleto"] = $"{lagoa.Aviso}, {lagoa.Ficha.Vazio:0.00}";
        await Foto("33-incompleto");
        if (lagoa.Aviso != "Incompleto") throw new InvalidOperationException("Não notou o arquivo incompleto.");
        var (inicio, disco) = (DateTime.UtcNow, 0L);
        j.Abrir(baixando, true);
        await Esperar(() => j.AvisoTexto.Text.Contains("incompleto") && !j.Tocando && j.Inicio.IsVisible, "o aviso de arquivo incompleto");
        _r["avisouEm"] = Math.Round((DateTime.UtcNow - inicio).TotalSeconds, 1);
        await Task.Delay(1500);
        if (j.Tocando) throw new InvalidOperationException("O arquivo incompleto continuou aberto.");
        await Foto("34-aviso-incompleto");
        File.Copy(filme, inteiro, true);
        await using (var f = new FileStream(inteiro, FileMode.Append)) f.Write(new byte[4000]);
        await j.Estante_.Atualizar();
        lagoa = Do("Lagoa Seca");
        _r["copias"] = l.Count(i => i.Nome == "Lagoa Seca") + ", " + Path.GetFileName(lagoa.Ficha.Caminho) + ", " + string.Join(" | ", j.Estante_.OutrasCopias(lagoa).Select(x => x.Copia));
        if (l.Count != 10 || lagoa.Ficha.Caminho != inteiro || j.Estante_.OutrasCopias(lagoa).Count != 1) throw new InvalidOperationException("As cópias do mesmo filme não viraram um cartaz só.");
        j.MostrarFicha(lagoa);
        await Task.Delay(700);
        j.FichaRolagem.ScrollToEnd();
        await Task.Delay(400);
        await Foto("35-ficha-copias");
        Tecla(Key.Escape);

        // Disco desligado: a pasta some, mas os filmes continuam na estante, apagados, e não viram repetidos.
        var fora = Directory.CreateDirectory(Path.Combine(saida, "Disco")).FullName;
        foreach (var (n, k) in new[] { ("Lagoa Seca (2020).mkv", 6000), ("Vento de Longe (2018).mkv", 7000) }) { File.Copy(filme, Path.Combine(fora, n), true); await using var f = new FileStream(Path.Combine(fora, n), FileMode.Append); f.Write(new byte[k]); }
        j.Estante_.Juntar(fora);
        await j.Estante_.Atualizar();
        if (l.Count != 11 || Do("Vento de Longe").Aviso != "") throw new InvalidOperationException("A segunda pasta não entrou.");
        Directory.Move(fora, fora + "2");
        await j.Estante_.Atualizar();
        _r["desligado"] = Do("Vento de Longe").Aviso + ", " + l.Count;
        await Foto("36-disco-desligado");
        if (l.Count != 11 || Do("Vento de Longe").Aviso != "Disco desligado" || Do("Lagoa Seca").Ficha.Caminho != inteiro || Do("Vento de Longe").Ficha.Duracao < 1) throw new InvalidOperationException("O disco desligado bagunçou a estante.");
        Directory.Move(fora + "2", fora);
        await j.Estante_.Atualizar();
        if (Do("Vento de Longe").Aviso != "") throw new InvalidOperationException("O disco voltou e a estante não notou.");
        j.Estante_.Tirar(fora);
        File.Delete(baixando);
        File.Delete(inteiro);
        await j.Estante_.Atualizar();
    }

    /// <summary>Capítulos, cenas na barra, foto e a janelinha.</summary>
    async Task Novidades()
    {
        await Esperar(() => j.Motor!.LerNumero("chapter-list/count") == 3, "os capítulos");
        await Esperar(() => j.Cenas is not null, "as cenas da barra");
        j.Sobreposicao.MostrarBarras();
        await Task.Delay(300);
        if (j.Sobreposicao.TituloFilme.Text != "Ação & teste") throw new InvalidOperationException("O título no player ficou: " + j.Sobreposicao.TituloFilme.Text);
        j.Sobreposicao.Simular(12);
        await Esperar(() => j.Cenas!.Pedir(12) is not null, "a cena da barra");
        j.Sobreposicao.Simular(12);
        await Task.Delay(300);
        await Foto("23-cena-na-barra");
        j.Sobreposicao.Simular(null);
        j.Sobreposicao.Capitulos.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Task.Delay(400);
        await Foto("24-capitulos");
        j.Sobreposicao.FecharMenu();
        Tecla(Key.PageDown);
        await Esperar(() => Math.Abs(j.Motor!.LerNumero("time-pos") - 8) < 0.2 || Math.Abs(j.Motor.LerNumero("time-pos") - 15) < 0.2, "o próximo capítulo");
        Tecla(Key.PageUp);
        await Task.Delay(1200);
        _r["capitulo"] = j.Motor!.LerNumero("time-pos");

        var foto = await j.Fotografar();
        if (foto is null) throw new InvalidOperationException("A foto da cena não saiu.");
        var b = new System.Windows.Media.Imaging.JpegBitmapEncoder();
        b.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(foto)));
        await using (var f = File.Create(Path.Combine(saida, "25-foto-da-cena.jpg"))) b.Save(f);
        _r["foto"] = $"{Path.GetFileName(foto)}, {b.Frames[0].PixelWidth}x{b.Frames[0].PixelHeight}";

        Tecla(Key.J);
        await Task.Delay(1200);
        j.Sobreposicao.MostrarBarras();
        await Task.Delay(400);
        await Foto("26-janelinha");
        _r["janelinha"] = $"{j.EmJanelinha}, {j.ActualWidth:0}x{j.ActualHeight:0}, por cima {(Win.GetWindowLongPtrW(new System.Windows.Interop.WindowInteropHelper(j).Handle, -20) & 8) != 0}";
        if (!j.EmJanelinha || j.ActualWidth > 700 || Math.Abs(j.ActualWidth / j.ActualHeight - 16.0 / 9) > 0.05) throw new InvalidOperationException("A janelinha não ficou certa.");
        Tecla(Key.J);
        await Task.Delay(700);
        if (j.EmJanelinha || j.ActualWidth < 820) throw new InvalidOperationException("Não voltou da janelinha.");

        using var midia = Midia.Criar(new System.Windows.Interop.WindowInteropHelper(j).Handle);
        if (midia is not null) { await midia.Mostrar("Ação & teste", "2019", null, true); midia.Andamento(false, 5, 22, true); }
        _r["teclasDeMidia"] = midia is not null;
    }

    /// <summary>Confere se cada resposta muda o som do jeito certo e se o teste passa por todas as caixas.</summary>
    async Task Som()
    {
        _r["saidaDoWindows"] = SomDoWindows.Canais()?.ToString() ?? "nenhuma";
        var w = new JanelaSom(j, (6, 0x60F));
        w.Show();
        await Task.Delay(700);
        await Foto("11-som");
        w.Som.Explicar(Onde.Fone);
        await Task.Delay(500);
        await Foto("12-som-fone");
        w.Som.Escolher(Onde.Receiver);
        w.Som.Explicar(Onde.Receiver);
        await Esperar(() => j.Motor!.Ler("audio-spdif") == "ac3,eac3,dts-hd,truehd", "o áudio direto");
        await Task.Delay(500);
        await Foto("13-som-receiver");
        w.Som.Escolher(Onde.Caixas);
        w.Som.Explicar(Onde.Caixas);
        await Esperar(() => j.Motor!.Ler("audio-channels") == "auto-safe" && j.Motor.Ler("audio-spdif") == "", "os canais das caixas");
        w.Som.Testar();
        await Esperar(() => w.Som.Passou.Count > 1, "o teste das caixas");
        await Foto("14-som-caixas");
        await Esperar(() => !w.Som.Testando, "o fim do teste das caixas");
        _r["caixas"] = w.Som.Passou.ToArray();
        if (w.Som.Passou.Count != 6 || w.Som.Passou[^1] != "Subwoofer") throw new InvalidOperationException("O teste não passou por todas as caixas.");
        w.Som.Escolher(Onde.Fone);
        await Esperar(() => j.Motor!.Ler("audio-channels") == "stereo", "os dois canais");
        w.Close();
        if (Config.Ler().Onde != Onde.Fone) throw new InvalidOperationException("A resposta não ficou salva.");
        var sem = new JanelaSom(j, (2, 3));
        sem.Show();
        sem.Som.Escolher(Onde.Caixas);
        await Task.Delay(700);
        await Foto("15-som-windows");
        sem.Som.Escolher(Onde.Fone);
        sem.Close();
    }

    public async Task Rodar(string filme)
    {
        var codigo = 1;
        try
        {
            await Esperar(() => j.Tocando && j.Motor!.LerNumero("time-pos") > 1, "o filme começar");
            if (j.EmTelaCheia) throw new InvalidOperationException("O filme deveria abrir em janela.");
            await Mouse(filme);
            if (Environment.GetEnvironmentVariable("RECADO")?.Contains("[so mouse]") == true) { _r["ok"] = true; Fechar(0); return; }
            Tecla(Key.F);
            await Esperar(() => j.EmTelaCheia, "a tela cheia");
            await Task.Delay(500);
            _r["sobreposicaoEscondida"] = !j.Sobreposicao.IsVisible;
            await Foto("1-filme");

            // Pausado, porque o servidor desenha o vídeo no processador e fica lento.
            Tecla(Key.Space);
            await Esperar(() => j.Motor!.Ler("pause") == "yes", "pausar para a foto");
            j.Sobreposicao.MostrarBarras();
            Tecla(Key.I);
            await Esperar(() => j.Sobreposicao.TecnicoNaTela, "o painel técnico");
            await Task.Delay(500);
            await Foto("2-controles");
            _r["tecnico"] = MainWindow.DadosTecnicos(j.Motor!, "\\\\.\\DISPLAY1").Select(x => $"{x.Item1}: {x.Item2}").ToArray();
            _r["faixas"] = j.Motor!.LerFaixas().Select(f => $"{(f.Selecionada ? "*" : " ")} {f.Tipo}: {Core.Faixas.Nome(f)}").ToArray();
            _r["vo"] = j.Motor.Ler("current-vo");
            _r["contexto"] = j.Motor.Ler("current-gpu-context");

            j.Sobreposicao.Ajustes.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Esperar(() => j.Sobreposicao.MenuAberto, "o menu");
            await Task.Delay(500);
            await Foto("3-ajustes");
            j.Sobreposicao.FecharMenu();
            j.Sobreposicao.Legendas.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(500);
            await Foto("3-legendas");
            j.Sobreposicao.FecharMenu();
            Tecla(Key.I);
            await Novidades();
            Tecla(Key.F);
            await Esperar(() => j.EmTelaCheia, "voltar à tela cheia");

            var antes = j.Motor.Ler("sid");
            Tecla(Key.S);
            await Esperar(() => j.Motor.Ler("sid") != antes, "a legenda trocar");
            Tecla(Key.Space);
            await Esperar(() => j.Motor.Ler("pause") == "no", "voltar a tocar");
            Tecla(Key.F);
            await Task.Delay(1200);
            _r["saiuDaTelaCheia"] = !j.EmTelaCheia;
            j.Sobreposicao.MostrarBarras();
            await Task.Delay(500);
            await Foto("4-janela");
            j.Sobreposicao.EsconderBarras();
            j.TrocarPerfil(true);
            var (t0, r0) = (j.Motor.LerNumero("time-pos"), DateTime.UtcNow);
            await Task.Delay(4000);
            _r["ritmoPerfilLeve"] = Math.Round((j.Motor.LerNumero("time-pos") - t0) / (DateTime.UtcNow - r0).TotalSeconds, 2);
            Tecla(Key.F);
            await Task.Delay(800);
            j.Motor.Comando("seek", "19", "absolute");
            await Esperar(() => !j.Tocando, "o filme terminar", 60);
            _r["voltouParaJanela"] = !j.EmTelaCheia;
            await Task.Delay(500);
            await Foto("5-inicio");
            var boas = j.MostrarBoasVindas();
            await Task.Delay(700);
            await Foto("27-boas-vindas");
            boas.Avancar();
            await Task.Delay(700);
            await Foto("28-boas-vindas-som");
            boas.Avancar();
            await Task.Delay(600);
            await Foto("29-boas-vindas-fim");
            boas.Terminar();
            await Task.Delay(400);
            var novas = new JanelaNovidades { Owner = j };
            novas.Show();
            await Task.Delay(600);
            await Foto("30-novidades");
            novas.Close();
            var conta = new JanelaAjustes(j);
            conta.Show();
            for (var i = 0; i < 8; i++)
            {
                conta.Abrir(i);
                await Task.Delay(500);
                await Foto("7-ajustes-" + (i + 1));
            }
            conta.Close();
            j.AbrirAparencia(j);
            await Task.Delay(700);
            await Foto("10-aparencia");
            foreach (System.Windows.Window w in j.OwnedWindows) if (w is JanelaLegenda) w.Close();
            await Som();
            await Estante(filme);
            _r["ok"] = true;
            codigo = 0;
        }
        catch (Exception e) { _r["erro"] = e.ToString(); await Foto("erro"); }
        Fechar(codigo);
    }

    /// <summary>Tradução local de uma legenda em inglês, com o modelo de verdade.</summary>
    public async Task RodarLegendas(string filme)
    {
        var codigo = 1;
        try
        {
            var srt = Path.ChangeExtension(filme, null) + ".pt-BR.srt";
            await Esperar(() => j.Tocando && j.Motor!.LerNumero("time-pos") > 2.4, "o filme começar");
            Tecla(Key.Space);
            await Esperar(() => File.Exists(srt), "a tradução do disco", 1500);
            _r["doDisco"] = File.ReadAllText(srt).Split("\r\n");
            await Task.Delay(1500);
            await Foto("6-traduzida");
            _r["legendaAtual"] = j.Motor!.LerFaixas().Where(f => f.Tipo == "sub").Select(f => (f.Selecionada ? "* " : "  ") + Core.Faixas.Nome(f)).ToArray();
            if (j.Motor!.LerFaixas().Where(f => f.Tipo == "sub" && f.Externa).ToList() is not [{ Selecionada: true }]) throw new InvalidOperationException("A legenda final deveria ser a única externa e estar ligada.");
            Tecla(Key.X);
            await Esperar(() => Math.Abs(j.Motor.LerNumero("sub-delay") - 0.1) < 0.001, "o ajuste manual");
            _r["ok"] = true;
            codigo = 0;
        }
        catch (Exception e) { _r["erro"] = e + "\n" + j.EstadoLegenda; await Foto("erro"); }
        Fechar(codigo);
    }

    void Fechar(int codigo)
    {
        File.WriteAllText(Path.Combine(saida, "resultado.json"), JsonSerializer.Serialize(_r,
            new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        System.Windows.Application.Current.ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
        j.Close();
        System.Windows.Application.Current.Shutdown(codigo);
    }

    void Tecla(Key k) => j.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, System.Windows.PresentationSource.FromVisual(j)!, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    /// <summary>Pede uma captura ao script externo e espera ele responder.</summary>
    async Task Foto(string nome)
    {
        var pedido = Path.Combine(saida, nome + ".pedir");
        File.WriteAllText(pedido, "");
        for (var i = 0; i < 80 && File.Exists(pedido); i++) await Task.Delay(100);
    }

    static async Task Esperar(Func<bool> ok, string oque, int segundos = 40)
    {
        for (var i = 0; i < segundos * 10; i++) { if (ok()) return; await Task.Delay(100); }
        throw new TimeoutException("Demorou demais: " + oque);
    }
}
