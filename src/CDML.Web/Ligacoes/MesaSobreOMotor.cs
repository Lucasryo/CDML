using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A mesa da secretária sobre IServicoDaMesa: só tradução (o nome do campo do motor vira o da tela).</summary>
public sealed class MesaSobreOMotor(IServicoDaMesa servico) : IMesaNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["hora"] = "Hora", ["movimento"] = "Movimento", ["observacao"] = "Observacao", ["tipo"] = "Tipo", ["minutos"] = "Minutos", ["saiAs"] = "SaiAs",
        ["motivo"] = "Motivo", ["data"] = "Data", ["destino"] = "Destino", ["meio"] = "Meio",
    };

    public Task<MesaDoDia> MesaAsync(DateOnly data, CancellationToken ct = default) => servico.MesaAsync(data, ct);

    public async Task<ResultadoDaAcao> RegistrarPresencaAsync(Guid profissionalId, MovimentoDoProfissional movimento, TimeOnly? hora, string? observacao, CancellationToken ct = default)
    {
        var r = await servico.RegistrarPresencaAsync(profissionalId, movimento, hora, observacao, ct);
        return DaRecepcao.Traduzir(r, $"{PresencaDoProfissional.Rotulo(movimento)}: registrado.", Campos, r.Valor);
    }

    public async Task<PrevisaoNaTelaDoImprevisto> PreverImprevistoAsync(DadosDoImprevisto dados, CancellationToken ct = default)
    {
        var r = await servico.PreverImprevistoAsync(dados, ct);
        return new(DaRecepcao.Traduzir(r, "Confira quem é afetado.", Campos), r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> RegistrarImprevistoAsync(DadosDoImprevisto dados, CancellationToken ct = default)
    {
        var r = await servico.RegistrarImprevistoAsync(dados, ct);
        return DaRecepcao.Traduzir(r, "Imprevisto registrado. Avise os pacientes e decida cada horário.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> EncerrarImprevistoAsync(Guid imprevistoId, string? motivo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.EncerrarImprevistoAsync(imprevistoId, motivo, ct), "Imprevisto encerrado. Fica no registro do dia.", Campos, imprevistoId);

    public async Task<ResultadoDaAcao> AvisarAsync(AvisoEmLote aviso, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        var r = await servico.AvisarAsync(aviso, ct);
        var (um, varios) = !aviso.Falou ? ("paciente sem resposta registrado", "pacientes sem resposta registrados")
            : aviso.Manter ? ("paciente avisado, fica no horário", "pacientes avisados, ficam no horário") : ("paciente avisado", "pacientes avisados");
        return DaRecepcao.Traduzir(r, r.Valor is { } d ? Frase(d, um, varios) : "Aviso registrado.", Campos, aviso.ImprevistoId);
    }

    public async Task<ResultadoDaAcao> ManterAsync(Guid imprevistoId, IReadOnlyList<Guid> agendamentos, CancellationToken ct = default)
    {
        var r = await servico.ManterAsync(imprevistoId, agendamentos, ct);
        return DaRecepcao.Traduzir(r, r.Valor is { } d ? Frase(d, "paciente fica no horário", "pacientes ficam no horário") : "Mantido.", Campos, imprevistoId);
    }

    public async Task<PropostaNaTela> ProporRemarcacaoAsync(PedidoDeRemarcacao pedido, CancellationToken ct = default)
    {
        var r = await servico.ProporRemarcacaoAsync(pedido, ct);
        return new(DaRecepcao.Traduzir(r, "Confira a proposta antes de remarcar.", Campos), r.Valor ?? []);
    }

    public async Task<ResultadoDaAcao> RemarcarEmLoteAsync(Guid imprevistoId, IReadOnlyList<RemarcacaoConfirmada> remarcacoes, CancellationToken ct = default)
    {
        var r = await servico.RemarcarEmLoteAsync(imprevistoId, remarcacoes, ct);
        return DaRecepcao.Traduzir(r, r.Valor is { } d ? Frase(d, "paciente remarcado", "pacientes remarcados") : "Remarcado.", Campos, imprevistoId);
    }

    public async Task<ResultadoDaAcao> CancelarEmLoteAsync(Guid imprevistoId, IReadOnlyList<Guid> agendamentos, string? motivo, CancellationToken ct = default)
    {
        var r = await servico.CancelarEmLoteAsync(imprevistoId, agendamentos, motivo, ct);
        return DaRecepcao.Traduzir(r, r.Valor is { } d ? Frase(d, "horário cancelado", "horários cancelados") + " O registro fica, com o motivo." : "Cancelado.",
            Campos, imprevistoId);
    }

    public Task<ResumoDaPassagem> ResumoDaPassagemAsync(CancellationToken ct = default) => servico.ResumoDaPassagemAsync(ct);

    public async Task<ResultadoDaAcao> PassarTurnoAsync(string? observacao, Guid? substitui, CancellationToken ct = default)
    {
        var r = await servico.PassarTurnoAsync(observacao, substitui, ct);
        return DaRecepcao.Traduzir(r, substitui is null ? "Passagem de turno registrada. Quem chega vê ao abrir o dia." : "Passagem corrigida. A anterior fica no registro.",
            Campos, r.Valor);
    }

    /// <summary>"3 pacientes avisados." e o que não deu, na mesma frase (a mensagem recusada ou sem confirmação).</summary>
    private static string Frase(DesfechoDoLote d, string singular, string plural)
    {
        var frase = d.Feitos == 1 ? $"1 {singular}." : $"{d.Feitos} {plural}.";
        return d.Avisos.Count == 0 ? frase : $"{frase} {string.Join(" ", d.Avisos)}";
    }
}
