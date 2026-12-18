using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// Nenhum contrato da recepção traz valor, preço, saldo ou guia com valor (decisão do dono, 15/11/2026).

// ═════════════ Pacientes ═════════════

/// <summary>
/// O formulário do paciente. Nome, CPF, telefone, e-mail, endereço e consentimento vão para a contraparte (a mesma pessoa do
/// faturamento e do financeiro); o resto, para a ficha da recepção. <paramref name="ConfirmarHomonimo"/>: a recepção viu o aviso
/// de possível cadastro repetido (mesmo nome e nascimento) e confirma que é outra pessoa.
/// </summary>
public sealed record DadosDoPaciente(
    string Nome,
    string? NomeSocial,
    DateOnly? DataDeNascimento,
    string? Cpf,
    SexoDoPaciente Sexo,
    string? Telefone,
    string? TelefoneSecundario,
    string? Email,
    string? Endereco,
    bool ConsenteWhatsApp,
    bool ConsenteSms,
    bool ConsenteEmail,
    string? OrigemDoConsentimento,
    string? ResponsavelNome,
    string? ResponsavelParentesco,
    string? ResponsavelTelefone,
    string? ResponsavelCpf,
    string? ObservacaoAdministrativa,
    bool ConfirmarHomonimo = false);

/// <summary>Uma linha da busca de pacientes. <paramref name="Nome"/> é o nome para chamar (o social, quando há).</summary>
public sealed record PacienteNaLista(Guid PacienteId, string Nome, string NomeCivil, DateOnly? DataDeNascimento, string? Cpf, string? Telefone,
    string? Convenios, DateOnly? ProximoAgendamento, bool FichaIncompleta, bool Parecido = false);

/// <summary>
/// O pedido da lista de Pacientes: a busca, o filtro (<see cref="FiltroDePacientes"/>; nulo é nenhum), a aba (só fichas
/// incompletas) e a página (a partir de 1).
/// </summary>
public sealed record PedidoDaListaDePacientes(string? Texto, FiltroDePacientes? Filtro = null, bool SoFichaIncompleta = false, int Pagina = 1, int TamanhoDaPagina = 10);

/// <summary>
/// Uma página da lista de Pacientes e os números de TUDO o que a busca e o filtro acham (não só da página): quantos achou,
/// quantos têm a ficha incompleta e quantos têm horário marcado de hoje em diante. <see cref="Pagina{T}.Total"/> é o total da
/// aba; <see cref="Cadastro"/>, os pacientes ativos sem busca nem filtro (o "de 33" da barra de filtros).
/// </summary>
public sealed record ListaDePacientes(Pagina<PacienteNaLista> Pagina, int Achados, int FichasIncompletas, int ComHorarioMarcado, int Cadastro);

public sealed record CarteirinhaNaFicha(Guid CarteirinhaId, Guid ConvenioId, string Convenio, string Numero, DateOnly? Validade, bool Vencida, bool Ativa);

/// <summary>Um horário no histórico da ficha: com a falta, o cancelamento (quem cancelou e por quê), o encaixe e o sem horário.</summary>
public sealed record AgendamentoNaFicha(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, TipoDeAgendamento Tipo, SituacaoDoAgendamento Situacao,
    bool Encaixe = false, bool SemHorario = false, string? MotivoDoCancelamento = null, string? CanceladoPor = null, DateTimeOffset? CanceladoEm = null);

/// <summary>A ficha inteira, para a tela preencher o formulário (regra de UX 3) e mostrar as carteirinhas e os próximos horários.</summary>
public sealed record FichaDoPaciente(
    Guid PacienteId,
    DadosDoPaciente Dados,
    string? CpfFormatado,
    int? Idade,
    bool MenorDeIdade,
    DateTimeOffset? ConsentimentoRegistradoEm,
    string? ConsentimentoRegistradoPor,
    IReadOnlyList<CarteirinhaNaFicha> Carteirinhas,
    IReadOnlyList<AgendamentoNaFicha> Agendamentos,
    string CadastradoPor,
    DateTimeOffset CadastradoEm,
    int Faltas = 0,
    int Cancelamentos = 0,
    IReadOnlyList<DeclaracaoNaFicha>? Declaracoes = null,
    IReadOnlyList<ContatoNaFicha>? Contatos = null,
    IReadOnlyList<GuiaNaFicha>? Guias = null,
    bool VeDetalheDaGuia = false,
    bool PreCadastro = false,
    IReadOnlyList<MescladoNaFicha>? Mesclados = null,
    PedidoDeMesclaNaFicha? PedidoDeMescla = null);

/// <summary>v118 (M7): a mescla que a recepção pediu ao gerente e ainda não foi feita (o duplicado é o que sairia).</summary>
public sealed record PedidoDeMesclaNaFicha(Guid DuplicadoId, string Duplicado, string Motivo, DateTimeOffset Em, string Por);

/// <summary>Uma declaração de comparecimento emitida para o paciente.</summary>
public sealed record DeclaracaoNaFicha(Guid AgendamentoId, string Codigo, DateOnly DataDoAtendimento, DateTimeOffset EmitidaEm, string EmitidaPor);

/// <summary>Um contato registrado com o paciente (administrativo).</summary>
public sealed record ContatoNaFicha(Guid ContatoId, MeioDeContato Meio, string Resumo, DateTimeOffset Em, string Por);

/// <summary>
/// Uma guia do paciente como a ficha mostra a autorização. A recepção vê só se tem senha ("com senha"/"sem senha"); quem tem
/// Faturamento.Ver vê também o número, a senha e a situação. Nunca valor.
/// </summary>
public sealed record GuiaNaFicha(Guid GuiaId, DateOnly DataDoAtendimento, string Convenio, bool ComSenha, string? Numero = null, string? Senha = null,
    DateOnly? ValidadeDaSenha = null, string? Situacao = null);

/// <summary>Um cadastro duplicado que foi mesclado neste (fica como trilha).</summary>
public sealed record MescladoNaFicha(Guid PacienteId, string Nome, DateTimeOffset Em, string Por);

