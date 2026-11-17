using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A recepção v8 (parte A) sobre o motor: só tradução da recusa para a frase junto do campo.</summary>
public sealed class RecepcaoV8ASobreOMotor(IServicoDaRecepcaoV8A servico) : IRecepcaoV8ANaTela
{
    private static readonly Dictionary<string, string> Campos = new()
    {
        ["nome"] = "Nome", ["sala"] = "Sala", ["senha"] = "Senha", ["paciente"] = "Paciente", ["itens"] = "Itens", ["desconto"] = "Desconto",
        ["validade"] = "Validade", ["observacao"] = "Observacao", ["orcamento"] = "Orcamento", ["agendamento"] = "Agendamento", ["foto"] = "Foto",
    };

    public Task<FilaDeSenhas> SenhasAsync(CancellationToken ct = default) => servico.SenhasAsync(ct);

    public async Task<SenhaEmitidaNaTela> EmitirSenhaAsync(string? nome, Guid? pacienteId, bool preferencial, CancellationToken ct = default)
    {
        var r = await servico.EmitirSenhaAsync(nome, pacienteId, preferencial, ct);
        return r.Sucesso && r.Valor is { } s
            ? new SenhaEmitidaNaTela(ResultadoDaAcao.Feito($"Senha {s.Codigo} emitida", s.Id), s)
            : new SenhaEmitidaNaTela(Traducao.Acao(r, string.Empty, Campos), null);
    }

    public async Task<ResultadoDaAcao> ChamarSenhaAsync(Guid senhaId, string? sala, CancellationToken ct = default)
    {
        var r = await servico.ChamarSenhaAsync(senhaId, sala, ct);
        return r.Sucesso && r.Valor is { } c ? ResultadoDaAcao.Feito($"Senha {c.Codigo} · {c.Nome} · {c.Sala} no painel", c.Id) : Traducao.Acao(r, string.Empty, Campos);
    }

    public async Task<ResultadoDaAcao> EncerrarSenhaAsync(Guid senhaId, bool atendida, CancellationToken ct = default) =>
        Traducao.Acao(await servico.EncerrarSenhaAsync(senhaId, atendida, ct), atendida ? "Senha atendida" : "Senha encerrada: desistiu", Campos);

    public Task<IReadOnlyList<SenhaNoPainel>> SenhasNoPainelAsync(CancellationToken ct = default) => servico.SenhasNoPainelAsync(ct);

    public Task<IReadOnlyList<OrcamentoNaTela>> OrcamentosAsync(CancellationToken ct = default) => servico.OrcamentosAsync(ct);

    public Task<OrcamentoNaTela?> OrcamentoAsync(Guid id, CancellationToken ct = default) => servico.OrcamentoAsync(id, ct);

    public async Task<ResultadoDaAcao> CriarOrcamentoAsync(NovoOrcamento novo, CancellationToken ct = default)
    {
        var r = await servico.CriarOrcamentoAsync(novo, ct);
        return r.Sucesso ? ResultadoDaAcao.Feito("Orçamento pronto para imprimir", r.Valor) : Traducao.Acao(r, string.Empty, Campos);
    }

    public async Task<ResultadoDaAcao> ConverterOrcamentoAsync(Guid orcamentoId, Guid agendamentoId, CancellationToken ct = default) =>
        Traducao.Acao(await servico.ConverterOrcamentoAsync(orcamentoId, agendamentoId, ct), "Orçamento convertido: o horário está na agenda e a cobrança vai ao balcão", Campos);

    public async Task<ResultadoDaAcao> RecusarOrcamentoAsync(Guid orcamentoId, CancellationToken ct = default) =>
        Traducao.Acao(await servico.RecusarOrcamentoAsync(orcamentoId, ct), "Orçamento recusado", Campos);

    public Task<FotoNaTela?> FotoAsync(Guid pacienteId, CancellationToken ct = default) => servico.FotoAsync(pacienteId, ct);

    public async Task<ResultadoDaAcao> SalvarFotoAsync(Guid pacienteId, byte[]? conteudo, string? tipo, CancellationToken ct = default) =>
        Traducao.Acao(await servico.SalvarFotoAsync(pacienteId, conteudo, tipo, ct), "Foto guardada na ficha", Campos);

    public Task<ResponsavelDoPaciente?> ResponsavelAsync(Guid pacienteId, CancellationToken ct = default) => servico.ResponsavelAsync(pacienteId, ct);

    public Task<ResponsavelDoPaciente?> ResponsavelDoHorarioAsync(Guid agendamentoId, CancellationToken ct = default) => servico.ResponsavelDoHorarioAsync(agendamentoId, ct);

    public Task<EsperaDoDia> EsperaDoDiaAsync(CancellationToken ct = default) => servico.EsperaDoDiaAsync(ct);
}
