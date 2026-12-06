using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Consultorio.Teleconsulta;

/// <summary>
/// O bloco "Teleconsulta" no detalhe do horário (Agenda, Recepção do dia e o fim do Agendar). Nulo quando o recurso está
/// desligado: nada aparece.
/// </summary>
/// <param name="EhTeleconsulta">O horário é teleconsulta agora.</param>
/// <param name="PodeMudar">Quem está na tela marca e desmarca (Recepcao.Agendar) e o horário ainda está aberto.</param>
/// <param name="PedeLink">O adaptador é o "link externo": a clínica cola o link da outra ferramenta.</param>
/// <param name="LinkExterno">O link colado (só para quem pode mudar; https).</param>
/// <param name="AceiteEm">Quando o paciente aceitou no portal; nulo: ainda não.</param>
/// <param name="Pendencia">O que falta configurar no servidor (sem endereço nem segredo); nula quando nada falta.</param>
public sealed record TeleconsultaNoHorario(Guid AgendamentoId, bool EhTeleconsulta, bool PodeMudar, bool PedeLink, string? LinkExterno, DateTimeOffset? AceiteEm,
    string? Pendencia);

/// <summary>Uma teleconsulta do paciente no portal: o aceite e o botão de entrar.</summary>
/// <param name="AbreAs">Quando o botão "Entrar na teleconsulta" libera (na hora da clínica).</param>
/// <param name="PodeEntrar">Aceitou, a janela está aberta e a sala pode ser aberta.</param>
/// <param name="PorQueNaoEntra">A frase do botão que ainda não age (nula quando entra, ou antes do aceite).</param>
public sealed record TeleconsultaNoPortal(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, bool Hoje, DateTimeOffset? AceiteEm,
    DateTime AbreAs, bool PodeEntrar, string? PorQueNaoEntra)
{
    public bool Aceita => AceiteEm is not null;
}

/// <summary>A sala no atendimento, ao lado da evolução.</summary>
/// <param name="PodeAbrir">Quem está na tela é o profissional do horário e a sala pode ser aberta.</param>
/// <param name="PorQueNaoAbre">A frase do botão desabilitado; nula quando abre.</param>
/// <param name="SalaAberta">Há uma sala aberta (o médico ou o paciente já entrou): "Encerrar a sala" aparece.</param>
public sealed record SalaNoAtendimento(Guid AgendamentoId, bool PodeAbrir, string? PorQueNaoAbre, bool SalaAberta, DateTimeOffset? AceiteEm);

/// <summary>
/// v115: a teleconsulta (docs/decisoes/teleconsulta.md), num serviço só. Desligada (o padrão), toda leitura devolve nada e todo
/// ato recusa. A recepção marca o horário como teleconsulta; o paciente aceita e entra pelo portal (só as PRÓPRIAS consultas;
/// a de outro responde "não encontrada"); o médico abre a sala do atendimento. A sala é criada quando alguém entra (perto da
/// hora), nunca na marcação. A consulta não é gravada.
/// </summary>
public interface IServicoDaTeleconsulta
{
    /// <summary>O recurso está ligado para quem está na tela (equipe).</summary>
    Task<bool> LigadaAsync(CancellationToken ct = default);

    // ── Recepção (o detalhe do horário) ──

    Task<TeleconsultaNoHorario?> DoHorarioAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.Agendar. Marca ou desmarca o horário como teleconsulta (fica na trilha).</summary>
    Task<Resultado> MarcarAsync(Guid agendamentoId, bool teleconsulta, CancellationToken ct = default);

    /// <summary>Recepcao.Agendar. O link da outra ferramenta (https); vazio tira.</summary>
    Task<Resultado> InformarLinkAsync(Guid agendamentoId, string? link, CancellationToken ct = default);

    // ── Paciente (portal; o paciente DA SESSÃO, sem permissão da equipe) ──

    /// <summary>As teleconsultas de hoje em diante, ainda por acontecer (no máximo três, a mais próxima primeiro).</summary>
    Task<IReadOnlyList<TeleconsultaNoPortal>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>O aceite do paciente, com data e hora (fica na trilha).</summary>
    Task<Resultado> AceitarAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default);

    /// <summary>O link do paciente: só com o aceite, na janela, numa consulta dele. Cria a sala se ninguém criou.</summary>
    Task<Resultado<Uri>> EntrarComoPacienteAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default);

    // ── Médico (o atendimento) ──

    Task<SalaNoAtendimento?> DoAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Consultorio.Atender, e só o profissional do horário. Cria a sala se ninguém criou e devolve o link do médico.</summary>
    Task<Resultado<Uri>> AbrirComoMedicoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Consultorio.Atender, e só o profissional do horário. O link deixa de ser entregue; abrir de novo cria outra sala.</summary>
    Task<Resultado> EncerrarAsync(Guid agendamentoId, CancellationToken ct = default);
}