/// <summary>Um paciente que pode ser o mesmo (mesmo nome e nascimento, ou mesmo CPF).</summary>
public sealed record PossivelRepeticao(Guid PacienteId, string Nome, DateOnly? DataDeNascimento);

/// <summary>Um convênio que atende pela clínica (só o nome: a recepção não vê preço nem tabela).</summary>
/// <param name="EhOperadoraAns">v92: falso para cartão ou assistência sem ANS: o atendimento é particular (paga no balcão) pela tabela dele.</param>
public sealed record ConvenioDaRecepcao(Guid ConvenioId, string Nome, bool EhOperadoraAns = true);

public interface IServicoDePacientes
{
    /// <summary>
    /// Busca rápida (Recepcao.Ver): nome ou nome social (parte), CPF, data de nascimento (dd/mm/aaaa), telefone (os números)
    /// ou carteirinha. Sem texto: os últimos cadastrados.
    /// </summary>
    Task<IReadOnlyList<PacienteNaLista>> BuscarAsync(string? texto, int limite = 50, CancellationToken ct = default);

    /// <summary>
    /// A lista de Pacientes (Recepcao.Ver): a busca e o filtro (<see cref="FiltroDePacientes"/>) aplicados no banco, uma página e
    /// os números de tudo o que passa, mais o cadastro inteiro para o "12 de 33".
    /// </summary>
    Task<ListaDePacientes> ListarAsync(PedidoDaListaDePacientes pedido, CancellationToken ct = default);

