namespace CDML.Dominio.Acesso;

/// <summary>
/// Quem entra no sistema. Senha só como hash; segredo do segundo fator só cifrado. O carimbo de
/// segurança muda quando algo que prova identidade muda (senha, segundo fator, "sair de todas"):
/// toda sessão aberta com o carimbo antigo cai na próxima conferência.
/// </summary>
public sealed class Usuario
{
    public const int TentativasAntesDoBloqueio = 5;
    public static readonly TimeSpan DuracaoDoBloqueio = TimeSpan.FromMinutes(5);   // dono, 20/11/2026: 5 minutos

    private Usuario() { }

    public Usuario(string nome, string email, Guid perfilId, string hashDaSenha, DateTimeOffset agora, DateTimeOffset senhaProvisoriaVenceEm)
    {
        Id = Guid.NewGuid();
        Nome = nome.Trim();
        Email = NormalizarEmail(email);
        PerfilId = perfilId;
        HashDaSenha = hashDaSenha;
        SenhaProvisoriaVenceEm = senhaProvisoriaVenceEm;
        Ativo = true;
        CriadoEm = agora;
        CarimboDeSeguranca = Guid.NewGuid();
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; } = string.Empty;

    /// <summary>O nome de entrada. Guardado em minúsculas e sem espaço nas pontas.</summary>
    public string Email { get; private set; } = string.Empty;

    public Guid PerfilId { get; private set; }

    public string HashDaSenha { get; private set; } = string.Empty;

    /// <summary>Preenchido enquanto a senha for a provisória (criada pelo gestor ou pelo comando): tem de ser trocada na entrada e vence.</summary>
    public DateTimeOffset? SenhaProvisoriaVenceEm { get; private set; }

    /// <summary>O segredo TOTP, cifrado pela proteção de dados (as chaves ficam fora do banco).</summary>
    public string? SegredoDoSegundoFator { get; private set; }

    /// <summary>Último passo de 30 s aceito: o mesmo código não serve duas vezes.</summary>
    public long UltimoPassoAceito { get; private set; }

    public int FalhasSeguidas { get; private set; }

    public DateTimeOffset? BloqueadoAte { get; private set; }

    public bool Ativo { get; private set; }

    public Guid CarimboDeSeguranca { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset? UltimaEntradaEm { get; private set; }

    /// <summary>Permissões dadas a esta pessoa além das do perfil.</summary>
    public List<string> PermissoesExtras { get; private set; } = [];

    /// <summary>Permissões do perfil que esta pessoa NÃO tem.</summary>
    public List<string> PermissoesRetiradas { get; private set; } = [];

    public bool SegundoFatorCadastrado => SegredoDoSegundoFator is not null;

    public bool SenhaEhProvisoria => SenhaProvisoriaVenceEm is not null;

    public static string NormalizarEmail(string email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public bool EstaBloqueado(DateTimeOffset agora) => BloqueadoAte is { } ate && ate > agora;

    /// <summary>Conta uma senha ou código errado. Na quinta seguida, bloqueia por 5 minutos. Devolve verdadeiro se bloqueou agora.</summary>
    public bool RegistrarFalha(DateTimeOffset agora)
    {
        FalhasSeguidas++;
        if (FalhasSeguidas < TentativasAntesDoBloqueio)
        {
            return false;
        }

        BloqueadoAte = agora + DuracaoDoBloqueio;
        FalhasSeguidas = 0;
        return true;
    }

    public void ZerarFalhas() => FalhasSeguidas = 0;

    public void RegistrarEntrada(DateTimeOffset agora)
    {
        FalhasSeguidas = 0;
        BloqueadoAte = null;
        UltimaEntradaEm = agora;
    }

    public void Desbloquear()
    {
        FalhasSeguidas = 0;
        BloqueadoAte = null;
    }

    public void TrocarSenha(string novoHash)
    {
        HashDaSenha = novoHash;
        SenhaProvisoriaVenceEm = null;
        RenovarCarimbo();
    }

    /// <summary>O gestor (ou o comando de implantação) define uma senha provisória: a pessoa troca na próxima entrada.</summary>
    public void DefinirSenhaProvisoria(string hash, DateTimeOffset venceEm)
    {
        HashDaSenha = hash;
        SenhaProvisoriaVenceEm = venceEm;
        Desbloquear();
        RenovarCarimbo();
    }

    /// <summary>Troca o hash sem mudar nada mais: quando os parâmetros do hash sobem, a senha é recalculada na entrada.</summary>
    public void AtualizarHashMantendoSenha(string novoHash) => HashDaSenha = novoHash;

    public void CadastrarSegundoFator(string segredoCifrado, long passoAceito)
    {
        SegredoDoSegundoFator = segredoCifrado;
        UltimoPassoAceito = passoAceito;
        RenovarCarimbo();
    }

    /// <summary>Apaga o segundo fator: a pessoa cadastra outro na próxima entrada (perdeu o aplicativo).</summary>
    public void ZerarSegundoFator()
    {
        SegredoDoSegundoFator = null;
        UltimoPassoAceito = 0;
        RenovarCarimbo();
    }

    public void AceitarPasso(long passo) => UltimoPassoAceito = passo;

    public void DefinirAcessos(Guid perfilId, IEnumerable<string> extras, IEnumerable<string> retiradas)
    {
        PerfilId = perfilId;
        PermissoesExtras = extras.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        PermissoesRetiradas = retiradas.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
    }

    public void Desativar()
    {
        Ativo = false;
        RenovarCarimbo();
    }

    public void Reativar() => Ativo = true;

    /// <summary>Derruba toda sessão aberta, em todos os aparelhos (inclusive "confiar neste computador").</summary>
    public void RenovarCarimbo() => CarimboDeSeguranca = Guid.NewGuid();

    /// <summary>As permissões que valem para esta pessoa: as do perfil, mais as extras, menos as retiradas.</summary>
    public IReadOnlySet<string> PermissoesEfetivas(Perfil perfil, IEnumerable<string> todasAsDeclaradas)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        var conjunto = new HashSet<string>(perfil.TodasAsPermissoes ? todasAsDeclaradas : perfil.Permissoes, StringComparer.Ordinal);
        conjunto.UnionWith(PermissoesExtras);
        if (!perfil.TodasAsPermissoes)
        {
            // Do Gestor não se retira nada: é a garantia de sempre haver quem destrave um acesso.
            conjunto.ExceptWith(PermissoesRetiradas);
        }

        return conjunto;
    }
}
