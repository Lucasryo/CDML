using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// A agenda de verdade: a grade do dia e da semana, achar horário, os tipos de atendimento, a série, o registro de contato e a
// lista de espera. Como o resto da recepção, nenhum contrato traz valor, preço ou saldo (decisão do dono, 15/11/2026).

// ═════════════ Tipos de atendimento ═════════════

/// <summary>
/// O formulário do tipo de atendimento. Duração nula: recusa (a duração do agendamento vem daqui). A especialidade é escolhida
/// do cadastro (nome como está lá).
/// </summary>
public sealed record DadosDoTipoDeAtendimento(string? Nome, TipoDeAgendamento Natureza, int? DuracaoEmMinutos, string? Especialidade, string? CodigoDoProcedimento,
    string? InstrucoesDePreparo, ExameNoMapaDoCorpo? Mapa = null);

/// <summary>
/// O exame no mapa do corpo (fase 2): a região (chave de RegioesDoCorpo, ou "corpo" para o sistêmico) e, quando o exame dá número,
/// a medida da série, a unidade e a linha de referência. Nulo no salvamento: o que estava fica.
/// </summary>
public sealed record ExameNoMapaDoCorpo(string? Regiao, string? Medida = null, string? Unidade = null, decimal? Referencia = null, bool ReferenciaEhMinima = false);

/// <summary>Um tipo de atendimento como a tela mostra.</summary>
public sealed record TipoDeAtendimentoNaTela(Guid TipoId, string Nome, TipoDeAgendamento Natureza, int DuracaoEmMinutos, string? Especialidade,
    string? CodigoDoProcedimento, string? InstrucoesDePreparo, bool Ativo, ExameNoMapaDoCorpo? Mapa = null);

// ═════════════ Contato ═════════════

public sealed record ContatoNaTela(Guid ContatoId, MeioDoContato Meio, ResultadoDoContato Resultado, string? Observacao, DateTimeOffset Em, string Por);

// ═════════════ A grade ═════════════

/// <summary>
/// Um trecho fechado da coluna (a pausa, um bloqueio de parte do dia). <paramref name="PedidoDoPortal"/>: o horário está reservado
/// por um pedido do portal (dono, 22/11/2026): a grade desenha o bloco "Pedido do portal", que abre a decisão.
/// </summary>
public sealed record TrechoFechado(TimeOnly Inicio, TimeOnly Fim, string Motivo, Guid? PedidoDoPortal = null);

/// <summary>
/// Um horário livre da grade. <paramref name="NaEspera"/>: quantos da lista de espera combinam com ele. <paramref name="SemGrade"/>:
/// o profissional não tem grade; o horário vem do expediente e se marca como encaixe (dono, 24/11/2026).
/// </summary>
/// <summary>
/// Os horários livres de um dia para marcar. <paramref name="SemGrade"/>: o profissional não tem grade e os horários vêm do
/// expediente da clínica; marca-se como encaixe (a regra da agenda só confere o turno de quem tem grade).
/// </summary>
public sealed record LivresParaMarcar(IReadOnlyList<TimeOnly> Horarios, bool SemGrade = false);

/// <summary>
/// Por que o horário digitado vai como encaixe (a mesma regra do RegrasDaAgenda.PrecisaDeEncaixe): "Cai sobre Ana Fictícia às 09:00",
/// "Fora do horário da clínica" ou "Sem horário da clínica configurado". O aviso diz "<motivo>: vai como encaixe."
/// </summary>
public sealed record ConflitoDeHorario(string Motivo);

public sealed record LivreNaGrade(TimeOnly Inicio, TimeOnly Fim, int NaEspera, bool SemGrade = false);

/// <summary>
/// Um agendamento como bloco da grade: o agendamento, o tipo de atendimento (nome e Id, para o preparo), a raia (encaixe por cima
/// de outro horário fica lado a lado: raia 0 de 2, raia 1 de 2), a sessão da série ("Sessão 3 de 10"), o último contato e
/// quantas vezes o paciente faltou (só o número).
/// </summary>
/// <remarks><paramref name="PedidoDoPaciente"/>: o pedido aberto pelo WhatsApp (remarcar, cancelar); <paramref name="PrimeiraVez"/>: o paciente não
/// tem atendimento antes deste dia.</remarks>
public sealed record BlocoNaGrade(AgendamentoNaTela Agendamento, string Tipo, Guid? TipoDeAtendimentoId, int Raia, int Raias, Guid? SerieId, string? Sessao,
    ContatoNaTela? UltimoContato, int Contatos, int FaltasDoPaciente, RespostaDoPaciente? PedidoDoPaciente = null, bool PrimeiraVez = false);

