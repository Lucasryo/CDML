using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

// A recepção na tela. As formas de leitura são as do motor (CDML.Aplicacao.Recepcao): nenhuma traz valor, preço, saldo ou
// guia com valor (decisão do dono, 15/11/2026). As ações devolvem ResultadoDaAcao: recusado = nada gravado, com a frase junto
// do campo. A regra mora no motor (RegrasDaAgenda, Agendamento, ServicoDoAtendimento); a ligação só traduz.

/// <summary>Pacientes: busca, ficha, cadastro e carteirinhas.</summary>
public interface IPacientesNaTela
{
    Task<IReadOnlyList<PacienteNaLista>> BuscarAsync(string? texto, CancellationToken ct = default);

    /// <summary>A lista da tela Pacientes, filtrada e paginada no banco: uma página e os números de tudo o que passa.</summary>
    Task<ListaDePacientes> ListarAsync(PedidoDaListaDePacientes pedido, CancellationToken ct = default);

    Task<FichaDoPaciente?> ObterAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>A ficha cadastral para imprimir: grava "ficha impressa" na trilha.</summary>
    Task<Resultado<FichaImpressa>> ImprimirFichaAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<ConvenioDaRecepcao>> ConveniosAsync(CancellationToken ct = default);

    /// <summary>v114: o convênio (com ou sem ANS) do último atendimento a que o paciente veio; nulo: particular, nunca veio ou convênio inativo.</summary>
    Task<Guid?> ConvenioDaUltimaVezAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>
    /// Cadastra (sem Id) ou altera. Campos da tela: Nome, NomeSocial, Nascimento, Cpf, Telefone, TelefoneSecundario, Email,
    /// Endereco, Consentimento, Responsavel, ResponsavelCpf, ResponsavelTelefone, Observacao; "Homonimo" é o aviso de cadastro
    /// repetido (a tela oferece "é outra pessoa"). No cadastro, o Id do paciente volta em <see cref="ResultadoDaAcao.Id"/>.
    /// </summary>
    Task<ResultadoDaAcao> SalvarAsync(Guid? pacienteId, DadosDoPaciente dados, CancellationToken ct = default);

    /// <summary>Campos: Convenio, Numero, Validade.</summary>
    Task<ResultadoDaAcao> IncluirCarteirinhaAsync(Guid pacienteId, Guid? convenioId, string? numero, DateOnly? validade, CancellationToken ct = default);

    Task<ResultadoDaAcao> AlterarCarteirinhaAsync(Guid carteirinhaId, string? numero, DateOnly? validade, CancellationToken ct = default);

    Task<ResultadoDaAcao> DesativarCarteirinhaAsync(Guid carteirinhaId, CancellationToken ct = default);

    /// <summary>Pré-cadastro rápido. Campos: Nome, Nascimento, Telefone, Responsavel; "Homonimo" é o aviso de cadastro repetido. O Id volta em Id.</summary>
    Task<ResultadoDaAcao> PreCadastrarAsync(DadosDoPreCadastro dados, CancellationToken ct = default);

    /// <summary>Campos: Meio, Resumo.</summary>
    Task<ResultadoDaAcao> RegistrarContatoAsync(Guid pacienteId, MeioDeContato? meio, string? resumo, CancellationToken ct = default);

    /// <summary>O que a mescla levaria (nada é gravado), ou a recusa.</summary>
    Task<PrevisaoNaTela> PreverMesclaAsync(Guid ficaId, Guid saiId, CancellationToken ct = default);

    /// <summary>Campo: Motivo. Recusa com a frase do impedimento (CPFs diferentes, nascimento diferente, está na clínica).</summary>
    Task<ResultadoDaAcao> MesclarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default);

    /// <summary>v118 (M7): a recepção pede ao gerente a mescla com o duplicado. Campos: Motivo, Paciente.</summary>
    Task<ResultadoDaAcao> PedirMesclaAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default);
}

/// <summary>A previsão da mescla (ou a recusa, com nada gravado).</summary>
public sealed record PrevisaoNaTela(ResultadoDaAcao Resultado, PrevisaoDaMescla? Previsao);

/// <summary>
/// A fila do dia além da agenda: chamar o paciente (e o painel da sala de espera), a prioridade legal, a chegada sem horário,
/// a saída e a configuração da chamada (salas, sala padrão, por ordem de chegada, limites da fila).
/// </summary>
public interface IFilaNaTela
{
    Task<IReadOnlyList<SalaNaRecepcao>> SalasAsync(CancellationToken ct = default);

    Task<ConfiguracaoDaChamada> ConfiguracaoAsync(CancellationToken ct = default);

    /// <summary>Só as chamadas de hoje: primeiro nome com a inicial e a sala (LGPD).</summary>
    Task<PainelDeChamada> PainelAsync(CancellationToken ct = default);

