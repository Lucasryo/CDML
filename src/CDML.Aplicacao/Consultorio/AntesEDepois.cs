namespace CDML.Aplicacao.Consultorio;

/// <summary>Uma foto da ficha que entra no "Antes e depois": o anexo e a data que vale para ela.</summary>
public sealed record FotoParaComparar(AnexoNaTela Anexo, DateOnly Data);

/// <summary>
/// "Antes e depois" (v111): que arquivos entram na comparação e qual vem primeiro. Regra pura sobre a lista que o consultório já
/// devolve para quem está na tela (<see cref="IConsultasDoConsultorio.AnexosAsync"/>, que só traz o que a pessoa pode abrir). Abrir
/// cada foto continua sendo <see cref="IConsultasDoConsultorio.AbrirAnexoAsync"/>, que confere a permissão de novo e registra em
/// "Quem leu o prontuário". Nada é editado nem sai do sistema.
/// </summary>
public static class AntesEDepois
{
    /// <summary>Com menos de duas fotos não há o que comparar.</summary>
    public const int Minimo = 2;

    /// <summary>O teto das duas fotos juntas (12 MB): acima disso a comparação não abre, para não pesar na tela.</summary>
    public const long TetoDoPar = 12L * 1024 * 1024;

    public const string FraseDoTeto = "Fotos grandes demais para comparar aqui. Abra uma de cada vez.";

    public static bool CabeNoPar(AnexoNaTela uma, AnexoNaTela outra)
    {
        ArgumentNullException.ThrowIfNull(uma);
        ArgumentNullException.ThrowIfNull(outra);
        return uma.Tamanho + outra.Tamanho <= TetoDoPar;
    }

    public static bool EhFoto(AnexoNaTela anexo)
    {
        ArgumentNullException.ThrowIfNull(anexo);
        return anexo.TipoDeConteudo.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A data da foto: a do documento, quando alguém informou; senão, o dia do envio na clínica.</summary>
    public static DateOnly DataDe(AnexoNaTela anexo)
    {
        ArgumentNullException.ThrowIfNull(anexo);
        return anexo.DataDoDocumento ?? MapaDoPacienteMontado.DiaNaClinica(anexo.EnviadoEm);
    }

    /// <summary>Só as imagens, da mais nova para a mais antiga.</summary>
    public static IReadOnlyList<FotoParaComparar> Fotos(IEnumerable<AnexoNaTela> anexos)
    {
        ArgumentNullException.ThrowIfNull(anexos);
        return anexos.Where(EhFoto).Select(a => new FotoParaComparar(a, DataDe(a))).OrderByDescending(f => f.Data).ThenByDescending(f => f.Anexo.EnviadoEm).ToList();
    }

    /// <summary>A mais antiga é o "antes", seja qual for a ordem em que a pessoa tocou.</summary>
    public static (FotoParaComparar Antes, FotoParaComparar Depois) EmOrdem(FotoParaComparar uma, FotoParaComparar outra)
    {
        ArgumentNullException.ThrowIfNull(uma);
        ArgumentNullException.ThrowIfNull(outra);
        var umaVemAntes = uma.Data < outra.Data || (uma.Data == outra.Data && uma.Anexo.EnviadoEm <= outra.Anexo.EnviadoEm);
        return umaVemAntes ? (uma, outra) : (outra, uma);
    }
}
