namespace CDML.Dominio.Situacao;

/// <summary>
/// v113 (caixa de erros): um erro não tratado do sistema, AGRUPADO pela assinatura (o tipo do erro e o caminho pelo código). Guarda
/// só o que é do programa: o tipo, onde aconteceu (nomes de método), a tela pelo molde do endereço ("/pacientes/{id}"), a versão,
/// quantas vezes, a primeira e a última vez. NUNCA a mensagem do erro, dado de paciente, o que alguém digitou nem identificador de
/// pessoa: quem monta o registro (<c>AssinaturaDoErro</c>) só lê o tipo e a pilha. Marcado como resolvido, volta a abrir sozinho
/// se o mesmo erro acontecer de novo.
/// </summary>
public sealed class ErroDoSistema
{
    public const int AssinaturaMaxima = 64;
    public const int TipoMaximo = 300;
    public const int LocalMaximo = 300;
    public const int PilhaMaxima = 4000;
    public const int TelaMaxima = 200;
    public const int VersaoMaxima = 40;
    public const int NomeMaximo = 120;

    private ErroDoSistema()
    {
        Assinatura = Tipo = Local = Pilha = Tela = Versao = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O que agrupa: a mesma assinatura é o mesmo erro (índice único).</summary>
    public string Assinatura { get; private set; }

    /// <summary>O tipo do erro, com os de dentro ("InvalidOperationException &gt; NpgsqlException").</summary>
    public string Tipo { get; private set; }

    /// <summary>O primeiro método do CDML no caminho do erro ("ServicoDoBalcao.ReceberAsync").</summary>
    public string Local { get; private set; }

    /// <summary>O caminho pelo código, um método por linha, sem valores.</summary>
    public string Pilha { get; private set; }

    /// <summary>A tela da última vez, pelo molde do endereço.</summary>
    public string Tela { get; private set; }

    /// <summary>A versão do sistema na última vez.</summary>
    public string Versao { get; private set; }

    public long Contagem { get; private set; }

    public DateTimeOffset PrimeiraVez { get; private set; }

    public DateTimeOffset UltimaVez { get; private set; }

    public DateTimeOffset? ResolvidoEm { get; private set; }

    public string? ResolvidoPor { get; private set; }

    /// <summary>Quantas vezes voltou a acontecer depois de marcado como resolvido.</summary>
    public int Reaberturas { get; private set; }

    public bool Resolvido => ResolvidoEm is not null;

    public static ErroDoSistema Registrar(string assinatura, string tipo, string local, string pilha, string tela, string versao, long vezes, DateTimeOffset primeira, DateTimeOffset ultima)
    {
        if (string.IsNullOrWhiteSpace(assinatura) || assinatura.Length > AssinaturaMaxima) throw new ArgumentException("Assinatura inválida.", nameof(assinatura));
        ArgumentOutOfRangeException.ThrowIfLessThan(vezes, 1);
        return new ErroDoSistema
        {
            Id = Guid.NewGuid(), Assinatura = assinatura, Tipo = Cortar(tipo, TipoMaximo), Local = Cortar(local, LocalMaximo), Pilha = Cortar(pilha, PilhaMaxima),
            Tela = Cortar(tela, TelaMaxima), Versao = Cortar(versao, VersaoMaxima), Contagem = vezes, PrimeiraVez = primeira, UltimaVez = ultima < primeira ? primeira : ultima,
        };
    }

    /// <summary>O mesmo erro aconteceu de novo: soma, atualiza a última vez, a tela e a versão; se estava resolvido, reabre.</summary>
    public void Somar(long vezes, string tela, string versao, DateTimeOffset ultima)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(vezes, 1);
        Contagem += vezes;
        if (ultima > UltimaVez)
        {
            UltimaVez = ultima;
            Tela = Cortar(tela, TelaMaxima);
            Versao = Cortar(versao, VersaoMaxima);
        }

        if (ResolvidoEm is { } quando && ultima > quando)
        {
            ResolvidoEm = null;
            ResolvidoPor = null;
            Reaberturas++;
        }
    }

    /// <summary>Marca como resolvido. Falso se já estava.</summary>
    public bool Resolver(string quem, DateTimeOffset agora)
    {
        if (Resolvido) return false;
        ResolvidoEm = agora;
        ResolvidoPor = Cortar(string.IsNullOrWhiteSpace(quem) ? "Sem nome" : quem.Trim(), NomeMaximo);
        return true;
    }

    private static string Cortar(string? texto, int maximo) => string.IsNullOrEmpty(texto) ? string.Empty : texto.Length <= maximo ? texto : texto[..maximo];
}
