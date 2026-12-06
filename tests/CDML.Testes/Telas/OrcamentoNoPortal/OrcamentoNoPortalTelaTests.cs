using Bunit;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Portal;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Orçamento aceito pelo paciente no portal, nas telas: o cartão do portal em cada situação (decidir, aceito com PIX, recusado,
/// vencido) e a Recepção › Orçamentos sobre a prévia (o motor de verdade sobre dados fictícios; hoje é 12/11/2026): enviar gera o
/// link para copiar e a linha ganha a barra de passos. Dados fictícios.
/// </summary>
public class OrcamentoNoPortalTelaTests : ContextoDasTelas
{
    private sealed class SemToken : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken? GetAntiforgeryToken() => null;
    }

    public OrcamentoNoPortalTelaTests()
    {
        Services.AddSingleton<AntiforgeryStateProvider>(new SemToken());
    }

    /// <summary>
    /// Orçamentos nasce desligado: liga como Master (só ele liga recursos) e volta a ver como antes. A prévia liga o portal do paciente.
    /// </summary>
    private async Task LigarOrcamentosAsync()
    {
        VerComoMaster();
        var recursos = Services.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().Recursos(Services);
        foreach (var chave in new[] { CDML.Dominio.Recursos.CatalogoDeRecursos.Orcamentos, CDML.Dominio.Recursos.CatalogoDeRecursos.PortalDoPaciente })
        {
            var r = await recursos.MudarAsync(new CDML.Aplicacao.Recursos.MudancaPedida(chave, CDML.Dominio.Recursos.EscopoDoRecurso.Ambiente, "Production", true, "Teste fictício"));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }
    }

    private static readonly DateTimeOffset Aceito = new(2026, 11, 12, 11, 30, 0, TimeSpan.FromHours(-3));

    private static OrcamentoNoPortal Orcamento(SituacaoDoOrcamentoNoPortal situacao, CDML.Aplicacao.Portas.PixGerado? pix = null, string? frase = null, bool pago = false) =>
        new(Guid.NewGuid(), 7, [new ItemCongeladoDoOrcamento("Consulta em clínica médica", 1, 180m, 180m), new ItemCongeladoDoOrcamento("Eletrocardiograma", 2, 60.25m, 120.50m)],
            300.50m, 20m, 280.50m, new DateOnly(2026, 11, 22), "Pagamento na recepção ou por PIX", "Orçamento nº 7\nTotal: R$ 280,50", situacao, frase,
            situacao == SituacaoDoOrcamentoNoPortal.Aceito ? Aceito : null, situacao == SituacaoDoOrcamentoNoPortal.Recusado ? Aceito : null, pago, pix, null);

    private IRenderedComponent<OrcamentoParaOPaciente> Cartao(OrcamentoNoPortal o, string? erro = null, bool emEnvio = false, bool pixLigado = true) =>
        RenderComponent<OrcamentoParaOPaciente>(p => p.Add(x => x.Orcamento, o).Add(x => x.Erro, erro).Add(x => x.EmEnvio, emEnvio).Add(x => x.PixLigado, pixLigado));

    [Fact]
    public void O_paciente_ve_itens_valores_validade_e_condicoes_e_aceita_marcando_li_e_concordo()
    {
        var t = Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.PodeDecidir));

        t.Find("h1").TextContent.Should().Be("Orçamento nº 7");
        t.FindAll("[data-item-do-orcamento]").Should().HaveCount(2);
        t.FindAll("[data-item-do-orcamento]")[1].TextContent.Replace('\u00a0', ' ').Should().Contain("2 × R$ 60,25").And.Contain("R$ 120,50");
        t.Find("[data-desconto]").TextContent.Replace('\u00a0', ' ').Should().Be("− R$ 20,00");
        t.Find("[data-total]").TextContent.Replace('\u00a0', ' ').Should().Be("R$ 280,50");
        t.Find("[data-validade]").TextContent.Should().Be("22/11/2026");
        t.Find("[data-condicoes]").TextContent.Should().Be("Pagamento na recepção ou por PIX");

        // O aceite é ato sem volta: a marca "Li e concordo" é a confirmação, com rótulo; o botão principal é um só.
        var concordo = t.Find("[data-concordo]");
        concordo.GetAttribute("type").Should().Be("checkbox");
        concordo.Closest("label")!.TextContent.Should().Contain("concordo com os itens e os valores").And.Contain("O aceite não é o pagamento");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("aceitar-orcamento");
        t.Find("[data-acao=recusar-orcamento]").ClassList.Should().Contain("botao--secundario");
        t.Find("#po-motivo").GetAttribute("maxlength").Should().Be(EnvioDoOrcamento.MotivoMaximo.ToString(System.Globalization.CultureInfo.InvariantCulture));
        t.Find("label[for=po-motivo]").Should().NotBeNull("todo campo tem rótulo");
        t.FindAll("button.botao").Should().OnlyContain(b => b.ClassList.Contains("botao--toque"), "todo botão do portal tem 48 px de toque");
        t.FindAll("[data-pix]").Should().BeEmpty("sem aceite não há PIX");
        t.Find("[data-texto-do-aceite]").TextContent.Should().Contain("Total: R$ 280,50");
    }

    [Fact]
    public void O_erro_do_li_e_concordo_fica_junto_da_caixa_marcada_como_invalida()
    {
        const string frase = "Para aceitar, marque que leu o orçamento e concorda com os itens e os valores.";
        var t = RenderComponent<OrcamentoParaOPaciente>(p => p.Add(x => x.Orcamento, Orcamento(SituacaoDoOrcamentoNoPortal.PodeDecidir)).Add(x => x.ErroDoConcordo, frase));

        var caixa = t.Find("[data-concordo]");
        caixa.GetAttribute("aria-invalid").Should().Be("true");
        caixa.GetAttribute("aria-describedby").Should().Be("po-concordo-erro", "o texto do rótulo já é o nome da caixa; repetir não ajuda");
        var erro = t.Find("#po-concordo-erro");
        erro.TextContent.Should().Be(frase);
        erro.GetAttribute("role").Should().Be("alert");
        erro.ParentElement!.QuerySelector("[data-concordo]").Should().NotBeNull("o erro mora junto da caixa, não solto acima do formulário");
        t.FindAll("[data-erro-do-orcamento]").Should().BeEmpty();

        var semErro = Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.PodeDecidir));
        semErro.Find("[data-concordo]").HasAttribute("aria-invalid").Should().BeFalse();
        semErro.Find("[data-concordo]").HasAttribute("aria-describedby").Should().BeFalse();
    }

    [Fact]
    public void A_recusa_do_servico_aparece_junto_do_formulario()
    {
        var t = Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.PodeDecidir), erro: "Para aceitar, marque que leu o orçamento e concorda com os itens e os valores.");
        t.Find("[data-erro-do-orcamento]").GetAttribute("role").Should().Be("alert");
        t.Find("[data-erro-do-orcamento]").TextContent.Should().StartWith("Para aceitar, marque");
    }

    [Fact]
    public void Aceito_mostra_o_pix_do_valor_exato_e_diz_que_pix_gerado_nao_e_pago()
    {
        var pix = new CDML.Aplicacao.Portas.PixGerado("00020126CODIGOFICTICIO", "<svg viewBox=\"0 0 8 8\"></svg>");
        var t = Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.Aceito, pix));

        t.Find("[data-aceito]").TextContent.Should().Contain("Você aceitou este orçamento em 12/11/2026 às 11:30");
        t.Find("[data-pix] textarea").TextContent.Should().Be("00020126CODIGOFICTICIO");
        t.Find("[data-pix-nao-e-pago]").TextContent.Should().Contain("Até lá, ele não aparece como pago");
        t.FindAll("form").Should().BeEmpty("decidido, não há mais o que enviar");
        t.FindAll("[data-pago]").Should().BeEmpty();

        Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.Aceito, pix), pixLigado: false).FindAll("[data-pix]").Should().BeEmpty("a clínica desligou o PIX no portal");
        Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.Aceito, pix, pago: true)).Find("[data-pago]").TextContent.Should().Be("Pagamento confirmado pela clínica.");
    }

    [Fact]
    public void Recusado_e_vencido_dizem_o_que_fazer_sem_formulario_e_no_envio_o_formulario_fica_montado_escondido()
    {
        Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.Recusado)).Find("[data-recusado]").TextContent.Should().Contain("Para um novo, fale com a recepção");

        var vencido = Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.Vencido, frase: "Este orçamento venceu em 22/11/2026. Peça um novo à recepção."));
        vencido.Find("[data-nao-decide]").TextContent.Should().Be("Este orçamento venceu em 22/11/2026. Peça um novo à recepção.");
        vencido.FindAll("form, [data-acao=aceitar-orcamento]").Should().BeEmpty();
        // v115, revisão: mesmo que o serviço mandasse itens, o cartão vencido ou cancelado não desenha itens nem valores.
        vencido.FindAll("[data-item-do-orcamento], [data-total], [data-condicoes], [data-texto-do-aceite]").Should().BeEmpty();
        var cancelado = Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.Cancelado, frase: "Este link foi cancelado pela clínica. Peça um novo à recepção."));
        cancelado.FindAll("[data-item-do-orcamento], [data-total], [data-condicoes], [data-texto-do-aceite]").Should().BeEmpty();
        cancelado.Markup.Should().NotContain("280,50");

        var noEnvio = Cartao(Orcamento(SituacaoDoOrcamentoNoPortal.Vencido, frase: "x"), erro: "Este orçamento venceu em 22/11/2026. Peça um novo à recepção.", emEnvio: true);
        noEnvio.Find("[data-erro-do-orcamento]").TextContent.Should().Contain("venceu");
        noEnvio.Find("form").HasAttribute("hidden").Should().BeTrue();
    }

    [Fact]
    public async Task A_recepcao_envia_o_orcamento_copia_o_link_e_a_linha_ganha_a_barra_de_passos()
    {
        var pacientes = Services.GetRequiredService<IPacientesNaTela>();
        var achados = await pacientes.BuscarAsync("a");
        var comPortal = achados[0];
        var semPortal = achados.First(p => p.PacienteId != comPortal.PacienteId);
        (await Services.GetRequiredService<IAcessoDoPortalNaTela>().GerarAsync(comPortal.PacienteId)).Sucesso.Should().BeTrue();
        var v8 = Services.GetRequiredService<IRecepcaoV8ANaTela>();
        var itens = new List<ItemInformado> { new(null, "Consulta fictícia do portal", 1, 210m) };
        (await v8.CriarOrcamentoAsync(new NovoOrcamento(comPortal.PacienteId, null, null, itens, 0, new DateOnly(2026, 11, 20), null))).Ok.Should().BeTrue();
        (await v8.CriarOrcamentoAsync(new NovoOrcamento(semPortal.PacienteId, null, null, itens, 0, new DateOnly(2026, 11, 20), null))).Ok.Should().BeTrue();

        // Desligado (o padrão): o rodapé não oferece um envio que o servidor recusaria; o porquê está escrito (v115, revisão).
        var desligado = RenderComponent<Orcamentos>();
        Esperar(desligado, () => desligado.FindAll("tr[data-linha]").Count >= 2);
        NaFila(desligado, () => desligado.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(comPortal.Nome, StringComparison.Ordinal)).Click());
        Esperar(desligado, () => desligado.FindAll("[data-por-que-nao-envia]").Count == 1);
        desligado.Find("[data-por-que-nao-envia]").TextContent.Should().Contain("desligados").And.Contain("Configuração › Recursos");
        desligado.FindAll(".flutua__pe [data-acao=enviar-ao-portal]").Should().BeEmpty();
        await LigarOrcamentosAsync();

        var t = RenderComponent<Orcamentos>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count >= 2);
        t.FindAll("th").Select(h => h.TextContent).Should().Contain("No portal");

        // Sem acesso ao portal: o porquê fica na seção "No portal do paciente" e o enviar sai do rodapé (revisão de UX, 06/12: a dica
        // ao lado do botão desabilitado quebrava o rodapé em duas linhas a 1024). A principal do momento é converter, no balcão.
        var linhaSem = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(semPortal.Nome, StringComparison.Ordinal));
        linhaSem.QuerySelector("[data-portal=nao-enviado]").Should().NotBeNull();
        NaFila(t, () => linhaSem.Click());
        Esperar(t, () => t.FindAll("[data-por-que-nao-envia]").Count == 1);
        t.Find("[data-por-que-nao-envia]").TextContent.Should().Be("Sem link ainda. O paciente não tem acesso ao portal: gere o acesso na ficha dele.");
        t.FindAll(".flutua__pe [data-acao=enviar-ao-portal]").Should().BeEmpty("botão que não age nem faz sentido agora some; o porquê está escrito");
        t.FindAll(".flutua__pe .botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("converter");

        // Com acesso: envia, mostra o link para copiar (sem nome nem dado do paciente) e a linha diz "Link gerado" com a barra de passos.
        var linha = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(comPortal.Nome, StringComparison.Ordinal));
        NaFila(t, () => linha.Click());
        Esperar(t, () => t.FindAll(".flutua__pe [data-acao=enviar-ao-portal]:not([disabled])").Count == 1);
        t.Find(".flutua__pe [data-acao=enviar-ao-portal]").TextContent.Should().Contain("Gerar link para o paciente");
        // Revisão de UX (06/12): uma principal por vista, a do momento. Antes do aceite, enviar é a cheia; converter fica contorno; o
        // raro (pacote, recusado) vai para "Mais". O rodapé cabe numa linha a 1024: no máximo quatro controles.
        t.FindAll(".flutua__pe .botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("enviar-ao-portal");
        t.Find(".flutua__pe [data-acao=converter]").ClassList.Should().Contain("botao--secundario");
        t.FindAll(".flutua__pe [data-acao=recusar]").Should().BeEmpty("recusado não é botão solto: parecia estado");
        t.FindAll(".flutua__pe > .botao:not([data-mais-acoes]), .flutua__pe > a.botao, .flutua__pe > .menu-linha").Count.Should().BeLessThanOrEqualTo(4);
        NaFila(t, () => t.Find(".flutua__pe [data-menu-da-linha=orcamento]").Click());
        t.FindAll("[data-item-do-menu]").Select(i => i.TextContent).Should().Contain("Marcar como recusado").And.NotContain("Recusado pelo paciente");
        NaFila(t, () => t.Find(".flutua__pe [data-menu-da-linha=orcamento]").Click());
        NaFila(t, () => t.Find(".flutua__pe [data-acao=enviar-ao-portal]").Click());
        Esperar(t, () => t.FindAll("[data-link-gerado]").Count == 1);
        var link = t.Find("[data-link-gerado] input").GetAttribute("value")!;
        link.Should().MatchRegex("/portal/orcamento/[A-Za-z0-9_-]{43}$").And.NotContain(comPortal.Nome.Split(' ')[0]).And.NotContain(comPortal.PacienteId.ToString());
        t.FindAll("[data-acao=copiar-link]").Should().ContainSingle();
        Esperar(t, () => t.FindAll("[data-passos-do-portal] li").Count == 4);
        t.Find("[data-passo=visto]").TextContent.Should().Contain("Ainda não abriu o link");
        t.Find(".flutua__pe [data-acao=enviar-ao-portal]").TextContent.Should().Contain("Gerar link novo");
        t.Find(".flutua__pe [data-acao=enviar-ao-portal]").ClassList.Should().NotContain("botao--principal", "com o link enviado, a principal passa a ser converter");
        t.FindAll(".flutua__pe .botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("converter");
        NaFila(t, () => t.Find(".flutua__pe [data-menu-da-linha=orcamento]").Click());
        t.FindAll("[data-item-do-menu=cancelar-link]").Should().ContainSingle("cancelar o link é raro: fica em Mais, separado, e pede confirmação");
        var naLinha = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(comPortal.Nome, StringComparison.Ordinal));
        naLinha.QuerySelector("[data-portal=Enviado] [data-passos]")!.GetAttribute("data-passos").Should().Be("1");
        naLinha.QuerySelector("[data-etapa-texto]")!.TextContent.Should().Be("Link gerado");
    }
    [Fact]
    public async Task O_ip_do_aceite_nao_aparece_na_recepcao_so_fica_no_envio_como_prova()
    {
        // LGPD: o endereço de rede do aceite prova a concordância; quem tem só Recepcao.Ver vê quando o paciente aceitou, não de onde.
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a"))[0];
        (await Services.GetRequiredService<IAcessoDoPortalNaTela>().GerarAsync(paciente.PacienteId)).Sucesso.Should().BeTrue();
        var itens = new List<ItemInformado> { new(null, "Consulta fictícia do aceite", 1, 150m) };
        (await Services.GetRequiredService<IRecepcaoV8ANaTela>().CriarOrcamentoAsync(new NovoOrcamento(paciente.PacienteId, null, null, itens, 0, new DateOnly(2026, 11, 20), null))).Ok.Should().BeTrue();

        await LigarOrcamentosAsync();
        var t = RenderComponent<Orcamentos>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Any(l => l.TextContent.Contains(paciente.Nome, StringComparison.Ordinal)));
        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(paciente.Nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll(".flutua__pe [data-acao=enviar-ao-portal]:not([disabled])").Count == 1);
        NaFila(t, () => t.Find(".flutua__pe [data-acao=enviar-ao-portal]").Click());
        Esperar(t, () => t.FindAll("[data-link-gerado]").Count == 1);
        var token = t.Find("[data-link-gerado] input").GetAttribute("value")!.Split('/')[^1];

        var noPortal = Services.GetRequiredService<IServicoDoOrcamentoNoPortal>();
        (await noPortal.AceitarAsync(paciente.PacienteId, token, "192.168.0.9")).Sucesso.Should().BeTrue();

        var depois = RenderComponent<Orcamentos>();
        Esperar(depois, () => depois.FindAll("tr[data-linha]").Any(l => l.TextContent.Contains(paciente.Nome, StringComparison.Ordinal)));
        NaFila(depois, () => depois.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(paciente.Nome, StringComparison.Ordinal)).Click());
        Esperar(depois, () => depois.FindAll("[data-passo=aceito]").Count == 1);
        depois.Find("[data-passo=aceito]").TextContent.Should().Contain("Aceito pelo paciente");
        depois.Markup.Should().NotContain("192.168.0.9", "o IP do aceite fica só no envio, como prova; não vai para a tela do dia a dia");
    }
}

