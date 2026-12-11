using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>O balcão sobre IServicoDoBalcao: só tradução (o nome do campo do motor vira o da tela). Nenhuma frase daqui diz esperado ou diferença.</summary>
public sealed class BalcaoSobreOMotor(IServicoDoBalcao servico) : IBalcaoNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["valor"] = "Valor", ["desconto"] = "Desconto", ["motivo"] = "Motivo", ["formas"] = "Formas", ["dinheiro"] = "Dinheiro", ["pix"] = "Pix",
        ["debito"] = "Debito", ["credito"] = "Credito", ["entregue"] = "Entregue", ["parcelas"] = "Parcelas", ["autorizacao"] = "Autorizacao",
        ["pixConferido"] = "PixConferido", ["gaveta"] = "Gaveta", ["contado"] = "Contado", ["observacao"] = "Observacao",
        ["especialidade"] = "Especialidade", ["avisoDoPacote"] = "AvisoDoPacote", ["tipoDeAtendimento"] = "TipoDeAtendimento", ["forma"] = "Forma",
        ["divisao"] = "Divisao",
    };

    public Task<CobrancaNoBalcao?> CobrancaAsync(Guid agendamentoId, CancellationToken ct = default) => servico.CobrancaAsync(agendamentoId, ct);

    public async Task<PixNaTela> PixAsync(Guid agendamentoId, decimal valor, CancellationToken ct = default)
    {
        var r = await servico.PixAsync(agendamentoId, valor, ct);
        return new(DaRecepcao.Traduzir(r, "PIX gerado.", Campos), r.Sucesso ? r.Valor : null);
    }

    public async Task<RecebimentoNaTela> ReceberAsync(PagamentoNoBalcao pagamento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pagamento);
        if (Traducao.Faltando((pagamento.Formas.Count == 0, "Formas", "Escolha como o paciente pagou.")) is { } falta) return new(falta, null);
        var r = await servico.ReceberAsync(pagamento, ct);
        var feito = r.Valor is { } c ? $"Recebido: {Formato.Dinheiro(c.Total)}. Comprovante {c.NumeroFormatado}." : "Recebido.";
        return new(DaRecepcao.Traduzir(r, feito, Campos, r.Valor?.RecebimentoId), r.Sucesso ? r.Valor : null);
    }

    public Task<ComprovanteDoBalcao?> ComprovanteAsync(Guid recebimentoId, CancellationToken ct = default) => servico.ComprovanteAsync(recebimentoId, ct);

    public Task<TurnoNoBalcao> TurnoAsync(CancellationToken ct = default) => servico.TurnoAsync(ct);

    public async Task<ResultadoDaAcao> AbrirCaixaAsync(Guid? gavetaId, decimal? contado, CancellationToken ct = default)
    {
        if (Traducao.Faltando((contado is not >= 0, "Contado", "Conte o troco da gaveta e informe o valor (pode ser 0,00).")) is { } falta) return falta;
        return DaRecepcao.Traduzir(await servico.AbrirCaixaAsync(gavetaId, contado!.Value, ct), "Caixa aberto. Bom trabalho!", Campos);
    }

    public async Task<ResultadoDaAcao> FecharCaixaAsync(decimal? dinheiro, decimal? pix, decimal? debito, decimal? credito, CancellationToken ct = default)
    {
        if (Traducao.Faltando((dinheiro is null, "Dinheiro", "Conte o dinheiro da gaveta (pode ser 0,00)."), (pix is null, "Pix", "Some os PIX recebidos (pode ser 0,00)."),
                (debito is null, "Debito", "Some os comprovantes de débito da maquininha (pode ser 0,00)."),
                (credito is null, "Credito", "Some os comprovantes de crédito da maquininha (pode ser 0,00).")) is { } falta) return falta;
        return DaRecepcao.Traduzir(await servico.FecharCaixaAsync(new ContagemDoCaixa(dinheiro!.Value, pix!.Value, debito!.Value, credito!.Value), ct),
            "Caixa fechado. A sua contagem foi para o financeiro conferir.", Campos);
    }

    public async Task<ResultadoDaAcao> PedirEstornoAsync(Guid recebimentoId, string? motivo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.PedirEstornoAsync(recebimentoId, motivo, ct), "Devolução pedida. O financeiro foi avisado e faz a devolução.", Campos, recebimentoId);

    public Task<ConferenciaDoBalcao> ConferenciaAsync(CancellationToken ct = default) => servico.ConferenciaAsync(ct);

    public async Task<ResultadoDaAcao> ConferirFechamentoAsync(Guid sessaoId, string? observacao, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.ConferirFechamentoAsync(sessaoId, observacao, ct), "Fechamento conferido.", Campos, sessaoId);

    public async Task<ResultadoDaAcao> EstornarAsync(Guid recebimentoId, string? motivo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.EstornarAsync(recebimentoId, motivo, ct), "Recebimento devolvido. A conta do atendimento voltou a ficar em aberto.", Campos, recebimentoId);

    public Task<DivisaoDoRecebimento?> DivisaoAsync(Guid recebimentoId, CancellationToken ct = default) => servico.DivisaoAsync(recebimentoId, ct);

    public async Task<ResultadoDaAcao> CorrigirDivisaoAsync(Guid recebimentoId, IReadOnlyList<ValorNaForma> vista, IReadOnlyList<ValorNaForma> certa, string? motivo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.CorrigirDivisaoAsync(new DivisaoCorrigida(recebimentoId, vista, certa, motivo), ct),
            "Divisão corrigida. O comprovante continua o mesmo.", Campos, recebimentoId);

    public Task<DevolucaoPossivel?> DevolucaoPossivelAsync(Guid recebimentoId, CancellationToken ct = default) => servico.DevolucaoPossivelAsync(recebimentoId, ct);

    public async Task<ResultadoDaAcao> DevolverParteAsync(Guid recebimentoId, decimal? valor, FormaNoBalcao? forma, string? motivo, Guid chave, CancellationToken ct = default)
    {
        if (Traducao.Faltando((valor is not > 0, "Valor", "Diga quanto devolver."), (forma is null, "Forma", "Escolha em que forma o dinheiro volta.")) is { } falta) return falta;
        var r = await servico.DevolverParteAsync(new DevolucaoParcial(recebimentoId, valor!.Value, forma!.Value, motivo, chave), ct);
        var feito = r.Sucesso ? $"Devolvido {Formato.Dinheiro(valor.Value)} em {RegrasDoBalcao.Nome(forma.Value)}. O comprovante vale agora {Formato.Dinheiro(r.Valor)}." : "Devolvido.";
        return DaRecepcao.Traduzir(r, feito, Campos, recebimentoId);
    }

    public async Task<ResultadoDaAcao> DesfazerDevolucaoAsync(Guid devolucaoId, string? motivo, CancellationToken ct = default)
    {
        var r = await servico.DesfazerDevolucaoAsync(devolucaoId, motivo, ct);
        var feito = r.Sucesso ? $"Devolução desfeita. O comprovante vale {Formato.Dinheiro(r.Valor)}." : "Devolução desfeita.";
        return DaRecepcao.Traduzir(r, feito, Campos, devolucaoId);
    }

    public async Task<ResultadoDaAcao> TrocarFormaAsync(Guid recebimentoId, FormaNoBalcao de, FormaNoBalcao? para, string? motivo, CancellationToken ct = default)
    {
        if (Traducao.Faltando((para is null, "Forma", "Escolha a forma certa.")) is { } falta) return falta;
        var r = await servico.TrocarFormaAsync(new TrocaDeForma(recebimentoId, de, para!.Value, motivo), ct);
        return DaRecepcao.Traduzir(r, $"Forma trocada de {RegrasDoBalcao.Nome(de)} para {RegrasDoBalcao.Nome(para.Value)}. O comprovante e o valor continuam os mesmos.", Campos, recebimentoId);
    }
}

