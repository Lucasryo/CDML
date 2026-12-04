using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Copiloto;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Copiloto;

/// <summary>
/// v111, "Antes de entrar", a regra sem banco: só o que está registrado vira linha, na ordem de leitura do médico; o histórico
/// administrativo (quem não lê o prontuário) não vira resumo; o retorno diz se está no prazo; falta antiga não é "recente".
/// </summary>
public class RegrasDoAntesDeEntrarTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 22);
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);
    private static readonly Guid Paciente = Guid.NewGuid();
    private static readonly Guid Anterior = Guid.NewGuid();
    private static readonly Guid Agora = Guid.NewGuid();
    private static readonly string[] SeisNomes = ["A", "B", "C", "D", "E", "F"];

    private static DateTimeOffset Em(int diasAtras) => new(Hoje.AddDays(-diasAtras).ToDateTime(new TimeOnly(10, 0)), Brasilia);

    private static ItemDoHistorico Item(TipoNoHistorico tipo, int diasAtras, Guid? atendimento = null, string titulo = "x", string? detalhe = null, bool emAberto = false) =>
        new(tipo, Guid.NewGuid(), atendimento, Em(diasAtras), titulo, detalhe, "Dra. Ana Exemplo", emAberto);

    private static HistoricoDoPaciente Historico(bool prontuario, params ItemDoHistorico[] itens) =>
        new(Paciente, "Paciente Exemplo", prontuario, null, itens.OrderByDescending(i => i.Em).ToList());

    private static PedidoDoAntesDeEntrar Pedido(string? motivo = null) => new(Paciente, Agora, Guid.NewGuid(), new HorarioDeHoje("Consulta", motivo));

    private static RetornoNaTela Retorno(EstadoDoRetorno estado, DateOnly? marcadoPara = null, Guid? paciente = null) =>
        new(Guid.NewGuid(), paciente ?? Paciente, "Paciente Exemplo", null, OrigemDoRetorno.PedidoDoProfissional, null, "Dra. Ana Exemplo", "Dra. Ana Exemplo",
            Hoje.AddDays(-40), Hoje.AddDays(-10), Hoje.AddDays(5), estado, null, 0, null, null, marcadoPara, Hoje);

    private static AlergiaOuProblemaNaTela Problema(TipoDeProblema tipo, string nome, GravidadeDaAlergia? gravidade = null, bool acompanhar = false,
        SituacaoDoProblema situacao = SituacaoDoProblema.Ativo) =>
        new(Guid.NewGuid(), tipo, nome, gravidade, situacao, "Dra. Ana Exemplo", Em(400), null, null, null, Acompanhar: acompanhar);

    private static AntesDeEntrar? Montar(HistoricoDoPaciente h, IReadOnlyList<AlergiaOuProblemaNaTela>? problemas = null, IReadOnlyList<RetornoNaTela>? retornos = null,
        IReadOnlyList<AnexoNaTela>? exames = null, string? motivo = null) =>
        RegrasDoAntesDeEntrar.Montar(h, Pedido(motivo), Hoje, null, problemas ?? [], retornos ?? [], exames ?? []);

    [Fact]
    public void Quem_nao_le_o_prontuario_nao_tem_resumo()
    {
        var administrativo = Historico(false, Item(TipoNoHistorico.Atendimento, 40, Anterior));
        Montar(administrativo, [Problema(TipoDeProblema.Alergia, "Dipirona", GravidadeDaAlergia.Grave)]).Should().BeNull();
    }

    [Fact]
    public void Sem_atendimento_anterior_e_primeira_vez_e_o_de_agora_nao_conta()
    {
        var r = Montar(Historico(true, Item(TipoNoHistorico.Atendimento, 0, Agora, emAberto: true)), motivo: " Dor lombar ")!;
        r.PrimeiraVez.Should().BeTrue();
        r.Linhas.Should().Equal(new LinhaDoAntesDeEntrar(ParteDoAntesDeEntrar.Horario, "Hoje", "Consulta · Dor lombar"));
    }

    [Fact]
    public void As_linhas_saem_na_ordem_de_leitura_so_com_o_que_esta_registrado()
    {
        var h = Historico(true,
            Item(TipoNoHistorico.Atendimento, 40, Anterior, "Consulta com Dra. Ana Exemplo", "Lombalgia mecânica. Orientado alongamento."),
            Item(TipoNoHistorico.Atestado, 40, Anterior, "Atestado de 2 dias"),
            Item(TipoNoHistorico.PedidoDeExame, 40, Anterior, "Exame: Hemograma"),
            Item(TipoNoHistorico.Anexo, 3, null, "Resultado de exame: Hemograma"),
            Item(TipoNoHistorico.Falta, 20, null, "Faltou: Consulta com Dra. Ana Exemplo"),
            Item(TipoNoHistorico.Falta, 300, null, "Faltou: Consulta com Dra. Ana Exemplo"),
            Item(TipoNoHistorico.Atendimento, 0, Agora, emAberto: true));
        var trazido = new AnexoNaTela(Guid.NewGuid(), TipoDeAnexo.ResultadoDeExame, "Hemograma de outubro", null, "hemograma.pdf", "application/pdf", 10, "Joana Recepção", Em(0), null);

        var r = Montar(h,
            [Problema(TipoDeProblema.Alergia, "Látex"), Problema(TipoDeProblema.Alergia, "Dipirona", GravidadeDaAlergia.Grave),
                Problema(TipoDeProblema.Alergia, "Iodo", situacao: SituacaoDoProblema.Resolvido), Problema(TipoDeProblema.Problema, "Hipertensão", acompanhar: true),
                Problema(TipoDeProblema.Problema, "Rinite")],
            [Retorno(EstadoDoRetorno.Marcado, Hoje), Retorno(EstadoDoRetorno.Vencido, paciente: Guid.NewGuid())], [trazido])!;

        r.PrimeiraVez.Should().BeFalse();
        r.Linhas.Select(l => l.Parte).Should().Equal(ParteDoAntesDeEntrar.Horario, ParteDoAntesDeEntrar.UltimaVinda, ParteDoAntesDeEntrar.OQueMudou,
            ParteDoAntesDeEntrar.Alergias, ParteDoAntesDeEntrar.Acompanhar, ParteDoAntesDeEntrar.Exames, ParteDoAntesDeEntrar.Retorno, ParteDoAntesDeEntrar.Documentos,
            ParteDoAntesDeEntrar.Faltas);
        var linha = r.Linhas.ToDictionary(l => l.Parte);
        linha[ParteDoAntesDeEntrar.UltimaVinda].Should().Be(new LinhaDoAntesDeEntrar(ParteDoAntesDeEntrar.UltimaVinda, "Última vinda",
            "13/10/2026 · Dra. Ana Exemplo · há 40 dias", "Lombalgia mecânica. Orientado alongamento."));
        linha[ParteDoAntesDeEntrar.OQueMudou].Texto.Should().Be("1 exame ou arquivo");
        linha[ParteDoAntesDeEntrar.Alergias].Should().Be(new LinhaDoAntesDeEntrar(ParteDoAntesDeEntrar.Alergias, "Alergias", "Dipirona (grave) · Látex", Tom: TomDaLinha.Erro),
            "a grave vem primeiro; a resolvida não aparece");
        linha[ParteDoAntesDeEntrar.Acompanhar].Texto.Should().Be("Hipertensão", "só o problema que o médico marcou para acompanhar");
        linha[ParteDoAntesDeEntrar.Exames].Texto.Should().Be("Hemograma de outubro");
        linha[ParteDoAntesDeEntrar.Retorno].Texto.Should().Be("Pedido em 13/10/2026 por Dra. Ana Exemplo · até 27/11/2026 · marcado para 22/11/2026, no prazo");
        linha[ParteDoAntesDeEntrar.Documentos].Texto.Should().Be("Atestado de 2 dias · Exame: Hemograma");
        linha[ParteDoAntesDeEntrar.Faltas].Should().Be(new LinhaDoAntesDeEntrar(ParteDoAntesDeEntrar.Faltas, "Falta recente", "1 em 6 meses · 02/11/2026", Tom: TomDaLinha.Atencao),
            "a falta de 300 dias atrás não é recente");
    }

    [Theory]
    [InlineData(EstadoDoRetorno.NoPrazo, null, "sem horário, no prazo", TomDaLinha.Normal)]
    [InlineData(EstadoDoRetorno.Vencendo, null, "sem horário, no prazo", TomDaLinha.Normal)]
    [InlineData(EstadoDoRetorno.Vencido, null, "sem horário, prazo vencido", TomDaLinha.Erro)]
    [InlineData(EstadoDoRetorno.Marcado, 10, "marcado para 02/12/2026, fora do prazo", TomDaLinha.Atencao)]
    public void O_retorno_diz_se_tem_horario_e_se_esta_no_prazo(EstadoDoRetorno estado, int? marcadoEmDias, string fim, TomDaLinha tom)
    {
        var h = Historico(true, Item(TipoNoHistorico.Atendimento, 40, Anterior));
        var r = Montar(h, retornos: [Retorno(estado, marcadoEmDias is { } d ? Hoje.AddDays(d) : null)])!;
        r.Linhas.Single(l => l.Parte == ParteDoAntesDeEntrar.Retorno).Should().Match<LinhaDoAntesDeEntrar>(l => l.Texto.EndsWith(fim) && l.Tom == tom);
    }

    [Fact]
    public void Retorno_dispensado_nao_aparece_e_lista_longa_e_resumida()
    {
        var h = Historico(true, Item(TipoNoHistorico.Atendimento, 40, Anterior));
        var alergias = SeisNomes.Select(n => Problema(TipoDeProblema.Alergia, n)).ToList();
        var r = Montar(h, alergias, [Retorno(EstadoDoRetorno.Dispensado)])!;
        r.Linhas.Should().NotContain(l => l.Parte == ParteDoAntesDeEntrar.Retorno);
        r.Linhas.Single(l => l.Parte == ParteDoAntesDeEntrar.Alergias).Should().Match<LinhaDoAntesDeEntrar>(l => l.Texto == "A · B · C · D e mais 2" && l.Tom == TomDaLinha.Atencao);
    }
}
