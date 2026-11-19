using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;

namespace CDML.Aplicacao.Cadastros;

// ───────────── Formulários (o que a tela manda) ─────────────

/// <summary>Formulário de contraparte. Documento aceita CPF ou CNPJ (inclusive alfanumérico), com ou sem máscara.</summary>
public sealed record DadosDaContraparte(
    TipoDeContraparte Tipo,
    string Nome,
    string? NomeFantasia,
    string? Documento,
    string? Email,
    string? Telefone,
    string? Endereco,
    string? Observacao,
    int? PrazoDeRecebimentoEmDias);

/// <summary>Consentimento de comunicação (régua de cobrança, recibo). Com algum canal, a origem é obrigatória.</summary>
public sealed record ConsentimentoInformado(bool Email, bool WhatsApp, bool Sms, string? Origem);

public sealed record DadosDaContaFinanceira(
    string Nome,
    TipoDeContaFinanceira Tipo,
    string? Banco,
    string? Agencia,
    string? Numero,
    decimal SaldoInicial,
    DateOnly DataDoSaldoInicial,
    int? DiaDeVencimentoDaFatura);

/// <summary>Código vazio: o motor gera (próximo número dentro do grupo, como "7.05"; grupo novo, "10").</summary>
public sealed record DadosDaCategoria(string Codigo, string Nome, NaturezaDaCategoria Natureza, Guid? PaiId, bool AceitaLancamento);

/// <summary>Código vazio: o motor gera ("CC01", "CC02"…). Ao alterar, código vazio mantém o atual.</summary>
public sealed record DadosDoCentroDeCusto(string Codigo, string Nome);

public sealed record DadosDaFormaDePagamento(string Nome, TipoDeFormaDePagamento Tipo);

public sealed record FiltroDeContrapartes(string? Busca = null, TipoDeContraparte? Tipo = null, bool IncluirInativas = false, int Pagina = 1, int TamanhoDaPagina = 25);

// ───────────── Leituras (o que a tela mostra) ─────────────

public sealed record ItemDeContraparte(
    Guid Id,
    TipoDeContraparte Tipo,
    string Nome,
    string? NomeFantasia,
    string? DocumentoFormatado,
    string? Email,
    string? Telefone,
    bool Ativa,
    bool ConsenteEmail,
    bool ConsenteWhatsApp,
    bool ConsenteSms);

public sealed record DetalheDaContraparte(
    Guid Id,
    TipoDeContraparte Tipo,
    string Nome,
    string? NomeFantasia,
    TipoDeDocumento? TipoDeDocumento,
    string? DocumentoFormatado,
    string? Email,
    string? Telefone,
    string? Endereco,
    string? Observacao,
    int? PrazoDeRecebimentoEmDias,
    bool ConsenteEmail,
    bool ConsenteWhatsApp,
    bool ConsenteSms,
    string? OrigemDoConsentimento,
    DateTimeOffset? ConsentimentoRegistradoEm,
    string? ConsentimentoRegistradoPor,
    bool Ativa,
    DateTimeOffset CriadaEm);

/// <summary>Conta financeira com o saldo de hoje (saldo inicial + movimentos até hoje).</summary>
public sealed record ItemDeContaFinanceira(
    Guid Id,
    string Nome,
    TipoDeContaFinanceira Tipo,
    string? Banco,
    string? Agencia,
    string? Numero,
    decimal SaldoInicial,
    DateOnly DataDoSaldoInicial,
    decimal SaldoAtual,
    int? DiaDeVencimentoDaFatura,
    bool Ativa);

/// <summary>Plano de contas achatado, na ordem do código; a árvore se monta por <see cref="PaiId"/> e <see cref="Nivel"/> (1 = grupo).</summary>
public sealed record NoDoPlanoDeContas(
    Guid Id,
    string Codigo,
    string Nome,
    NaturezaDaCategoria Natureza,
    Guid? PaiId,
    int Nivel,
    bool AceitaLancamento,
    PapelDaCategoria Papel,
    bool Ativa);

public sealed record ItemDeCentroDeCusto(Guid Id, string Codigo, string Nome, bool Ativo);

public sealed record ItemDeFormaDePagamento(Guid Id, string Nome, TipoDeFormaDePagamento Tipo, bool Ativa);