/// <summary>UX 4: o andamento no portal que não foi lido não se parece com "não enviado" (dados fictícios, sobre a prévia).</summary>
public class AndamentoNoPortalNaoLidoTelaTests : ContextoDasTelas
{
    private sealed class AndamentoQueFalha : IServicoDoOrcamentoNoPortal
    {
        public Task<CDML.Aplicacao.Financeiro.Resultado<LinkDoOrcamento>> EnviarAsync(Guid orcamentoId, Guid? envioQueSubstitui = null, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<CDML.Aplicacao.Financeiro.Resultado> RevogarAsync(Guid orcamentoId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<AndamentosDosOrcamentos> AndamentosAsync(CancellationToken ct = default) => throw new InvalidOperationException("portal fora (teste)");

        public Task<IReadOnlyList<OrcamentoAceitoParaResolver>> AceitosParaResolverAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OrcamentoAceitoParaResolver>>([]);

        public Task<OrcamentoNoPortal?> AbrirAsync(Guid pacienteId, string? token, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<CDML.Aplicacao.Financeiro.Resultado> AceitarAsync(Guid pacienteId, string? token, string? endereco, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<CDML.Aplicacao.Financeiro.Resultado> RecusarAsync(Guid pacienteId, string? token, string? motivo, string? endereco, CancellationToken ct = default) => throw new NotSupportedException();
    }

    public AndamentoNoPortalNaoLidoTelaTests() => Services.AddScoped<IServicoDoOrcamentoNoPortal>(_ => new AndamentoQueFalha());

    [Fact]
    public async Task Sem_ler_o_portal_a_celula_diz_nao_lido_e_um_aviso_so_fica_acima_da_tabela()
    {
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a"))[0];
        var itens = new List<ItemInformado> { new(null, "Consulta fictícia", 1, 210m) };
        (await Services.GetRequiredService<IRecepcaoV8ANaTela>().CriarOrcamentoAsync(new NovoOrcamento(paciente.PacienteId, null, null, itens, 0, new DateOnly(2026, 11, 20), null))).Ok.Should().BeTrue();

        var t = RenderComponent<Orcamentos>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count >= 1);
        t.FindAll("[data-portal-nao-lido]").Should().ContainSingle().Which.TextContent.Should().Contain(Orcamentos.PortalNaoLido);
        t.FindAll("tr[data-linha] [data-portal=nao-enviado]").Should().BeEmpty("não lido não é não enviado");
        t.FindAll("tr[data-linha] [data-portal=nao-lido]").Should().NotBeEmpty().And.OnlyContain(c => c.TextContent == "Não lido");
    }
}
