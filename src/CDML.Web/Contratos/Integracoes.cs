namespace CDML.Web.Contratos;

public sealed record ChavePixDaClinica(string? Chave, string? NomeDoRecebedor, string? Cidade);

public enum TipoDeFeriado
{
    Nacional,
    Estadual,
    Municipal
}

/// <summary>Um feriado na lista. Nacional vem da lista oficial e não se remove (Id nulo); estadual e municipal são cadastro da clínica.</summary>
public sealed record FeriadoNaTela(Guid? Id, DateOnly Data, string Nome, TipoDeFeriado Tipo);

/// <summary>
/// Dados da clínica usados no menu, nos recibos e nas mensagens. Sem razão social, CNPJ e endereço, nenhuma mensagem de
/// cobrança sai ao paciente (CDC art. 42-A). O logotipo, até chegar o arquivo original, é o monograma. O CNES vai no lote TISS:
/// sem ele, nenhum lote de guias é gerado.
/// </summary>
public sealed record DadosDaClinica(string? RazaoSocial, string? NomeDeExibicao, string? Cnpj, string? Endereco, string? Telefone, string? Cnes = null,
    string? Cidade = null, string? Uf = null);

/// <param name="LimiteDeAprovacao">TOP 5 item 1 (v117): contas a pagar acima deste valor pedem aprovação antes de pagar; nulo = sem aprovação.</param>
public sealed record ConfiguracoesDeIntegracao(ChavePixDaClinica Pix, IReadOnlyList<FeriadoNaTela> Feriados, DadosDaClinica Clinica, decimal? LimiteDeAprovacao = null);

public interface IIntegracoesDaClinica
{
    Task<ConfiguracoesDeIntegracao> LerAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarPixAsync(ChavePixDaClinica pix, CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarClinicaAsync(DadosDaClinica clinica, CancellationToken ct = default);
    /// <summary>TOP 5 item 1 (v117): a alçada de aprovação das contas a pagar; nulo ou zero desliga.</summary>
    Task<ResultadoDaAcao> SalvarAlcadaAsync(decimal? limite, CancellationToken ct = default);
    /// <summary>Feriado estadual ou municipal da clínica (nacional não se cadastra).</summary>
    Task<ResultadoDaAcao> AdicionarFeriadoAsync(DateOnly? data, string? nome, TipoDeFeriado? tipo, CancellationToken ct = default);
    Task<ResultadoDaAcao> RemoverFeriadoAsync(Guid id, CancellationToken ct = default);
}
