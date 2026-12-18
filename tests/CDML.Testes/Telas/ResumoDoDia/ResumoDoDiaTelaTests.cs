using Bunit;
using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Telas.Analise;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v115, o resumo do dia da gestão na tela (bUnit): os quatro números com o apoio que diz de onde vêm, a tabela por profissional (nada do
/// que o painel e "Precisa de você" já mostram), e os três estados (carregando, falha sem derrubar nada, clínica sem movimento).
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
        ? new(Hoje, new ConsultasDeHoje(0, 0, 0, 0, 0), Comparecimento.Nenhum, null, CustoDasFaltas.Nenhum, new ReceitaDoDia(0m, 0, 0m), [])
        : new(Hoje, new ConsultasDeHoje(18, 12, 7, 5, 1), new Comparecimento(184, 16), new ComparecimentoDoDia(Hoje.AddDays(-1), new Comparecimento(22, 2)),
            new CustoDasFaltas(9, 2450m, 1, 2), new ReceitaDoDia(6300m, 1, 2180.5m),
            [new(Guid.NewGuid(), "Dra. Lúcia Exemplo", 9, 3, new Comparecimento(95, 5), 14200m, new CustoDasFaltas(4, 1400m, 0, 0)),
             new(Guid.NewGuid(), "Dr. Tiago Exemplo", 9, 2, Comparecimento.Nenhum, 0m, CustoDasFaltas.Nenhum)]);

    private IRenderedComponent<ResumoDoDia> Abrir(ResumoFixo servico)
    {
        Services.AddScoped<IResumoDaGestao>(_ => servico);
        return RenderComponent<ResumoDoDia>();
    }

    [Fact]
    public void Mostra_os_numeros_do_dia_e_a_tabela_por_profissional_e_nada_que_o_Inicio_ja_mostra()
    {
        var t = Abrir(new ResumoFixo(() => Resumo()));
        Esperar(t, () => t.FindAll("[data-resumo-profissional]").Count == 2);
        string Texto(string chave) => t.Find($"[data-resumo={chave}]").TextContent.Replace(' ', ' ');

        t.Find("h2#resumo-do-dia-titulo").TextContent.Should().Be("Resumo do dia");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("o resumo tem o seu \"?\"");
        Texto("consultas").Should().Contain("Consultas hoje").And.Contain("18").And.Contain("12 confirmadas · 7 chegaram");
        Texto("comparecimento").Should().Contain("92%").And.Contain("30 dias · ontem: 91,7%");
        Texto("faltas").Should().Contain("Custo das faltas no mês").And.Contain("2.450").And.Contain("9 faltas · 1 sem preço · 2 já pagas");
        Texto("receita").Should().Contain("Receita prevista hoje").And.Contain("6.300").And.Contain("pela agenda · 1 horário sem preço").And.NotContain("2.180");
        t.FindAll("[data-resumo]").Select(x => x.GetAttribute("data-resumo")).Should().Equal(["consultas", "comparecimento", "faltas", "receita"],
            "o vencido, o a pagar, as glosas e os repasses são do painel e de \"Precisa de você\" logo abaixo: uma porta por pergunta");

        var lucia = t.FindAll("[data-resumo-profissional]")[0].TextContent.Replace(' ', ' ');
        lucia.Should().Contain("Dra. Lúcia Exemplo").And.Contain("3 de 9").And.Contain("95%").And.Contain("R$ 14.200,00").And.Contain("R$ 1.400,00").And.Contain("4 faltas");
        t.FindAll("[data-resumo-profissional]")[1].TextContent.Should().Contain("—", "sem atendimento nem falta em 30 dias, o comparecimento fica vazio");

        t.FindAll("[data-resumo-atencao]").Should().BeEmpty("o que pede ação mora em \"Precisa de você\"");
        t.Markup.Should().NotContain("(s)");
    }

    [Fact]
    public void Cada_coluna_por_profissional_diz_o_proprio_periodo_e_sem_horario_hoje_mostra_traco_e_nao_0_de_0()
    {
        var resumo = Resumo() with
        {
            Profissionais =
            [
                new(Guid.NewGuid(), "Dra. Lúcia Exemplo", 9, 3, new Comparecimento(95, 5), 14200m, new CustoDasFaltas(4, 1400m, 0, 0)),
                new(Guid.NewGuid(), "Dr. Caio Exemplo", 0, 0, new Comparecimento(40, 0), 3200m, CustoDasFaltas.Nenhum),
            ],
        };
        var t = Abrir(new ResumoFixo(() => resumo));
        Esperar(t, () => t.FindAll("[data-resumo-profissional]").Count == 2);

        t.FindAll("[data-resumo-profissionais] th").Select(th => th.TextContent).Should().Equal(
            ["Profissional", "Hoje", "Comparec. 30 dias", "Faturado no mês", "Faltas no mês"], "cada coluna diz o próprio período");
        t.Find("[data-resumo-profissionais]").TextContent.Should().NotContain("mês até hoje", "o período genérico mentia para Hoje e para os 30 dias");
        t.FindAll("[data-resumo-profissional] td[data-rotulo]").Select(td => td.GetAttribute("data-rotulo")).Distinct().Should().Equal(
            ["Profissional", "Hoje", "Comparec. 30 dias", "Faturado no mês", "Faltas no mês"], "o cartão do celular usa o mesmo rótulo do cabeçalho");
        t.Find("[data-resumo-profissionais]").GetAttribute("data-tabela-rotulada").Should().Be("2", "no celular, duas colunas: o rótulo cabe inteiro");

        var hoje = t.FindAll("[data-resumo-hoje]");
        hoje[0].TextContent.Replace(' ', ' ').Should().Be("3 de 9");
        hoje[1].TextContent.Should().Be("— sem horário hoje", "sem horário hoje não há \"0 de 0\"; o leitor de tela ouve o porquê do traço");
        hoje[1].QuerySelector(".so-leitor").Should().NotBeNull();
        t.FindAll("[data-resumo-profissional]")[1].TextContent.Should().Contain("100%", "o comparecimento é dos 30 dias, e o cabeçalho diz isso");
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
