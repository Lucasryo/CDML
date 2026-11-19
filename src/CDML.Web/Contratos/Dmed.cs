using CDML.Aplicacao.Financeiro.Dmed;
using CDML.Dominio.Financeiro;

namespace CDML.Web.Contratos;

/// <summary>O arquivo gerado (para baixar) ou a recusa, com a frase junto do campo.</summary>
public sealed record DmedGerada(ResultadoDaAcao Resultado, ArquivoDaDmed? Arquivo);

/// <summary>Financeiro › DMED: a conferência do ano e o arquivo para o contador. Nada é transmitido.</summary>
public interface IDmedNaTela
{
    Task<ConferenciaDaDmed> ConferirAsync(int ano, CancellationToken ct = default);

    /// <summary>Campos: Cnpj, NomeEmpresarial, CpfResponsavel, Cnes, CpfPreenchedor, NomePreenchedor, Ddd, Telefone, Ano.</summary>
    Task<DmedGerada> GerarAsync(int ano, DeclaranteDaDmed declarante, CancellationToken ct = default);
}