    /// <summary>As chamadas dos últimos minutos, para a recepção (quem chamou, o paciente, a sala e se está a receber).</summary>
    Task<IReadOnlyList<ChamadaRecente>> ChamadasRecentesAsync(int minutos = 30, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ChamadaRecente>>([]);

    /// <summary>Campo: Sala. A mensagem do feito diz o nome que o painel mostra e a sala.</summary>
    Task<ResultadoDaAcao> ChamarAsync(Guid agendamentoId, Guid? salaId, CancellationToken ct = default);

    Task<ResultadoDaAcao> MarcarPrioridadeAsync(Guid agendamentoId, CondicaoDePrioridade condicoes, CancellationToken ct = default);

    /// <summary>Campos: Paciente, Profissional, Convenio. O Id do atendimento volta em Id.</summary>
    Task<ResultadoDaAcao> ChegadaSemHorarioAsync(DadosDaChegadaSemHorario dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarSaidaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Campo: Nome.</summary>
    Task<ResultadoDaAcao> CriarSalaAsync(string? nome, CancellationToken ct = default);

    Task<ResultadoDaAcao> RenomearSalaAsync(Guid salaId, string? nome, CancellationToken ct = default);

    Task<ResultadoDaAcao> AtivarSalaAsync(Guid salaId, bool ativa, CancellationToken ct = default);

    /// <summary>Campos: Profissional, Sala.</summary>
    Task<ResultadoDaAcao> DefinirAtendimentoAsync(Guid profissionalId, bool porOrdemDeChegada, Guid? salaPadraoId, CancellationToken ct = default);

    /// <summary>Campos: Limite, Tolerancia.</summary>
    Task<ResultadoDaAcao> DefinirLimitesAsync(int? limiteDeEspera, int? toleranciaDeAtraso, CancellationToken ct = default);

    /// <summary>v91: o horário da clínica (os livres de todo profissional) e a duração padrão.</summary>
    Task<HorarioDaClinicaNaTela> HorarioDaClinicaAsync(CancellationToken ct = default);

    /// <summary>Campos: Dias, Fecha, Duracao.</summary>
    Task<ResultadoDaAcao> DefinirHorarioDaClinicaAsync(HorarioDaClinicaNaTela horario, CancellationToken ct = default);
}

/// <summary>A declaração emitida (ou a recusa, com nada gravado).</summary>
public sealed record DeclaracaoNaTela(ResultadoDaAcao Resultado, DeclaracaoDeComparecimento? Declaracao);

/// <summary>A agenda, a recepção do dia, a "Minha agenda" e os atendimentos sem guia (para o faturamento).</summary>
/// <summary>v114: o que a tela mostra antes de confirmar a troca de forma. <paramref name="Recusa"/>: a troca não pode ser feita, e por quê.</summary>
public sealed record PreviaDaFormaNaTela(PreviaDaForma? Previa, string? Recusa);

public interface IAgendaNaTela
{
    /// <summary>Os horários do paciente, com o estado do pagamento do particular (ficha › Atendimentos).</summary>
    Task<IReadOnlyList<AgendamentoNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<ProfissionalNaAgenda>> ProfissionaisAsync(CancellationToken ct = default);

    Task<IReadOnlyList<UsuarioParaLigar>> UsuariosAsync(CancellationToken ct = default);

    Task<DiaDaAgenda> DiaAsync(DateOnly data, Guid? profissionalId = null, CancellationToken ct = default);

    Task<SemanaDaAgenda?> SemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default);

    Task<IReadOnlyList<BloqueioNaAgenda>> BloqueiosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);

    Task<IReadOnlyList<TimeOnly>> HorariosLivresAsync(Guid profissionalId, DateOnly data, CancellationToken ct = default);

    Task<IReadOnlyList<AgendamentoNaTela>> PedemAcaoAsync(CancellationToken ct = default);

    Task<ListaFiltrada<AgendamentoNaTela>> PedemAcaoAsync(FiltroDaAgenda filtro, CancellationToken ct = default);

    Task<FilaDoDia> FilaAsync(DateOnly data, CancellationToken ct = default);

