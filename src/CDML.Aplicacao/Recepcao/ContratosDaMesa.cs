using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// A mesa da secretária: o posto de comando do dia na recepção (docs/decisoes/recepcao-mesa-da-secretaria.md). Os
// profissionais do dia, os imprevistos com os pacientes afetados, a linha do tempo e a passagem de turno. Como o resto da
// recepção, nenhum contrato traz valor em dinheiro.

// ═════════════ Os profissionais do dia ═════════════

/// <summary>A ocupação da agenda no dia.</summary>
/// <param name="Horarios">Horários da grade no dia (sem a pausa e sem o que está bloqueado).</param>
/// <param name="Marcados">Horários ocupados por quem foi marcado na grade (sem os encaixes; faltas e cancelados liberam).</param>
/// <param name="Livres">Livres de agora em diante (o que ainda pode receber encaixe hoje).</param>
/// <param name="LivresComEspera">Dos livres, quantos combinam com alguém da lista de espera.</param>
public sealed record OcupacaoDoDia(int Horarios, int Marcados, int Encaixes, int Livres, int LivresComEspera)
{
    /// <summary>De 0 a 100: marcados e encaixes sobre os horários da grade (pode passar de 100 com encaixe).</summary>
    public int Percentual => Horarios == 0 ? 0 : (int)Math.Round(100m * (Marcados + Encaixes) / Horarios, MidpointRounding.AwayFromZero);
}

public sealed record MovimentoNaTela(MovimentoDoProfissional Movimento, DateTimeOffset Em, string Por, string? Observacao);

/// <summary>Um profissional no dia, como a mesa mostra: como está agora, a agenda e quem espera por ele.</summary>
/// <param name="Comeca">Quando começa hoje (o turno da grade ou o primeiro marcado); nulo: não atende.</param>
/// <param name="Esperando">Pacientes que chegaram e esperam por ele.</param>
/// <param name="AtrasoDaFila">Quanto a fila dele está atrasada agora (minutos do primeiro que espera além do horário marcado).</param>
/// <param name="Proximo">O próximo paciente a atender (quem espera primeiro, ou o próximo marcado).</param>
public sealed record ProfissionalNoDia(Guid ProfissionalId, string Nome, string? Especialidade, TimeOnly? Comeca, TimeOnly? Termina, SituacaoDoProfissional Situacao,
    OcupacaoDoDia Ocupacao, int Esperando, int EmAtendimento, int Atendidos, int AChegar, int Faltas, int? AtrasoDaFila, string? Proximo, TimeOnly? ProximoHorario,
    IReadOnlyList<MovimentoNaTela> Movimentos, Guid? ImprevistoAbertoId, string? BloqueioDoDia);

// ═════════════ Imprevistos ═════════════

/// <summary>Um paciente afetado, como a mesa mostra: o horário original, o de agora, o aviso e a decisão.</summary>
/// <param name="AgoraEm">Onde o horário está agora (depois de remarcado: "ter 18/11 às 09:00 com Dra. Teresa").</param>
public sealed record AfetadoNaTela(Guid AgendamentoId, Guid PacienteId, string Paciente, string? Telefone, TimeOnly InicioOriginal, int? AtrasoPrevisto,
    bool JaNaClinica, SituacaoDoAgendamento SituacaoAgora, string? AgoraEm, MeioDoContato? MeioDoAviso, bool? Falou, DateTimeOffset? AvisadoEm, string? AvisadoPor,
    DecisaoSobreAfetado? Decisao, string? DetalheDaDecisao, DateTimeOffset? DecididoEm, string? DecididoPor)
{
    public bool Pendente => Decisao is null;

    /// <summary>Ainda dá para decidir aqui: o horário continua aberto (ou na sala de espera) e sem decisão.</summary>
    public bool Decidivel => Pendente && SituacaoAgora is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado or SituacaoDoAgendamento.Chegou;
}

public sealed record ImprevistoNaTela(Guid ImprevistoId, Guid ProfissionalId, string Profissional, string? Especialidade, DateOnly Data, TipoDeImprevisto Tipo,
    string Descricao, string? Motivo, SituacaoDoImprevisto Situacao, DateTimeOffset RegistradoEm, string RegistradoPor, bool AgendaFechada,
    DateTimeOffset? EncerradoEm, string? EncerradoPor, string? MotivoDoEncerramento, IReadOnlyList<AfetadoNaTela> Afetados)
{
    public int Pendentes => Afetados.Count(a => a.Pendente);

    public int Avisados => Afetados.Count(a => a.Falou == true);

    public bool Aberto => Situacao == SituacaoDoImprevisto.Aberto;
}