    Task<FichaDoPaciente?> ObterAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>A ficha cadastral para imprimir (Recepcao.ImprimirFicha): só identificação, endereço, contato e convênio; grava "ficha impressa" na trilha.</summary>
    Task<Resultado<FichaImpressa>> ImprimirFichaAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Quem já está cadastrado com o mesmo nome e nascimento (para avisar antes de gravar).</summary>
    Task<IReadOnlyList<PossivelRepeticao>> PossiveisRepeticoesAsync(string? nome, DateOnly? nascimento, Guid? ignorar = null, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.CadastrarPaciente. CPF repetido recusa (campo cpf). Mesmo nome e nascimento recusa com campo "homonimo" até a
    /// recepção confirmar (<see cref="DadosDoPaciente.ConfirmarHomonimo"/>): avisa, não impede.
    /// </summary>
    Task<Resultado<Guid>> CadastrarAsync(DadosDoPaciente dados, CancellationToken ct = default);

    Task<Resultado> AlterarAsync(Guid pacienteId, DadosDoPaciente dados, CancellationToken ct = default);

    /// <summary>Recepcao.CadastrarPaciente. A carteirinha é a mesma do faturamento (CarteirinhasDosPacientes).</summary>
    Task<Resultado<Guid>> IncluirCarteirinhaAsync(Guid pacienteId, Guid convenioId, string? numero, DateOnly? validade, CancellationToken ct = default);

    Task<Resultado> AlterarCarteirinhaAsync(Guid carteirinhaId, string? numero, DateOnly? validade, CancellationToken ct = default);

    /// <summary>Carteirinha trocada se desativa; não se apaga.</summary>
    Task<Resultado> DesativarCarteirinhaAsync(Guid carteirinhaId, CancellationToken ct = default);

    /// <summary>Os convênios ativos (nome), para o cadastro e a agenda.</summary>
    Task<IReadOnlyList<ConvenioDaRecepcao>> ConveniosAsync(CancellationToken ct = default);

    /// <summary>
    /// v114 ("da última vez"): Recepcao.Ver. O convênio do último atendimento a que o paciente veio: a operadora, ou o convênio sem
    /// ANS (assistência ou cartão) da tabela. Nulo: foi particular, nunca veio, ou o convênio não está mais ativo. Só sugestão.
    /// </summary>
    Task<Guid?> ConvenioDaUltimaVezAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.CadastrarPaciente. Pré-cadastro rápido no balcão (nome, nascimento e telefone; o responsável, se for menor). A
    /// ficha fica "incompleta" até ser completada. As mesmas conferências do cadastro (homônimo avisa).
    /// </summary>
    Task<Resultado<Guid>> PreCadastrarAsync(DadosDoPreCadastro dados, CancellationToken ct = default);

    /// <summary>Recepcao.CadastrarPaciente. Registra um contato com o paciente (administrativo, nunca clínico).</summary>
    Task<Resultado<Guid>> RegistrarContatoAsync(Guid pacienteId, MeioDeContato meio, string? resumo, CancellationToken ct = default);
}

// ═════════════ Agenda ═════════════

public sealed record TurnoInformado(DayOfWeek Dia, TimeOnly Inicio, TimeOnly Fim, TimeOnly? PausaDe = null, TimeOnly? PausaAte = null);

/// <summary>A grade de um profissional. <paramref name="UsuarioId"/>: o usuário do sistema que é este profissional (opcional).</summary>
public sealed record DadosDaGrade(Guid ProfissionalId, int DuracaoEmMinutos, IReadOnlyList<TurnoInformado> Turnos, string? ProcedimentoDaConsulta, Guid? UsuarioId);

/// <summary>
/// O profissional como a agenda o mostra. <paramref name="Configurada"/>: já tem grade. v95 (dono, 29/11: "Retirar todo vínculo de
/// especialidade"): <paramref name="Especialidade"/> e <paramref name="Especialidades"/> vêm sempre vazios (o nome no código ficou, para
/// não quebrar quem monta); <paramref name="TipoMaisUsado"/> é o tipo que ele mais marcou (a sugestão do Agendar).
/// </summary>
public sealed record ProfissionalNaAgenda(Guid ProfissionalId, string Nome, string? Especialidade, bool Configurada, int DuracaoEmMinutos,
    IReadOnlyList<TurnoInformado> Turnos, string? ProcedimentoDaConsulta, Guid? UsuarioId, string? Usuario, IReadOnlyList<string>? Especialidades = null,
    Guid? TipoMaisUsado = null)
{
    /// <summary>v89; vazia desde a v95.</summary>
    public IReadOnlyList<string> QueAtende => Especialidades ?? (Especialidade is null ? [] : [Especialidade]);
}

/// <summary>Um usuário ativo do sistema, para ligar ao profissional.</summary>
public sealed record UsuarioParaLigar(Guid UsuarioId, string Nome, string? Profissional);

public sealed record DadosDoBloqueio(Guid? ProfissionalId, DateOnly? De, DateOnly? Ate, TimeOnly? HoraDe, TimeOnly? HoraAte, string? Motivo);

/// <param name="Feriado">Vem do calendário da clínica (não se remove aqui).</param>
public sealed record BloqueioNaAgenda(Guid? BloqueioId, Guid? ProfissionalId, string Alcance, DateOnly De, DateOnly Ate, TimeOnly? HoraDe, TimeOnly? HoraAte,
    string Motivo, bool Feriado, string? CriadoPor);

/// <summary>
/// Marcar um horário. <paramref name="DuracaoEmMinutos"/> nula: a do tipo de atendimento ou, sem tipo, a da agenda do
/// profissional. <paramref name="TipoDeAtendimentoId"/>: o tipo do cadastro (a natureza, a duração e o código vêm dele).
/// </summary>
public sealed record DadosDoAgendamento(Guid PacienteId, Guid ProfissionalId, DateOnly Data, TimeOnly Inicio, TipoDeAgendamento Tipo, Guid? ConvenioId,
    bool Encaixe = false, int? DuracaoEmMinutos = null, string? CodigoDoProcedimento = null, string? Observacao = null, Guid? TipoDeAtendimentoId = null);

/// <summary>O que a marcação devolve: o Id e os avisos que não impedem (carteirinha vencida ou ausente).</summary>
/// <param name="Encaixe">Gravado como encaixe (o pedido de encaixe sem conflito e dentro do horário vira horário normal, v98).</param>
public sealed record AgendamentoMarcado(Guid AgendamentoId, IReadOnlyList<string> Avisos, bool Encaixe = false);

/// <summary>
/// Um agendamento como as telas da recepção o mostram: quem, com quem, quando, o caminho no dia e o que a recepção vê do
/// faturamento ("guia enviada" ou "guia pendente"): nunca valor.
/// </summary>
public sealed record AgendamentoNaTela(
    Guid AgendamentoId,
    Guid PacienteId,
    string Paciente,
    string? Telefone,
    Guid ProfissionalId,
    string Profissional,
    DateOnly Data,
    TimeOnly Inicio,
    TimeOnly Fim,
    TipoDeAgendamento Tipo,
    Guid? ConvenioId,
    string? Convenio,
    bool Encaixe,
    SituacaoDoAgendamento Situacao,
    DateTimeOffset? ConfirmadoEm,
    DateTimeOffset? ChegouEm,
    DateTimeOffset? AtendimentoIniciadoEm,
    DateTimeOffset? AtendidoEm,
    GuiaDoAtendimento Guia,
    string? MotivoDaGuiaPendente,
    string? MotivoDoCancelamento,
    string? CanceladoPor,
    string? AvisoDeCarteirinha,
    string? Observacao,
    int Remarcacoes,
    bool SemHorario = false,
    CondicaoDePrioridade Condicoes = CondicaoDePrioridade.Nenhuma,
    NivelDePrioridade Prioridade = NivelDePrioridade.Comum,
    IReadOnlyList<string>? MotivosDaPrioridade = null,
    DateTimeOffset? ChamadoEm = null,
    string? Sala = null,
    int Chamadas = 0,
    DateTimeOffset? SaiuEm = null,
    bool Pago = false,
    bool ExtraAReceber = false)
{
    /// <summary>Particular (sem convênio): é o que se cobra no balcão.</summary>
    public bool Particular => ConvenioId is null;

    /// <summary>v92: o cartão ou a assistência sem ANS cuja tabela dá o preço deste particular (a etiqueta vem em <see cref="Convenio"/>).</summary>
    public Guid? TabelaDoConvenioId { get; init; }

    /// <summary>O que o campo "Vai por" mostra escolhido: o convênio que gera guia, o cartão sem ANS, ou nulo (particular).</summary>
    public Guid? VaiPor => ConvenioId ?? TabelaDoConvenioId;

    /// <summary>Particular de hoje, não cancelado nem com falta, ainda sem recebimento no balcão.</summary>
    public bool AReceber => Particular && !Pago && Pacote is null && Situacao is not (SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou);

    /// <summary>
    /// B55: o pacote ativo que cobre este atendimento ("Pacote X · sessão 3 de 10", com "resta 1" ou "vence em dd/MM" quando acaba), da regra única PacoteQueCobre. Com pacote,
    /// não se cobra ao marcar nem na chegada: a sessão baixa no atendimento.
    /// </summary>
    public string? Pacote { get; init; }

    /// <summary>O pacote que cobre está acabando (restam poucas sessões) ou vencendo em até 7 dias: o selo vem em atenção.</summary>
    public bool PacoteAcabando { get; init; }

    /// <summary>v118 (M1): quando o horário foi cancelado; só o cancelado hoje se reativa pela recepção.</summary>
    public DateTimeOffset? CanceladoEm { get; init; }

    /// <summary>v117 (LQ2): a recepção tirou o pacote deste atendimento ("Não usar o pacote"): a linha oferece "Usar o pacote de novo".</summary>
    public bool SemPacote { get; init; }

    /// <summary>v114: o que falta devolver ao paciente deste atendimento (a conta paga ficou mais barata).</summary>
    public decimal? ADevolver { get; init; }

    /// <summary>Q5 (v117): o que a conta viva do atendimento já recebeu (balcão ou financeiro): o aviso de "Cancelar o horário".</summary>
    public decimal? ValorRecebido { get; init; }

    /// <summary>O recebimento do balcão (vivo) deste atendimento: o que "Cancelar e estornar o pagamento" devolve.</summary>
    public Guid? RecebimentoId { get; init; }

    /// <summary>Pago no balcão: a forma em palavras ("PIX", "Dinheiro", "PIX + Dinheiro"). Nulo se não pagou.</summary>
    public string? FormaPaga { get; init; }

    /// <summary>O saldo da conta a receber do atendimento (a prevista da marcação ou a da finalização). Nulo sem conta.</summary>
    public decimal? ValorAReceber { get; init; }

    /// <summary>v104: marcado sem o tipo de atendimento (os importados): o preço não tem de onde sair até escolher o tipo.</summary>
    public bool SemTipo { get; init; }

    /// <summary>v122: o nome do tipo de atendimento gravado ("USG Gestação inicial"); nulo sem tipo. É o que muda o preço e o repasse.</summary>
    public string? Atendimento { get; init; }

    /// <summary>v104: nenhuma conta do atendimento (nem cancelada à mão).</summary>
    public bool SemConta { get; init; }

    /// <summary>v104: sem conta e sem preço na tabela para ele hoje (o tipo, a tabela, o profissional). Preço zero é preço (cortesia).</summary>
    public bool SemPreco { get; init; }

    /// <summary>v104: particular a cobrar sem valor nenhum (sem conta e sem preço: sem tipo ou sem preço). É o "N atendimentos sem valor".</summary>
    public bool SemValor => AReceber && SemConta && SemPreco;

    /// <summary>
    /// Particular que já entrou na sala (em atendimento ou atendido) e ainda não pagou: pendência de pagamento na saída
    /// (dono, 19/11/2026, rodada v13; o extra do médico ou o que ninguém cobrou).
    /// </summary>
    public bool PendenteNaSaida => Particular && !Pago && Pacote is null && Situacao is SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido;

    /// <summary>Quando este particular paga (ao marcar, na chegada, pendente na saída); nulo: convênio, pago ou sem recebimento.</summary>
    public MomentoDoPagamento? Momento(DateOnly hoje) => Particular && !Pago && Pacote is null ? RegraDoPagamentoDoParticular.Momento(Situacao, Data, hoje) : null;

    public int Passos => Agendamento.Passos(Situacao);

    /// <summary>Ainda não chegou (agendado ou confirmado): é o que se confirma, remarca ou cancela.</summary>
    public bool Aberto => Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado;
}

/// <summary>Um horário da coluna do profissional no dia: livre, bloqueado ou com um (ou mais, no encaixe) agendamento.</summary>
public sealed record HorarioDoDia(TimeOnly Inicio, TimeOnly Fim, bool Livre, string? Bloqueio, IReadOnlyList<AgendamentoNaTela> Agendamentos);

/// <param name="Bloqueio">O motivo, quando o dia inteiro está bloqueado (ou é feriado).</param>
public sealed record ColunaDoProfissional(Guid ProfissionalId, string Nome, string? Especialidade, bool TemGrade, bool AtendeNoDia, string? Bloqueio,
    int Livres, IReadOnlyList<HorarioDoDia> Horarios);

public sealed record DiaDaAgenda(DateOnly Data, string? Feriado, IReadOnlyList<ColunaDoProfissional> Profissionais);

/// <remarks><paramref name="HorariosLivres"/>: os horários livres do dia (dono, 24/11/2026: todo horário aparece, também na Minha agenda);
/// <paramref name="SemGrade"/>: vêm do expediente, porque o profissional não tem grade (marca-se como encaixe).</remarks>
public sealed record DiaNaSemana(DateOnly Data, bool Atende, string? Bloqueio, int Livres, IReadOnlyList<AgendamentoNaTela> Agendamentos,
    IReadOnlyList<TimeOnly>? HorariosLivres = null, bool SemGrade = false);

public sealed record SemanaDaAgenda(DateOnly Inicio, Guid ProfissionalId, string Profissional, IReadOnlyList<DiaNaSemana> Dias);

/// <summary>Os números do topo da recepção do dia.</summary>
/// <param name="Agendados">Os do dia que não foram cancelados.</param>
/// <param name="Chegaram">Chegou, em atendimento ou atendido.</param>
/// <param name="Aguardando">Chegaram e ainda não entraram.</param>
public sealed record ResumoDoDia(int Agendados, int Chegaram, int Aguardando, int EmAtendimento, int Atendidos, int Faltas, int Cancelados, int AChegar);

/// <param name="LimiteDeEspera">Minutos de espera que acendem o alerta suave (configurável pela clínica).</param>
/// <param name="ToleranciaDeAtraso">Minutos depois do horário antes de quem não chegou aparecer como atrasado.</param>
/// <remarks>
/// Com filtro, <see cref="Itens"/> e <see cref="Resumo"/> são os do filtro; <see cref="Total"/> conta os horários do dia sem ele e
/// <see cref="NaEspera"/> traz TODOS os que chegaram e esperam: a ordem sugerida da fila não muda porque a tela filtrou.
/// </remarks>
public sealed record FilaDoDia(DateOnly Data, ResumoDoDia Resumo, IReadOnlyList<AgendamentoNaTela> Itens,
    int LimiteDeEspera = RegrasDaFila.LimiteDeEsperaPadrao, int ToleranciaDeAtraso = RegrasDaFila.ToleranciaDeAtrasoPadrao, int? SemFiltro = null,
    IReadOnlyList<EsperaNaFila>? NaEspera = null)
{
    /// <summary>v100: a última mensagem do balcão (wa.me) aberta por horário do dia, para o selo da linha (nunca mandar duas vezes).</summary>
    public IReadOnlyDictionary<Guid, Relacionamento.MensagemAbertaNoBalcao> PeloWhatsApp { get; init; } = new Dictionary<Guid, Relacionamento.MensagemAbertaNoBalcao>();

    /// <summary>Quem chegou e espera (de todos os horários do dia, com ou sem filtro), para a ordem sugerida.</summary>
    public IReadOnlyList<EsperaNaFila> Esperando => NaEspera ?? QuemEspera(Itens);

    public static IReadOnlyList<EsperaNaFila> QuemEspera(IEnumerable<AgendamentoNaTela> itens) =>
        itens.Where(a => a.Situacao == SituacaoDoAgendamento.Chegou && a.ChegouEm is not null)
            .Select(a => new EsperaNaFila(a.AgendamentoId, a.ProfissionalId, a.ChegouEm!.Value, a.Inicio, a.SemHorario, a.Prioridade)).ToList();

    public int Total => SemFiltro ?? Itens.Count;
}

/// <summary>O que o sistema sabe na chegada, para a recepção conferir (regra de UX 3): telefone e a carteirinha do convênio no dia.</summary>
/// <param name="Prioridade">As condições já marcadas neste horário ou, se nenhuma, as permanentes da última chegada (o sistema preenche).</param>
/// <param name="ConvenioDoCadastroId">
/// v109 (dono, 03/12/2026: "perguntar sempre quando o paciente está cadastrado com convênio"): o horário é particular e o paciente tem
/// carteirinha ativa de uma operadora ANS ativa. A chegada pergunta "Como vai pagar hoje?"; a carteirinha vem nos campos acima.
/// </param>
public sealed record DadosDaChegada(Guid AgendamentoId, string Paciente, string? Telefone, Guid? ConvenioId, string? Convenio, Guid? CarteirinhaId,
    string? NumeroDaCarteirinha, DateOnly? ValidadeDaCarteirinha, string? Aviso, string? Endereco = null,
    CondicaoDePrioridade Prioridade = CondicaoDePrioridade.Nenhuma, DateOnly? DataDeNascimento = null, bool FichaIncompleta = false,
    Guid? ConvenioDoCadastroId = null);

/// <summary>O que a recepção conferiu. Telefone e carteirinha mudados entram no mesmo salvamento da chegada.</summary>
/// <param name="Endereco">Nulo: não mexe no endereço.</param>
/// <param name="TrocarConvenio">Verdadeiro: o paciente vai por <paramref name="ConvenioId"/> (nulo = particular) em vez do marcado.</param>
/// <param name="PagamentoEscolhido">v109: a resposta da recepção a "Como vai pagar hoje?" (nula: não foi perguntado). Vai para a trilha.</param>
public sealed record ConferenciaDaChegada(string? Telefone, string? NumeroDaCarteirinha, DateOnly? ValidadeDaCarteirinha, string? Endereco = null,
    CondicaoDePrioridade Prioridade = CondicaoDePrioridade.Nenhuma, bool TrocarConvenio = false, Guid? ConvenioId = null,
    PagamentoNaChegada? PagamentoEscolhido = null);

/// <summary>v109: como o paciente com convênio vai pagar hoje, escolhido na chegada (nunca pré-escolhido).</summary>
public enum PagamentoNaChegada
{
    Convenio,
    Particular,
}

/// <summary>O que a marcação de atendido devolve: se a guia foi ao faturamento ou ficou pendente (com o motivo). Nunca valor.</summary>
public sealed record AtendimentoConcluido(GuiaDoAtendimento Guia, string? MotivoDaGuiaPendente);

/// <summary>v110: a falta desfeita; <paramref name="Sobreposicao"/> diz quem já ocupa o horário (nula: o horário estava livre).</summary>
public sealed record FaltaDesfeita(SituacaoDoAgendamento Situacao, string? Sobreposicao);

/// <summary>A declaração de comparecimento: sem nenhum dado clínico (nem tipo, nem profissional, nem convênio).</summary>
/// <param name="Saida">
/// A saída registrada pela recepção, ou a hora do atendido. D6 (teste de uso de 01/12/2026): sem nenhuma das duas, é nula e a
/// declaração diz "a partir das HH:mm", nunca a hora da emissão como se fosse a saída ("das 00:03 às 00:03").
/// </param>
public sealed record DeclaracaoDeComparecimento(
    string Codigo,
    string Paciente,
    DateOnly? DataDeNascimento,
    DateOnly Data,
    TimeOnly Chegada,
    TimeOnly? Saida,
    string Clinica,
    string? Endereco,
    string? Telefone,
    string? Cnpj,
    string EmitidaPor,
    DateTimeOffset EmitidaEm);

/// <summary>A "Minha agenda" do profissional logado. <paramref name="Ligado"/> falso: o usuário não está ligado a nenhum profissional.</summary>
/// <param name="ProfissionalId">O profissional em vista (nulo com <paramref name="Todos"/>): a agenda impressa é a dele.</param>
public sealed record MinhaAgenda(bool Ligado, string? Profissional, DateOnly Hoje, DateOnly Inicio, IReadOnlyList<DiaNaSemana> Dias, bool Todos = false, Guid? Eu = null,
    Guid? ProfissionalId = null);

/// <summary>Um atendimento de convênio já atendido cuja guia não foi criada: o faturamento resolve.</summary>
public sealed record AtendimentoSemGuia(Guid AgendamentoId, string Paciente, string Profissional, string Convenio, DateOnly Data, TimeOnly Inicio,
    TipoDeAgendamento Tipo, string Motivo, DateTimeOffset? AtendidoEm);

/// <summary>O que pede ação da recepção e do faturamento (regra de UX 6). Cada número só vem para quem tem a permissão.</summary>
/// <param name="Amanha">O próximo dia útil da clínica.</param>
public sealed record AvisosDaRecepcao(DateOnly Amanha, int AmanhaSemConfirmar, int CarteirinhasComProblema, int AtendimentosSemGuia);

public interface IServicoDaAgenda
{
    /// <summary>Recepcao.ConfigurarAgenda. Mudar a grade não mexe no que já foi marcado.</summary>
    Task<Resultado> DefinirGradeAsync(DadosDaGrade dados, CancellationToken ct = default);

