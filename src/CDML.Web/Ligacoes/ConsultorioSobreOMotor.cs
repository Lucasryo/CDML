using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>
/// O consultório sobre o núcleo (IServicoDoConsultorio e IConsultasDoConsultorio, branch consultorio/nucleo). Só traduz:
/// a recusa do núcleo vira a frase junto do campo; o que o núcleo devolve passa como está.
/// </summary>
public sealed class ConsultorioSobreOMotor(IServicoDoConsultorio servico, IConsultasDoConsultorio consultas) : IConsultorioNaTela
{
    // O núcleo nomeia o campo como a propriedade do comando; a tela usa o mesmo nome (Itens, Dias, Exame…).
    private static ResultadoDaAcao Acao(CDML.Aplicacao.Financeiro.Resultado r, string feito, Guid? id = null)
    {
        var t = Traducao.Acao(r, feito);
        return t.Ok && id is not null ? ResultadoDaAcao.Feito(feito, id) : t;
    }

    public Task<FilaDoConsultorio> FilaAsync(CancellationToken ct = default) => consultas.FilaAsync(ct);

    public async Task<ChamadaNaTela> ChamarAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await servico.ChamarAsync(agendamentoId, null, ct);
        return r.Sucesso && r.Valor is { } c
            ? new ChamadaNaTela(ResultadoDaAcao.Feito($"Chamada feita: {c.NomeNoPainel} · {c.Sala}", c.AtendimentoId), c)
            : new ChamadaNaTela(Acao(r, string.Empty), null);
    }

    public async Task<ResultadoDaAcao> IniciarAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await servico.IniciarAsync(agendamentoId, ct);
        return Acao(r, "Atendimento iniciado", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> DevolverAEsperaAsync(Guid atendimentoId, CancellationToken ct = default) =>
        Acao(await servico.DevolverAEsperaAsync(atendimentoId, ct), "Paciente devolvido à espera");

    public Task<AtendimentoNaTela?> AtendimentoAsync(Guid atendimentoId, CancellationToken ct = default) => consultas.AtendimentoAsync(atendimentoId, ct);

    public async Task<ResultadoDaAcao> SalvarEvolucaoAsync(Guid atendimentoId, EvolucaoInformada evolucao, CancellationToken ct = default) =>
        Acao(await servico.SalvarEvolucaoAsync(atendimentoId, evolucao, ct), "Evolução salva");

    public async Task<FinalizacaoNaTela> FinalizarAsync(Guid atendimentoId, EvolucaoInformada? ultimaVersao, CancellationToken ct = default)
    {
        var r = await servico.FinalizarAsync(atendimentoId, ultimaVersao, ct);
        return r.Sucesso && r.Valor is { } f
            ? new FinalizacaoNaTela(ResultadoDaAcao.Feito(f.Frase, f.AtendimentoId, f.Cobranca?.ValorDaTabela), f)
            : new FinalizacaoNaTela(Acao(r, string.Empty), null);
    }

    public Task<MapaDoPaciente?> MapaDoPacienteAsync(Guid atendimentoId, CancellationToken ct = default) => consultas.MapaDoPacienteAsync(atendimentoId, ct);

    public async Task<ResultadoDaAcao> RegistrarResultadoAsync(Guid atendimentoId, ResultadoInformado resultado, CancellationToken ct = default)
    {
        var r = await servico.RegistrarResultadoAsync(atendimentoId, resultado, ct);
        return Acao(r, "Resultado lançado", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> AvaliarRegiaoAsync(Guid atendimentoId, AvaliacaoDaRegiao avaliacao, CancellationToken ct = default)
    {
        var r = await servico.AvaliarRegiaoAsync(atendimentoId, avaliacao, ct);
        return Acao(r, "Região avaliada", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> AdicionarAdendoAsync(Guid atendimentoId, string? texto, CancellationToken ct = default)
    {
        var r = await servico.AdicionarAdendoAsync(atendimentoId, texto, ct);
        return Acao(r, "Adendo gravado", r.Sucesso ? r.Valor : null);
    }

    public async Task<IReadOnlyList<DestinoDaCopia>> DestinosDaCopiaAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        var r = await servico.DestinosDaCopiaAsync(atendimentoId, ct);
        return r.Sucesso ? r.Valor! : [];
    }

    public async Task<ResultadoDaAcao> MarcarNoPacienteErradoAsync(Guid atendimentoId, string? motivo, Guid? copiarPara, CancellationToken ct = default) =>
        Acao(await servico.MarcarNoPacienteErradoAsync(atendimentoId, motivo, copiarPara, ct),
            copiarPara is null ? "Registro retirado deste prontuário" : "Registro retirado deste prontuário e copiado para o paciente certo");

    public async Task<ResultadoDaAcao> PrescreverAsync(Guid atendimentoId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia = false, CancellationToken ct = default)
    {
        var r = await servico.PrescreverAsync(atendimentoId, itens, orientacoes, confirmouAlergia, ct);
        return Acao(r, "Receita pronta para imprimir", r.Sucesso ? r.Valor : null);
    }

    public Task<IReadOnlyList<ModeloDePrescricaoNaTela>> ModelosAsync(CancellationToken ct = default) => consultas.ModelosAsync(ct);

    public async Task<ResultadoDaAcao> SalvarModeloAsync(Guid? modeloId, ModeloInformado modelo, CancellationToken ct = default)
    {
        var r = await servico.SalvarModeloAsync(modeloId, modelo, ct);
        return Acao(r, "Modelo salvo", r.Sucesso ? r.Valor : null);
    }

    public async Task<AtestadoEmitido> EmitirAtestadoAsync(Guid atendimentoId, AtestadoInformado atestado, CancellationToken ct = default)
    {
        var r = await servico.EmitirAtestadoAsync(atendimentoId, atestado, ct);
        return r.Sucesso && r.Valor is { } a
            ? new AtestadoEmitido(ResultadoDaAcao.Feito("Atestado pronto para imprimir", a.Id), a)
            : new AtestadoEmitido(Acao(r, string.Empty), null);
    }

    public async Task<DeclaracaoNaTela> EmitirDeclaracaoAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        var r = await servico.EmitirDeclaracaoAsync(atendimentoId, ct);
        return r.Sucesso && r.Valor is { } d
            ? new DeclaracaoNaTela(ResultadoDaAcao.Feito("Declaração pronta para imprimir"), d)
            : new DeclaracaoNaTela(Acao(r, string.Empty), null);
    }

    public async Task<ResultadoDaAcao> PedirExameAsync(Guid atendimentoId, PedidoDeExameInformado pedido, CancellationToken ct = default)
    {
        var r = await servico.PedirExameAsync(atendimentoId, pedido, ct);
        return Acao(r, "Exame pedido: a recepção encaminha", r.Sucesso ? r.Valor : null);
    }

    public Task<ResultadoDaAcao> PrescreverSemAtendimentoAsync(Guid pacienteId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia = false, CancellationToken ct = default) =>
        PrescreverSemAtendimentoAsync(pacienteId, itens, orientacoes, confirmouAlergia, null, ct);

    public async Task<ResultadoDaAcao> PrescreverSemAtendimentoAsync(Guid pacienteId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia, Guid? assinanteId, CancellationToken ct = default)
    {
        var r = await servico.PrescreverSemAtendimentoAsync(pacienteId, itens, orientacoes, confirmouAlergia, assinanteId, ct);
        return Acao(r, "Receita pronta para imprimir", r.Sucesso ? r.Valor : null);
    }

    public Task<AtestadoEmitido> EmitirAtestadoSemAtendimentoAsync(Guid pacienteId, AtestadoInformado atestado, CancellationToken ct = default) =>
        EmitirAtestadoSemAtendimentoAsync(pacienteId, atestado, null, ct);

    public async Task<AtestadoEmitido> EmitirAtestadoSemAtendimentoAsync(Guid pacienteId, AtestadoInformado atestado, Guid? assinanteId, CancellationToken ct = default)
    {
        var r = await servico.EmitirAtestadoSemAtendimentoAsync(pacienteId, atestado, assinanteId, ct);
        return r.Sucesso && r.Valor is { } a
            ? new AtestadoEmitido(ResultadoDaAcao.Feito("Atestado pronto para imprimir", a.Id), a)
            : new AtestadoEmitido(Acao(r, string.Empty), null);
    }

    public Task<ResultadoDaAcao> PedirExameSemAtendimentoAsync(Guid pacienteId, PedidoDeExameInformado pedido, CancellationToken ct = default) =>
        PedirExameSemAtendimentoAsync(pacienteId, pedido, null, ct);

    public async Task<ResultadoDaAcao> PedirExameSemAtendimentoAsync(Guid pacienteId, PedidoDeExameInformado pedido, Guid? assinanteId, CancellationToken ct = default)
    {
        var r = await servico.PedirExameSemAtendimentoAsync(pacienteId, pedido, assinanteId, ct);
        return Acao(r, "Pedido de exame pronto para imprimir", r.Sucesso ? r.Valor : null);
    }

    public Task<AtendimentoNaTela?> FolhaSemAtendimentoAsync(string documento, Guid documentoId, CancellationToken ct = default) =>
        consultas.FolhaSemAtendimentoAsync(documento, documentoId, ct);

    public Task<DocumentoImportadoNaTela?> DocumentoImportadoAsync(Guid documentoId, CancellationToken ct = default) => consultas.DocumentoImportadoAsync(documentoId, ct);

    public async Task<ResultadoDaAcao> AnexarAsync(AnexoInformado anexo, Stream conteudo, CancellationToken ct = default)
    {
        var r = await servico.AnexarAsync(anexo, conteudo, ct);
        return Acao(r, "Arquivo guardado na ficha", r.Sucesso ? r.Valor : null);
    }

    public Task<HistoricoDoPaciente?> HistoricoAsync(Guid pacienteId, CancellationToken ct = default) => consultas.HistoricoAsync(pacienteId, ct);

    public Task<IReadOnlyList<AnexoNaTela>> AnexosAsync(Guid pacienteId, CancellationToken ct = default) => consultas.AnexosAsync(pacienteId, ct);

    public Task<ArquivoDoAnexo?> AbrirAnexoAsync(Guid anexoId, CancellationToken ct = default) => consultas.AbrirAnexoAsync(anexoId, ct);

    public Task<bool> LeProntuarioAsync(CancellationToken ct = default) => consultas.LeProntuarioAsync(ct);

    public async Task<ResultadoDaAcao> SalvarResumoClinicoAsync(Guid pacienteId, ResumoClinicoInformado resumo, CancellationToken ct = default) =>
        Acao(await servico.SalvarResumoClinicoAsync(pacienteId, resumo, ct), "Resumo clínico salvo");
}
