using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v111, a pré-consulta ponta a ponta na prévia (dados fictícios): a paciente entra no portal, toca em "Preparar a consulta" na
/// consulta do próximo dia útil (a semente da Helena), responde uma pergunta por tela (texto, opção, pular, "sim: qual"), confere o
/// resumo e envia ao médico; depois reabre e muda. Em 360, 390 e 1366: sem rolagem de lado, nada cortado, toque de 48 e texto de 16
/// no celular. Na Recepção do dia, só o selo "Pré-consulta respondida", sem o conteúdo. Com CDML_CAPTURAS, guarda as capturas.
/// </summary>
public sealed class PreConsultaPeloPortalTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string SenhaNova = "Portal-Preparo-2026";
    private const string Motivo = "Dor nas costas ao sentar, do robô";
    private static readonly (int Largura, int Altura)[] Tamanhos = [(390, 844), (360, 740), (1366, 800)];

    [FatoDoRoteiro]
    public async Task Paciente_prepara_a_consulta_pelo_portal_e_a_recepcao_so_ve_o_selo()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        var falhas = new List<string>();
        string usuario = string.Empty, senha = string.Empty;

        async Task ConferirAsync(IPage p, int largura, string tela)
        {
            await p.WaitForLoadStateAsync(LoadState.NetworkIdle);
            if (pasta is { Length: > 0 })
            {
                Directory.CreateDirectory(pasta);
                await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{tela}.png"), FullPage = true });
            }

            var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
            problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
            if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
            if (largura < 1024)
            {
                // Toque de 48 em todo alvo da conversa e texto de 16 no que se digita (o celular não amplia).
                var pequenos = await p.EvaluateAsync<string[]>(@"() => [...document.querySelectorAll('.portal__conteudo .botao, .portal__opcao, .portal__conteudo textarea, .portal__conteudo input[type=text]')]
                    .filter(e => e.offsetParent !== null && e.getBoundingClientRect().height < 47.5).map(e => (e.getAttribute('data-acao') || e.id || e.textContent || '').trim().slice(0, 30))");
                if (pequenos.Length > 0) problemas.Add("alvo com menos de 48: " + string.Join(", ", pequenos));
                var miudos = await p.EvaluateAsync<string[]>(@"() => [...document.querySelectorAll('.portal__conteudo textarea, .portal__conteudo input[type=text], .portal__opcao')]
                    .filter(e => e.offsetParent !== null && parseFloat(getComputedStyle(e).fontSize) < 16).map(e => (e.id || e.textContent || '').trim().slice(0, 30))");
                if (miudos.Length > 0) problemas.Add("texto com menos de 16: " + string.Join(", ", miudos));
            }

            if (problemas.Count > 0) falhas.Add($"{largura} {tela}: {string.Join(" · ", problemas)}");
        }

        // 1) A recepção gera o acesso da Helena (a semente deixa uma consulta dela no próximo dia útil).
        await RodarAsync("Pré-consulta · o acesso da paciente", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            await s.IrParaAsync("/recepcao/pacientes");
            await p.Locator("#pa-busca").FillAsync("Helena Prado");
            var linha = p.Locator("main tbody tr[data-linha]", new() { HasText = "90001-0001" });
            await Expect(linha.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await linha.First.ClickAsync();
            await s.EsperarAsync();
            await p.Locator(".sobreposto [data-acao=acesso-portal]").First.ClickAsync();
            await s.EsperarAsync();
            await Ajuda.GerarAcessoAoPortalAsync(p);
            usuario = (await p.Locator("[data-acesso-gerado] [data-usuario]").InnerTextAsync()).Trim();
            senha = (await p.Locator("[data-acesso-gerado] [data-senha]").InnerTextAsync()).Trim();
        });

        // 2) O portal, num contexto próprio (a sessão da paciente), em cada largura.
        var primeira = true;
        var enviada = false;
        foreach (var (largura, altura) in Tamanhos)
        {
            await using var contexto = await Ambiente.Navegador.NewContextAsync(new()
            {
                BaseURL = Ambiente.Servidor.Endereco, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo",
                ViewportSize = new() { Width = largura, Height = altura }, HasTouch = largura < 1024, IsMobile = largura < 768,
            });
            var p = await contexto.NewPageAsync();
            await p.GotoAsync("/portal/entrar");
            await p.Locator("#pe-usuario").FillAsync(usuario);
            await p.Locator("#pe-senha").FillAsync(primeira ? senha : SenhaNova);
            await p.Locator("form.portal__formulario button[type=submit]").ClickAsync();
            if (primeira)
            {
                await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/portal/nova-senha"));
                await p.Locator("#pn-nova").FillAsync(SenhaNova);
                await p.Locator("#pn-confirmacao").FillAsync(SenhaNova);
                await p.Locator("form.portal__formulario button[type=submit]").ClickAsync();
                primeira = false;
            }

            await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/portal(\\?.*)?$"));
            await p.GotoAsync("/portal/consultas");
            await ConferirAsync(p, largura, "consultas");
            var preparar = p.Locator("[data-acao=preparar-consulta]");
            if (await preparar.CountAsync() == 0)
            {
                // Feriado longo: o próximo dia útil fica a mais de 3 dias e a preparação ainda não abriu. Não há o que percorrer.
                falhas.Add($"{largura}: nenhuma consulta com \"Preparar a consulta\" (a consulta da semente está a mais de 3 dias?)");
                continue;
            }

            var endereco = await preparar.First.EvaluateAsync<string>("a => a.href");   // o endereço resolvido pelo navegador (lição 19)
            await preparar.First.ClickAsync();
            async Task ProximoAsync(string acao = "proximo")
            {
                var antes = p.Url;
                await p.Locator($"[data-acao={acao}]").ClickAsync();
                await Expect(p).Not.ToHaveURLAsync(antes, new() { Timeout = 15_000 });
            }

            if (!enviada)
            {
                // A conversa inteira, uma pergunta por tela.
                await Expect(p.Locator("form[data-passo='1'] [data-pergunta=motivo]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(p.Locator("[data-nao-e-urgencia]")).ToContainTextAsync("Isto não é atendimento de urgência");
                if (await p.Locator("[data-pergunta]").CountAsync() != 1) falhas.Add($"{largura}: mais de uma pergunta na mesma tela");
                await ConferirAsync(p, largura, "pergunta-1-texto");
                await p.Locator("#pq-valor").FillAsync(Motivo);
                await ProximoAsync();
                await Expect(p.Locator("form[data-passo='2'] [data-pergunta=desde-quando]")).ToBeVisibleAsync();
                await p.Locator("[data-opcao='Semanas']").ClickAsync();
                await Expect(p.Locator("[data-opcao='Semanas'] input")).ToBeCheckedAsync();
                await ConferirAsync(p, largura, "pergunta-2-opcoes");
                await ProximoAsync();
                await Expect(p.Locator("form[data-passo='3'] [data-pergunta=remedios]")).ToBeVisibleAsync();
                await ProximoAsync("pular");
                await Expect(p.Locator("form[data-passo='4'] [data-pergunta=alergia]")).ToBeVisibleAsync();
                await p.Locator("[data-opcao='Sim']").ClickAsync();
                await p.Locator("#pq-qual").FillAsync("Dipirona");
                await ConferirAsync(p, largura, "pergunta-4-sim-qual");
                await ProximoAsync();
                await Expect(p.Locator("form[data-passo='5'] [data-pergunta=exames]")).ToBeVisibleAsync();
                await ProximoAsync("voltar");
                await Expect(p.Locator("#pq-qual")).ToHaveValueAsync("Dipirona");   // voltar não perde o que foi respondido
                await ProximoAsync();
                await p.Locator("[data-opcao='Não']").ClickAsync();
                await ProximoAsync();
                await Expect(p.Locator("form[data-passo='6'] [data-pergunta=mais]")).ToBeVisibleAsync();
                await ProximoAsync();

                // O resumo para conferir, e "Enviar ao médico".
                await Expect(p.Locator("[data-passo=resumo] [data-resposta=motivo]")).ToContainTextAsync(Motivo);
                await Expect(p.Locator("[data-resposta=alergia]")).ToContainTextAsync("Sim · Dipirona");
                await Expect(p.Locator("[data-resposta=remedios][data-respondida=nao]")).ToBeVisibleAsync();
                await ConferirAsync(p, largura, "resumo");
                await p.Locator("[data-acao=enviar-ao-medico]").ClickAsync();
                await Expect(p.Locator("[data-pre-consulta-enviada]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync(p, largura, "enviada");
                enviada = true;
            }
            else
            {
                // Já enviada: abre no resumo; "Mudar" leva à pergunta, com a resposta de antes, e continua editável.
                await Expect(p.Locator("[data-pre-consulta-enviada]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync(p, largura, "enviada");
                await p.Locator("[data-resposta=motivo] [data-acao=mudar-resposta]").ClickAsync();
                await Expect(p.Locator("#pq-valor")).ToHaveValueAsync(Motivo, new() { Timeout = 15_000 });
                await ConferirAsync(p, largura, "pergunta-1-texto");
                foreach (var passo in new[] { 2, 4 })
                {
                    await p.GotoAsync($"{endereco}?passo={passo}");
                    await Expect(p.Locator($"form[data-passo='{passo}']")).ToBeVisibleAsync();
                    await ConferirAsync(p, largura, $"pergunta-{passo}");
                }
            }

            await p.GotoAsync("/portal/consultas");
            await Expect(p.Locator("[data-pre-consulta=enviada]").First).ToBeVisibleAsync();
            await ConferirAsync(p, largura, "consultas-enviada");
        }

        // 3) A Recepção do dia: só o selo (o da semente de hoje), nunca o que o paciente contou.
        await RodarAsync("Pré-consulta · a recepção só vê o selo", async s =>
        {
            var p = s.Pagina;
            try
            {
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync("/recepcao");
                await Expect(p.Locator("main tr[data-linha]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                var selo = p.Locator("tr[data-linha] [data-pre-consulta-respondida]");
                if (await selo.CountAsync() > 0)
                {
                    await Expect(selo.First).ToHaveTextAsync("Pré-consulta respondida");
                    var texto = await p.Locator("main").InnerTextAsync();
                    if (texto.Contains("Dor nas costas", StringComparison.OrdinalIgnoreCase) || texto.Contains("Losartana", StringComparison.OrdinalIgnoreCase))
                    {
                        falhas.Add("A Recepção do dia mostra o que o paciente contou (é dado clínico)");
                    }
                }
                else
                {
                    s.Passo("sem horário de hoje com pré-consulta na semente (fim de semana ou fim do dia): o selo fica com o teste de tela");
                }
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
            }
        });

        Assert.True(falhas.Count == 0, "Pré-consulta com problema:\n" + string.Join("\n", falhas));
    }
}
