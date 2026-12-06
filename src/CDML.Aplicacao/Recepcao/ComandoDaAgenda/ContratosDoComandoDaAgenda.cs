using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.ComandoDaAgenda;

/// <summary>O que a frase pede à agenda.</summary>
public enum IntencaoDoComando
{
    Marcar = 1,
    Encaixar = 2,
    Remarcar = 3,
    Desmarcar = 4,
}

/// <summary>Os campos que a frase pode trazer. <see cref="DiaDeAntes"/> e <see cref="HoraDeAntes"/>: o horário que já existe, no remarcar.</summary>
public enum CampoDoComando
{
    Paciente = 1,
    Profissional = 2,
    Especialidade = 3,
    Dia = 4,
    Hora = 5,
    Tipo = 6,
    DiaDeAntes = 7,
    HoraDeAntes = 8,

    /// <summary>v115: uma segunda ação na mesma frase ("marcar Ana … e desmarcar Bia …"): só a primeira é feita.</summary>
    Acao = 9,
}

/// <summary>O que a frase trouxe para um campo: o pedaço como a pessoa digitou e como o sistema entendeu ("amanhã 14h" → "amanhã, 07/12").</summary>
public sealed record TrechoDoComando(CampoDoComando Campo, string Trecho, string Entendido);

/// <summary>O que faltou ou ficou em dúvida, com a frase que diz o que fazer. <paramref name="Trecho"/>: o pedaço da frase, quando há.</summary>
public sealed record DuvidaDoComando(CampoDoComando Campo, string Frase, string? Trecho = null);

/// <summary>
/// A frase entendida, sem banco: a intenção, os campos (os nomes como foram digitados, sem acento) e, para cada um, o trecho de origem.
/// No marcar, no encaixar e no desmarcar, <see cref="Dia"/> e <see cref="Hora"/> são o horário do ato; no remarcar, o novo horário, e
/// <see cref="DiaDeAntes"/>/<see cref="HoraDeAntes"/> o que já existe. O que não veio ou não se entendeu fica nulo, com a dúvida: nunca um palpite.
/// </summary>
public sealed record ComandoEntendido(
    IntencaoDoComando Intencao,
    string Frase,
    string? Paciente,
    string? Profissional,
    string? Especialidade,
    DateOnly? Dia,
    TimeOnly? Hora,
    DateOnly? DiaDeAntes,
    TimeOnly? HoraDeAntes,
    TipoDeAgendamento? Tipo,
    IReadOnlyList<TrechoDoComando> Trechos,
    IReadOnlyList<DuvidaDoComando> Duvidas)
{
    public TrechoDoComando? Trecho(CampoDoComando campo) => Trechos.FirstOrDefault(t => t.Campo == campo);

    public bool EmDuvida(CampoDoComando campo) => Duvidas.Any(d => d.Campo == campo);
}

/// <summary>Uma linha do "confira" no pop-out: o que veio do comando (<paramref name="Ok"/>) ou o que ficou em branco e por quê.</summary>
public sealed record ConferenciaDoComando(string Texto, string? Apoio = null, bool Ok = true);

/// <summary>
/// O que abre o pop-out de sempre, já preenchido. Marcar e encaixar: o paciente (ou, sem cadastro ou na dúvida, o nome para a busca do
/// passo 1), o profissional, o dia, a hora e o retorno. Remarcar: o horário que existe (<paramref name="AgendamentoId"/>, no dia
/// <paramref name="DiaDoAgendamento"/>) e o novo dia e hora. Desmarcar: o horário que existe; a confirmação, com o motivo, é a de sempre.
/// </summary>
public sealed record PreenchimentoDoComando(
    IntencaoDoComando Intencao,
    Guid? PacienteId,
    string? Paciente,
    string? BuscaDoPaciente,
    Guid? ProfissionalId,
    DateOnly? Dia,
    TimeOnly? Hora,
    bool Retorno,
    Guid? AgendamentoId,
    DateOnly? DiaDoAgendamento,
    IReadOnlyList<ConferenciaDoComando> Conferir);

/// <summary>
/// Uma escolha no Ctrl K: "Marcar Ana Souza · amanhã, 07/12, às 14:00 · Dra. Lia". <paramref name="Apoio"/>: o nascimento ou "sem cadastro".
/// <paramref name="Ocupado"/>: a hora pedida que não está livre, dita em texto com os livres de depois ("14:00 ocupado · livres
/// depois: 14:30 · 15:00"); a tela mostra como aviso, não como apoio em cinza (revisão de design v115: só a cor não avisava).
/// </summary>
public sealed record OpcaoDoComando(string Rotulo, string? Apoio, PreenchimentoDoComando Preenchimento, string? Ocupado = null);

/// <summary>
/// O comando resolvido com o banco: como a frase foi entendida (em pedaços), as escolhas (uma; ou uma por paciente ou horário quando o
/// nome casa com mais de um) e o que ficou em dúvida, em frases curtas. Sem escolha, <paramref name="Problemas"/> diz por quê.
/// </summary>
public sealed record ComandoResolvido(
    IntencaoDoComando Intencao,
    IReadOnlyList<string> Entendido,
    IReadOnlyList<OpcaoDoComando> Opcoes,
    IReadOnlyList<string> Problemas);

public interface IServicoDoComandoDaAgenda
{
    /// <summary>
    /// O comando resolvido, ou nulo quando a frase não é um comando da agenda ou a pessoa não pode marcar (a permissão do próprio ato).
    /// Só leitura: nada é gravado; quem marca, remarca ou desmarca é o pop-out de sempre, com a pessoa conferindo.
    /// </summary>
    Task<ComandoResolvido?> ResolverAsync(string? frase, CancellationToken ct = default);
}