// ───────────── Serviços ─────────────

/// <summary>Cadastro de contrapartes: paciente, convênio, fornecedor, profissional, outro.</summary>
public interface IServicoDeContrapartes
{
    Task<Resultado<Guid>> CriarAsync(DadosDaContraparte dados, CancellationToken ct = default);

    Task<Resultado> AlterarAsync(Guid id, DadosDaContraparte dados, CancellationToken ct = default);

    Task<Resultado> RegistrarConsentimentoAsync(Guid id, ConsentimentoInformado consentimento, CancellationToken ct = default);

    /// <summary>Desativar tira das listas de escolha; nada do passado muda.</summary>
    Task<Resultado> DefinirAtivaAsync(Guid id, bool ativa, CancellationToken ct = default);

    Task<Pagina<ItemDeContraparte>> ListarAsync(FiltroDeContrapartes filtro, CancellationToken ct = default);

    Task<DetalheDaContraparte?> ObterAsync(Guid id, CancellationToken ct = default);

    /// <summary>Para o campo "Credor"/"Devedor" com busca: só ativas, até 20.</summary>
    Task<IReadOnlyList<OpcaoDeLista>> BuscarOpcoesAsync(string? texto, TipoDeContraparte? tipo, CancellationToken ct = default);
}

/// <summary>Contas financeiras, plano de contas, centros de custo e formas de pagamento.</summary>
public interface IServicoDeCadastrosFinanceiros
{
    Task<Resultado<Guid>> CriarContaAsync(DadosDaContaFinanceira dados, CancellationToken ct = default);

    /// <summary>Saldo inicial só muda enquanto a conta não tem movimento; depois disso, a correção é um ajuste.</summary>
    Task<Resultado> AlterarContaAsync(Guid id, DadosDaContaFinanceira dados, CancellationToken ct = default);

    Task<Resultado> DefinirContaAtivaAsync(Guid id, bool ativa, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeContaFinanceira>> ListarContasAsync(bool incluirInativas = false, CancellationToken ct = default);

    /// <summary>Cria o plano de contas e as formas de pagamento de partida. Rodar de novo não duplica (devolve quantos criou).</summary>
    Task<Resultado<int>> CriarPlanoInicialAsync(CancellationToken ct = default);

    Task<Resultado<Guid>> CriarCategoriaAsync(DadosDaCategoria dados, CancellationToken ct = default);

    /// <summary>
    /// Categoria nova (que recebe lançamento) sob o grupo de nome <paramref name="nomeDoGrupo"/> e da mesma natureza. Sem esse
    /// grupo no plano, ele nasce junto, na raiz, no MESMO salvamento (B43: o plano vazio não deixava criar nada). Financeiro.Configurar.
    /// </summary>
    Task<Resultado<Guid>> CriarCategoriaNoGrupoAsync(string nomeDoGrupo, string nome, NaturezaDaCategoria natureza, CancellationToken ct = default);

    Task<Resultado> AlterarCategoriaAsync(Guid id, string codigo, string nome, CancellationToken ct = default);

    Task<Resultado> DefinirCategoriaAtivaAsync(Guid id, bool ativa, CancellationToken ct = default);

    Task<IReadOnlyList<NoDoPlanoDeContas>> ListarPlanoDeContasAsync(bool incluirInativas = false, CancellationToken ct = default);

    Task<Resultado<Guid>> CriarCentroDeCustoAsync(DadosDoCentroDeCusto dados, CancellationToken ct = default);

    Task<Resultado> AlterarCentroDeCustoAsync(Guid id, DadosDoCentroDeCusto dados, CancellationToken ct = default);

    Task<Resultado> DefinirCentroDeCustoAtivoAsync(Guid id, bool ativo, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeCentroDeCusto>> ListarCentrosDeCustoAsync(bool incluirInativos = false, CancellationToken ct = default);

    Task<Resultado<Guid>> CriarFormaDePagamentoAsync(DadosDaFormaDePagamento dados, CancellationToken ct = default);

    Task<Resultado> DefinirFormaDePagamentoAtivaAsync(Guid id, bool ativa, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeFormaDePagamento>> ListarFormasDePagamentoAsync(bool incluirInativas = false, CancellationToken ct = default);
}
