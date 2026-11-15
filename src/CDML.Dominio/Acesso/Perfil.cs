namespace CDML.Dominio.Acesso;

/// <summary>Um conjunto nomeado de permissões. O usuário tem um perfil e, por cima, ajustes próprios.</summary>
public sealed class Perfil
{
    public const string NomeGestor = "Gestor";
    public const string NomeFinanceiro = "Financeiro";
    public const string NomeFaturamento = "Faturamento";
    public const string NomeRecepcao = "Recepção";
    public const string NomeProfissional = "Profissional";
    public const string NomeGerente = "Gerente";

    private Perfil() { }

    public Perfil(string nome, bool todasAsPermissoes, PerfilDePartida partida, IEnumerable<string> permissoes)
    {
        Id = Guid.NewGuid();
        Nome = nome;
        TodasAsPermissoes = todasAsPermissoes;
        Partida = partida;
        Permissoes = permissoes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; } = string.Empty;

    /// <summary>
    /// O Gestor: tem toda permissão que existe, inclusive a de módulo que ainda vai chegar. É o
    /// único jeito de a clínica nunca ficar sem quem destrave um acesso.
    /// </summary>
    public bool TodasAsPermissoes { get; private set; }

    /// <summary>Qual perfil de partida este é (para receber permissão de módulo novo). Nenhum: criado pelo gestor.</summary>
    public PerfilDePartida Partida { get; private set; }

    public List<string> Permissoes { get; private set; } = [];

    public void DefinirPermissoes(IEnumerable<string> permissoes) =>
        Permissoes = permissoes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    public void Acrescentar(string permissao)
    {
        if (!Permissoes.Contains(permissao, StringComparer.Ordinal))
        {
            Permissoes = [.. Permissoes, permissao];
        }
    }
}
