using Bunit;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>A tela de Pacotes sobre a prévia (dados fictícios): buscar o paciente, ver o "N de M", vender e devolver sessão com motivo.</summary>
public class PacotesTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Pacotes> Abrir()
    {
        var t = RenderComponent<Pacotes>();
        Esperar(t, () => t.FindAll("[data-no-catalogo]").Count > 0);
        return t;
    }

    private static void EscolherPaciente(IRenderedComponent<Pacotes> t, string busca)
    {
        NaFila(t, () => t.Find("#pac-busca").Input(busca));
        Esperar(t, () => t.FindAll("[data-achados] [data-paciente]").Count > 0);
        NaFila(t, () => t.Find("[data-achados] [data-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-pacote]").Count > 0);
    }

    [Fact]
    public void Mostra_o_catalogo_e_sem_paciente_pede_a_busca_com_vender_desabilitado()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Pacotes");
        t.FindAll("[data-no-catalogo]").Should().HaveCountGreaterThan(1);
        t.Find("[data-no-catalogo]").TextContent.Should().Contain("R$");
        t.FindAll("[data-escolha-o-paciente]").Should().ContainSingle();
        // D047: sem paciente, "Vender pacote" não fica mudo: diz o que falta (e leva o foco à busca).
        t.Find("[data-acao=vender]").HasAttribute("disabled").Should().BeFalse();
        NaFila(t, () => t.Find("[data-acao=vender]").Click());
        Esperar(t, () => t.FindAll("[data-escolha-o-paciente-primeiro]").Count == 1);
        t.FindAll("[data-flutuante=vender]").Should().BeEmpty("sem paciente, a venda não abre");
    }

    [Fact]
    public void Paciente_escolhido_mostra_n_de_m_vende_com_parcelas_e_devolve_sessao_com_motivo()
    {
        var t = Abrir();
        EscolherPaciente(t, "Beatriz");
        t.Find("[data-pacote] [data-saldo]").TextContent.Should().Contain("4").And.Contain("de 10");
        t.Find("[data-pacote] [data-situacao]").TextContent.Should().Be("Em uso");

        NaFila(t, () => t.Find("[data-acao=vender]").Click());
        Esperar(t, () => t.FindAll("#v-pacote").Count == 1);
        // O botão que não age diz o que falta (achado nº 4 do UX: vender e receber no mesmo pop-out grande).
        var botao = t.Find("[data-acao=confirmar-venda]");
        (botao.HasAttribute("disabled"), botao.TextContent.Trim()).Should().Be((true, "Escolha o pacote"));

        EscolherNoChip(t, "v-pacote", "Retornos");
        EscolherNoChip(t, "v-parcelas", "4 vezes");
        Esperar(t, () => t.FindAll("[data-resumo-da-venda]").Count == 1);

        t.Find("[data-resumo-da-venda]").TextContent.Replace(" ", " ", StringComparison.Ordinal).Should().Contain("4 × R$ 130,00");

        // Receber agora (vem em Sim): pede a forma; PIX pede a conferência antes de gravar.
        t.Find("[data-acao=confirmar-venda]").TextContent.Trim().Should().Be("Escolha a forma do pagamento");
        NaFila(t, () => t.Find("#v-forma-Pix").Click());
        // Teste de uso 24/11 (R3): o botão diz que falta a conferência do PIX e espera; nada é vendido antes.
        t.Find("[data-acao=confirmar-venda]").TextContent.Trim().Should().Be("Marque que o PIX apareceu como pago");
        t.Find("[data-acao=confirmar-venda]").HasAttribute("disabled").Should().BeTrue();
        t.FindAll("[data-pacote]").Should().HaveCount(1, "nada foi vendido");
        NaFila(t, () => t.Find("[data-pix-conferido] input").Change(true));
        t.Find("[data-acao=confirmar-venda]").TextContent.Trim().Should().StartWith("Vender e receber");
        NaFila(t, () => t.Find("[data-acao=confirmar-venda]").Click());
        Esperar(t, () => t.FindAll("[data-pacote]").Count == 2);
        // Na prévia o relógio é fixo: a venda nova e a semeada têm a mesma hora, então cada pacote é achado pelo nome, não pela ordem.
        Saldo(t, "Retornos").Should().Contain("0").And.Contain("de 4");

        NaFila(t, () => t.Find("[data-acao=devolver]").Click());
        Esperar(t, () => t.FindAll("#d-motivo").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-devolver]").Click());
        Esperar(t, () => t.FindAll("#d-motivo-erro").Count == 1);
        NaFila(t, () => t.Find("#d-motivo").Input("Atendimento lançado por engano"));
        NaFila(t, () => t.Find("[data-acao=confirmar-devolver]").Click());
        Esperar(t, () => t.FindAll("[data-sessao]").Any(s => s.TextContent.Contains("devolvida: Atendimento lançado por engano", StringComparison.Ordinal)));
        Saldo(t, "Fisioterapia").Should().Contain("3").And.Contain("de 10");
    }

    [Fact]
    public void Cancelar_o_pacote_pago_mostra_a_conta_devolve_menos_com_motivo_e_o_comprovante_da_devolucao()
    {
        // Dono, 25/11/2026: Fisioterapia de R$ 900 paga no PIX, 3 de 10 usadas: a conta devolve 7 × R$ 90 = R$ 630.
        var t = Abrir();
        EscolherPaciente(t, CDML.Web.Previa.RecepcaoDaPrevia.PacienteDoCancelamento);
        NaFila(t, () => t.Find("[data-acao=cancelar-pacote]").Click());
        Esperar(t, () => t.FindAll("[data-conta-do-cancelamento]").Count == 1);
        t.Find("[data-a-devolver]").TextContent.Should().Be(Dinheiro(630m));
        t.Find("[data-usado]").TextContent.Should().Be($"3 de 10 sessões × {Dinheiro(90m)} = {Dinheiro(270m)}");
        t.FindAll("[data-pagamentos-do-pacote] li").Should().ContainSingle();
        t.Find("[data-acao=confirmar-cancelamento-do-pacote]").TextContent.Trim().Should().Be($"Cancelar e devolver {Dinheiro(630m)}");

        // Devolver menos pede o motivo do ajuste; sem ele, nada é gravado.
        NaFila(t, () => t.Find("#cp-motivo").Input("Paciente mudou de cidade"));
        NaFila(t, () => t.Find("#cp-valor").Change("600,00"));
        Esperar(t, () => t.FindAll("#cp-ajuste").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-cancelamento-do-pacote]").Click());
        Esperar(t, () => t.FindAll("#cp-ajuste-erro").Count == 1);
        NaFila(t, () => t.Find("#cp-ajuste").Input("Multa de R$ 30 do contrato"));
        NaFila(t, () => t.Find("[data-acao=confirmar-cancelamento-do-pacote]").Click());
        Esperar(t, () => t.FindAll("[data-devolvido]").Count == 1);
        t.Find("[data-pacote] [data-situacao]").TextContent.Should().Be("Cancelado");
        t.Find("[data-devolvido]").TextContent.Should().Contain(Dinheiro(600m));
        t.FindAll("[data-acao=cancelar-pacote]").Should().BeEmpty("cancelado não cancela de novo");

        var id = Guid.Parse(t.Find("[data-pacote]").GetAttribute("data-pacote")!);
        var c = RenderComponent<ComprovanteDaDevolucao>(p => p.Add(x => x.Id, id));
        Esperar(c, () => c.FindAll("[data-comprovante-da-devolucao]").Count == 1);
        c.Find("[data-extenso]").TextContent.Should().Be("seiscentos reais");
        c.Find("[data-retido]").TextContent.Should().Contain("Multa de R$ 30 do contrato");
        c.FindAll("[data-saida]").Should().ContainSingle().Which.TextContent.Should().Contain("Pix").And.Contain("600,00");
    }

    private static string Dinheiro(decimal v) => CDML.Web.Design.Formato.Dinheiro(v);

    private static string Saldo(IRenderedComponent<Pacotes> t, string nome) =>
        t.FindAll("[data-pacote]").First(p => p.TextContent.Contains(nome, StringComparison.Ordinal)).QuerySelector("[data-saldo]")!.TextContent;

    /// <summary>Quem entra com o perfil Recepção de partida (as permissões de verdade da preparação do acesso): recebe no balcão, não estorna.</summary>
    private sealed class PerfilRecepcao : CDML.Aplicacao.Portas.IUsuarioAtual
    {
        private static readonly CDML.Aplicacao.Acesso.CatalogoDePermissoes Catalogo = new(CDML.Aplicacao.Acesso.CatalogoDePermissoes.AssembliesDoSistema()
            .Concat([typeof(CDML.Aplicacao.Acesso.PerfisDoSistema).Assembly, typeof(CDML.Web.RegistroDasTelas).Assembly]).Distinct());

        private readonly HashSet<string> _permissoes = CDML.Aplicacao.Acesso.PerfisDoSistema.PermissoesDePartida(CDML.Dominio.Acesso.PerfilDePartida.Recepcao, Catalogo).ToHashSet(StringComparer.Ordinal);
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Camila Recepção";
        public bool Pode(string permissao) => _permissoes.Contains(permissao);
    }

    [Fact]
    public void Recepcao_pede_o_cancelamento_sem_ver_valores_e_o_botao_sai_depois_do_pedido()
    {
        // Conferência na tela (25/11/2026): depois do pedido, o cartão seguia com "Pedir cancelamento" (pedir de novo).
        Services.AddScoped<CDML.Aplicacao.Portas.IUsuarioAtual, PerfilRecepcao>();
        var t = Abrir();
        EscolherPaciente(t, "Beatriz");
        var botao = t.Find("[data-pacote] [data-acao=cancelar-pacote]");
        botao.TextContent.Trim().Should().Be("Pedir cancelamento");
        NaFila(t, () => botao.Click());
        Esperar(t, () => t.FindAll("[data-acao=confirmar-pedido-de-cancelamento]").Count == 1);
        t.Find("[data-flutuante=cancelar-pacote]").TextContent.Should().NotContain("R$", "a recepção pede sem ver a conta");
        NaFila(t, () => t.Find("#cp-motivo").Input("Paciente vai se mudar"));
        NaFila(t, () => t.Find("[data-acao=confirmar-pedido-de-cancelamento]").Click());
        Esperar(t, () => t.FindAll("[data-pacote] [data-cancelamento-pedido]").Count == 1);
        t.FindAll("[data-pacote] [data-acao=cancelar-pacote]").Should().BeEmpty("o pedido já foi feito: o selo fica, o botão sai");
    }

    /// <summary>Quem entra com o perfil Financeiro de partida (sem Recepção.Ver).</summary>
    private sealed class PerfilFinanceiro : CDML.Aplicacao.Portas.IUsuarioAtual
    {
        private readonly HashSet<string> _permissoes = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"].ToHashSet(StringComparer.Ordinal);
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Camila Financeiro";
        public bool Pode(string permissao) => _permissoes.Contains(permissao);
    }

    [Fact]
    public void Perfil_financeiro_busca_o_paciente_sem_derrubar_a_tela()
    {
        Services.AddScoped<CDML.Aplicacao.Portas.IUsuarioAtual, PerfilFinanceiro>();
        var t = Abrir();
        NaFila(t, () => t.Find("#pac-busca").Input("Beatriz"));
        Esperar(t, () => t.FindAll("[data-achados] [data-paciente]").Count > 0 || t.FindAll("[data-falha-busca]").Count > 0);
        t.FindAll("[data-falha-busca]").Should().BeEmpty("quem vende pacote acha o paciente (B19)");
    }
}
