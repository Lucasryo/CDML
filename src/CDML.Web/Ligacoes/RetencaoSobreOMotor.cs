using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A retenção das telas sobre <see cref="IServicoDaRetencao"/>: só tradução (o campo do motor vira o da tela).</summary>
public sealed class RetencaoSobreOMotor(IServicoDaRetencao servico) : IRetencaoNaTela
{
    public Task<PainelDaRetencao> PainelAsync(Guid? regraId, FiltroDaRetencao? filtro = null, CancellationToken ct = default) => servico.PainelAsync(regraId, filtro, ct);

    public Task<ResultadoDaRetencao> ResultadoAsync(DateOnly desde, CancellationToken ct = default) => servico.ResultadoAsync(desde, ct);

    public async Task<PreviaNaTela> PreviaDoLoteAsync(Guid regraId, IReadOnlyCollection<Guid>? pacientes, CancellationToken ct = default)
    {
        var r = await servico.PreviaDoLoteAsync(regraId, pacientes, ct);
        return new PreviaNaTela(Traducao.Acao(r, "Prévia pronta."), r.Sucesso ? r.Valor : null);
    }

    public async Task<LoteNaTela> ConvidarAsync(Guid regraId, IReadOnlyCollection<Guid> pacientes, CancellationToken ct = default)
    {
        var r = await servico.ConvidarAsync(regraId, pacientes, ct);
        if (!r.Sucesso) return new LoteNaTela(Traducao.Acao(r, string.Empty), null);
        var l = r.Valor!;
        return new LoteNaTela(ResultadoDaAcao.Feito(Frase(l)), l);
    }

    /// <summary>O que o envio fez, numa frase verdadeira: "enviado" só quando a Meta aceitou.</summary>
    public static string Frase(LoteDeConvites l)
    {
        ArgumentNullException.ThrowIfNull(l);
        if (l.Pedidos == 1)
        {
            return l.Enviados == 1 ? "Convite enviado pelo WhatsApp. Se o paciente quiser agendar, ele aparece aqui como \"Quer agendar\"."
                : l.SoEmArquivo == 1 ? "Convite gravado em arquivo (homologação): nada foi enviado ao paciente."
                : l.Recusados == 1 ? "A Meta recusou o convite: veja o motivo na linha e ligue para o paciente."
                : l.NaoSeSabe == 1 ? "Não deu para confirmar o envio: o convite pode ter saído. Não convide de novo; espere a resposta ou ligue."
                : l.JaConvidados == 1 ? "Este paciente já foi convidado por esta regra: nada saiu de novo."
                : "Este paciente não pode receber agora (saiu da lista, ou falta o aceite ou o celular): nada saiu.";
        }

        var partes = new List<string> { $"{l.Enviados} enviados" };
        if (l.SoEmArquivo > 0) partes.Add($"{l.SoEmArquivo} só em arquivo");
        if (l.Recusados > 0) partes.Add($"{l.Recusados} recusados pela Meta");
        if (l.NaoSeSabe > 0) partes.Add($"{l.NaoSeSabe} sem confirmação (não reenviar)");
        if (l.JaConvidados + l.Pulados > 0) partes.Add($"{l.JaConvidados + l.Pulados} não saíram (já convidados ou sem aceite)");
        return string.Join(" · ", partes) + ".";
    }

    public async Task<ResultadoDaAcao> RegistrarContatoAsync(Guid regraId, Guid pacienteId, MeioDoConvite meio, RespostaAoConvite resposta, string? resumo,
        CancellationToken ct = default) =>
        Traducao.Acao(await servico.RegistrarContatoAsync(regraId, pacienteId, meio, resposta, resumo, ct), "Contato registrado (vai também para a ficha).");

    public async Task<ResultadoDaAcao> DispensarAsync(Guid regraId, Guid pacienteId, string? motivo, DateOnly? ate, CancellationToken ct = default) =>
        Traducao.Acao(await servico.DispensarAsync(regraId, pacienteId, motivo, ate, ct), ate is { } a ? $"Dispensado desta regra até {a:dd/MM/yyyy}." : "Dispensado desta regra.");

    public async Task<ResultadoDaAcao> NaoReceberMaisAsync(Guid pacienteId, MotivoDeNaoReceber motivo, string? observacao, CancellationToken ct = default) =>
        Traducao.Acao(await servico.NaoReceberMaisAsync(pacienteId, motivo, observacao, ct), "Fora de todas as regras: não recebe mais convites.");

    public async Task<ResultadoDaAcao> RegistrarAceiteAsync(Guid pacienteId, bool aceita, string? origem, CancellationToken ct = default) =>
        Traducao.Acao(await servico.RegistrarAceiteAsync(pacienteId, aceita, origem, ct), aceita ? "Aceite do convite registrado." : "Aceite retirado.");

    public Task<OpcoesDaRegra> OpcoesDaRegraAsync(CancellationToken ct = default) => servico.OpcoesDaRegraAsync(ct);

    public async Task<ResultadoDaAcao> SalvarRegraAsync(Guid? regraId, DadosDaRegraDeRetencao dados, CancellationToken ct = default)
    {
        var r = await servico.SalvarRegraAsync(regraId, dados, ct);
        return r.Sucesso ? ResultadoDaAcao.Feito(regraId is null ? "Regra criada." : "Regra alterada.", r.Valor) : Traducao.Acao(r, string.Empty);
    }

    public async Task<ResultadoDaAcao> DesativarRegraAsync(Guid regraId, CancellationToken ct = default) =>
        Traducao.Acao(await servico.DesativarRegraAsync(regraId, ct), "Regra desativada: sai das listas; os convites feitos continuam no resultado.");

    public async Task<ResultadoDaAcao> ReativarRegraAsync(Guid regraId, CancellationToken ct = default) =>
        Traducao.Acao(await servico.ReativarRegraAsync(regraId, ct), "Regra reativada.");

    public async Task<ResultadoDaAcao> SalvarEnvioAsync(bool convitesLigados, decimal? precoPorMensagem, CancellationToken ct = default) =>
        Traducao.Acao(await servico.SalvarEnvioAsync(convitesLigados, precoPorMensagem, ct), convitesLigados ? "Convites ligados." : "Salvo: os convites estão desligados.");
}
