using Bunit;
using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Telas.Analise;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v115, o resumo do dia da gestão na tela (bUnit): os oito números com o apoio que diz de onde vêm, a tabela por profissional, o que
/// pede atenção com o botão para a tela que resolve, e os três estados (carregando, falha sem derrubar nada, clínica sem movimento).
/// Desligado em "O que a clínica usa", ou sem o serviço (a prévia em memória), não desenha nada. Dados fictícios.
/// </summary>
public class ResumoDoDiaTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private sealed class ResumoFixo(Func<ResumoDaGestao> ler) : IResumoDaGestao
    {
        public int Leituras { get; private set; }

        public Task<ResumoDaGestao> DeHojeAsync(CancellationToken ct = default)
        {
            Leituras++;
            return Task.FromResult(ler());
        }
    }

    private sealed class ResumoDesligado : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(chave != RecursosDoResumoDaGestao.ResumoDoDia);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { RecursosDoResumoDaGestao.ResumoDoDia });
    }

    private static ResumoDaGestao Resumo(bool vazio = false) => vazio
        ? new(Hoje, new ConsultasDeHoje(0, 0, 0, 0, 0), Comparecimento.Nenhum, null, CustoDasFaltas.Nenhum, new ReceitaDoDia(0m, 0, 0m),
            new ContasDoDia(0m, 0, 0m, 0, null, 0m, 0), null, null, [], [], 0)
        : new(Hoje, new ConsultasDeHoje(18, 12, 7, 5, 1), new Comparecimento(184, 16), new ComparecimentoDoDia(Hoje.AddDays(-1), new Comparecimento(22, 2)),
            new CustoDasFaltas(9, 2450m, 1, 2), new ReceitaDoDia(6300m, 1, 2180.5m),
            new ContasDoDia(890m, 3, 1240m, 4, Hoje.AddDays(-12), 610.2m, 2), new GlosasComPrazo(2, 380m, 1, Hoje.AddDays(3)), new RepassesAFechar(2026, 10, 7420m, 3),
            [new(Guid.NewGuid(), "Dra. Lúcia Exemplo", 9, 3, new Comparecimento(95, 5), 14200m, new CustoDasFaltas(4, 1400m, 0, 0)),
             new(Guid.NewGuid(), "Dr. Tiago Exemplo", 9, 2, Comparecimento.Nenhum, 0m, CustoDasFaltas.Nenhum)],
            [new("glosas", "Glosa com prazo de recurso", "o prazo mais perto é 15/11", 1, 230m, "Abrir as glosas", "faturamento/glosas"),
             new("radar-7-2026-11-12", "Atendido que ainda não pagou", "Bia Exemplo · hoje", 1, 350m, "Receber na Recepção do dia", "recepcao?dia=2026-11-12")], 3);

    private IRenderedComponent<ResumoDoDia> Abrir(ResumoFixo servico)
    {
        Services.AddScoped<IResumoDaGestao>(_ => servico);
        return RenderComponent<ResumoDoDia>();
    }

    [Fact]
    public void Mostra_os_numeros_do_dia_a_tabela_por_profissional_e_o_que_pede_atencao_com_a_tela_que_resolve()
    {
        var t = Abrir(new ResumoFixo(() => Resumo()));
        Esperar(t, () => t.FindAll("[data-resumo-profissional]").Count == 2);
        string Texto(string chave) => t.Find($"[data-resumo={chave}]").TextContent.Replace(' ', ' ');

        t.Find("h2#resumo-do-dia-titulo").TextContent.Should().Be("Resumo do dia");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("o resumo tem o seu \"?\"");
        Texto("consultas").Should().Contain("Consultas hoje").And.Contain("18").And.Contain("12 confirmadas · 7 chegaram");
        Texto("comparecimento").Should().Contain("92%").And.Contain("30 dias · ontem: 91,7%");
        Texto("faltas").Should().Contain("Custo das faltas no mês").And.Contain("2.450").And.Contain("9 faltas · 1 sem preço · 2 já pagas");
        Texto("receita").Should().Contain("Receita de hoje").And.Contain("2.180").And.Contain("recebida, de R$ 6.300,00 previstos · 1 horário sem preço");
        Texto("receber").Should().Contain("Vencido").And.Contain("1.240").And.Contain("R$ 890,00 vence hoje");
        t.Find("[data-porta-resumo=vencido]").GetAttribute("href").Should().Be(CDML.Web.Telas.Enderecos.Receber(CDML.Web.Contratos.SituacaoDoTitulo.Vencido));
        Texto("pagar").Should().Contain("A pagar hoje").And.Contain("610").And.Contain("2 contas");
        Texto("glosas").Should().Contain("Glosas com prazo").And.Contain("380").And.Contain("2 guias · 1 em até 5 dias");
        Texto("repasses").Should().Contain("Repasses de outubro").And.Contain("7.420").And.Contain("3 profissionais");

        var lucia = t.FindAll("[data-resumo-profissional]")[0].TextContent.Replace(' ', ' ');
        lucia.Should().Contain("Dra. Lúcia Exemplo").And.Contain("3 de 9").And.Contain("95%").And.Contain("R$ 14.200,00").And.Contain("R$ 1.400,00").And.Contain("4 faltas");
        t.FindAll("[data-resumo-profissional]")[1].TextContent.Should().Contain("—", "sem atendimento nem falta em 30 dias, o comparecimento fica vazio");

        var itens = t.FindAll("[data-resumo-atencao]");
        itens.Select(i => i.GetAttribute("data-resumo-atencao")).Should().Equal("glosas", "radar-7-2026-11-12");
        itens[1].QuerySelector("a")!.GetAttribute("href").Should().Be("recepcao?dia=2026-11-12");
        t.Find("[data-resumo-atencao-mais]").TextContent.Should().Contain("e mais 3 coisas");
        t.Markup.Should().NotContain("(s)").And.NotContain("radar-7-2026-11-12</", "nenhuma chave técnica como texto");
    }

    [Fact]
    public void Sem_permissao_de_faturamento_a_faixa_fica_sem_as_glosas_e_sem_nada_pedindo_atencao_diz_isso()
    {
        var t = Abrir(new ResumoFixo(() => Resumo() with { Glosas = null, Atencao = [], AtencaoDeFora = 0 }));
        Esperar(t, () => t.FindAll("[data-resumo=consultas]").Count == 1);
        t.FindAll("[data-resumo=glosas]").Should().BeEmpty();
        t.Find("[data-resumo-atencao-vazio]").TextContent.Should().Be("Nada pede atenção no Radar nem nas glosas.");
    }

    [Fact]
    public void Clinica_sem_movimento_diz_quando_o_resumo_aparece_e_nao_mostra_zeros()
    {
        var t = Abrir(new ResumoFixo(() => Resumo(vazio: true)));
        Esperar(t, () => t.FindAll("[data-resumo-vazio]").Count == 1);
        t.FindAll("[data-resumo]").Should().BeEmpty();
    }

    [Fact]
    public void Falha_na_leitura_diz_que_nada_foi_alterado_e_tenta_de_novo_sem_parecer_vazio()
    {
        var vez = 0;
        var servico = new ResumoFixo(() => ++vez == 1 ? throw new InvalidOperationException("banco fora") : Resumo());
        var t = Abrir(servico);
        Esperar(t, () => t.FindAll("[data-resumo-falha]").Count == 1);
        t.Find("[data-resumo-falha]").TextContent.Should().Contain("Não consegui ler o resumo do dia. Nenhum lançamento foi alterado.");
        t.FindAll("[data-resumo-vazio]").Should().BeEmpty("não ler não é o mesmo que não ter nada");

        t.Find("[data-acao=resumo-de-novo]").Click();
        Esperar(t, () => t.FindAll("[data-resumo=consultas]").Count == 1);
        servico.Leituras.Should().Be(2);
    }

    [Fact]
    public void Desligado_em_O_que_a_clinica_usa_nao_desenha_nem_le()
    {
        Services.AddScoped<IServicoDeRecursos>(_ => new ResumoDesligado());
        var servico = new ResumoFixo(() => Resumo());
        var t = Abrir(servico);
        t.FindAll("[data-resumo-do-dia]").Should().BeEmpty();
        servico.Leituras.Should().Be(0);
    }

    [Fact]
    public void Na_previa_em_memoria_sem_o_motor_o_resumo_nao_aparece_para_os_numeros_nao_destoarem_do_painel()
    {
        Services.GetService<IResumoDaGestao>().Should().BeNull("a prévia em memória mistura serviços falsos (lição B4)");
        RenderComponent<ResumoDoDia>().FindAll("[data-resumo-do-dia]").Should().BeEmpty();
    }

    [Fact]
    public void O_recurso_nasce_ligado_com_a_rodada_e_mora_na_Analise() =>
        CatalogoDeRecursos.Achar(RecursosDoResumoDaGestao.ResumoDoDia).Should()
            .Match<DefinicaoDeRecurso>(x => x.LigadoPorPadrao && x.NovoDesde == "v115" && x.Area == "Análise" && x.Rotas == null);
}
