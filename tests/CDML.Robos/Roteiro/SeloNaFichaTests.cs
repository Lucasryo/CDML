using CDML.Robos.Apoio;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Ficha do paciente › Atendimentos (o selo do pagamento da v44 em cada atendimento particular) e › Financeiro (D071: o valor
/// não encosta nem corta), em 390 e 1366, com um atendimento de hoje aberto pelo profissional e a ficha vista pela gestão. Confere que nada corta nem
/// sai da janela; com CDML_CAPTURAS, salva &lt;largura&gt;-atendimentos.png e &lt;largura&gt;-financeiro.png.
/// </summary>
public sealed class SeloNaFichaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] Abas = ["atendimentos", "financeiro"];

    [FatoDoRoteiro]
    public async Task Ficha_com_o_selo_e_o_financeiro_inteiros_em_390_e_1366()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        foreach (var (largura, altura) in new[] { (390, 844), (1366, 800) })
        {
            await RodarAsync($"Ficha com o selo em {largura}", async s =>
            {
                var p = s.Pagina;
                // O caso com selo: o profissional abre um atendimento de hoje e a gestão abre a ficha desse paciente. Se o Meu dia
                // da prévia já não tiver ninguém (outro robô atendeu antes), a ficha vem pela lista de Pacientes. A prévia volta
                // sempre a Master: um robô que para no meio não pode deixar os seguintes como profissional.
                string? ficha = null;
                try
                {
                    await p.GotoAsync("/previa/ver-como?perfil=profissional");
                    await s.EsperarAsync();
                    await s.IrParaAsync("/consultorio");
                    await s.EsperarAsync();
                    // De preferência um particular (o selo só aparece no particular; convênio fica sem valor).
                    var particular = p.Locator("main tr:has-text(\"Particular\") [data-acao=continuar], main tr:has-text(\"Particular\") [data-acao=atender]:not([disabled])");
                    var qualquer = p.Locator("main [data-acao=continuar], main [data-acao=atender]:not([disabled])");
                    var alvo = await particular.CountAsync() > 0 ? particular : qualquer;
                    if (await alvo.CountAsync() > 0)
                    {
                        await alvo.First.ClickAsync();
                        await s.EsperarAsync();
                        ficha = await p.Locator("[data-acao=ficha-completa]").First.GetAttributeAsync("href");
                    }
                }
                finally
                {
                    await p.GotoAsync("/previa/ver-como?perfil=master");
                    await s.EsperarAsync();
                }

                if (ficha is null)
                {
                    await s.IrParaAsync("/recepcao/pacientes");
                    await p.Locator("main tbody tr").First.ClickAsync();
                    await p.Locator(".sobreposto .modal").GetByText("Abrir a ficha", new() { Exact = true }).ClickAsync();
                    await p.WaitForURLAsync("**/pacientes/*");
                    await s.EsperarAsync();
                    ficha = new Uri(p.Url).AbsolutePath;
                }

                await s.IrParaAsync("/" + ficha.TrimStart('/'));
                await s.EsperarAsync();
                var problemas = new List<string>();
                foreach (var aba in Abas)
                {
                    s.Passo($"aba {aba}");
                    await p.Locator($"#aba-{aba}").ClickAsync();
                    await p.Locator($"[data-aba={aba}]").WaitForAsync(new() { Timeout = 15_000 });
                    await p.WaitForTimeoutAsync(400);
                    problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                    problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                    if (pasta is { Length: > 0 })
                    {
                        Directory.CreateDirectory(pasta);
                        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{aba}.png"), FullPage = true });
                    }
                }

                if (problemas.Count > 0) throw new InvalidOperationException($"Ficha em {largura}: {string.Join(" · ", problemas)}");
            }, largura, altura, toque: largura < 1024);
        }
    }
}