/// <summary>
/// Uma coluna da grade: um profissional num dia (a grade do dia) ou um dia de um profissional (a semana). O turno do dia, o
/// que está fechado dentro dele, os livres e os blocos. <paramref name="BloqueioDoDia"/>: o dia inteiro fechado (feriado,
/// férias), com o motivo.
/// </summary>
public sealed record ColunaDaGrade(Guid ProfissionalId, string Profissional, string? Especialidade, DateOnly Data, bool TemGrade, TimeOnly? TurnoInicio,
    TimeOnly? TurnoFim, string? BloqueioDoDia, IReadOnlyList<TrechoFechado> Fechados, IReadOnlyList<LivreNaGrade> Livres, IReadOnlyList<BlocoNaGrade> Blocos);

/// <summary>
/// A grade de um dia (uma coluna por profissional) ou de uma semana (uma coluna por dia de um profissional), com o eixo de
/// horas comum (<paramref name="De"/> a <paramref name="Ate"/>, em horas cheias) e os cancelados, que saem da grade mas
/// ficam numa lista. Com filtro: <paramref name="ColunasEscondidas"/> (profissionais fora do filtro), <paramref name="HorariosEscondidos"/>
/// e <paramref name="HorariosNoTotal"/> (os horários do período, com e sem filtro), para a tela dizer o que o filtro esconde.
/// </summary>
public sealed record GradeDaAgenda(DateOnly Inicio, DateOnly Fim, string? Feriado, TimeOnly De, TimeOnly Ate, IReadOnlyList<ColunaDaGrade> Colunas,
    IReadOnlyList<AgendamentoNaTela> Cancelados, IReadOnlyList<string> Especialidades, int NaListaDeEspera, int ColunasEscondidas = 0, int HorariosEscondidos = 0,
    int HorariosNoTotal = 0);

// ═════════════ Achar horário ═════════════

/// <summary>
/// A procura do próximo horário livre: por profissional, por especialidade ou por tipo de atendimento (a duração vem do tipo;
/// sem profissional nem especialidade, vale a especialidade do tipo).
/// </summary>
public sealed record BuscaDeHorario(Guid? ProfissionalId, string? Especialidade, Guid? TipoDeAtendimentoId, DateOnly? APartirDe, PeriodoDoDia Periodo = PeriodoDoDia.Qualquer);

public sealed record HorarioSugerido(Guid ProfissionalId, string Profissional, string? Especialidade, DateOnly Data, TimeOnly Inicio, TimeOnly Fim);

// ═════════════ Série ═════════════

/// <summary>
/// O pedido de série: o agendamento da primeira sessão (paciente, profissional, data, hora, tipo, convênio) e a repetição
/// (dias da semana, toda semana ou a cada duas, quantas sessões).
/// </summary>
/// <param name="PeloPacote">"Marcar as próximas sessões" do pacote (dono, 25/11/2026): a quantidade vai até as sessões do pacote ainda
/// sem horário, e a sessão depois da validade fica de fora.</param>
public sealed record DadosDaSerie(DadosDoAgendamento Primeira, IReadOnlyList<DayOfWeek> Dias, int ACadaSemanas, int Quantidade, bool PeloPacote = false);

/// <summary>Uma sessão da série na prévia: cabe ou não, e por quê (a frase da regra da agenda).</summary>
public sealed record SessaoPrevista(int Numero, DateOnly Data, TimeOnly Inicio, bool Cabe, string? Motivo);

/// <summary>O ritmo sugerido para as sessões (fluxo "Vender pacote + marcar as sessões"): o do atendimento de hoje.</summary>
public sealed record RitmoDasSessoes(Guid PacienteId, Guid ProfissionalId, string Profissional, IReadOnlyList<DayOfWeek> Dias, TimeOnly Inicio, TipoDeAgendamento Tipo,
    Guid? TipoDeAtendimentoId, string? CodigoDoProcedimento, DateOnly APartirDe);

