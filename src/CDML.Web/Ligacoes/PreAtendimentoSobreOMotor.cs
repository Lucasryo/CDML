using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O pré-atendimento sobre os serviços da recepção: só tradução (o nome do campo do motor vira o da tela).</summary>
public sealed class PreAtendimentoSobreOMotor(IServicoDoPreAtendimento servico, IConsultasDoPreAtendimento consultas) : IPreAtendimentoNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["resultado"] = "Resultado", ["observacao"] = "Observacao", ["protocolo"] = "Protocolo", ["senha"] = "Senha", ["data"] = "Data",
        ["validade"] = "Validade", ["motivo"] = "Motivo", ["paciente"] = "Paciente", ["agendamento"] = "Paciente",
    };

    public Task<FilaDeConfirmacao> FilaDeConfirmacaoAsync(DateOnly dia, CancellationToken ct = default) => consultas.FilaDeConfirmacaoAsync(dia, ct);

    public Task<FilaDeAutorizacoesPrevias> AutorizacoesAsync(CancellationToken ct = default) => consultas.AutorizacoesAsync(ct);

    public Task<LigacoesDoDia> LigacoesDoDiaAsync(DateOnly dia, CancellationToken ct = default) => consultas.LigacoesDoDiaAsync(dia, ct);

    public Task<PacienteAoTelefone?> PacienteAoTelefoneAsync(Guid pacienteId, CancellationToken ct = default) => consultas.PacienteAoTelefoneAsync(pacienteId, ct);

    public Task<AvisosDoPreAtendimento> AvisosAsync(CancellationToken ct = default) => consultas.AvisosAsync(ct);

    public async Task<TentativaNaTela> RegistrarTentativaAsync(Guid agendamentoId, ResultadoDaConfirmacao resultado, string? observacao, CancellationToken ct = default)
    {
        var r = await servico.RegistrarTentativaAsync(agendamentoId, resultado, observacao, ct);
        var feito = resultado switch
        {
            ResultadoDaConfirmacao.Confirmou => "Presença confirmada.",
            ResultadoDaConfirmacao.Desmarcou => "Horário desmarcado: a vaga está livre na agenda.",
            ResultadoDaConfirmacao.PediuParaRemarcar => "Registrado: pediu para remarcar. Remarque na agenda.",
            ResultadoDaConfirmacao.NaoAtendeu => "Registrado: não atendeu. Tente de novo mais tarde.",
            ResultadoDaConfirmacao.DeixouRecado => "Registrado: recado deixado.",
            _ => "Registrado: número errado. Confira o telefone na ficha.",
        };
        return new TentativaNaTela(DaRecepcao.Traduzir(r, feito, Campos, agendamentoId), r.Sucesso ? r.Valor!.VagaAberta : null);
    }

    public async Task<ResultadoDaAcao> PedirAutorizacaoAsync(Guid agendamentoId, string? protocolo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.PedirAutorizacaoAsync(agendamentoId, protocolo, ct), "Pedido registrado: aguardando o convênio.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> RegistrarAutorizadaAsync(Guid agendamentoId, DadosDaAutorizacaoPrevia dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((string.IsNullOrWhiteSpace(dados.Senha), "Senha", "Informe a senha da autorização (está na resposta do convênio)."),
                (dados.Data is null, "Data", "Informe a data da autorização (está na resposta do convênio).")) is { } falta) return falta;
        return DaRecepcao.Traduzir(await servico.RegistrarAutorizadaAsync(agendamentoId, dados, ct), "Autorização registrada. A senha vai na guia do atendimento.", Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> RegistrarNegadaAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default)
    {
        if (Traducao.Faltando((string.IsNullOrWhiteSpace(motivo), "Motivo", "Diga o motivo da negativa, como o convênio respondeu.")) is { } falta) return falta;
        return DaRecepcao.Traduzir(await servico.RegistrarNegadaAsync(agendamentoId, motivo, ct), "Negativa registrada. Avise o paciente das saídas.", Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> RegistrarLigacaoAsync(DadosDaLigacao dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((dados.Motivo == MotivoDaLigacao.Outro && string.IsNullOrWhiteSpace(dados.Observacao), "Observacao",
                "Em \"outro\", diga em poucas palavras o que a pessoa queria.")) is { } falta) return falta;
        var r = await servico.RegistrarLigacaoAsync(dados, ct);
        return DaRecepcao.Traduzir(r, $"Ligação registrada: {LigacaoRecebida.Rotulo(dados.Motivo).ToLowerInvariant()}.", Campos, r.Valor);
    }
}