    /// <summary>Acesso.Gerenciar (o Master). Liga, troca ou desliga o usuário do sistema que é o profissional; sem grade, guarda só a ligação.</summary>
    Task<Resultado> LigarUsuarioAsync(Guid profissionalId, Guid? usuarioId, CancellationToken ct = default);

    /// <summary>Acesso.Gerenciar. Cadastra o profissional e liga o usuário no mesmo salvamento (Convidar pessoa › profissional novo).</summary>
    Task<Resultado<Guid>> CadastrarProfissionalComUsuarioAsync(CDML.Aplicacao.Faturamento.DadosDoProfissional dados, Guid usuarioId, CancellationToken ct = default);

    Task<Resultado<Guid>> BloquearAsync(DadosDoBloqueio dados, CancellationToken ct = default);

    /// <summary>O bloqueio removido fica guardado (quem e quando).</summary>
    Task<Resultado> RemoverBloqueioAsync(Guid bloqueioId, CancellationToken ct = default);

    /// <summary>Recepcao.Agendar. Recusa no passado, em bloqueio ou feriado, fora da grade e em horário ocupado (exceto encaixe). Carteirinha só avisa.</summary>
    Task<Resultado<AgendamentoMarcado>> MarcarAsync(DadosDoAgendamento dados, CancellationToken ct = default);

