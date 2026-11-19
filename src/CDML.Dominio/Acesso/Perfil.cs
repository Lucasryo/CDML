namespace CDML.Dominio.Acesso;

/// <summary>Um conjunto nomeado de permissões. O usuário tem um perfil e, por cima, ajustes próprios.</summary>
public sealed class Perfil
{
    /// <summary>O perfil que tem todas as permissões e é o único que administra acessos (decisão do dono, 15/11/2026).</summary>
    public const string NomeMaster = "Master";

    /// <summary>O nome antigo do Master. A preparação do acesso renomeia o perfil uma vez, com evento na trilha.</summary>
    public const string NomeGestor = "Gestor";
    public const string NomeFinanceiro = "Financeiro";
    public const string NomeRecepcao = "Recepção";
    public const string NomeProfissional = "Profissional";
    public const string NomeGerente = "Gerente";
    public const string NomeEnfermagem = "Enfermagem";

    /// <summary>A conta da TV da sala de espera: só o painel de chamada.</summary>
    public const string NomePainelDeChamada = "Painel de chamada";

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
    /// O Master (antes "Gestor"): tem toda permissão que existe, inclusive a de módulo que ainda vai chegar. É o
    /// único jeito de a clínica nunca ficar sem quem destrave um acesso.
    /// </summary>
    public bool TodasAsPermissoes { get; private set; }

    /// <summary>Qual perfil de partida este é (para receber permissão de módulo novo). Nenhum: criado pelo gestor.</summary>
    public PerfilDePartida Partida { get; private set; }

    public List<string> Permissoes { get; private set; } = [];

    /// <summary>Troca o nome. As pessoas e as permissões do perfil não mudam.</summary>
    public void Renomear(string nome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        Nome = nome.Trim();
    }

    /// <summary>
    /// Deixa de ser perfil de partida e passa a ser um perfil da clínica, com as mesmas pessoas e permissões: não recebe
    /// mais sozinho a permissão de módulo novo. Usado quando um perfil de partida sai do sistema.
    /// </summary>
    public void DeixarDeSerDePartida() => Partida = PerfilDePartida.Nenhum;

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
