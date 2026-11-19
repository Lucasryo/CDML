

namespace CDML.Web.Contratos;

/// <summary>O ZIP gerado (para baixar) ou a recusa.</summary>
public sealed record ExportacaoGerada(ResultadoDaAcao Resultado, CDML.Aplicacao.Financeiro.ArquivoGerado? Arquivo);

/// <summary>Cadastros › Exportar os dados: a exportação completa em formato aberto.</summary>
public interface IExportacaoNaTela
{
    Task<ExportacaoGerada> GerarAsync(CancellationToken ct = default);
}
