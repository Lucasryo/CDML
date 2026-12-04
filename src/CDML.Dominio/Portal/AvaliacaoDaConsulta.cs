using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Portal;

/// <summary>
/// v111, "Como foi a consulta?": a resposta do paciente, no portal, à pergunta "De 0 a 10, você recomendaria a clínica?", com um
/// comentário curto opcional. UMA por consulta (índice único no agendamento), só de consulta realizada, até
/// <see cref="DiasParaResponder"/> dias depois. "Agora não" também é uma resposta: grava sem nota, não entra na conta do NPS e a
/// pergunta não volta. Nada se altera depois de gravado. O comentário é texto livre do paciente: só quem tem a permissão da
/// Satisfação (Master e Gerente) lê, e o profissional não vê quem escreveu.
/// </summary>
public sealed class AvaliacaoDaConsulta
{
    public const int NotaMinima = 0;
    public const int NotaMaxima = 10;
    public const int ComentarioMaximo = 300;

    /// <summary>Até quantos dias depois da consulta o paciente responde.</summary>
    public const int DiasParaResponder = 7;

    private AvaliacaoDaConsulta()
    {
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): a avaliação passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public DateOnly DataDaConsulta { get; private set; }

    /// <summary>De 0 a 10; nula quando o paciente pulou a pergunta.</summary>
    public int? Nota { get; private set; }

    public string? Comentario { get; private set; }

    public DateTimeOffset RespondidaEm { get; private set; }

    public bool Pulou => Nota is null;

    /// <summary>O último dia em que a consulta desta data ainda aceita resposta.</summary>
    public static DateOnly UltimoDia(DateOnly dataDaConsulta) => dataDaConsulta.AddDays(DiasParaResponder);

    /// <summary>Do dia da consulta até 7 dias depois (inclusive).</summary>
    public static bool NoPrazo(DateOnly dataDaConsulta, DateOnly hoje) => hoje >= dataDaConsulta && hoje <= UltimoDia(dataDaConsulta);

    /// <summary>O comentário como fica gravado: sem espaço nas pontas, sem quebra de linha repetida; vazio vira nulo.</summary>
    public static string? Limpar(string? comentario)
    {
        if (string.IsNullOrWhiteSpace(comentario)) return null;
        return string.Join(' ', comentario.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Grava a resposta. <paramref name="nota"/> nula é "Agora não" (o comentário não vai junto). Recusa consulta que não foi
    /// realizada, fora do prazo, nota fora de 0 a 10 e comentário longo.
    /// </summary>
    public static AvaliacaoDaConsulta Responder(Agendamento consulta, int? nota, string? comentario, DateOnly hoje, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        if (consulta.Situacao != SituacaoDoAgendamento.Atendido)
        {
            throw new RegraVioladaException("Só dá para avaliar uma consulta realizada.", "consulta");
        }

        if (!NoPrazo(consulta.Data, hoje))
        {
            throw new RegraVioladaException($"O prazo para avaliar esta consulta acabou em {UltimoDia(consulta.Data):dd/MM/yyyy}.", "prazo");
        }

        if (nota is < NotaMinima or > NotaMaxima)
        {
            throw new RegraVioladaException("Escolha uma nota de 0 a 10.", "nota");
        }

        var texto = nota is null ? null : Limpar(comentario);
        if (texto is { Length: > ComentarioMaximo })
        {
            throw new RegraVioladaException($"O comentário tem até {ComentarioMaximo} letras. Escreva mais curto.", "comentario");
        }

        return new AvaliacaoDaConsulta
        {
            Id = Guid.NewGuid(), AgendamentoId = consulta.Id, PacienteId = consulta.PacienteId, ProfissionalId = consulta.ProfissionalId,
            DataDaConsulta = consulta.Data, Nota = nota, Comentario = texto, RespondidaEm = agora,
        };
    }
}
