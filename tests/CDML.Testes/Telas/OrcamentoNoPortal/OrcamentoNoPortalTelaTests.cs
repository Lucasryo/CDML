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
        t.FindAll("[data-item-do-orcamento]")[1].TextContent.Should().Contain("2 × R$ 60,25").And.Contain("R$ 120,50");
        t.Find("[data-desconto]").TextContent.Should().Be("− R$ 20,00");
        t.Find("[data-total]").TextContent.Should().Be("R$ 280,50");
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

        var t = RenderComponent<Orcamentos>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count >= 2);
        t.FindAll("th").Select(h => h.TextContent).Should().Contain("No portal");

        // Sem acesso ao portal: o botão fica desabilitado e diz por quê (nada de botão mudo).
        var linhaSem = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(semPortal.Nome, StringComparison.Ordinal));
        linhaSem.QuerySelector("[data-portal=nao-enviado]").Should().NotBeNull();
        NaFila(t, () => linhaSem.Click());
        Esperar(t, () => t.FindAll(".flutua__pe [data-acao=enviar-ao-portal]").Count == 1);
        var travado = t.Find(".flutua__pe [data-acao=enviar-ao-portal]");
        (travado.HasAttribute("disabled") || travado.GetAttribute("aria-disabled") == "true").Should().BeTrue();
        travado.GetAttribute("title").Should().Be("O paciente não tem acesso ao portal: gere o acesso na ficha dele.");
        t.Find("[data-portal-nao-enviado]").TextContent.Should().StartWith("Ainda não enviado");

        // Com acesso: envia, mostra o link para copiar (sem nome nem dado do paciente) e a linha diz "Enviado" com a barra de passos.
        var linha = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(comPortal.Nome, StringComparison.Ordinal));
        NaFila(t, () => linha.Click());
        Esperar(t, () => t.FindAll(".flutua__pe [data-acao=enviar-ao-portal]:not([disabled])").Count == 1);
        t.Find(".flutua__pe [data-acao=enviar-ao-portal]").TextContent.Should().Contain("Enviar para o paciente aceitar");
        NaFila(t, () => t.Find(".flutua__pe [data-acao=enviar-ao-portal]").Click());
        Esperar(t, () => t.FindAll("[data-link-gerado]").Count == 1);
        var link = t.Find("[data-link-gerado] input").GetAttribute("value")!;
        link.Should().MatchRegex("/portal/orcamento/[A-Za-z0-9_-]{43}$").And.NotContain(comPortal.Nome.Split(' ')[0]).And.NotContain(comPortal.PacienteId.ToString());
        t.FindAll("[data-acao=copiar-link]").Should().ContainSingle();
        Esperar(t, () => t.FindAll("[data-passos-do-portal] li").Count == 4);
        t.Find("[data-passo=visto]").TextContent.Should().Contain("Ainda não abriu o link");
        t.Find(".flutua__pe [data-acao=enviar-ao-portal]").TextContent.Should().Contain("Gerar link novo");
        t.FindAll(".flutua__pe [data-acao=cancelar-link]").Should().ContainSingle();
        var naLinha = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(comPortal.Nome, StringComparison.Ordinal));
        naLinha.QuerySelector("[data-portal=Enviado] [data-passos]")!.GetAttribute("data-passos").Should().Be("1");
        naLinha.QuerySelector("[data-etapa-texto]")!.TextContent.Should().Be("Enviado");
    }
}
