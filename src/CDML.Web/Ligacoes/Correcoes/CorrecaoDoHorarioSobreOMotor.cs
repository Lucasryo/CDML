using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A resposta da correção para a tela: o resultado (com o campo do erro) e a prévia (o que acompanha e o dinheiro).</summary>
public sealed record CorrecaoNaResposta(ResultadoDaAcao Resultado, PreviaDaCorrecao? Previa);

/// <summary>v118 (A1): "Corrigir profissional ou paciente" no detalhe do horário (Recepção do dia).</summary>
public interface ICorrecaoDoHorarioNaTela
{
    Task<CorrecaoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<CorrecaoNaResposta> PreverAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, CancellationToken ct = default);

    /// <summary>Campos da tela: "Profissional", "Paciente", "Motivo".</summary>
    Task<CorrecaoNaResposta> CorrigirAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, string? motivo, CancellationToken ct = default);
}

/// <summary>A correção sobre IServicoDaCorrecaoDoHorario: só tradução (motivo vazio vira o erro do campo, sem chamar o motor).</summary>
public sealed class CorrecaoDoHorarioSobreOMotor(IServicoDaCorrecaoDoHorario servico) : ICorrecaoDoHorarioNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["profissional"] = "Profissional", ["paciente"] = "Paciente", ["motivo"] = "Motivo", ["situacao"] = "Situacao",
    };

    public Task<CorrecaoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default) => servico.PrepararAsync(agendamentoId, ct);

    public async Task<CorrecaoNaResposta> PreverAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, CancellationToken ct = default) =>
        Resposta(await servico.PreverAsync(agendamentoId, profissionalId, pacienteId, ct), "Prévia pronta.");

    public async Task<CorrecaoNaResposta> CorrigirAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, string? motivo, CancellationToken ct = default)
    {
        if (Traducao.Faltando((string.IsNullOrWhiteSpace(motivo), "Motivo", "Diga o que estava errado (por exemplo: marquei com o médico errado).")) is { } falta)
        {
            return new CorrecaoNaResposta(falta, null);
        }

        var r = await servico.CorrigirAsync(agendamentoId, profissionalId, pacienteId, motivo, ct);
        return Resposta(r, r.Valor is { } p ? Feito(p) : "Horário corrigido.");
    }

    private static string Feito(PreviaDaCorrecao p) =>
        p.PacienteDe != p.PacientePara ? $"Horário corrigido: agora é de {p.PacientePara}." : $"Horário corrigido: agora é com {p.ProfissionalPara}.";

    private static CorrecaoNaResposta Resposta(Resultado<PreviaDaCorrecao> r, string feito) => new(Traducao.Acao(r, feito, Campos), r.Sucesso ? r.Valor : null);
}
