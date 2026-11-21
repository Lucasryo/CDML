namespace CDML.Dominio.Portal;

/// <summary>
/// O acesso do paciente ao portal (decisão do dono, 19/11/2026). Nasce no cadastro, com o usuário ligado ao nome ou ao e-mail e
/// uma senha provisória forte que o paciente troca no primeiro acesso. É separado do <c>Usuario</c> da equipe: o paciente não
/// tem perfil, permissão nem segundo fator, e nunca aparece na lista de acessos da clínica.
/// Senha só como hash. O carimbo de segurança muda a cada troca de senha: a sessão aberta com o carimbo velho cai.
/// </summary>
public sealed class AcessoDoPaciente
{
    public const int TentativasAntesDoBloqueio = 5;
    public static readonly TimeSpan DuracaoDoBloqueio = TimeSpan.FromMinutes(5);   // dono, 20/11/2026: 5 minutos

    /// <summary>A senha provisória vale 72 horas, como a da equipe. Depois, a recepção gera outra ("Gerar nova senha").</summary>
    public static readonly TimeSpan ValidadeDaSenhaProvisoria = TimeSpan.FromHours(72);

    private AcessoDoPaciente() { }

    public Guid Id { get; private set; }

    /// <summary>O paciente (o mesmo Id da contraparte e da ficha da recepção). Um acesso por paciente.</summary>
    public Guid PacienteId { get; private set; }

    /// <summary>O nome de entrada, em minúsculas: o e-mail do paciente ou "nome.sobrenome" (com número quando repete).</summary>
    public string Usuario { get; private set; } = string.Empty;

    public string HashDaSenha { get; private set; } = string.Empty;

    /// <summary>Verdadeiro enquanto a senha for a gerada pela clínica: o portal obriga a trocar antes de qualquer outra tela.</summary>
    public bool TrocarSenhaNoProximoAcesso { get; private set; }

    public int FalhasSeguidas { get; private set; }

    public DateTimeOffset? BloqueadoAte { get; private set; }

    public bool Ativo { get; private set; }

    public Guid CarimboDeSeguranca { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPor { get; private set; } = string.Empty;

    public DateTimeOffset? UltimaEntradaEm { get; private set; }

    /// <summary>Quando a clínica gerou a última senha provisória (no cadastro ou em "gerar nova senha").</summary>
    public DateTimeOffset SenhaGeradaEm { get; private set; }

    public static AcessoDoPaciente Criar(Guid pacienteId, string usuario, string hashDaSenha, string criadoPor, DateTimeOffset agora)
    {
        if (pacienteId == Guid.Empty) throw new ArgumentException("O paciente é obrigatório.", nameof(pacienteId));
        if (string.IsNullOrWhiteSpace(usuario)) throw new ArgumentException("O usuário é obrigatório.", nameof(usuario));
        if (string.IsNullOrWhiteSpace(hashDaSenha)) throw new ArgumentException("O hash da senha é obrigatório.", nameof(hashDaSenha));
        return new AcessoDoPaciente
        {
            Id = Guid.NewGuid(),
            PacienteId = pacienteId,
            Usuario = RegrasDoAcessoDoPaciente.Normalizar(usuario),
            HashDaSenha = hashDaSenha,
            TrocarSenhaNoProximoAcesso = true,
            Ativo = true,
            CarimboDeSeguranca = Guid.NewGuid(),
            CriadoEm = agora,
            CriadoPor = (criadoPor ?? string.Empty).Trim(),
            SenhaGeradaEm = agora,
        };
    }

    public bool EstaBloqueado(DateTimeOffset agora) => BloqueadoAte is { } ate && ate > agora;

    /// <summary>A senha ainda é a provisória e passou das 72 horas: não entra mais. O acesso continua; a recepção gera outra.</summary>
    public bool ProvisoriaVencida(DateTimeOffset agora) => TrocarSenhaNoProximoAcesso && agora > SenhaGeradaEm + ValidadeDaSenhaProvisoria;

    /// <summary>Conta uma senha errada. Na quinta seguida, bloqueia por 5 minutos. Devolve verdadeiro se bloqueou agora.</summary>
    public bool RegistrarFalha(DateTimeOffset agora)
    {
        FalhasSeguidas++;
        if (FalhasSeguidas < TentativasAntesDoBloqueio) return false;
        BloqueadoAte = agora + DuracaoDoBloqueio;
        FalhasSeguidas = 0;
        return true;
    }

    public void RegistrarEntrada(DateTimeOffset agora)
    {
        FalhasSeguidas = 0;
        BloqueadoAte = null;
        UltimaEntradaEm = agora;
    }

    /// <summary>O paciente troca a senha (no primeiro acesso ou depois). A provisória deixa de valer e as outras sessões caem.</summary>
    public void TrocarSenha(string novoHash)
    {
        if (string.IsNullOrWhiteSpace(novoHash)) throw new ArgumentException("O hash da senha é obrigatório.", nameof(novoHash));
        HashDaSenha = novoHash;
        TrocarSenhaNoProximoAcesso = false;
        CarimboDeSeguranca = Guid.NewGuid();
    }

    /// <summary>A recepção gera uma nova senha provisória (o paciente esqueceu): desbloqueia e obriga a trocar de novo.</summary>
    public void DefinirSenhaProvisoria(string hash, DateTimeOffset agora)
    {
        if (string.IsNullOrWhiteSpace(hash)) throw new ArgumentException("O hash da senha é obrigatório.", nameof(hash));
        HashDaSenha = hash;
        TrocarSenhaNoProximoAcesso = true;
        FalhasSeguidas = 0;
        BloqueadoAte = null;
        Ativo = true;
        SenhaGeradaEm = agora;
        CarimboDeSeguranca = Guid.NewGuid();
    }

    /// <summary>Derruba as sessões abertas (troca o carimbo), sem mudar a senha: usado quando a troca de senha bloqueia.</summary>
    public void EncerrarSessoes() => CarimboDeSeguranca = Guid.NewGuid();

    public void Desativar()
    {
        Ativo = false;
        CarimboDeSeguranca = Guid.NewGuid();
    }
}
