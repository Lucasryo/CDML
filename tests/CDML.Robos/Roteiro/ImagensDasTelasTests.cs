using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (lição 67): a tela quebrada reprova sozinha, sem depender de alguém olhar. As telas mais usadas e as que quebraram na
/// v111, em 390, 1024 e 1366, comparadas ponto a ponto com a imagem de referência (<see cref="ImagemDaTela"/>).
/// Para a imagem sair igual em toda rodada, este robô sobe uma prévia SÓ DELE, no mesmo banco: ninguém gravou nela (a dos outros
/// robôs muda a cada robô que roda antes), o relógio da clínica fica PARADO numa terça às 09:40 (Previa__Agora e
/// Previa__RelogioParado) e o relógio do navegador também. Só olha: não clica em nada que grave.
/// Como atualizar uma referência: docs/qualidade/imagens-de-referencia.md.
/// </summary>
public sealed class ImagensDasTelasTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    /// <summary>A hora parada da clínica (terça-feira, dia útil comum, de manhã: a fila do dia tem de tudo).</summary>
    private const string Agora = "2026-11-24T09:40";

    /// <summary>As telas comparadas: as mais usadas do dia e as que quebraram na v111 (Recepção do dia, Radar, O mês que vem aí).</summary>
    /// <remarks>Máscara: o trecho da tela que muda de uma subida da prévia para outra sem ser defeito, coberto na imagem.</remarks>
    public static readonly IReadOnlyList<(string Nome, string Rota, string? Mascara)> Telas =
    [
        ("inicio", "/", null), ("recepcao-do-dia", "/recepcao", null), ("agenda", "/recepcao/agenda", null),
        // Pacientes ficou de fora (lição 72, v113): a ordem dos pacientes semeados muda a cada subida da prévia; cobrir o corpo da
        // lista não bastou, porque a largura das colunas vem dos nomes à vista e o cabeçalho anda 2 px (0,113% em 1024, acima do
        // tolerado). A tela segue coberta pelos robôs dela e pelo "Todas as telas"; volta para cá quando a semente tiver ordem fixa.
        ("entradas-e-saidas", "/recepcao/caixa", null), ("meu-dia", "/consultorio", null), ("radar-do-dia", "/radar-do-dia", null),
        ("o-mes-que-vem", "/o-mes-que-vem", null),
    ];

    private static readonly (int Largura, int Altura, bool Toque)[] Larguras = [(1366, 800, false), (1024, 768, false), (390, 844, true)];

    [FatoDoRoteiro]
    public async Task As_telas_continuam_iguais_as_imagens_de_referencia()
    {
        var saida = ConfiguracaoDosRobos.PastaDeSaida;
        await using var previa = await ServidorDosRobos.SubirAsync(Ambiente.ConexaoDoBanco, saida, ambiente: new Dictionary<string, string>
        {
            ["Previa__Agora"] = Agora,
            ["Previa__RelogioParado"] = "true",
            ["Previa__ReservadosDosRobos"] = "false",
        }, registro: "servidor-das-imagens.log");
        var comparador = await Ambiente.Navegador.NewPageAsync();
        var imagem = new ImagemDaTela(comparador, saida);
        var resultados = new List<ImagemConferida>();
        try
        {
            await CompararAsTelasAsync(previa.Endereco, imagem, resultados);
        }
        finally
        {
            await comparador.CloseAsync();   // também quando o robô estoura no meio
        }

        var relato = string.Join("\n", resultados.Select(r => $"  {r.Nome}: {r.Situacao}{(r.Detalhe is null ? string.Empty : " · " + r.Detalhe)}"));
        if (imagem.NaoPararam.Count > 0)
        {
            relato += $"\n  ATENÇÃO: a espera de 15 s estourou com a tela ainda mudando em: {string.Join(", ", imagem.NaoPararam)}";
        }

        await File.WriteAllTextAsync(Path.Combine(saida, "imagens.txt"), $"Ambiente das referências: {ImagemDaTela.Ambiente}\n{relato}\n");
        AvisarDoArranque(saida, resultados);
        resultados.Where(r => r.Reprova).Should().BeEmpty(
            $"a tela mudou em relação à imagem de referência ({ImagemDaTela.Ambiente}). Se a mudança é de propósito, atualize a referência como diz "
            + $"docs/qualidade/imagens-de-referencia.md; se não é, a tela quebrou.\n{relato}");
    }

    private async Task CompararAsTelasAsync(string endereco, ImagemDaTela imagem, List<ImagemConferida> resultados)
    {
        var noNavegador = DateTime.ParseExact(Agora, "yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        foreach (var (largura, altura, toque) in Larguras)
        {
            await using var contexto = await Ambiente.Navegador.NewContextAsync(new()
            {
                BaseURL = endereco,
                StorageStatePath = Ambiente.ArquivoDaSessao,
                ViewportSize = new() { Width = largura, Height = altura },
                HasTouch = toque,
                IsMobile = toque,
                Locale = "pt-BR",
                TimezoneId = "America/Sao_Paulo",
                ReducedMotion = ReducedMotion.Reduce,
            });
            contexto.SetDefaultTimeout(30_000);
            var pagina = await contexto.NewPageAsync();
            await pagina.Clock.SetFixedTimeAsync(noNavegador);
            await pagina.GotoAsync("/previa/ver-como?perfil=master");
            foreach (var (nome, rota, mascara) in Telas)
            {
                await pagina.GotoAsync(rota);
                await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
                // A tela certa: se a sessão não valer, a tela de entrada não pode virar a referência "igual" para sempre.
                var onde = new Uri(pagina.Url).AbsolutePath;
                (onde.StartsWith("/entrar", StringComparison.Ordinal) || onde.StartsWith("/acesso-negado", StringComparison.Ordinal))
                    .Should().BeFalse($"{rota} tinha de abrir, e o robô foi parar em {onde}");
                (await pagina.Locator("#blazor-error-ui").IsVisibleAsync()).Should().BeFalse($"{rota} mostrou \"Algo falhou nesta tela\"");
                resultados.Add(await imagem.ConferirAsync(pagina, $"{nome}-{largura}", mascara is null ? null : [pagina.Locator(mascara)]));
            }

            if (largura == 1366)
            {
                // Prova negativa, em toda rodada: some o título da tela e a comparação TEM de acusar (um comparador que aprova
                // tudo não protege nada). A referência é a imagem boa desta mesma rodada.
                var boa = await pagina.ScreenshotAsync(new() { Animations = ScreenshotAnimations.Disabled, Caret = ScreenshotCaret.Hide, Scale = ScreenshotScale.Css });
                await pagina.EvaluateAsync("() => { const t = document.querySelector('main h1, main h2'); if (!t) throw new Error('sem título para a prova negativa'); t.style.visibility = 'hidden'; }");
                var semTitulo = await pagina.ScreenshotAsync(new() { Animations = ScreenshotAnimations.Disabled, Caret = ScreenshotCaret.Hide, Scale = ScreenshotScale.Css });
                (await imagem.CompararAsync(boa, semTitulo)).Tolerada.Should().BeFalse("o título da tela sumiu: a comparação tem de reprovar");
                (await imagem.CompararAsync(boa, boa)).Pontos.Should().Be(0, "a imagem comparada com ela mesma não tem diferença");
            }
        }
    }

    /// <summary>
    /// Regra de arranque (revisão da v113): no CI, com a pasta das referências sem NENHUMA imagem, a rodada só grava (no artefato)
    /// e passa, mas deixa este arquivo: o passo seguinte do job o transforma no aviso "arranque: nada foi comparado". Com ao menos
    /// uma imagem na pasta, a referência que falta reprova (ImagemDaTela.ConferirAsync), e este arquivo não existe.
    /// </summary>
    private static void AvisarDoArranque(string saida, List<ImagemConferida> resultados)
    {
        var arranque = Path.Combine(saida, "imagens-arranque.txt");
        if (ImagemDaTela.Ambiente == "ci" && resultados.Count > 0 && resultados.All(r => r.Situacao == "gravada"))
        {
            File.WriteAllText(arranque,
                $"arranque: nada foi comparado. A pasta tests/CDML.Robos/Imagens/ci não tem nenhuma imagem; as {resultados.Count} desta rodada estão em imagens/novas/ci, "
                + "no artefato do job. Traga-as com tools/imagens-de-referencia.sh <número do run> e faça o commit.\n");
        }
        else if (File.Exists(arranque))
        {
            File.Delete(arranque);
        }
    }
}
