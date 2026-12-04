using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Portal;

namespace CDML.Aplicacao.Portal;

/// <summary>Uma consulta do paciente que já pode ser preparada, e em que pé está a pré-consulta dela.</summary>
public sealed record PreConsultaDaConsulta(Guid AgendamentoId, bool Comecada, bool Enviada);

/// <summary>A pré-consulta de uma consulta, como o paciente a vê no portal: as perguntas, o que já respondeu e se ainda edita.</summary>
/// <param name="PorQueNao">Com <paramref name="PodeEditar"/> falso, a frase que diz por quê (cedo demais, a hora chegou, desligada).</param>
public sealed record PreConsultaNoPortal(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, string Tipo, bool PodeEditar, string? PorQueNao,
    IReadOnlyList<PerguntaDaPreConsulta> Perguntas, IReadOnlyList<RespostaDaPreConsulta> Respostas, DateTimeOffset? EnviadaEm, DateTimeOffset? AtualizadaEm)
{
    public RespostaDaPreConsulta? De(string chave) => Respostas.FirstOrDefault(r => string.Equals(r.Chave, chave, StringComparison.Ordinal));
}

/// <summary>Uma linha do cartão "O paciente contou": o rótulo da pergunta e a resposta.</summary>
public sealed record LinhaDaPreConsulta(string Rotulo, string Texto);

/// <summary>O cartão "O paciente contou" do atendimento.</summary>
/// <param name="AlergiaInformada">A alergia que o paciente disse ter; não entra sozinha no cadastro: o médico confirma.</param>
/// <param name="AlergiaJaRegistrada">Já há uma alergia ativa com esse nome na ficha (não oferece registrar de novo).</param>
/// <param name="PodeCopiar">Só quem atende, com o atendimento aberto, copia para a evolução.</param>
public sealed record CartaoDaPreConsulta(Guid Id, Guid PacienteId, DateTimeOffset RespondidaEm, DateTimeOffset AtualizadaEm, IReadOnlyList<LinhaDaPreConsulta> Linhas,
    string? AlergiaInformada, bool AlergiaJaRegistrada, DateTimeOffset? CopiadaEm, bool PodeCopiar);

/// <summary>Como a pré-consulta vira o cartão do atendimento e o resumo do portal (uma regra, os dois lados e a prévia).</summary>
public static class LeituraDaPreConsulta
{
    /// <summary>As respostas na ordem das perguntas, só as respondidas: "Sim · dipirona" no "sim: qual".</summary>
    public static IReadOnlyList<LinhaDaPreConsulta> Linhas(IReadOnlyList<PerguntaDaPreConsulta> perguntas, IReadOnlyList<RespostaDaPreConsulta> respostas)
    {
        ArgumentNullException.ThrowIfNull(perguntas);
        ArgumentNullException.ThrowIfNull(respostas);
        return perguntas
            .Select(p => (Pergunta: p, Resposta: respostas.FirstOrDefault(r => string.Equals(r.Chave, p.Chave, StringComparison.Ordinal))))
            .Where(x => x.Resposta is not null)
            .Select(x => new LinhaDaPreConsulta(x.Pergunta.NoResumo, x.Resposta!.Complemento is { Length: > 0 } qual ? $"{x.Resposta.Valor} · {qual}" : x.Resposta.Valor))
            .ToList();
    }

    public static CartaoDaPreConsulta Montar(PreConsulta pre, IReadOnlyList<PerguntaDaPreConsulta> perguntas, IEnumerable<string> alergiasAtivas, bool podeCopiar)
    {
        ArgumentNullException.ThrowIfNull(pre);
        ArgumentNullException.ThrowIfNull(alergiasAtivas);
        var alergia = pre.AlergiaInformada();
        return new CartaoDaPreConsulta(pre.Id, pre.PacienteId, pre.RespondidaEm ?? pre.AtualizadaEm, pre.AtualizadaEm, Linhas(perguntas, pre.Lidas()), alergia,
            alergia is not null && alergiasAtivas.Any(a => string.Equals(a.Trim(), alergia, StringComparison.OrdinalIgnoreCase)), pre.CopiadaParaAEvolucaoEm, podeCopiar);
    }
}

/// <summary>
/// A pré-consulta (v111): o paciente conta pelo portal, antes de vir, o que o médico perguntaria nos primeiros minutos. Não é
/// triagem: não classifica urgência nem sugere nada. Toda chamada do portal recebe o paciente DA SESSÃO e só alcança as consultas
/// dele; a leitura do consultório segue as regras do prontuário; a recepção só sabe QUE foi respondida.
/// </summary>
public interface IServicoDaPreConsulta
{
    /// <summary>O recurso "Pré-consulta pelo portal" está ligado (padrão: ligado).</summary>
    Task<bool> LigadaAsync(CancellationToken ct = default);

    /// <summary>As consultas do paciente que já podem ser preparadas (de 3 dias antes até a hora marcada). Vazio com o recurso desligado.</summary>
    Task<IReadOnlyList<PreConsultaDaConsulta>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>A pré-consulta de uma consulta DO paciente; nulo quando a consulta não existe ou é de outro (a mesma resposta).</summary>
    Task<PreConsultaNoPortal?> AbrirAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Grava a resposta de uma pergunta (em branco: pulada). É o "salvar e continuar depois": cada passo fica guardado.</summary>
    Task<Resultado> ResponderAsync(Guid pacienteId, Guid agendamentoId, string? chaveDaPergunta, string? valor, string? complemento, CancellationToken ct = default);

    /// <summary>"Enviar ao médico": a partir daqui o consultório vê. Editar depois continua valendo até a hora da consulta.</summary>
    Task<Resultado> EnviarAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default);

    /// <summary>O cartão do atendimento; nulo para quem não lê o prontuário, sem pré-consulta enviada ou com o recurso desligado. Registra a leitura.</summary>
    Task<CartaoDaPreConsulta?> DoAtendimentoAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>O parágrafo para a evolução ("Paciente refere, em pré-consulta pelo portal: …"); só de quem atende, com o atendimento aberto.</summary>
    Task<Resultado<string>> CopiarParaAEvolucaoAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Os horários do dia com pré-consulta enviada: só os Ids, para o selo da recepção. Nunca o conteúdo.</summary>
    Task<IReadOnlySet<Guid>> RespondidasNoDiaAsync(DateOnly dia, CancellationToken ct = default);
}