/// <summary>
/// O pedido das sessões: quem, com quem, os dias da semana, a hora e quantas, a partir de quando. <paramref name="PeloPacote"/>: a
/// quantidade vai até o saldo sem horário do pacote que cobre, e nada passa da validade dele.
/// </summary>
public sealed record PedidoDeSessoes(Guid PacienteId, Guid ProfissionalId, IReadOnlyList<DayOfWeek> Dias, TimeOnly Inicio, int Quantidade, DateOnly APartirDe,
    TipoDeAgendamento Tipo = TipoDeAgendamento.Consulta, Guid? TipoDeAtendimentoId = null, string? CodigoDoProcedimento = null, bool PeloPacote = false);

/// <summary>O que foi marcado: a série e cada sessão (as marcadas e as que ficaram de fora, com o motivo).</summary>
public sealed record SessoesMarcadas(Guid SerieId, IReadOnlyList<SessaoSugerida> Sessoes, IReadOnlyList<DateOnly> Marcadas);

/// <summary>O que a série marcou: as que couberam e as que ficaram de fora, com o motivo.</summary>
public sealed record SerieMarcada(Guid SerieId, IReadOnlyList<SessaoPrevista> Sessoes, IReadOnlyList<string> Avisos)
{
    public int Marcadas => Sessoes.Count(s => s.Cabe);
}

// ═════════════ Lista de espera ═════════════

public sealed record DadosDaEspera(Guid PacienteId, Guid? ProfissionalId, string? Especialidade, Guid? TipoDeAtendimentoId, PeriodoDoDia Periodos,
    IReadOnlyList<DayOfWeek>? Dias, Guid? ConvenioId, PrioridadeDaEspera Prioridade, string? Observacao);

public sealed record OfertaNaTela(DateOnly Data, TimeOnly Inicio, string Profissional, ResultadoDaOferta Resultado, string? Observacao, DateTimeOffset Em, string Por);

public sealed record EsperaNaTela(
    Guid EsperaId,
    Guid PacienteId,
    string Paciente,
    string? Telefone,
    Guid? ProfissionalId,
    string? Profissional,
    string? Especialidade,
    Guid? TipoDeAtendimentoId,
    string? Tipo,
    PeriodoDoDia Periodos,
    IReadOnlyList<DayOfWeek> Dias,
    Guid? ConvenioId,
    string? Convenio,
    PrioridadeDaEspera Prioridade,
    string? Observacao,
    DateTimeOffset Desde,
    int DiasNaEspera,
    int Recusas,
    int Faltas,
    IReadOnlyList<OfertaNaTela> Ofertas)
{
    /// <summary>"Dra. Lívia Moraes" ou "Qualquer profissional" (v95: sem especialidade).</summary>
    public string ComQuem => Profissional ?? "Qualquer profissional";
}

/// <summary>Uma vaga da agenda (o horário livre que se oferece).</summary>
public sealed record VagaPedida(Guid ProfissionalId, DateOnly Data, TimeOnly Inicio)
{
    /// <summary>
    /// D1 (revisão da Qualidade do d1d92555): o horário antigo de um remarcar que NÃO ficou livre (o encaixe por cima de outro
    /// paciente, ou não conferido). Ele avisa que remarcou, mas não se oferece à lista de espera.
    /// </summary>
    public bool Ocupada { get; init; }
}

/// <summary>Quem da lista de espera combina com uma vaga, na ordem de oferecer. <paramref name="AvisoLigado"/>: há envio de mensagem.</summary>
public sealed record QuemCombina(VagaPedida Vaga, string Profissional, TimeOnly Fim, IReadOnlyList<EsperaNaTela> Pessoas, bool AvisoLigado);

/// <summary>As vagas dos próximos dias que combinam com alguém da lista (o aviso do sino). <paramref name="Primeira"/>: a mais cedo.</summary>
public sealed record VagasComEspera(int Vagas, int Pessoas, int Dias, VagaPedida? Primeira);

// ═════════════ Serviços ═════════════

/// <summary>
/// O que a agenda de verdade grava: tipos de atendimento (Recepcao.ConfigurarAgenda), série e contato (Recepcao.Agendar) e a
/// lista de espera (Recepcao.ListaDeEspera). Tudo com a trilha no mesmo salvamento.
/// </summary>
public interface IServicoDaMarcacao
{
    Task<Resultado<Guid>> CriarTipoAsync(DadosDoTipoDeAtendimento dados, CancellationToken ct = default);

    Task<Resultado> AlterarTipoAsync(Guid tipoId, DadosDoTipoDeAtendimento dados, CancellationToken ct = default);

