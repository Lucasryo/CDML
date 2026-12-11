using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Financeiro.Notas;
using CDML.Dominio.Financeiro;

namespace CDML.Web.Contratos;

// Rodada v84: contas a pagar e a receber simples e as notas fiscais (importar com prévia, exportar). Os nomes foram combinados com o
// Design (Shared/CDML/rodada-v84/CONTRATOS.md). As leituras são as do motor; as ações devolvem ResultadoDaAcao, com os campos
// "Quem", "Valor", "Vencimento", "Categoria", "Parcelas", "Arquivos".

public interface IContasSimplesNaTela
{
    Task<ListaDasContas> ListarAsync(FiltroDasContas filtro, CancellationToken ct = default);

    Task<SugestaoDaConta> SugerirAsync(NaturezaDoTitulo natureza, Guid? quemId, CancellationToken ct = default);

    /// <summary>A conta a pagar com o mesmo fornecedor, valor e vencimento; nulo se não há.</summary>
    Task<ContaParecida?> ParecidaAsync(Guid quemId, decimal valor, DateOnly vencimento, CancellationToken ct = default);

    /// <summary>Id = o título criado.</summary>
    Task<ResultadoDaAcao> CriarAsync(ContaNova conta, CancellationToken ct = default);

    /// <summary>Id = o movimento (para o Desfazer). No receber, <paramref name="formaId"/> é obrigatória (a tela pergunta "Como pagou?").
    /// Sem <paramref name="data"/> vale hoje; sem <paramref name="valor"/>, o saldo.</summary>
    Task<ResultadoDaAcao> PagarAsync(Guid parcelaId, Guid chave, Guid? formaId = null, DateOnly? data = null, decimal? valor = null, CancellationToken ct = default);

    /// <summary>No recebimento o motivo é obrigatório.</summary>
    Task<ResultadoDaAcao> DesfazerAsync(Guid movimentoId, string? motivo = null, CancellationToken ct = default);

    /// <summary>As formas para onde o recebimento pode ir, ou a frase que diz por que não pode.</summary>
    Task<TrocaNaConta> FormasParaTrocarAsync(Guid movimentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> TrocarFormaAsync(Guid movimentoId, Guid? formaId, string? motivo, CancellationToken ct = default);
}

public sealed record PreviaDasNotasNaTela(ResultadoDaAcao Resultado, CDML.Aplicacao.Financeiro.Notas.PreviaDaImportacao? Previa);

public sealed record ExportacaoNaTela(ResultadoDaAcao Resultado, ArquivoGerado? Arquivo);

public interface INotasFiscaisNaTela
{
    Task<PreviaDasNotasNaTela> PreverAsync(IReadOnlyList<ArquivoEnviado> arquivos, CancellationToken ct = default);

    /// <summary>A mensagem diz quantas entraram ("3 notas importadas; 1 já estava importada.").</summary>
    Task<ResultadoDaAcao> ImportarAsync(IReadOnlyList<ArquivoEnviado> arquivos, IReadOnlyList<EscolhaDaNota>? escolhas, CancellationToken ct = default);

    Task<IReadOnlyList<NotaDaConta>> DaContaAsync(Guid tituloId, CancellationToken ct = default);

    Task<ExportacaoNaTela> ExportarAsync(ExportacaoDeNotas pedido, CancellationToken ct = default);

    /// <summary>O XML ou o PDF anexado (o download pelo circuito, com cdml.baixar). Nulo se não existe ou não pode ver.</summary>
    Task<ArquivoGerado?> BaixarAsync(Guid anexoId, CancellationToken ct = default);
}
