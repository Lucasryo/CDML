namespace CDML.Dominio.Situacao;

/// <summary>
/// v114 (Bloco 3i, recusas visíveis): uma recusa que o sistema deu a alguém (regra de negócio, permissão negada, mês fechado,
/// conflito), AGRUPADA por dia e pela assinatura (o motivo, o MODELO da frase, o campo, a operação, a tela e o perfil). Guarda o
/// modelo da frase, nunca a frase com dados: nome, número, valor, data e texto entre aspas viram "…" ou "#" antes de chegar aqui
/// (<c>RecusasDoSistema.ModeloDaFrase</c>). Nunca nome de paciente, identificador de pessoa nem o que alguém digitou.
/// </summary>
public sealed class RecusaDoDia
{
    public const int AssinaturaMaxima = 64;
    public const int MotivoMaximo = 40;
    public const int FraseMaxima = 300;
    public const int CampoMaximo = 100;
    public const int OperacaoMaxima = 200;
    public const int TelaMaxima = 200;
    public const int PerfilMaximo = 120;

    private RecusaDoDia()
    {
        Assinatura = Motivo = Frase = Campo = Operacao = Tela = Perfil = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O dia da clínica em que aconteceu (a contagem é por dia).</summary>
    public DateOnly Dia { get; private set; }

    /// <summary>O que agrupa dentro do dia (índice único com o dia).</summary>
    public string Assinatura { get; private set; }

    /// <summary>Regra, Sem permissão, Mês fechado, Não encontrado ou Conflito.</summary>
    public string Motivo { get; private set; }

    /// <summary>O modelo da frase que a pessoa viu ("O caixa \"…\" está fechado: abra o seu caixa…").</summary>
    public string Frase { get; private set; }

    /// <summary>O campo junto do qual a frase apareceu, quando houver.</summary>
    public string Campo { get; private set; }

    /// <summary>A operação recusada ("ServicoDoBalcao.ReceberAsync").</summary>
    public string Operacao { get; private set; }

    /// <summary>A tela, pelo molde do endereço ("/recepcao/agenda").</summary>
    public string Tela { get; private set; }

    /// <summary>O perfil de quem recebeu a recusa ("Recepção"), nunca a pessoa.</summary>
    public string Perfil { get; private set; }

    public long Contagem { get; private set; }

    public DateTimeOffset PrimeiraVez { get; private set; }

    public DateTimeOffset UltimaVez { get; private set; }

    public static RecusaDoDia Registrar(DateOnly dia, string assinatura, string motivo, string frase, string campo, string operacao, string tela, string perfil,
        long vezes, DateTimeOffset primeira, DateTimeOffset ultima)
    {
        if (string.IsNullOrWhiteSpace(assinatura) || assinatura.Length > AssinaturaMaxima) throw new ArgumentException("Assinatura inválida.", nameof(assinatura));
        ArgumentOutOfRangeException.ThrowIfLessThan(vezes, 1);
        return new RecusaDoDia
        {
            Id = Guid.NewGuid(), Dia = dia, Assinatura = assinatura, Motivo = Cortar(motivo, MotivoMaximo), Frase = Cortar(frase, FraseMaxima),
            Campo = Cortar(campo, CampoMaximo), Operacao = Cortar(operacao, OperacaoMaxima), Tela = Cortar(tela, TelaMaxima), Perfil = Cortar(perfil, PerfilMaximo),
            Contagem = vezes, PrimeiraVez = primeira, UltimaVez = ultima < primeira ? primeira : ultima,
        };
    }

    /// <summary>A mesma recusa aconteceu de novo no mesmo dia: soma e atualiza a última vez.</summary>
    public void Somar(long vezes, DateTimeOffset primeira, DateTimeOffset ultima)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(vezes, 1);
        Contagem += vezes;
        if (primeira < PrimeiraVez) PrimeiraVez = primeira;
        if (ultima > UltimaVez) UltimaVez = ultima;
    }

    private static string Cortar(string? texto, int maximo) => string.IsNullOrEmpty(texto) ? string.Empty : texto.Length <= maximo ? texto : texto[..maximo];
}
