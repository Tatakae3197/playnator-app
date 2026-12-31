# Playnator

Player de filmes para Windows, feito para remux de Blu-ray 4K: imagem e som fiéis ao disco, legenda em português procurada sozinha, estante com capas e um jeito de assistir junto com quem está longe.

É grátis, sem anúncio e sem fins comerciais. A interface é só em português.

## Baixar

O instalador fica em [Releases](https://github.com/Tatakae3197/playnator-app/releases/latest). Depois disso o app se atualiza sozinho pelo botão Atualizar, e só instala o que tiver a assinatura do projeto.

O Windows avisa que não reconhece o programa, porque o instalador ainda não tem certificado pago. Para seguir, clique em **Mais informações** e em **Executar assim mesmo**.

## O que precisa

- Windows 10 (versão 1809 ou mais nova) ou Windows 11, de 64 bits.
- Placa de vídeo que abra HEVC de 10 bits, para filmes em 4K. As da NVIDIA, AMD e Intel dos últimos anos abrem.
- Para as capas, uma chave grátis do [TMDB](https://www.themoviedb.org/settings/api). Para as legendas, uma conta grátis da [OpenSubtitles](https://www.opensubtitles.com/en/consumers). As duas são opcionais.

| | Assistir | Transmitir a tela e comprimir para os outros |
|---|---|---|
| AMD | Testado em placa de verdade | Testado em placa de verdade |
| NVIDIA | Deve funcionar, ainda sem teste em placa de verdade | Idem |
| Intel | Deve funcionar, ainda sem teste em placa de verdade | Idem |
| Sem placa compatível | Pelo processador, melhor até 1080p | Pelo processador, até 1080p |
| Mac, celular e Linux | Pelo navegador, com o link de quem convida, no Wi-Fi, no 4G e no 5G | Não |

Testou em NVIDIA ou Intel? Conte em [Issues](https://github.com/Tatakae3197/playnator-app/issues), com o modelo da placa. O botão Relatar problema, em Ajustes, Sobre, prepara o texto sem nomes de filmes, pastas ou pessoas, e você lê tudo antes de enviar.

## O que sai do seu computador

Não há conta, anúncio nem coleta de dados. O app só fala com a internet para:

- **Capas:** manda o nome e o ano do filme ao TMDB, se você pôs a chave.
- **Legendas:** manda o nome, o ano e uma impressão digital do arquivo à OpenSubtitles, se você pôs a conta.
- **Assistir junto e transmitir:** liga os dois computadores direto, com criptografia. Quem entra vê o seu nome e pode ver o seu endereço de internet, como em qualquer ligação direta. Para eles se acharem são usados servidores públicos da n0, da Cloudflare e do Google; sem caminho direto, os dados passam cifrados pelo da n0. Se o roteador permitir, uma porta é aberta durante a sessão e fechada no fim.
- **Atualizar:** pergunta ao GitHub se há versão nova.
- **Por que está travando e Testar a minha internet:** só quando você clica, medem a sua internet no serviço de teste da Cloudflare.
- **Traduzir:** a tradução roda no seu computador. A primeira vez baixa 5,8 GB do Hugging Face, só se você pedir.

As chaves ficam cifradas pelo Windows, para o seu usuário.

## Disco lento

O app mede a leitura do disco de cada filme. Em HD lento ou pendrive, ele lê mais adiante, limita quantas pessoas cabem no assistir junto e avisa quando nem sozinho o filme vai bem.

## Segurança

- O app só instala atualização com a assinatura do projeto, conferida ao baixar e de novo ao instalar. A chave que assina não fica no GitHub: nem quem tomasse a conta do projeto conseguiria mandar uma atualização falsa.
- Ter o link não basta: quem convidou aprova cada pessoa antes de ela ver qualquer coisa, até o nome do filme.
- O convite do assistir junto é uma senha de 128 bits que vale só para aquela sessão. Encerrou, o link morre. Quem convida mostra apenas o filme aberto ou a tela escolhida; não há como pedir outro arquivo.
- Um link que chega de fora só entra na sessão depois que você confirma.
- Transmissão esquecida se encerra sozinha depois de 30 minutos sem ninguém assistindo.

Para conferir que um instalador saiu mesmo deste código, com o [GitHub CLI](https://cli.github.com): `gh attestation verify Playnator-1.0.2-instalador.exe -R Tatakae3197/playnator-app`.

Achou uma falha? Veja [SECURITY.md](SECURITY.md).

## Uso responsável

O Playnator não traz nem procura filmes. Use com o que é seu e respeite os direitos autorais, também ao assistir junto.

## Para quem programa

- `src/Playnator.Core`: regras sem Windows, com testes em `tests/Playnator.Tests`.
- `src/Playnator`: o app em WPF sobre o libmpv.
- `transmissor`: captura e codificação da tela, em C++.
- `instalador`: ferramentas usadas, instalador e autoteste.

Cada envio compila, instala e testa no Windows pelo GitHub Actions. O commit pode pedir só uma parte com `[so compila]` ou `[so visual]`. Para lançar uma versão, suba o número em `Directory.Build.props`, dispare o workflow "Compilar e testar" e assine fora do GitHub o `latest.json` do instalador que saiu dele. Os três arquivos em `lancamento` fazem o resto.

## Licença

GPL versão 3 ou posterior, em [LICENSE](LICENSE). Os projetos usados estão em [LICENCAS.txt](src/Playnator/LICENCAS.txt).

Este produto usa a API do TMDB, mas não é endossado nem certificado pelo TMDB.
