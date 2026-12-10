using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

// O pagamento no balcão na tela (docs/decisoes/pagamento-no-balcao.md). As formas de leitura são as do motor
// (CDML.Aplicacao.Recepcao): o que a recepção lê tem só o valor DESTA cobrança e os recebimentos que ELA fez hoje; o que tem
// esperado e diferença (a conferência) só o financeiro lê. As ações devolvem ResultadoDaAcao: recusado = nada gravado, com a
// frase junto do campo. A regra mora no motor (RegrasDoBalcao, ServicoDoBalcao); a ligação só traduz.

/// <summary>O recebimento feito (o comprovante) ou a recusa, com nada gravado.</summary>
public sealed record RecebimentoNaTela(ResultadoDaAcao Resultado, ComprovanteDoBalcao? Comprovante);

/// <summary>O PIX do valor (QR e copia e cola) ou a frase de por que não há QR.</summary>
public sealed record PixNaTela(ResultadoDaAcao Resultado, PixDoBalcao? Pix);

/// <summary>O balcão: receber, o caixa da recepção (abrir e fechar às cegas), os recebimentos dela hoje; e a conferência do financeiro.</summary>
public interface IBalcaoNaTela
{
    Task<CobrancaNoBalcao?> CobrancaAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<PixNaTela> PixAsync(Guid agendamentoId, decimal valor, CancellationToken ct = default);

    /// <summary>
    /// Campos: Valor, Desconto, Motivo, Formas, Dinheiro, Pix, Debito, Credito, Entregue, Parcelas, Autorizacao, PixConferido.
    /// A mesma chave (gerada ao abrir o formulário) nunca lança duas vezes.
    /// </summary>
    [Ligacoes.Grava]   // grava o recebimento e devolve o recibo (GravacoesDosContratosTests)
    Task<RecebimentoNaTela> ReceberAsync(PagamentoNoBalcao pagamento, CancellationToken ct = default);

    Task<ComprovanteDoBalcao?> ComprovanteAsync(Guid recebimentoId, CancellationToken ct = default);

    Task<TurnoNoBalcao> TurnoAsync(CancellationToken ct = default);

    /// <summary>Campos: Gaveta, Contado. Nunca diz o esperado.</summary>
    Task<ResultadoDaAcao> AbrirCaixaAsync(Guid? gavetaId, decimal? contado, CancellationToken ct = default);

    /// <summary>Campos: Dinheiro, Pix, Debito, Credito. A resposta nunca diz o esperado nem a diferença.</summary>
    Task<ResultadoDaAcao> FecharCaixaAsync(decimal? dinheiro, decimal? pix, decimal? debito, decimal? credito, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> PedirEstornoAsync(Guid recebimentoId, string? motivo, CancellationToken ct = default);

    Task<ConferenciaDoBalcao> ConferenciaAsync(CancellationToken ct = default);

    /// <summary>Campo: Observacao.</summary>
    Task<ResultadoDaAcao> ConferirFechamentoAsync(Guid sessaoId, string? observacao, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> EstornarAsync(Guid recebimentoId, string? motivo, CancellationToken ct = default);

    /// <summary>v106: quanto do comprovante ainda se pode devolver e em quais formas; nulo quando não existe.</summary>
    Task<DevolucaoPossivel?> DevolucaoPossivelAsync(Guid recebimentoId, CancellationToken ct = default);

    /// <summary>v106: devolve parte do comprovante. Campos: Valor, Forma, Motivo. A mesma chave nunca devolve duas vezes.</summary>
    Task<ResultadoDaAcao> DevolverParteAsync(Guid recebimentoId, decimal? valor, FormaNoBalcao? forma, string? motivo, Guid chave, CancellationToken ct = default);

    /// <summary>v118 (A9): desfaz uma devolução de parte, com motivo.</summary>
    Task<ResultadoDaAcao> DesfazerDevolucaoAsync(Guid devolucaoId, string? motivo, CancellationToken ct = default);

    /// <summary>v112: troca a forma de pagamento do recebimento sem devolver nem receber de novo. Campos: Forma, Motivo.</summary>
    Task<ResultadoDaAcao> TrocarFormaAsync(Guid recebimentoId, FormaNoBalcao de, FormaNoBalcao? para, string? motivo, CancellationToken ct = default);

    /// <summary>v118: a divisão atual do comprovante; nulo quando não existe.</summary>
    Task<DivisaoDoRecebimento?> DivisaoAsync(Guid recebimentoId, CancellationToken ct = default);

    /// <summary>v118: quanto foi pago em cada forma (o total não muda). Campos: Divisao, Motivo.</summary>
    Task<ResultadoDaAcao> CorrigirDivisaoAsync(Guid recebimentoId, IReadOnlyList<ValorNaForma> vista, IReadOnlyList<ValorNaForma> certa, string? motivo, CancellationToken ct = default);
}

/// <summary>A tabela do particular e as contas do balcão (financeiro).</summary>
public interface ITabelaDoParticularNaTela
{
    Task<TabelaDoParticularNaTela> LerAsync(CancellationToken ct = default);

    /// <summary>
    /// Campos: Tipo, Codigo, Profissional, Descricao, Valor, VigenteDe, Especialidade, TipoDeAtendimento. A especialidade e o tipo de
    /// atendimento (dono, 24/11/2026) são opcionais: preenchidos, o preço vale só para eles.
    /// </summary>
    Task<ResultadoDaAcao> IncluirPrecoAsync(TipoDeAgendamento? tipo, string? codigo, Guid? profissionalId, string? descricao, decimal? valor, DateOnly? vigenteDe,
        string? especialidade = null, Guid? tipoDeAtendimentoId = null, CancellationToken ct = default);

    /// <summary>v91: a tabela de um convênio (preço por especialidade, exame ou sessão); nulo: a do particular.</summary>
    Task<TabelaDoParticularNaTela> LerAsync(Guid? convenioId, CancellationToken ct = default) =>
        convenioId is null ? LerAsync(ct) : throw new NotSupportedException("Tabela de convênio sem motor.");

    /// <summary>v91: o mesmo "Novo preço", na tabela do convênio (Campo: Convenio).</summary>
    Task<ResultadoDaAcao> IncluirPrecoAsync(TipoDeAgendamento? tipo, string? codigo, Guid? profissionalId, string? descricao, decimal? valor, DateOnly? vigenteDe,
        string? especialidade, Guid? tipoDeAtendimentoId, Guid? convenioId, CancellationToken ct = default) =>
        convenioId is null ? IncluirPrecoAsync(tipo, codigo, profissionalId, descricao, valor, vigenteDe, especialidade, tipoDeAtendimentoId, ct)
            : throw new NotSupportedException("Tabela de convênio sem motor.");

    /// <summary>Campo: VigenteAte.</summary>
    Task<ResultadoDaAcao> EncerrarPrecoAsync(Guid precoId, DateOnly? ultimoDia, CancellationToken ct = default);

    /// <summary>Campos: ContaDoPix, ContaDosCartoes, Categoria.</summary>
    Task<ResultadoDaAcao> DefinirContasAsync(Guid? contaDoPix, Guid? contaDosCartoes, Guid? categoriaDaReceita, CancellationToken ct = default);

    /// <summary>Campo: AvisoDoPacote. Em branco volta ao padrão (2 sessões).</summary>
    Task<ResultadoDaAcao> DefinirAvisoDoPacoteAsync(int? sessoes, CancellationToken ct = default);
}
