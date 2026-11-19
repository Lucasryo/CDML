using CDML.Aplicacao.Portas;

namespace CDML.Web.Contratos;

public enum TipoDeContaFinanceira
{
    ContaCorrente,
    Caixa,
    Aplicacao,
    CartaoDeCredito
}

public sealed record ContaFinanceira(Guid Id, string Nome, TipoDeContaFinanceira Tipo, string? Banco, string? Agencia, string? Numero, decimal SaldoInicial,
    DateOnly? SaldoEm, bool Ativa);

public enum TipoDeCategoria
{
    Receita,
    Despesa
}

public sealed record Categoria(Guid Id, string Nome, TipoDeCategoria Tipo, string Grupo, bool Ativa);

public sealed record CentroDeCusto(Guid Id, string Nome, bool Ativo);

public enum PapelDaContraparte
{
    Cliente,
    Fornecedor,
    ClienteEFornecedor
}

/// <summary>O tipo do cadastro, como a escolha "quem paga" / "quem deve" agrupa as opções.</summary>
public enum TipoDeCadastro
{
    Outro,
    Paciente,
    Convenio,
    Fornecedor,
    Profissional
}

/// <param name="Paciente">Cadastrado como paciente (a ficha mostra as carteirinhas dos convênios).</param>
/// <param name="Tipo">O tipo do cadastro (só leitura: na criação vale o <paramref name="Papel"/>).</param>
public sealed record Contraparte(Guid Id, string Nome, string? Documento, PapelDaContraparte Papel, string? Email, string? Telefone, string? Cidade, bool Ativa, bool Paciente = false,
    TipoDeCadastro Tipo = TipoDeCadastro.Outro);

public interface ICadastros
{
    Task<IReadOnlyList<ContaFinanceira>> ContasAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarContaAsync(ContaFinanceira conta, CancellationToken ct = default);
    Task<IReadOnlyList<Categoria>> CategoriasAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarCategoriaAsync(Categoria categoria, CancellationToken ct = default);
    /// <summary>B43: cria o plano de contas e as formas de pagamento de partida (não duplica). Financeiro.Configurar.</summary>
    Task<ResultadoDaAcao> CarregarPlanoInicialAsync(CancellationToken ct = default);
    Task<IReadOnlyList<CentroDeCusto>> CentrosAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarCentroAsync(CentroDeCusto centro, CancellationToken ct = default);
    Task<IReadOnlyList<Contraparte>> ContrapartesAsync(string busca, CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarContraparteAsync(Contraparte contraparte, CancellationToken ct = default);
    /// <summary>Consulta pública de CNPJ (porta IConsultaDeCnpj). Só preenche: a pessoa confere antes de salvar.</summary>
    Task<RespostaDeCnpj> ConsultarCnpjAsync(string cnpj, CancellationToken ct = default);
}
