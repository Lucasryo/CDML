namespace CDML.Aplicacao.Financeiro.Dados;

/// <summary>
/// Acesso aos dados do financeiro e dos cadastros para os casos de uso. A implementação (EF Core,
/// PostgreSQL) mora em Infraestrutura/Persistencia/Financeiro; aqui só se monta a consulta
/// (<see cref="IQueryable{T}"/>) e se pede para executar. Um caso de uso = um <see cref="SalvarAsync"/>:
/// o ato e a trilha de auditoria entram juntos ou nenhum entra.
/// </summary>
public interface IDadosDoFinanceiro
{
    /// <summary>Consulta com rastreamento: o que for alterado nas entidades devolvidas é gravado no próximo salvar.</summary>
    IQueryable<T> Consultar<T>()
        where T : class;

    /// <summary>Consulta só de leitura (mais leve): para listas, painel e relatórios.</summary>
    IQueryable<T> Ler<T>()
        where T : class;

    void Adicionar<T>(T entidade)
        where T : class;

    /// <summary>
    /// v109: o que foi <see cref="Adicionar"/> neste ato e ainda não foi salvo. As consultas vão ao banco e não o enxergam: a regra
    /// que não pode lançar duas vezes no mesmo salvar (a conta do atendimento, chave única) confere aqui também.
    /// </summary>
    IReadOnlyList<T> Pendentes<T>()
        where T : class;

    /// <summary>
    /// Apaga um registro de cadastro sem efeito financeiro (feriado local). Lançamento financeiro
    /// nunca passa por aqui: corrige-se com estorno.
    /// </summary>
    void Remover<T>(T entidade)
        where T : class;

    Task<List<T>> ListarAsync<T>(IQueryable<T> consulta, CancellationToken ct = default);

    Task<T?> PrimeiroAsync<T>(IQueryable<T> consulta, CancellationToken ct = default);

    Task<int> ContarAsync<T>(IQueryable<T> consulta, CancellationToken ct = default);

    Task<bool> ExisteAsync<T>(IQueryable<T> consulta, CancellationToken ct = default);

    Task<decimal> SomarAsync(IQueryable<decimal> consulta, CancellationToken ct = default);

    /// <summary>
    /// Grava tudo numa transação. Chave repetida vira <see cref="RegistroRepetidoException"/>;
    /// gravação concorrente na mesma linha vira <see cref="GravacaoConcorrenteException"/>.
    /// </summary>
    Task SalvarAsync(CancellationToken ct = default);

    /// <summary>Esquece o que foi carregado e alterado sem salvar (depois de uma falha, antes de tentar de novo).</summary>
    void Descartar();

    /// <summary>v117: o horário da clínica e a configuração do balcão guardados no circuito (<see cref="LeiturasDaClinica"/>); sem ele, lê sempre.</summary>
    LeiturasDaClinica? Leituras => null;
}

/// <summary>O banco recusou por chave única repetida (duplo clique, mesma linha de extrato, mesma competência da recorrência).</summary>
public sealed class RegistroRepetidoException : Exception
{
    public RegistroRepetidoException()
    {
    }

    public RegistroRepetidoException(string message)
        : base(message)
    {
    }

    public RegistroRepetidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public RegistroRepetidoException(string message, string? indice, Exception innerException)
        : base(message, innerException)
    {
        Indice = indice;
    }

    /// <summary>Nome do índice único que recusou, quando o banco informa.</summary>
    public string? Indice { get; }
}

/// <summary>Outra pessoa alterou o mesmo registro entre a leitura e a gravação.</summary>
public sealed class GravacaoConcorrenteException : Exception
{
    public GravacaoConcorrenteException()
    {
    }

    public GravacaoConcorrenteException(string message)
        : base(message)
    {
    }

    public GravacaoConcorrenteException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// v115, revisão: a gravação concorrente com a frase do PRÓPRIO registro ("outra pessoa mudou este orçamento agora"), no lugar da
/// genérica de lançamento. O ExecutarAsync devolve a frase como conflito.
/// </summary>
public sealed class ConflitoDitoException : Exception
{
    public ConflitoDitoException()
    {
    }

    public ConflitoDitoException(string message)
        : base(message)
    {
    }

    public ConflitoDitoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