    Task<Resultado<AgendamentoMarcado>> RemarcarAsync(Guid agendamentoId, DateOnly data, TimeOnly inicio, bool encaixe, CancellationToken ct = default);

    Task<Resultado> ConfirmarAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Cancela com motivo. Não apaga: guarda quem, quando e por quê.</summary>
    Task<Resultado> CancelarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default);
}

public interface IServicoDoAtendimento
{
    /// <summary>Recepcao.Agendar, v114. A prévia da troca de forma, sem gravar nada: "de R$ X para R$ Y", o que falta receber, o que devolver e os avisos.</summary>
    Task<Resultado<PreviaDaForma>> PreverTrocaDeFormaAsync(Guid agendamentoId, Guid? convenioId, decimal? valorInformado = null, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Agendar, v114. Troca a forma (particular, convênio sem ANS, convênio com guia) em qualquer situação viva, sem registrar
    /// chegada, e acerta a conta no mesmo salvar. O motivo só é exigido depois da chegada. Campos: motivo, convenio, situacao, guia.
    /// </summary>
    Task<Resultado<PreviaDaForma>> TrocarFormaAsync(Guid agendamentoId, Guid? convenioId, string? motivo, decimal? valorInformado = null, CancellationToken ct = default);

    /// <summary>Recepcao.CorrigirAtendimento (gerente), v111. Uma correção com motivo; devolve a frase do que foi feito. Campos: motivo, convenio, situacao.</summary>
    Task<Resultado<string>> CorrigirAsync(CorrecaoDoGerente correcao, CancellationToken ct = default);

    /// <summary>Recepcao.CorrigirAtendimento, v111. Marca atendido fora do sistema tudo o que o profissional tinha no dia (um por um; a recusa de um não trava os outros).</summary>
    Task<Resultado<DiaCorrigido>> CorrigirDiaAsync(Guid profissionalId, DateOnly dia, string? motivo, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarChegada. A chegada e o que a recepção conferiu (telefone, carteirinha) num salvamento só.</summary>
    Task<Resultado> RegistrarChegadaAsync(Guid agendamentoId, ConferenciaDaChegada conferencia, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.RegistrarChegada. Desfaz a chegada registrada por engano (Agendamento.DesfazerChegada: só "Chegou", sem chamada, até 5
    /// minutos). O recebimento, se houve, fica (o estorno é do balcão). A trilha guarda quem desfez e quando.
    /// </summary>
    Task<Resultado> DesfazerChegadaAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<Resultado> IniciarAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>"Liberar sem pagamento" (rodada v13): o particular que ainda não pagou pode ser chamado e atendido; campo "motivo".</summary>

    /// <summary>
    /// Atendido. No convênio, o rascunho da guia nasce no faturamento no MESMO salvamento; se o rascunho não puder ser criado,
    /// o atendimento fica atendido com "guia pendente" e o motivo (nunca some).
    /// </summary>
    Task<Resultado<AtendimentoConcluido>> MarcarAtendidoAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<Resultado> RegistrarFaltaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// v110. Recepcao.RegistrarChegada. Desfaz a falta de hoje (o paciente chegou depois): o horário volta a agendado ou confirmado, a
    /// conta prevista volta no mesmo salvar (uma só) e o CRM ganha a nota de que a falta foi desfeita. Se outro horário já ocupa o
    /// lugar, desfaz assim mesmo e devolve o aviso da sobreposição.
    /// </summary>
    Task<Resultado<FaltaDesfeita>> DesfazerFaltaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// v118 (A3). Recepcao.RegistrarChegada. Desfaz o "Marcar atendido" de hoje feito por engano: o paciente volta à sala de espera (ou a
    /// marcado), com a mesma regra da correção do gerente e o motivo fixo na trilha. Evolução finalizada, guia criada ou outro dia recusam.
    /// </summary>
    Task<Resultado<string>> DesfazerAtendidoNoDiaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// v118 (M1, B2). Recepcao.Agendar. Reativa o horário cancelado HOJE por engano, se ele ainda não passou e continua livre: volta a
    /// marcado (ou confirmado) com a conta de antes, pela mesma regra da correção do gerente, e o motivo fixo na trilha. Cancelado em
    /// outro dia vai pela correção do gerente.
    /// </summary>
    Task<Resultado<string>> ReativarNoDiaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarChegada. Só de quem chegou. Registra a emissão na trilha.</summary>
    Task<Resultado<DeclaracaoDeComparecimento>> EmitirDeclaracaoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// Faturamento.Lancar: tenta de novo criar o rascunho da guia do atendimento pendente (depois de o cadastro ser corrigido). v107: com o
    /// código do procedimento que faltou, ele fica no atendimento (com trilha) e vai na guia. Campos de erro: "procedimento", "guia".
    /// </summary>
    Task<Resultado<AtendimentoConcluido>> CriarGuiaPendenteAsync(Guid agendamentoId, string? codigoDoProcedimento = null, CancellationToken ct = default);
}

public interface IConsultasDaRecepcao
{
    /// <summary>Recepcao.Ver. Os profissionais ativos com a grade.</summary>
    Task<IReadOnlyList<ProfissionalNaAgenda>> ProfissionaisAsync(CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarAgenda. Os usuários ativos, com o profissional a que já estão ligados.</summary>
    Task<IReadOnlyList<UsuarioParaLigar>> UsuariosAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O dia de todos os profissionais (ou de um), com os horários livres (o passo da duração, v98-2).</summary>
    Task<DiaDaAgenda> DiaAsync(DateOnly data, Guid? profissionalId = null, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. Sete dias de um profissional, a partir de <paramref name="inicio"/>.</summary>
    Task<SemanaDaAgenda?> SemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. Os bloqueios ativos e os feriados de um período.</summary>
    Task<IReadOnlyList<BloqueioNaAgenda>> BloqueiosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. Os horários livres de um profissional num dia (sem tipo: a duração da grade, no passo dela).</summary>
    Task<IReadOnlyList<TimeOnly>> HorariosLivresAsync(Guid profissionalId, DateOnly data, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. A fila do dia, na ordem do horário.</summary>
    Task<FilaDoDia> FilaAsync(DateOnly data, CancellationToken ct = default);

    /// <summary>A fila do dia com o filtro (profissional, situação, convênio, prioridade).</summary>
    Task<FilaDoDia> FilaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct = default);

    Task<AgendamentoNaTela?> AgendamentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O que o sistema sabe para a chegada (o telefone e a carteirinha do dia).</summary>
    Task<DadosDaChegada?> PrepararChegadaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.VerPropriaAgenda. A semana do profissional ligado ao usuário logado; nada de outro profissional.</summary>
    Task<MinhaAgenda> MinhaAgendaAsync(DateOnly inicio, CancellationToken ct = default);

    /// <summary>Faturamento.Ver. Os atendimentos de convênio com a guia pendente.</summary>
    Task<IReadOnlyList<AtendimentoSemGuia>> AtendimentosSemGuiaAsync(CancellationToken ct = default);

    /// <summary>O que pede ação, cada parte só para quem tem a permissão (as outras vêm zeradas).</summary>
    Task<AvisosDaRecepcao> AvisosAsync(CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Ver. Os horários dos próximos dias que pedem a carteirinha (de convênio, com a carteirinha vencida ou ausente na
    /// data). As confirmações aparecem no selo do WhatsApp de cada horário (<see cref="WhatsApp.IServicoDoWhatsApp.ConfirmacoesAsync"/>).
    /// </summary>
    Task<IReadOnlyList<AgendamentoNaTela>> PedemAcaoAsync(CancellationToken ct = default);

    /// <summary>O que pede ação, com o filtro dos horários.</summary>
    Task<ListaFiltrada<AgendamentoNaTela>> PedemAcaoAsync(FiltroDaAgenda filtro, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Ver ou atender. Os horários de um paciente, como a agenda os mostra, com o estado do pagamento do particular (o mesmo da
    /// Recepção do dia e da Agenda: recebimento do balcão e saldo da conta do atendimento). A ficha › Atendimentos lê daqui.
    /// </summary>
    Task<IReadOnlyList<AgendamentoNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);
}

// ═════════════ Fila do dia, chamada e painel ═════════════

/// <summary>Uma sala para onde se chama o paciente.</summary>
public sealed record SalaNaRecepcao(Guid SalaId, string Nome, bool Ativa);

/// <summary>Como cada profissional recebe: por ordem de chegada (sem horário) e a sala padrão.</summary>
public sealed record AtendimentoDoProfissional(Guid ProfissionalId, string Nome, string? Especialidade, bool PorOrdemDeChegada, Guid? SalaPadraoId, string? SalaPadrao);

/// <summary>A configuração da chamada: as salas, o atendimento de cada profissional e os limites da fila.</summary>
/// <summary>v91: o horário da clínica (os livres de todo profissional) e a duração padrão (quando o tipo não diz).</summary>
public sealed record HorarioDaClinicaNaTela(IReadOnlyList<DayOfWeek> Dias, TimeOnly Abre, TimeOnly Fecha, int DuracaoPadrao)
{
    public static HorarioDaClinicaNaTela De(PreferenciasDaRecepcao p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return new(p.Dias(), p.AbreAs, p.FechaAs, p.DuracaoPadraoEmMinutos);
    }
}

public sealed record ConfiguracaoDaChamada(IReadOnlyList<SalaNaRecepcao> Salas, IReadOnlyList<AtendimentoDoProfissional> Profissionais, int LimiteDeEspera, int ToleranciaDeAtraso);

/// <summary>O que a chamada devolve: o nome como o painel mostra, a sala e quantas vezes já foi chamado.</summary>
public sealed record ChamadaFeita(string NomeNoPainel, string Sala, int Chamadas);

/// <summary>Uma chamada como o painel da sala de espera mostra: primeiro nome e inicial, e a sala. Nunca profissional ou especialidade.</summary>
public sealed record ChamadaNoPainel(Guid ChamadaId, string Nome, string Sala, DateTimeOffset Em);

/// <summary>O painel da sala de espera: as chamadas de hoje, da mais recente para a mais antiga (a primeira em destaque).</summary>
public sealed record PainelDeChamada(DateOnly Dia, IReadOnlyList<ChamadaNoPainel> Chamadas);

/// <summary>
/// Uma chamada recente, para a recepção saber na hora quem foi chamado (dono, 26/11/2026: "assim aparece aviso para a recepção"):
/// quem chamou, o paciente (nome completo: é a recepção, não o painel), o profissional, a sala e se o particular ainda está a
/// receber (a recepção cobra; nunca trava o atendimento).
/// </summary>
public sealed record ChamadaRecente(Guid ChamadaId, DateTimeOffset Em, string ChamadaPor, Guid AgendamentoId, string Paciente, string Profissional, string Sala,
    bool AReceber);

/// <summary>Quem chegou sem horário para um profissional que atende por ordem de chegada.</summary>
public sealed record DadosDaChegadaSemHorario(Guid PacienteId, Guid ProfissionalId, TipoDeAgendamento Tipo, Guid? ConvenioId,
    CondicaoDePrioridade Prioridade = CondicaoDePrioridade.Nenhuma, string? Observacao = null);

/// <summary>O pré-cadastro rápido de quem chega sem cadastro: a ficha fica incompleta até a recepção completar.</summary>
/// <param name="Cpf">Opcional no balcão: com ele, a ficha nasce mais completa e o CPF já fica conferido (formato e repetido).</param>
public sealed record DadosDoPreCadastro(string? Nome, DateOnly? DataDeNascimento, string? Telefone, string? ResponsavelNome = null, bool ConfirmarHomonimo = false,
    string? Cpf = null);

public interface IServicoDaFila
{
    /// <summary>
    /// Recepcao.Chamar. Chama o paciente para a sala (nula: a sala padrão do profissional) e o painel da sala de espera mostra.
    /// Quem não tem Recepcao.Ver (o profissional) só chama os próprios pacientes.
    /// </summary>
    Task<Resultado<ChamadaFeita>> ChamarAsync(Guid agendamentoId, Guid? salaId, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarChegada. Marca (ou corrige) as condições de prioridade legal.</summary>
    Task<Resultado> MarcarPrioridadeAsync(Guid agendamentoId, CondicaoDePrioridade condicoes, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarChegada. Chegada sem horário (só para profissional que atende por ordem de chegada).</summary>
    Task<Resultado<Guid>> ChegadaSemHorarioAsync(DadosDaChegadaSemHorario dados, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarChegada. A saída do paciente, depois de atendido.</summary>
    Task<Resultado> RegistrarSaidaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.Chamar ou Recepcao.Ver. As salas ativas, para o "Chamar".</summary>
    Task<IReadOnlyList<SalaNaRecepcao>> SalasAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Ver. Salas, atendimento de cada profissional e os limites da fila.</summary>
    Task<ConfiguracaoDaChamada> ConfiguracaoAsync(CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarAgenda. Nome repetido recusa.</summary>
    Task<Resultado<Guid>> CriarSalaAsync(string? nome, CancellationToken ct = default);

    Task<Resultado> RenomearSalaAsync(Guid salaId, string? nome, CancellationToken ct = default);

    /// <summary>Sala desativada sai das escolhas e da sala padrão; fica no histórico das chamadas.</summary>
    Task<Resultado> AtivarSalaAsync(Guid salaId, bool ativa, CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarAgenda. Por ordem de chegada e a sala padrão (não mexe na grade). Pede a grade configurada.</summary>
    Task<Resultado> DefinirAtendimentoAsync(Guid profissionalId, bool porOrdemDeChegada, Guid? salaPadraoId, CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarAgenda. O limite de espera (alerta) e a tolerância de atraso.</summary>
    Task<Resultado> DefinirLimitesAsync(int limiteDeEspera, int toleranciaDeAtraso, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. v91: o horário da clínica e a duração padrão (o padrão, enquanto a clínica não configurou).</summary>
    Task<HorarioDaClinicaNaTela> HorarioDaClinicaAsync(CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarAgenda. v91: os dias, a hora de abrir e de fechar e a duração padrão. Campos: dias, fecha, duracao.</summary>
    Task<Resultado> DefinirHorarioDaClinicaAsync(HorarioDaClinicaNaTela horario, CancellationToken ct = default);

    /// <summary>Recepcao.VerPainel. As chamadas de hoje para o painel da sala de espera (LGPD: só primeiro nome, inicial e sala).</summary>
    Task<PainelDeChamada> PainelAsync(int quantas = 7, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. As chamadas dos últimos <paramref name="minutos"/> (da mais nova à mais antiga, até 10), de qualquer sala.</summary>
    Task<IReadOnlyList<ChamadaRecente>> ChamadasRecentesAsync(int minutos = 30, CancellationToken ct = default);
}

// ═════════════ Ficha: mescla de cadastros duplicados ═════════════

/// <summary>O que a mescla vai levar do cadastro que sai para o que fica, para a pessoa conferir antes de confirmar.</summary>
/// <param name="Impedimento">A frase do que impede a mescla (nulo: pode mesclar).</param>
public sealed record PrevisaoDaMescla(Guid FicaId, string Fica, Guid SaiId, string Sai, int Agendamentos, int Carteirinhas, int Titulos, int Guias,
    int Contatos, string? Impedimento);

public interface IServicoDeMescla
{
    /// <summary>Recepcao.MesclarPacientes. O que passaria de um cadastro para o outro (nada é gravado).</summary>
    Task<Resultado<PrevisaoDaMescla>> PreverAsync(Guid ficaId, Guid saiId, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.MesclarPacientes. Dois cadastros da mesma pessoa viram um: agendamentos, carteirinhas, títulos (e os movimentos
    /// deles), recorrências, regras de conciliação, guias, contatos e declarações passam para o que fica; o que fica completa o
    /// que lhe falta com os dados do outro; o que sai fica desativado, marcado "mesclado em", com quem, quando e o motivo.
    /// Tudo num salvamento só, com a trilha. CPFs diferentes recusa (não são a mesma pessoa).
    /// </summary>
    Task<Resultado> MesclarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.CadastrarPaciente (v118, M7). A recepção que acha um duplicado pede a mescla ao gerente: o pedido fica no
    /// cadastro que fica, com quem pediu, quando e por quê, e aparece no "Precisa de você". Nada passa de um cadastro ao outro.
    /// </summary>
    Task<Resultado> PedirAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default);
}
