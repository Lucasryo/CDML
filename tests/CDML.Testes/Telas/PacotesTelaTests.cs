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
        NaFila(t, () => t.Find("#ep-busca").Input(busca));
        Esperar(t, () => t.FindAll("[data-achados] [data-achado]").Count > 0);
        NaFila(t, () => t.Find("[data-achados] [data-achado]").Click());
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
    public void Paciente_escolhido_mostra_n_de_m_e_devolve_sessao_com_motivo()
    {
        var t = Abrir();
        EscolherPaciente(t, "Beatriz");
        t.Find("[data-pacote] [data-saldo]").TextContent.Should().Contain("4").And.Contain("de 10");
        t.Find("[data-pacote] [data-situacao]").TextContent.Should().Be("Em uso");

        // A venda é o fluxo guiado (catálogo de fluxos, 26/11/2026): teste próprio abaixo.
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

    [Fact]
    public async Task Vender_pacote_e_o_fluxo_guiado_de_tres_passos_com_o_resumo_ao_vivo_o_recebimento_e_as_sessoes_sugeridas()
    {
        // Catálogo de fluxos, onda 1 (dono, 26/11/2026): 1 o pacote, 2 receber, 3 marcar as sessões; no fim, a próxima ação.
        var t = Abrir();
        // Um particular com Consulta na agenda de hoje (o ritmo das sessões vem do atendimento dele).
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        var fila = await Services.GetRequiredService<CDML.Web.Contratos.IAgendaNaTela>().FilaAsync(hoje);
        var nome = fila.Itens.First(a => a.ConvenioId is null && a.Tipo == CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta).Paciente;
        NaFila(t, () => t.Find("#ep-busca").Input(nome));
        Esperar(t, () => t.FindAll("[data-achados] [data-achado]").Count > 0);
        NaFila(t, () => t.FindAll("[data-achados] [data-achado]").First(b => b.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-paciente-escolhido]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=vender]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=vender-pacote]").Count == 1 && t.FindAll("[data-fluxo-pilulas=fp-pacote]").Count == 1);
        var fluxo = () => t.Find("[data-fluxo=vender-pacote]");
        fluxo().GetAttribute("data-passo").Should().Be("1");
        t.Find("[data-acao=fluxo-principal]").HasAttribute("disabled").Should().BeTrue("sem pacote, a ação diz o que falta");
        NaFila(t, () => t.FindAll("[data-fluxo-pilulas=fp-pacote] [data-valor]").First(b => b.TextContent.Contains("Fisioterapia", StringComparison.Ordinal)).Click());
        t.Find("[data-resumo-do-pacote]").TextContent.Should().Contain("Fisioterapia").And.Contain("até");

        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());
        Esperar(t, () => fluxo().GetAttribute("data-passo") == "2");
        NaFila(t, () => t.Find("#fp-forma-Pix").Click());
        t.Find("[data-acao=fluxo-principal]").HasAttribute("disabled").Should().BeTrue("o PIX pede a conferência antes de gravar");
        NaFila(t, () => t.Find("#fp-pix-conferido").Change(true));
        t.Find("[data-acao=fluxo-principal]").TextContent.Trim().Should().StartWith("Vender e receber");
        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());

        // Passo 3: as datas sugeridas pelo horário de hoje; o resumo já diz o que foi pago.
        Esperar(t, () => fluxo().GetAttribute("data-passo") == "3" && t.FindAll("[data-fluxo-pilulas=fp-sessoes] [data-valor]").Count > 0);
        t.Find("[data-pago]").TextContent.Should().Contain("PIX");
        t.FindAll("[data-acao=fluxo-voltar]").Should().BeEmpty("vendido, não se volta: desfaz-se cancelando o pacote");
        t.FindAll("[data-acao=fluxo-pular]").Should().ContainSingle("as sessões podem ficar para depois");
        var rotulo = t.Find("[data-acao=fluxo-principal]").TextContent.Trim();
        rotulo.Should().MatchRegex(@"^Marcar (a sessão|as \d+ sessões)$");
        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());

        Esperar(t, () => fluxo().GetAttribute("data-concluido") == "true");
        t.Find("[data-fluxo=vender-pacote]").TextContent.Should().Contain("Pronto: pacote vendido").And.Contain("recebido").And.Contain("marcada");
        t.Find("[data-acao=fluxo-principal]").TextContent.Trim().Should().Be("Abrir a ficha do paciente");
        Esperar(t, () => t.FindAll("[data-pacote]").Any(p => p.TextContent.Contains("Fisioterapia", StringComparison.Ordinal)));
    }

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
        NaFila(t, () => t.Find("#ep-busca").Input("Beatriz"));
        // v89: a busca é a do Agendar (EscolhaDePaciente); se falhasse, a dica do campo diria "Não consegui buscar agora".
        Esperar(t, () => t.FindAll("[data-achados] [data-achado]").Count > 0 || t.Markup.Contains("Não consegui buscar", StringComparison.Ordinal));
        t.Markup.Should().NotContain("Não consegui buscar", "quem vende pacote acha o paciente (B19)");
        t.FindAll("[data-falha-busca]").Should().BeEmpty();
    }
}
