

namespace CDML.Web.Contratos;

/// <summary>O ZIP gerado (para baixar) ou a recusa.</summary>
public sealed record ExportacaoGerada(ResultadoDaAcao Resultado, CDML.Aplicacao.Financeiro.ArquivoGerado? Arquivo);

/// <summary>Cadastros › Exportar os dados: a exportação completa em formato aberto.</summary>
public interface IExportacaoNaTela
{
    [Ligacoes.Grava]   // grava a trilha (Auditar + SalvarAsync; revisão da Qualidade do 47040b52)
    Task<ExportacaoGerada> GerarAsync(CancellationToken ct = default);
}