    /// <summary>Desativa (ou reativa): o tipo sai da escolha ao marcar; o que já foi marcado continua.</summary>
    Task<Resultado> AtivarTipoAsync(Guid tipoId, bool ativo, CancellationToken ct = default);

    /// <summary>Recepcao.Agendar. "Confirmou" confirma o horário no mesmo salvamento.</summary>
    Task<Resultado<Guid>> RegistrarContatoAsync(Guid agendamentoId, MeioDoContato meio, ResultadoDoContato resultado, string? observacao, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. A prévia da série: cada sessão, se cabe e por quê não. Não grava nada.</summary>
    Task<Resultado<IReadOnlyList<SessaoPrevista>>> PreverSerieAsync(DadosDaSerie dados, CancellationToken ct = default);

    /// <summary>Recepcao.Agendar. Marca, num salvamento só, as sessões que cabem; as outras voltam listadas com o motivo.</summary>
    Task<Resultado<SerieMarcada>> MarcarSerieAsync(DadosDaSerie dados, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O ritmo sugerido pelo horário de um atendimento (o de hoje): o profissional, os dias e a hora.</summary>
    Task<Resultado<RitmoDasSessoes>> RitmoSugeridoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O ritmo pelo atendimento do paciente mais perto de hoje (o de hoje, o último, ou o próximo); nulo sem nenhum.</summary>
    Task<Resultado<RitmoDasSessoes?>> RitmoDoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. As datas das sessões, com o feriado e o horário ocupado trocados sozinhos. Não grava nada.</summary>
    Task<Resultado<IReadOnlyList<SessaoSugerida>>> SugerirSessoesAsync(PedidoDeSessoes pedido, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Agendar. Marca, num salvamento só (uma série), as sessões sugeridas que cabem (as mesmas de <see cref="SugerirSessoesAsync"/>);
    /// com <paramref name="apenas"/>, só os dias que a pessoa deixou marcados. Pelo pacote, no máximo o saldo sem horário.
    /// </summary>
    Task<Resultado<SessoesMarcadas>> MarcarSessoesAsync(PedidoDeSessoes pedido, IReadOnlyCollection<DateOnly>? apenas = null, CancellationToken ct = default);

    /// <summary>Recepcao.Agendar. Cancela as sessões ainda por acontecer da série (cada uma guarda o motivo). Devolve quantas.</summary>
    Task<Resultado<int>> CancelarSerieAsync(Guid serieId, string? motivo, CancellationToken ct = default);

    /// <summary>Recepcao.ListaDeEspera.</summary>
    Task<Resultado<Guid>> IncluirNaEsperaAsync(DadosDaEspera dados, CancellationToken ct = default);

    Task<Resultado> RetirarDaEsperaAsync(Guid esperaId, string? motivo, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.ListaDeEspera e Recepcao.Agendar. O paciente aceitou a vaga: marca o horário (as regras da agenda valem) e o
    /// pedido sai da lista, com a oferta registrada, num salvamento só.
    /// </summary>
    Task<Resultado<AgendamentoMarcado>> AgendarDaEsperaAsync(Guid esperaId, VagaPedida vaga, CancellationToken ct = default);

    /// <summary>Recepcao.ListaDeEspera. O paciente recusou: continua na lista, com a recusa registrada.</summary>
    Task<Resultado> RegistrarRecusaAsync(Guid esperaId, VagaPedida vaga, string? observacao, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.ListaDeEspera. Avisa o paciente pela porta <see cref="IAvisoDeVagaAoPaciente"/> (desligada por padrão: recusa
    /// sem enviar). Registra a resposta (enviado, recusado ou não sei) e nunca repete sozinho.
    /// </summary>
    Task<Resultado<RespostaDoAvisoDeVaga>> AvisarVagaAsync(Guid esperaId, VagaPedida vaga, CancellationToken ct = default);
}

/// <summary>As leituras da agenda de verdade. Recepcao.Ver, salvo onde dito.</summary>
public interface IConsultasDaAgenda
{
    /// <summary>A grade do dia: uma coluna por profissional ativo (filtro por profissional ou especialidade).</summary>
    Task<GradeDaAgenda> GradeDoDiaAsync(DateOnly data, Guid? profissionalId = null, string? especialidade = null, CancellationToken ct = default);

    /// <summary>
    /// A grade do dia com o filtro: profissional e especialidade escolhem as colunas; tipo, convênio, situação, encaixe e primeira
    /// vez escolhem os blocos. A grade diz quantas colunas e quantos horários o filtro escondeu.
    /// </summary>
    Task<GradeDaAgenda> GradeDoDiaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct = default);

    /// <summary>A grade da semana de um profissional: uma coluna por dia, de <paramref name="inicio"/> a seis dias depois. Nula: profissional não achado.</summary>
    Task<GradeDaAgenda?> GradeDaSemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default);

    /// <summary>A semana com o filtro dos blocos (o profissional da semana é o escolhido; o filtro de profissional não vale aqui).</summary>
    Task<GradeDaAgenda?> GradeDaSemanaAsync(Guid profissionalId, DateOnly inicio, FiltroDaAgenda filtro, CancellationToken ct = default);

    /// <summary>
    /// A agenda impressa (dono, 25/11/2026): o dia de um profissional, o dia de todos (um profissional por página) ou a semana de um
    /// profissional (um bloco por dia). Recepcao.Ver e a gestão (Consultorio.VerTodos) imprimem a de qualquer um; o profissional
    /// (Recepcao.VerPropriaAgenda), só a própria, e sem a situação do pagamento. Nunca dado clínico. Nula: sem permissão para
    /// essa agenda ou profissional não achado.
    /// </summary>
    Task<FolhaDaAgenda?> FolhaDaAgendaAsync(PedidoDaFolhaDaAgenda pedido, CancellationToken ct = default);

    /// <summary>
    /// Os horários livres de um profissional num dia para marcar, na mesma regra e fonte da grade do dia: com grade, os passos da
    /// grade em que cabe a duração do tipo (sem tipo: a da grade); sem grade, os do expediente da clínica, marcados SemGrade
    /// (entram como encaixe), como na coluna da grade (dono, 24/11/2026).
    /// </summary>
    Task<LivresParaMarcar> LivresDoDiaAsync(Guid profissionalId, DateOnly data, Guid? tipoDeAtendimentoId = null, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Ver. v98 (pedido da cliente): por que o horário digitado vai como encaixe, ou nulo quando ele fica horário normal. Uma
    /// regra só, a do gravar (RegrasDaAgenda.PrecisaDeEncaixe): sem horário da clínica, fora dele, ou por cima de outro paciente do
    /// mesmo profissional. <paramref name="ignorarAgendamentoId"/>: no remarcar, o próprio agendamento não conta.
    /// </summary>
    Task<ConflitoDeHorario?> ConflitoAsync(Guid profissionalId, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, Guid? ignorarAgendamentoId = null,
        CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Ver. A situação de cada dia do mês para o calendário do Agendar, Remarcar, Encaixe, Bloqueio e proposta do portal
    /// (v89, dono, 28/11/2026): pela grade, os bloqueios do dia inteiro, os feriados e a ocupação, com a mesma regra dos livres.
    /// </summary>
    Task<IReadOnlyDictionary<DateOnly, SituacaoDoDiaNaAgenda>> SituacaoDoMesAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default);

    /// <summary>
    /// O preço da tabela do particular para um horário ainda não marcado (o resumo do fluxo de agendar mostra antes de marcar): a mesma
    /// regra da conta do agendamento (TabelaDoParticular.PrecoPara, com a especialidade do profissional e o tipo de atendimento). Nulo:
    /// sem preço na tabela. O pacote que cobre só aparece depois de marcar.
    /// </summary>
    Task<decimal?> PrecoPrevistoAsync(Guid profissionalId, TipoDeAgendamento tipo, Guid? tipoDeAtendimentoId, DateOnly data, CancellationToken ct = default);

    /// <summary>
    /// v91 (dono): com convênio, o preço que o convênio combinou por especialidade, exame ou sessão (o BRASEG), pela mesma regra;
    /// nulo: o convênio não tem esse preço. Sem convênio, o do particular.
    /// </summary>
    Task<decimal?> PrecoPrevistoAsync(Guid profissionalId, TipoDeAgendamento tipo, Guid? tipoDeAtendimentoId, DateOnly data, Guid? convenioId, CancellationToken ct = default) =>
        convenioId is null ? PrecoPrevistoAsync(profissionalId, tipo, tipoDeAtendimentoId, data, ct) : Task.FromResult<decimal?>(null);

    /// <summary>Os próximos horários livres (até 5), do mais cedo ao mais tarde.</summary>
    Task<IReadOnlyList<HorarioSugerido>> ProximosHorariosAsync(BuscaDeHorario busca, CancellationToken ct = default);

    /// <summary>Os tipos de atendimento (só os ativos, ou todos para quem configura).</summary>
    Task<IReadOnlyList<TipoDeAtendimentoNaTela>> TiposAsync(bool incluirInativos = false, CancellationToken ct = default);

    /// <summary>As tentativas de contato de um agendamento, da mais nova à mais antiga.</summary>
    Task<IReadOnlyList<ContatoNaTela>> ContatosAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Quantas vezes o paciente faltou (só o número).</summary>
    Task<int> FaltasDoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Quem espera, na ordem de oferecer (prioridade, depois desde quando).</summary>
    Task<IReadOnlyList<EsperaNaTela>> ListaDeEsperaAsync(CancellationToken ct = default);

    /// <summary>Quem espera, com o filtro (profissional, especialidade, tipo, convênio, prioridade), e a contagem com e sem ele.</summary>
    Task<ListaFiltrada<EsperaNaTela>> ListaDeEsperaAsync(FiltroDaEspera filtro, CancellationToken ct = default);

    /// <summary>Quem da lista combina com o horário livre (vazio se o horário não está livre).</summary>
    Task<QuemCombina> QuemCombinaAsync(VagaPedida vaga, CancellationToken ct = default);

    /// <summary>As vagas dos próximos dias que combinam com alguém da lista (para o aviso). Zerado para quem não tem Recepcao.ListaDeEspera.</summary>
    Task<VagasComEspera> VagasComEsperaAsync(CancellationToken ct = default);
}

// ═════════════ A agenda impressa ═════════════

/// <summary>O que imprimir: o dia ou a semana que começa em <paramref name="Inicio"/>; sem <paramref name="ProfissionalId"/>, todos (só no dia).</summary>
public sealed record PedidoDaFolhaDaAgenda(DateOnly Inicio, bool Semana, Guid? ProfissionalId);

/// <summary>
/// A agenda impressa: uma página por profissional, cada uma com os dias (um no dia, os da semana na semana).
/// <paramref name="ComPagamento"/>: a situação diz "pago" ou "a receber" (a recepção e a gestão; o profissional não vê).
/// </summary>
public sealed record FolhaDaAgenda(DateOnly Inicio, DateOnly Fim, bool Semana, bool ComPagamento, IReadOnlyList<PaginaDaAgenda> Paginas);

public sealed record PaginaDaAgenda(Guid ProfissionalId, string Profissional, string? Especialidade, IReadOnlyList<DiaDaFolha> Dias);

/// <summary>Um dia da folha. <paramref name="Fechado"/>: o dia inteiro fechado (feriado, férias), com o motivo.</summary>
public sealed record DiaDaFolha(DateOnly Data, string? Fechado, IReadOnlyList<LinhaDaFolha> Linhas);

public enum TipoDeLinhaDaFolha
{
    /// <summary>Um paciente marcado.</summary>
    Horario = 1,

    /// <summary>Um horário livre: a linha discreta onde a recepção anota o encaixe à mão.</summary>
    Livre = 2,

    /// <summary>Um trecho fechado dentro do turno (pausa, bloqueio, pedido do portal reservado).</summary>
    Fechado = 3,
}

/// <summary>
/// Uma linha da folha: a hora e, no horário marcado, o paciente, o atendimento, o convênio (ou "Particular"), a situação e o
/// telefone. Nada de evolução, CID ou observação clínica.
/// </summary>
public sealed record LinhaDaFolha(TimeOnly Inicio, TimeOnly Fim, TipoDeLinhaDaFolha Tipo, string? Paciente = null, string? Atendimento = null,
    string? Convenio = null, string? Situacao = null, string? Telefone = null, bool Encaixe = false, string? Motivo = null);

/// <summary>
/// Como um dia aparece no calendário de quem marca (v89). Livre: há horário. Cheio: atende, mas sem horário livre (só encaixe).
/// SemAtendimento: a grade não tem turno no dia, ou o dia já passou. Feriado e Bloqueado (bloqueio do dia inteiro): não se marca.
/// </summary>
public enum SituacaoDoDiaNaAgenda
{
    Livre,
    Cheio,
    SemAtendimento,
    Feriado,
    Bloqueado,
}