/// <summary>O formulário do imprevisto. <paramref name="FecharAgenda"/>: bloquear a agenda no período, no mesmo salvamento.</summary>
/// <param name="Data">Nulo: hoje. "Não vem" e "sai antes" podem ser avisados para um dia à frente.</param>
public sealed record DadosDoImprevisto(Guid ProfissionalId, TipoDeImprevisto? Tipo, int? MinutosDeAtraso, TimeOnly? SaiAs, string? Motivo, bool FecharAgenda,
    DateOnly? Data = null);

/// <summary>Quem o imprevisto alcança (nada gravado), para a recepção ver antes de registrar.</summary>
public sealed record PrevisaoDoImprevisto(string Profissional, string Descricao, TimeOnly? ChegadaPrevista, IReadOnlyList<AfetadoNaTela> Afetados);

/// <summary>Para onde remarcar em lote.</summary>
public enum DestinoDaRemarcacao
{
    /// <summary>O próximo livre do mesmo profissional (nos dias seguintes, quando ele não atende hoje).</summary>
    MesmoProfissional = 1,

    /// <summary>O próximo livre de qualquer profissional da mesma especialidade (outro, hoje mesmo, se houver).</summary>
    MesmaEspecialidade = 2,

    /// <summary>O próximo livre de um profissional escolhido.</summary>
    Profissional = 3
}

public sealed record PedidoDeRemarcacao(Guid ImprevistoId, IReadOnlyList<Guid> Agendamentos, DestinoDaRemarcacao Destino, Guid? ProfissionalId = null);

/// <summary>Uma remarcação proposta (ou nenhuma, com o motivo em <paramref name="SemHorario"/>).</summary>
public sealed record RemarcacaoNaTela(Guid AgendamentoId, string Paciente, TimeOnly InicioOriginal, Guid? ProfissionalId, string? Profissional, DateOnly? Data,
    TimeOnly? Inicio, string? SemHorario);

/// <summary>O que a pessoa confirmou, linha a linha (pode ter trocado o horário de algum).</summary>
public sealed record RemarcacaoConfirmada(Guid AgendamentoId, Guid ProfissionalId, DateOnly Data, TimeOnly Inicio);

/// <summary>O aviso em lote: por onde, se falou, e se o horário fica como está (o "manter" junto do aviso).</summary>
/// <param name="PorMensagem">Mandar pela mensagem da clínica (só quando o envio está ligado). Falso: a recepção avisou e registra.</param>
public sealed record AvisoEmLote(Guid ImprevistoId, IReadOnlyList<Guid> Agendamentos, MeioDoContato Meio, bool Falou, bool Manter, bool PorMensagem = false);

/// <summary>O que o lote fez, numa frase, e o que não deu (por mensagem: recusado ou não se sabe).</summary>
public sealed record DesfechoDoLote(int Feitos, IReadOnlyList<string> Avisos);

// ═════════════ A linha do tempo ═════════════

public enum TipoDeTrecho
{
    Agendamento = 1,
    Livre = 2,
    Fechado = 3
}

/// <summary>Um trecho da linha do profissional: um atendimento, um horário livre (com quem da lista de espera combina) ou fechado.</summary>
public sealed record TrechoNaLinha(TimeOnly Inicio, TimeOnly Fim, TipoDeTrecho Tipo, Guid? AgendamentoId = null, string? Paciente = null,
    SituacaoDoAgendamento? Situacao = null, bool Encaixe = false, int NaEspera = 0, string? Motivo = null, bool Passou = false);

public sealed record LinhaDoProfissional(Guid ProfissionalId, string Nome, string? Especialidade, TimeOnly? TurnoInicio, TimeOnly? TurnoFim, string? BloqueioDoDia,
    IReadOnlyList<TrechoNaLinha> Trechos);

/// <summary>A próxima hora, em números: quem chega, quantos livres, e quantos deles combinam com a lista de espera.</summary>
public sealed record ProximaHora(int Chegam, int Livres, int LivresComEspera);

/// <summary>A linha do tempo do dia: o eixo (horas cheias), a hora de agora (só hoje) e uma linha por profissional.</summary>
public sealed record LinhaDoTempo(TimeOnly De, TimeOnly Ate, TimeOnly? Agora, IReadOnlyList<LinhaDoProfissional> Linhas, ProximaHora ProximaHora);

// ═════════════ Passagem de turno ═════════════

public sealed record PassagemNaTela(Guid PassagemId, DateOnly Data, DateTimeOffset Em, string Por, NumerosDaPassagem Numeros, IReadOnlyList<string> Pendencias,
    string? Observacao, bool Corrige);