/// <summary>A tabela do particular sobre IServicoDaTabelaDoParticular: só tradução.</summary>
public sealed class TabelaDoParticularSobreOMotor(IServicoDaTabelaDoParticular servico) : ITabelaDoParticularNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["tipo"] = "Tipo", ["codigo"] = "Codigo", ["profissional"] = "Profissional", ["descricao"] = "Descricao", ["valor"] = "Valor", ["vigenteDe"] = "VigenteDe",
        ["vigenteAte"] = "VigenteAte", ["contaDoPix"] = "ContaDoPix", ["contaDosCartoes"] = "ContaDosCartoes", ["categoria"] = "Categoria",
        // v90: o erro da especialidade e do exame fica junto do campo (antes caía no aviso do topo do pop-out).
        ["especialidade"] = "Especialidade", ["tipoDeAtendimento"] = "TipoDeAtendimento", ["forma"] = "Forma", ["convenio"] = "Convenio",
    };

    public Task<TabelaDoParticularNaTela> LerAsync(CancellationToken ct = default) => servico.LerAsync(ct);

    public Task<TabelaDoParticularNaTela> LerAsync(Guid? convenioId, CancellationToken ct = default) => servico.LerAsync(convenioId, ct);

    public Task<ResultadoDaAcao> IncluirPrecoAsync(TipoDeAgendamento? tipo, string? codigo, Guid? profissionalId, string? descricao, decimal? valor, DateOnly? vigenteDe,
        string? especialidade = null, Guid? tipoDeAtendimentoId = null, CancellationToken ct = default) =>
        IncluirPrecoAsync(tipo, codigo, profissionalId, descricao, valor, vigenteDe, especialidade, tipoDeAtendimentoId, null, ct);

    public async Task<ResultadoDaAcao> IncluirPrecoAsync(TipoDeAgendamento? tipo, string? codigo, Guid? profissionalId, string? descricao, decimal? valor, DateOnly? vigenteDe,
        string? especialidade, Guid? tipoDeAtendimentoId, Guid? convenioId, CancellationToken ct = default)
    {
        if (Traducao.Faltando((tipo is null, "Tipo", "Escolha o tipo de atendimento."), (string.IsNullOrWhiteSpace(descricao), "Descricao", "Descreva como sai no recibo."),
                (valor is not > 0, "Valor", "Informe o preço."), (vigenteDe is null, "VigenteDe", "Informe desde quando o preço vale.")) is { } falta) return falta;
        var r = await servico.IncluirPrecoAsync(new NovoPrecoDoParticular(tipo!.Value, codigo, profissionalId, descricao!, valor!.Value, vigenteDe!.Value,
            string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim(), tipoDeAtendimentoId, convenioId), ct);
        return DaRecepcao.Traduzir(r, $"Preço incluído: {Formato.Dinheiro(valor.Value)} a partir de {Formato.Data(vigenteDe.Value)}.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> EncerrarPrecoAsync(Guid precoId, DateOnly? ultimoDia, CancellationToken ct = default)
    {
        if (Traducao.Faltando((ultimoDia is null, "VigenteAte", "Informe o último dia em que o preço vale.")) is { } falta) return falta;
        return DaRecepcao.Traduzir(await servico.EncerrarPrecoAsync(precoId, ultimoDia!.Value, ct), $"O preço vale até {Formato.Data(ultimoDia.Value)}.", Campos, precoId);
    }

    public async Task<ResultadoDaAcao> DefinirContasAsync(Guid? contaDoPix, Guid? contaDosCartoes, Guid? categoriaDaReceita, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.DefinirContasAsync(contaDoPix, contaDosCartoes, categoriaDaReceita, ct), "Contas do balcão salvas.", Campos);

    public async Task<ResultadoDaAcao> DefinirAvisoDoPacoteAsync(int? sessoes, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.DefinirAvisoDoPacoteAsync(sessoes, ct),
            sessoes is { } n ? $"O pacote avisa quando restarem {n} sessões." : "O pacote avisa quando restarem 2 sessões (o padrão).", Campos);
}
