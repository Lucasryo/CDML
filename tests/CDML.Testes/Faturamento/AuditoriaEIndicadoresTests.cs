using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Dominio.Faturamento;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

/// <summary>As regras da Auditoria e dos Indicadores, sem banco: agrupamento, contagem, arredondamento e intervalos.</summary>
public class AuditoriaEIndicadoresTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();

    private static GuiaConferida Guia(long numero, Guid convenio, decimal valor, SituacaoDaGuia situacao, string[]? pendencias = null, string[]? avisos = null) =>
        new(Guid.NewGuid(), numero, $"Paciente Fictício {numero}", new DateOnly(2026, 11, 10), convenio, convenio == A ? "Convênio Fictício A" : "Convênio Fictício B", valor, situacao,
            (pendencias ?? []).Select(c => new PendenciaDaGuia(c, $"frase de {c} na guia {numero}", "campo", "acao")).ToList(),
            (avisos ?? []).Select(c => new AvisoDaGuia(c, $"aviso de {c} na guia {numero}")).ToList());

    [Fact]
    public void Auditoria_agrupa_por_regra_e_convenio_com_o_que_bloqueia_primeiro_e_conta_cada_guia_uma_vez()
    {
        var r = AuditoriaDasGuias.Montar(
        [
            Guia(1, A, 100m, SituacaoDaGuia.Rascunho, [CodigosDePendencia.ItemSemPreco, CodigosDePendencia.ItemSemPreco, CodigosDePendencia.CarteirinhaVencida]),
            Guia(2, A, 50m, SituacaoDaGuia.Rascunho, [CodigosDePendencia.ItemSemPreco], [CodigosDeAviso.PossivelRepeticao]),
            Guia(3, B, 30m, SituacaoDaGuia.Rascunho, [CodigosDePendencia.ItemSemPreco]),
            Guia(4, B, 20.55m, SituacaoDaGuia.Pronta, avisos: [CodigosDeAviso.PrecoAlterado]),
            Guia(5, B, 10m, SituacaoDaGuia.Rascunho),
        ]);

        r.Resumo.Should().Be(new ResumoDaAuditoria(Conferidas: 5, Convenios: 2, SemPendencia: 2, ValorSemPendencia: 30.55m, JaProntas: 1, ComPendencia: 3, ValorComPendencia: 180m, ComAviso: 2));
        r.Achados.Select(a => (a.Codigo, a.Convenio, a.Efeito, Guias: a.Guias.Count)).Should().Equal(
            (CodigosDePendencia.ItemSemPreco, "Convênio Fictício A", EfeitoDaRegra.Bloqueia, 2),
            (CodigosDePendencia.CarteirinhaVencida, "Convênio Fictício A", EfeitoDaRegra.Bloqueia, 1),
            (CodigosDePendencia.ItemSemPreco, "Convênio Fictício B", EfeitoDaRegra.Bloqueia, 1),
            (CodigosDeAviso.PossivelRepeticao, "Convênio Fictício A", EfeitoDaRegra.Atencao, 1),
            (CodigosDeAviso.PrecoAlterado, "Convênio Fictício B", EfeitoDaRegra.Atencao, 1));
        var semPreco = r.Achados[0];
        semPreco.Regra.Should().Be("Procedimento sem preço na tabela do convênio");
        semPreco.Valor.Should().Be(150m);
        semPreco.Guias.Select(g => g.Numero).Should().Equal([1, 2], "a guia com dois itens sem preço entra uma vez");
        semPreco.Guias[0].Frase.Should().Be("frase de item-sem-preco na guia 1");

        AuditoriaDasGuias.Montar([]).Should().BeEquivalentTo(new ResultadoDaAuditoria(new ResumoDaAuditoria(0, 0, 0, 0m, 0, 0, 0m, 0), []));
    }

    [Fact]
    public void Toda_pendencia_e_todo_aviso_da_conferencia_tem_a_regra_em_frase()
    {
        var codigos = typeof(CodigosDePendencia).GetFields().Concat(typeof(CodigosDeAviso).GetFields()).Select(f => (string)f.GetRawConstantValue()!).ToList();
        codigos.Should().HaveCountGreaterThan(15);
        foreach (var codigo in codigos)
            AuditoriaDasGuias.Regra(codigo).Should().NotBe(codigo, $"o código {codigo} precisa de uma frase em português de clínica").And.NotContain("-");
    }

    [Fact]
    public void Indicadores_glosa_com_uma_casa_prazo_real_em_dias_inteiros_e_vazio_sem_retorno()
    {
        RetornoDeGuia R(Guid convenio, string nome, int combinado, int dias, decimal baixado, decimal glosado) =>
            new(convenio, nome, combinado, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 1).AddDays(dias), baixado, glosado);

        var r = IndicadoresDeConvenios.Montar(
        [
            R(A, "Convênio Fictício A", 30, 40, 100m, 0m),
            R(A, "Convênio Fictício A", 30, 45, 200m, 33.35m),   // média 42,5 → 43 dias; 33,35 ÷ 300 = 11,1166… → 11,1 %
            R(B, "Convênio Fictício B", 45, 20, 80m, 0.36m),     // 0,45 % → 0,5 % (meio para longe do zero)
        ], new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31));

        r.Convenios.Should().Equal(
            new ConvenioNosIndicadores(A, "Convênio Fictício A", 2, 300m, 33.35m, 11.1m, 43, 30),
            new ConvenioNosIndicadores(B, "Convênio Fictício B", 1, 80m, 0.36m, 0.5m, 20, 45));
        r.Convenios.Select(c => c.Atraso).Should().Equal([13, -25], "do que mais passa do combinado ao que menos passa");
        (r.GuiasComRetorno, r.Apresentado, r.Glosado, r.PercentualDeGlosa, r.PrazoRealEmDias).Should().Be((3, 380m, 33.71m, 8.9m, 35));

        var vazio = IndicadoresDeConvenios.Montar([], new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 12));
        (vazio.PercentualDeGlosa, vazio.PrazoRealEmDias, vazio.Convenios.Count).Should().Be((null, null, 0), "sem guia com retorno não há zero: não há dado");
        IndicadoresDeConvenios.Percentual(10m, 0m).Should().BeNull();
    }

    [Theory]
    [InlineData(PeriodoDaAnalise.Mes, "2026-11-12", "2026-11-01", "2026-10-01", "2026-10-31", "2026-10-12")]
    [InlineData(PeriodoDaAnalise.Mes, "2026-03-31", "2026-03-01", "2026-02-01", "2026-02-28", "2026-02-28")]
    [InlineData(PeriodoDaAnalise.Trimestre, "2026-11-12", "2026-10-01", "2026-07-01", "2026-09-30", "2026-08-12")]
    [InlineData(PeriodoDaAnalise.Trimestre, "2026-02-10", "2026-01-01", "2025-10-01", "2025-12-31", "2025-11-10")]
    [InlineData(PeriodoDaAnalise.Ano, "2026-11-12", "2026-01-01", "2025-01-01", "2025-12-31", "2025-11-12")]
    [InlineData(PeriodoDaAnalise.Ano, "2028-02-29", "2028-01-01", "2027-01-01", "2027-12-31", "2027-02-28")]
    public void Intervalo_da_analise_vai_ate_hoje_e_compara_com_o_anterior_ate_o_mesmo_ponto(PeriodoDaAnalise periodo, string hoje, string inicio, string anteriorInicio, string anteriorFim, string mesmoPonto)
    {
        static DateOnly D(string s) => DateOnly.ParseExact(s, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        IntervaloDaAnalise.De(periodo, D(hoje)).Should().Be(new IntervaloDaAnalise(periodo, D(inicio), D(hoje), D(anteriorInicio), D(anteriorFim), D(mesmoPonto)));
    }
}