    Task<FilaDoDia> FilaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct = default);

    Task<DadosDaChegada?> PrepararChegadaAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<MinhaAgenda> MinhaAgendaAsync(DateOnly inicio, CancellationToken ct = default);

    Task<IReadOnlyList<AtendimentoSemGuia>> AtendimentosSemGuiaAsync(CancellationToken ct = default);

    Task<AvisosDaRecepcao> AvisosAsync(CancellationToken ct = default);

    /// <summary>Campos: Duracao, Turnos, Procedimento, Usuario.</summary>
    Task<ResultadoDaAcao> DefinirGradeAsync(DadosDaGrade dados, CancellationToken ct = default);

    /// <summary>Usuários e acessos: liga, troca ou desliga o usuário do sistema que é o profissional (só o Master). Campos: Usuario.</summary>
    Task<ResultadoDaAcao> LigarUsuarioAsync(Guid profissionalId, Guid? usuarioId, CancellationToken ct = default);

    /// <summary>Convidar pessoa › profissional novo: cadastra e liga no mesmo salvamento. Campos: NumeroNoConselho, Especialidade, Usuario…</summary>
    Task<ResultadoDaAcao> CadastrarProfissionalComUsuarioAsync(CDML.Aplicacao.Faturamento.DadosDoProfissional dados, Guid usuarioId, CancellationToken ct = default);

    /// <summary>Campos: Profissional, De, Ate, HoraAte, Motivo.</summary>
    Task<ResultadoDaAcao> BloquearAsync(DadosDoBloqueio dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> RemoverBloqueioAsync(Guid bloqueioId, CancellationToken ct = default);

    /// <summary>Campos: Paciente, Profissional, Data, Inicio, Tipo, Convenio, Procedimento, Observacao. A mensagem do feito traz o aviso da carteirinha.</summary>
    Task<ResultadoDaAcao> MarcarAsync(DadosDoAgendamento dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> RemarcarAsync(Guid agendamentoId, DateOnly? data, TimeOnly? inicio, bool encaixe, CancellationToken ct = default);

    Task<ResultadoDaAcao> ConfirmarAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> CancelarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default);

    /// <summary>Campos: Telefone, Carteirinha, Validade.</summary>
    Task<ResultadoDaAcao> RegistrarChegadaAsync(Guid agendamentoId, ConferenciaDaChegada conferencia, CancellationToken ct = default);

    /// <summary>Desfaz a chegada registrada por engano (no mesmo dia, sem chamada; v118, M2). Campos: situacao, prazo.</summary>
    Task<ResultadoDaAcao> DesfazerChegadaAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> IniciarAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>"Liberar sem pagamento" (rodada v13): campo Motivo; a recusa do pagamento chega no campo Pagamento.</summary>

    /// <summary>A mensagem diz se a guia foi ao faturamento ou ficou pendente. Nunca valor.</summary>
    Task<ResultadoDaAcao> MarcarAtendidoAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarFaltaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>v110: desfaz a falta de hoje (o paciente chegou). Campo: situacao. A mensagem traz o aviso de sobreposição, quando há.</summary>
    Task<ResultadoDaAcao> DesfazerFaltaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>v118 (A3): desfaz o atendido de hoje marcado por engano (a pessoa errada). Campo: situacao.</summary>
    Task<ResultadoDaAcao> DesfazerAtendidoNoDiaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>v118 (M1, B2): reativa o horário cancelado hoje por engano, se ainda livre. Campos: situacao, horario, data.</summary>
    Task<ResultadoDaAcao> ReativarNoDiaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>v111: a correção do gerente (Recepcao.CorrigirAtendimento), com motivo. Campos: Motivo, Convenio. A mensagem diz o que foi feito.</summary>
    Task<ResultadoDaAcao> CorrigirAsync(CorrecaoDoGerente correcao, CancellationToken ct = default);

    /// <summary>
    /// v114: a prévia da troca de forma (Recepcao.Agendar), sem gravar nada e sem registrar chegada: "de R$ X para R$ Y", o que falta
    /// receber, o que devolver e os avisos. Com a troca recusada, vem só a <see cref="PreviaDaFormaNaTela.Recusa"/>.
    /// </summary>
    Task<PreviaDaFormaNaTela> PreverTrocaDeFormaAsync(Guid agendamentoId, Guid? convenioId, decimal? valorInformado = null, CancellationToken ct = default);

    /// <summary>
    /// v114: troca a forma (particular, convênio sem ANS, convênio com guia) em qualquer situação viva, SEM registrar chegada, e acerta a
    /// conta no mesmo salvar. O motivo só é exigido depois da chegada. Campos: Motivo, Convenio. A mensagem diz o que foi feito.
    /// </summary>
    Task<ResultadoDaAcao> TrocarFormaAsync(Guid agendamentoId, Guid? convenioId, string? motivo, decimal? valorInformado = null, CancellationToken ct = default);

    /// <summary>v111: marca atendido fora do sistema o dia de um profissional. A mensagem traz quantos entraram e os que recusaram. Campos: Motivo, Profissional.</summary>
    Task<ResultadoDaAcao> CorrigirDiaAsync(Guid profissionalId, DateOnly dia, string? motivo, CancellationToken ct = default);

    Task<DeclaracaoNaTela> EmitirDeclaracaoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Faturamento: cria de novo o rascunho da guia pendente.</summary>
    Task<ResultadoDaAcao> CriarGuiaPendenteAsync(Guid agendamentoId, string? codigoDoProcedimento = null, CancellationToken ct = default);
}
