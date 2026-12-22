using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;
using Tela = CDML.Web.Telas.Financeiro.Repasses;

namespace CDML.Testes.Telas;

/// <summary>
/// A visão Dia de Financeiro › Repasses (docs/decisoes/financeiro-repasses.md, item 18), sobre um IRepassesDoDia falso (dados
/// inventados; hoje é 12/11/2026): abre no Mês, o Dia abre em hoje e o endereço guarda, outro dia, fechar o dia de um profissional,
/// o que chega depois fica a fechar, reabrir o dia com motivo e quem só vê não fecha nem reabre. O mês mostra o "Fechado por dia".
/// </summary>
public class RepassesDoDiaTelaTests : ContextoDasTelas
{
    private readonly RepassesDoDiaFalso _dia = new(new RelogioParado());

    private void UsarOFalso()
    {
        Services.AddSingleton<IRepassesDoDia>(_dia);
        Services.AddSingleton<IRepasses>(sp => _dia.Sobre(ActivatorUtilities.CreateInstance<RepassesDaPrevia>(sp)));
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<Tela> AbrirNoMes()
    {
        UsarOFalso();
        Nav.NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-profissional]").Count > 0);
        return t;
    }

    /// <summary>Sem nada no endereço, a tela abre no Dia, em hoje (pedido do dono, 16/12).</summary>
    private IRenderedComponent<Tela> AbrirNoDia()
    {
        UsarOFalso();
        var t = RenderComponent<Tela>();
        EsperarODia(t, "2026-11-12");
        return t;
    }

    private static void EsperarODia(IRenderedComponent<Tela> t, string dia) =>
        Esperar(t, () => t.FindAll($"[data-visao-dia='{dia}']").Count == 1 && t.FindAll("[data-visao-dia] [data-estado=carregando]").Count == 0
            && t.FindAll("[data-profissionais-do-dia], [data-dia-vazio]").Count > 0);

