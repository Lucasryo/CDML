using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

// A agenda de verdade na tela: a grade (dia e semana), achar horário, os tipos de atendimento, a série, o registro de contato
// e a lista de espera. As formas de leitura são as do motor (CDML.Aplicacao.Recepcao.ContratosDaAgenda); nenhuma traz valor.
// As ações devolvem ResultadoDaAcao: recusado = nada gravado, com a frase junto do campo.

/// <summary>A prévia ou a marcação da série: o resultado e cada sessão (cabe ou não, e por quê).</summary>
/// <summary>As sessões do pacote na tela (sugeridas, ou as que foram marcadas: <see cref="Marcadas"/>).</summary>
public sealed record SessoesNaTela(ResultadoDaAcao Resultado, IReadOnlyList<SessaoSugerida> Sessoes, IReadOnlyList<DateOnly> Marcadas);

public sealed record SerieNaTela(ResultadoDaAcao Resultado, IReadOnlyList<SessaoPrevista> Sessoes);

public interface IMarcacaoNaTela
{
    Task<GradeDaAgenda> GradeDoDiaAsync(DateOnly data, Guid? profissionalId = null, string? especialidade = null, CancellationToken ct = default);

    Task<GradeDaAgenda> GradeDoDiaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct = default);

    Task<GradeDaAgenda?> GradeDaSemanaAsync(Guid profissionalId, DateOnly inicio, FiltroDaAgenda filtro, CancellationToken ct = default);

    Task<ListaFiltrada<EsperaNaTela>> ListaDeEsperaAsync(FiltroDaEspera filtro, CancellationToken ct = default);

    Task<GradeDaAgenda?> GradeDaSemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default);

    /// <summary>A agenda impressa: o dia (de um ou de todos) ou a semana de um profissional. Nula: sem permissão para essa agenda.</summary>
    Task<FolhaDaAgenda?> FolhaDaAgendaAsync(PedidoDaFolhaDaAgenda pedido, CancellationToken ct = default);

    Task<LivresParaMarcar> LivresDoDiaAsync(Guid profissionalId, DateOnly data, Guid? tipoDeAtendimentoId = null, CancellationToken ct = default);

    /// <summary>Por que o horário digitado vai como encaixe (nulo: fica horário normal). No remarcar, o próprio agendamento não conta.</summary>
    Task<ConflitoDeHorario?> ConflitoAsync(Guid profissionalId, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, Guid? ignorarAgendamentoId = null,
        CancellationToken ct = default);

    /// <summary>v89: a situação de cada dia do mês (livre, cheio, sem atendimento, feriado, bloqueado) para o calendário de quem marca.</summary>
    Task<IReadOnlyDictionary<DateOnly, SituacaoDoDiaNaAgenda>> SituacaoDoMesAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default);

    /// <summary>O preço da tabela do particular antes de marcar (nulo: sem preço).</summary>
    Task<decimal?> PrecoPrevistoAsync(Guid profissionalId, TipoDeAgendamento tipo, Guid? tipoDeAtendimentoId, DateOnly data, CancellationToken ct = default);

    /// <summary>v91: com convênio, o preço que o convênio combinou (especialidade, exame ou sessão); nulo: sem preço.</summary>
    Task<decimal?> PrecoPrevistoAsync(Guid profissionalId, TipoDeAgendamento tipo, Guid? tipoDeAtendimentoId, DateOnly data, Guid? convenioId, CancellationToken ct = default) =>
        convenioId is null ? PrecoPrevistoAsync(profissionalId, tipo, tipoDeAtendimentoId, data, ct) : Task.FromResult<decimal?>(null);

    Task<IReadOnlyList<HorarioSugerido>> ProximosHorariosAsync(BuscaDeHorario busca, CancellationToken ct = default);

    Task<IReadOnlyList<TipoDeAtendimentoNaTela>> TiposAsync(bool incluirInativos = false, CancellationToken ct = default);

    Task<IReadOnlyList<ContatoNaTela>> ContatosAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<int> FaltasDoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<EsperaNaTela>> ListaDeEsperaAsync(CancellationToken ct = default);

    Task<QuemCombina> QuemCombinaAsync(VagaPedida vaga, CancellationToken ct = default);

    Task<VagasComEspera> VagasComEsperaAsync(CancellationToken ct = default);

    /// <summary>Cria (sem Id) ou altera. Campos: Nome, Natureza, Duracao, Especialidade, Procedimento, Preparo.</summary>
    Task<ResultadoDaAcao> SalvarTipoAsync(Guid? tipoId, DadosDoTipoDeAtendimento dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> AtivarTipoAsync(Guid tipoId, bool ativo, CancellationToken ct = default);

    /// <summary>Campos: Meio, Resultado, Observacao.</summary>
    Task<ResultadoDaAcao> RegistrarContatoAsync(Guid agendamentoId, MeioDoContato meio, ResultadoDoContato resultado, string? observacao, CancellationToken ct = default);

    /// <summary>Não grava nada. Campos: Paciente, Profissional, Dias, Frequencia, Quantidade, Tipo.</summary>
    Task<SerieNaTela> PreverSerieAsync(DadosDaSerie dados, CancellationToken ct = default);

    [Ligacoes.Grava]   // grava e devolve um dado (GravacoesDosContratosTests)
    Task<SerieNaTela> MarcarSerieAsync(DadosDaSerie dados, CancellationToken ct = default);

    /// <summary>O ritmo das sessões do pacote pelo atendimento do paciente mais perto de hoje; nulo sem atendimento (marca-se pela Agenda).</summary>
    Task<RitmoDasSessoes?> RitmoDoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>As datas sugeridas das sessões (feriado e conflito trocados). Não grava nada.</summary>
    Task<SessoesNaTela> SugerirSessoesAsync(PedidoDeSessoes pedido, CancellationToken ct = default);

    /// <summary>Marca as sessões sugeridas numa série. Campo: Quantidade, Sessoes.</summary>
    [Ligacoes.Grava]   // grava e devolve um dado (GravacoesDosContratosTests)
    Task<SessoesNaTela> MarcarSessoesAsync(PedidoDeSessoes pedido, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> CancelarSerieAsync(Guid serieId, string? motivo, CancellationToken ct = default);

    /// <summary>Campos: Paciente, Profissional, Especialidade, Tipo, Periodos, Convenio, Prioridade, Observacao.</summary>
    Task<ResultadoDaAcao> IncluirNaEsperaAsync(DadosDaEspera dados, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> RetirarDaEsperaAsync(Guid esperaId, string? motivo, CancellationToken ct = default);

    Task<ResultadoDaAcao> AgendarDaEsperaAsync(Guid esperaId, VagaPedida vaga, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarRecusaAsync(Guid esperaId, VagaPedida vaga, string? observacao, CancellationToken ct = default);

    /// <summary>Só aparece quando o envio está ligado (QuemCombina.AvisoLigado). A mensagem diz a verdade: enviado, recusado ou não se sabe.</summary>
    Task<ResultadoDaAcao> AvisarVagaAsync(Guid esperaId, VagaPedida vaga, CancellationToken ct = default);
}