/// <summary>O resumo que a recepção confere antes de passar o turno (calculado agora; nada gravado).</summary>
/// <param name="AindaNaClinica">Quem chegou e ainda não foi atendido ("Marta C. · Dra. Lívia · espera 25 min").</param>
public sealed record ResumoDaPassagem(DateOnly Data, NumerosDaPassagem Numeros, IReadOnlyList<string> Pendencias, IReadOnlyList<string> AindaNaClinica,
    PassagemNaTela? Ultima);

// ═════════════ A mesa ═════════════

/// <summary>A mesa do dia, de uma leitura só.</summary>
/// <param name="AvisoPorMensagem">Há envio de mensagem ligado para avisar os afetados (falso: a recepção liga).</param>
public sealed record MesaDoDia(DateOnly Data, bool Hoje, string? Feriado, IReadOnlyList<ProfissionalNoDia> Profissionais, int NaoAtendem,
    IReadOnlyList<ImprevistoNaTela> Imprevistos, LinhaDoTempo Linha, PassagemNaTela? UltimaPassagem, bool AvisoPorMensagem, int Tolerancia)
{
    /// <summary>Profissionais atrasados sem aviso (pedem ação).</summary>
    public int ProfissionaisAtrasados => Profissionais.Count(p => p.Situacao.PedeAcao);

    public int Presentes => Profissionais.Count(p => p.Situacao.NaClinica);

    /// <summary>Pacientes afetados por imprevisto ainda sem decisão.</summary>
    public int AfetadosPendentes => Imprevistos.Where(i => i.Aberto).Sum(i => i.Afetados.Count(a => a.Decidivel));
}

/// <summary>
/// A mesa da secretária: a leitura do dia, a presença do profissional, os imprevistos com as ações em lote e a passagem de
/// turno. Cada ação grava inteira (com a trilha) ou não grava nada (UX 7).
/// </summary>
public interface IServicoDaMesa
{
    /// <summary>Recepcao.Ver.</summary>
    Task<MesaDoDia> MesaAsync(DateOnly data, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarPresencaDoProfissional. Hora nula: agora.</summary>
    Task<Resultado<Guid>> RegistrarPresencaAsync(Guid profissionalId, MovimentoDoProfissional movimento, TimeOnly? hora, string? observacao, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarImprevisto. Quem o imprevisto alcançaria, sem gravar nada.</summary>
    Task<Resultado<PrevisaoDoImprevisto>> PreverImprevistoAsync(DadosDoImprevisto dados, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarImprevisto (e Recepcao.ConfigurarAgenda para fechar a agenda). Os afetados ficam congelados.</summary>
    Task<Resultado<Guid>> RegistrarImprevistoAsync(DadosDoImprevisto dados, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarImprevisto.</summary>
    Task<Resultado> EncerrarImprevistoAsync(Guid imprevistoId, string? motivo, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarImprevisto. Registra o aviso (e o "manter", se pedido) de todos os escolhidos, num salvamento só.</summary>
    Task<Resultado<DesfechoDoLote>> AvisarAsync(AvisoEmLote aviso, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarImprevisto. Os escolhidos ficam no horário (decisão "mantido").</summary>
    Task<Resultado<DesfechoDoLote>> ManterAsync(Guid imprevistoId, IReadOnlyList<Guid> agendamentos, CancellationToken ct = default);

    /// <summary>Recepcao.ResolverEmLote. A proposta (nada gravado): um horário para cada, sem repetir horário entre eles.</summary>
    Task<Resultado<IReadOnlyList<RemarcacaoNaTela>>> ProporRemarcacaoAsync(PedidoDeRemarcacao pedido, CancellationToken ct = default);

    /// <summary>Recepcao.ResolverEmLote e Recepcao.Agendar. Remarca todos ou nenhum (a regra da agenda confere cada um).</summary>
    Task<Resultado<DesfechoDoLote>> RemarcarEmLoteAsync(Guid imprevistoId, IReadOnlyList<RemarcacaoConfirmada> remarcacoes, CancellationToken ct = default);

    /// <summary>Recepcao.ResolverEmLote e Recepcao.Agendar. Cancela todos ou nenhum, com o mesmo motivo.</summary>
    Task<Resultado<DesfechoDoLote>> CancelarEmLoteAsync(Guid imprevistoId, IReadOnlyList<Guid> agendamentos, string? motivo, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O resumo do dia para passar o turno (calculado agora).</summary>
    Task<ResumoDaPassagem> ResumoDaPassagemAsync(CancellationToken ct = default);

    /// <summary>Recepcao.PassarTurno. Grava o resumo de agora com a observação; corrigir é registrar outra que substitui a anterior.</summary>
    Task<Resultado<Guid>> PassarTurnoAsync(string? observacao, Guid? substitui, CancellationToken ct = default);
}