    private static void AbrirProfissional(IRenderedComponent<Tela> t, string nome)
    {
        NaFila(t, () => t.Find($"[data-profissional-do-dia='{nome}']").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-dia] h2").Count == 1 && t.Find("[data-flutuante=repasse-do-dia] h2").TextContent == nome
            && t.FindAll("[data-detalhe-do-dia] [data-regra]").Count == 1);
    }

    private static string Linha(IRenderedFragment t, string nome) => Texto(t.Find($"[data-linha-do-dia='{nome}']"));

    private static string Texto(AngleSharp.Dom.IElement e) => System.Text.RegularExpressions.Regex.Replace(e.TextContent.Replace(' ', ' '), @"\s+", " ").Trim();

    [Fact]
    public void O_mes_abre_pelo_endereco_com_a_escolha_dia_ou_mes_no_alto()
    {
        var t = AbrirNoMes();

        t.FindAll("#repasses-visao [role=radio]").Select(b => b.TextContent).Should().Equal("Dia", "Mês");
        t.Find("#repasses-visao-mes").GetAttribute("aria-checked").Should().Be("true", "?visao=mes abre o Mês (a pendência do mês leva para cá)");
        t.Find("#repasses-mes option[selected]").TextContent.Should().Be("Outubro de 2026");
        t.FindAll("[data-visao-dia], [data-escolha-do-dia]").Should().BeEmpty();
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("abrir-lote");
        _dia.Lidos.Should().BeEmpty("no Mês, o dia não é lido");
    }

    [Fact]
    public void A_tela_abre_no_dia_de_hoje_com_a_lista_e_o_endereco_guarda_a_escolha()
    {
        var t = AbrirNoDia();

        t.Find("#repasses-visao-dia").GetAttribute("aria-checked").Should().Be("true");
        t.Find("[data-escolha-do-dia] h2[data-dia]").GetAttribute("data-dia").Should().Be("2026-11-12", "a tela abre no Dia, em hoje, do relógio");
        t.FindAll("#repasses-mes").Should().BeEmpty("no Dia, o calendário toma o lugar do mês");
        t.Find("[data-acao=dia-seguinte]").Travado().Should().BeTrue("o repasse do dia nasce do que já foi atendido e pago");
        t.FindAll("[data-acao=dia-hoje]").Should().BeEmpty();

        t.FindAll("[data-visao-dia] .indicador").Select(Texto).Should().Equal(
            "Repasse do dia R$225,002 profissionais",
            "A fechar R$180,001 profissional",
            "Fechado no dia R$45,001 fechamento");
        t.FindAll("[data-profissionais-do-dia] thead th").Select(th => th.TextContent).Should().Equal(
            "Profissional", "Atendimentos a fechar", "A fechar", "Fechado no dia", "Situação");
        Linha(t, "Dra. Ana Lima").Should().Be("ALDra. Ana Lima 2 R$180,00 R$0,00 A fechar");
        Linha(t, "Dr. Caio Reis").Should().Be("CRDr. Caio Reis 0 R$0,00 R$45,00 Fechado");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("abrir-lote-do-dia");
        _dia.Lidos.Should().Equal(new DateOnly(2026, 11, 12));

        NaFila(t, () => t.Find("#repasses-visao-mes").Click());
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0 && t.FindAll("[data-visao-dia]").Count == 0);
        Nav.Uri.Should().Contain("visao=mes").And.NotContain("dia=", "no Mês, o endereço guarda só a visão");
    }

    [Fact]
    public void Escolher_outro_dia_le_aquele_dia_e_o_endereco_abre_nele_de_novo()
    {
        var t = AbrirNoDia();

        NaFila(t, () => t.Find("[data-acao=dia-anterior]").Click());
        EsperarODia(t, "2026-11-11");
        Nav.Uri.Should().Contain("dia=2026-11-11");
        Linha(t, "Dra. Ana Lima").Should().Be("ALDra. Ana Lima 1 R$90,00 R$0,00 A fechar");
        t.FindAll("[data-linha-do-dia='Dr. Caio Reis']").Should().BeEmpty();
        t.FindAll("[data-acao=dia-hoje]").Should().ContainSingle("fora de hoje, um toque volta para hoje");
        t.Find("[data-acao=dia-seguinte]").Travado().Should().BeFalse();

        NaFila(t, () => t.Find("[data-acao=dia-hoje]").Click());
        EsperarODia(t, "2026-11-12");
        _dia.Lidos.Should().Equal(new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 11), new DateOnly(2026, 11, 12));
    }

    [Fact]
    public void O_endereco_com_o_dia_abre_direto_nele_e_dia_que_nao_chegou_vira_hoje()
    {
        UsarOFalso();
        Nav.NavigateTo("repasses?visao=dia&dia=2026-11-10");
        var t = RenderComponent<Tela>();
        EsperarODia(t, "2026-11-10");
        t.Find("[data-dia-vazio] h2").TextContent.Should().Be("Nenhum repasse em 10/11/2026");
        t.FindAll("[data-profissional]").Should().BeEmpty("o mês não é lido quando a tela abre no Dia");

        Nav.NavigateTo("repasses?visao=dia&dia=2026-11-20");
        EsperarODia(t, "2026-11-12");
    }

    [Fact]
    public void Fechar_o_dia_do_profissional_mostra_as_linhas_sugere_o_vencimento_confirma_e_gera_a_conta_a_pagar()
    {
        var t = AbrirNoDia();
        AbrirProfissional(t, "Dra. Ana Lima");
        var camada = RenderComponent<CamadaDeDialogos>();

        t.Find("[data-flutuante=repasse-do-dia]").TextContent.Should().Contain("Dia 12/11/2026");
        t.FindAll("[data-linhas-do-dia] tbody tr").Select(Texto).Should().Equal(
            "Consulta particularPaciente A · recibo 1 R$180,00 50% do líquido do particular R$90,00Corrigir valor",
            "Consulta particularPaciente B · recibo 2 R$180,00 50% do líquido do particular R$90,00Corrigir valor");
        t.Find("#rd-vencimento").GetAttribute("value").Should().Be("12/11/2026", "o vencimento vem sugerido: o próprio dia");
        t.FindAll("#rd-quem, #rd-categoria").Should().BeEmpty("quem recebe ninguém escolhe, e a categoria só aparece quando o sistema não sabe");
        t.FindAll("[data-fechamentos-do-dia], [data-acao=reabrir-o-dia]").Should().BeEmpty();

        t.Find("[data-acao=fechar-o-dia]").Click();
        Esperar(t, () => Services.GetRequiredService<Dialogos>().Atual is not null);
        var pergunta = Services.GetRequiredService<Dialogos>().Atual!;
        pergunta.Titulo.Should().Be("Fechar o dia 12/11/2026 de Dra. Ana Lima");
        pergunta.Perigo.Should().BeFalse("fechar é o ato normal do dia: o vermelho fica para reabrir");
        pergunta.Texto.Replace(' ', ' ').Should().Be("Gera a conta a pagar de R$ 180,00, com vencimento em 12/11/2026. Depois de fechado, o valor só muda reabrindo o dia.");
        camada.WaitForElement("[data-sim]").Click();

        Esperar(t, () => t.FindAll("[data-fechamentos-do-dia]").Count == 1);
        _dia.Pedidos.Should().ContainSingle().Which.Should().Be(new PedidoDeFechamentoDoDia(RepassesDoDiaFalso.Ana, new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 12)));
        Texto(t.Find("[data-fechamentos-do-dia]")).Should().Contain("Fechado por Gestora de teste em 12/11/2026 às 10:00")
            .And.Contain("2 atendimentos · a conta a pagar vence em 12/11/2026").And.Contain("R$180,00");
        t.FindAll("[data-acao=fechar-o-dia]").Should().BeEmpty("sem nada a fechar, o botão sai");
        Esperar(t, () => Linha(t, "Dra. Ana Lima") == "ALDra. Ana Lima 0 R$0,00 R$180,00 Fechado");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Dia fechado. A conta a pagar foi gerada.");
    }

    [Fact]
    public void A_conta_que_aguarda_aprovacao_diz_isso_e_o_link_abre_nela()
    {
        _dia.ContaAguarda = true;
        var t = AbrirNoDia();
        ResponderSimATudo();
        AbrirProfissional(t, "Dra. Ana Lima");

        t.Find("[data-acao=fechar-o-dia]").Click();
        Esperar(t, () => t.FindAll("[data-fechamentos-do-dia]").Count == 1);

        Texto(t.Find("[data-fechamentos-do-dia]")).Should().Contain("a conta a pagar vence em 12/11/2026 e aguarda aprovação");
        var link = t.Find("[data-acao=dia-contas-a-pagar]");
        link.TextContent.Trim().Should().Be("Ver a conta a pagar");
        Uri.UnescapeDataString(link.GetAttribute("href")!).Should().StartWith("pagar").And.Contain("#busca=Repasse do dia 12/11/2026 · Dra. Ana Lima");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Dia fechado. A conta a pagar foi gerada e aguarda aprovação.");
    }

    [Fact]
    public void O_calendario_nao_oferece_dia_que_nao_chegou()
    {
        var t = AbrirNoDia();

        var calendario = t.FindComponent<EscolhaDoDia>().Instance;
        calendario.Maximo.Should().Be(new DateOnly(2026, 11, 12));
    }

    [Fact]
    public void Dia_sem_nada_nao_repete_zeros_e_o_lote_fica_desligado_dizendo_por_que()
    {
        UsarOFalso();
        Nav.NavigateTo("repasses?visao=dia&dia=2026-11-10");
        var t = RenderComponent<Tela>();
        EsperarODia(t, "2026-11-10");

        t.FindAll("[data-visao-dia] .indicador").Should().BeEmpty();
        var lote = t.Find("[data-acao=abrir-lote-do-dia]");
        lote.Travado().Should().BeTrue();
        t.Markup.Should().Contain("Não há nada a fechar neste dia.");
    }

    [Fact]
    public void Dia_em_que_ninguem_tem_valor_diz_o_motivo_e_so_lista_quando_pedem()
    {
        UsarOFalso();
        _dia.SemValor.Add(new ProfissionalNoDia(Guid.NewGuid(), "Dra. Bia Sem Valor", null, 0m, 0m, 0, 0) { Motivo = "1 sem regra de repasse", MotivoPrincipal = MotivoDoParticularDeFora.SemRegra });
        _dia.SemValor.Add(new ProfissionalNoDia(Guid.NewGuid(), "Dr. Edu Sem Valor", null, 0m, 0m, 0, 0) { Motivo = "1 sem pagamento no balcão", MotivoPrincipal = MotivoDoParticularDeFora.AguardandoPagamento });
        Nav.NavigateTo("repasses?visao=dia&dia=2026-11-10");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-dia-sem-valor]").Count == 1);

        Texto(t.Find("[data-dia-sem-valor]")).Should().Contain("Nada a fechar em 10/11/2026").And.Contain("1 profissional com atendimento sem regra de repasse");
        t.FindAll("[data-profissionais-do-dia]").Should().BeEmpty("sem valor no dia, a lista de zerados não aparece sozinha");

        NaFila(t, () => t.Find("[data-acao=ver-sem-valor]").Click());
        Esperar(t, () => t.FindAll("[data-profissionais-do-dia]").Count == 1);
        t.FindAll("[data-motivo]").Select(Texto).Should().Equal("· 1 sem regra de repasse", "· 1 sem pagamento no balcão");
    }

    [Fact]
    public void Sem_vencimento_a_frase_vem_junto_do_campo_e_nada_e_perguntado()
    {
        var t = AbrirNoDia();
        AbrirProfissional(t, "Dra. Ana Lima");

        t.Find("#rd-vencimento").Change("");
        t.Find("[data-acao=fechar-o-dia]").Click();
        Esperar(t, () => t.FindAll("#rd-vencimento-erro").Count == 1);
        t.Find("#rd-vencimento-erro").TextContent.Should().Be("Informe o vencimento da conta a pagar.");
        Services.GetRequiredService<Dialogos>().Atual.Should().BeNull("sem vencimento não há o que confirmar");
        Linha(t, "Dra. Ana Lima").Should().Contain("A fechar");
    }

    [Fact]
    public void O_que_chega_depois_do_fechamento_fica_a_fechar_ao_lado_do_que_ja_foi_fechado()
    {
        _dia.ChegaOutroDepoisDeFechar = true;
        var t = AbrirNoDia();
        ResponderSimATudo();
        AbrirProfissional(t, "Dra. Ana Lima");

        t.Find("[data-acao=fechar-o-dia]").Click();
        Esperar(t, () => t.FindAll("[data-fechamentos-do-dia]").Count == 1 && t.FindAll("[data-linhas-do-dia] tbody tr").Count == 1);

        Texto(t.Find("[data-total-a-fechar]")).Should().Be("R$50,00");
        Texto(t.Find("[data-total-fechado]")).Should().Be("R$180,00");
        t.FindAll("[data-acao=fechar-o-dia]").Should().ContainSingle("o que chegou depois fecha num segundo fechamento do dia");
        Esperar(t, () => Linha(t, "Dra. Ana Lima") == "ALDra. Ana Lima 1 R$50,00 R$180,00 A fechar · 1 fechado");
    }

    [Fact]
    public void Reabrir_o_dia_e_acao_secundaria_abre_no_lugar_pede_o_motivo_e_volta_a_fechar()
    {
        var t = AbrirNoDia();
        AbrirProfissional(t, "Dr. Caio Reis");

        Texto(t.Find("[data-fechamentos-do-dia]")).Should().Contain("Fechado por Gestora de teste em 12/11/2026 às 08:30");
        t.FindAll("[data-acao=fechar-o-dia]").Should().BeEmpty();
        var reabrir = t.Find("[data-acao=reabrir-o-dia]");
        reabrir.ClassList.Should().Contain("botao--perigo-texto").And.NotContain("botao--principal");

        NaFila(t, () => t.Find("[data-acao=reabrir-o-dia]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-dia] [data-no-lugar=reabrir-o-dia]").Count == 1);
        t.FindAll("[data-flutuante]").Should().ContainSingle("nunca pop-out sobre pop-out: reabrir abre no lugar");
        Texto(t.Find("[data-no-lugar=reabrir-o-dia]")).Should().Contain("Reabrir o dia 12/11/2026").And.Contain("A conta a pagar de R$ 45,00 é cancelada junto");
        t.Find("[data-acao=confirmar-reabrir-o-dia]").Click();
        Esperar(t, () => t.FindAll("#rd-motivo-erro").Count == 1);
        t.Find("#rd-motivo-erro").TextContent.Should().Be("Diga o motivo de reabrir o dia: fica na trilha, junto do fechamento.");
        _dia.Reaberturas.Should().BeEmpty("sem motivo nada é reaberto");

        t.Find("#rd-motivo").Input("Atendimento lançado no dia errado");
        t.Find("[data-acao=confirmar-reabrir-o-dia]").Click();
        Esperar(t, () => t.FindAll("[data-no-lugar=reabrir-o-dia]").Count == 0 && t.FindAll("[data-reabertos-do-dia]").Count == 1);

        _dia.Reaberturas.Should().Equal((RepassesDoDiaFalso.FechamentoDoCaio, "Atendimento lançado no dia errado"));
        Texto(t.Find("[data-reabertos-do-dia]")).Should().Contain("Fechamento de R$ 45,00, feito por Gestora de teste em 12/11/2026 às 08:30")
            .And.Contain("Motivo: Atendimento lançado no dia errado");
        t.FindAll("[data-fechamentos-do-dia]").Should().BeEmpty();
        t.FindAll("[data-acao=fechar-o-dia]").Should().ContainSingle("reaberto, o dia volta a poder ser fechado");
        Esperar(t, () => Linha(t, "Dr. Caio Reis") == "CRDr. Caio Reis 1 R$45,00 R$0,00 A fechar");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Dia reaberto. A conta a pagar foi cancelada e os atendimentos voltaram a ficar a fechar.");
    }

    [Fact]
    public void Quem_so_ve_nao_fecha_nem_reabre_e_o_botao_diz_por_que()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = AbrirNoDia();

        // v123 (R3-10): no lugar do botão apagado, a frase do perfil que fecha.
        t.FindAll("[data-acao=abrir-lote-do-dia]").Should().BeEmpty();
        t.Find("[data-so-quem-fecha]").TextContent.Should().Be("Só o perfil Gerente fecha o repasse");

        AbrirProfissional(t, "Dra. Ana Lima");
        t.FindAll("[data-acao=fechar-o-dia]").Should().BeEmpty("quem só vê não fecha");
        t.Find("[data-flutuante=repasse-do-dia] [data-so-quem-fecha]").TextContent.Should().Be("Só o perfil Gerente fecha o repasse");
        t.FindAll("#rd-vencimento").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-flutuante=repasse-do-dia] .flutua__pe button:not([data-mais-acoes])").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-dia]").Count == 0);

        AbrirProfissional(t, "Dr. Caio Reis");
        t.FindAll("[data-fechamentos-do-dia]").Should().ContainSingle();
        t.FindAll("[data-acao=reabrir-o-dia]").Should().BeEmpty();
        _dia.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public void O_lote_do_dia_e_o_mesmo_do_mes_sem_a_coluna_do_convenio_e_com_o_vencimento_sugerido()
    {
        var t = AbrirNoDia();
        ResponderSimATudo();

        NaFila(t, () => t.Find("[data-acao=abrir-lote-do-dia]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=fechar-dia-em-lote] [data-lote-pronto]").Count == 1);
        t.Find("[data-flutuante=fechar-dia-em-lote] h2").TextContent.Should().Be("Fechar o dia em lote");
        t.FindAll("[data-lote-prontos] thead th").Select(th => th.TextContent).Should().Equal("Profissional", "Atendimentos", "Repasse");
        t.Find("#lote-vencimento").GetAttribute("value").Should().Be("12/11/2026");
        Texto(t.Find("[data-lote-de-fora]")).Should().Contain("Dr. Caio Reis");

        NaFila(t, () => t.Find("[data-acao=confirmar-lote]").Click());
        Esperar(t, () => t.FindAll("[data-lote-resultado]").Count == 1);
        _dia.Lotes.Should().ContainSingle().Which.Profissionais.Should().Equal(RepassesDoDiaFalso.Ana);
        Esperar(t, () => Linha(t, "Dra. Ana Lima").EndsWith("Fechado", StringComparison.Ordinal));
    }

    /// <summary>Na prévia de verdade: o mês de hoje tem o que já foi fechado por dia, com o selo e a coluna "Fechado por dia".</summary>
    [Fact]
    public void O_mes_mostra_o_fechado_por_dia_com_o_selo_e_leva_ao_dia()
    {
        Nav.NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);
        t.FindAll("[data-fechado-por-dia-no-mes], [data-fechado-por-dia]").Should().BeEmpty("outubro não teve fechamento por dia");

        t.Find("#repasses-mes").Change("2026-11");
        Esperar(t, () => t.FindAll("[data-fechado-por-dia-no-mes]").Count == 1);
        Texto(t.Find("[data-fechado-por-dia-no-mes]")).Should().Be("Fechado por dia em novembro de 2026: R$ 540,00. Não entra de novo no fechamento do mês.");
        t.FindAll("[data-profissionais] thead th").Select(th => th.TextContent).Should().Contain("Fechado por dia");
        Texto(t.Find("[data-linha-profissional='Dr. Rafael Moura'] [data-fechado-por-dia]")).Should().Be("R$360,00");
        Texto(t.Find("[data-linha-profissional='Dr. Rafael Moura'] .selo")).Should().Be("Fechado em parte", "o médico tem dia fechado e ainda tem atendimento aberto neste mês");

        NaFila(t, () => t.Find("[data-profissional='Dr. Rafael Moura']").Click());
        Esperar(t, () => t.FindAll("[data-fechados-no-dia]").Count == 1);
        Texto(t.Find("[data-fechados-no-dia]")).Should().StartWith("Fechado por dia · R$ 360,00 Dia 11/11/2026");
        t.FindAll("[data-acao=fechar-repasse]").Should().BeEmpty("o que foi fechado por dia não fecha de novo no mês");
        t.Find("[data-acao=ver-o-dia]").GetAttribute("href").Should().Be("repasses?visao=dia&dia=2026-11-11");
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Camila Financeiro";
        public bool Pode(string permissao) => permissao == P.Ver;
    }
}
