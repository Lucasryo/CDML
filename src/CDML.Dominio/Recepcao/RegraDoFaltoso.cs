using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// Quando a recepção trata o paciente como faltoso (recepção v8): a partir de <see cref="MinimoDeFaltas"/> faltas nos últimos
/// <see cref="JanelaEmMeses"/> meses. Uma linha só, da clínica; enquanto ninguém configurou, vale o padrão (2 faltas em 12 meses).
/// A marca só sugere confirmar antes: nunca impede marcar nem receber.
/// </summary>
public sealed class RegraDoFaltoso
{
    public static readonly Guid IdUnico = new("5e7e0c10-0000-4000-8000-0000000000fa");

    public const int MinimoPadrao = 2;
    public const int JanelaPadrao = 12;
    public const int MinimoMaximo = 20;
    public const int JanelaMaxima = 60;

    private RegraDoFaltoso()
    {
        AlteradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public int MinimoDeFaltas { get; private set; }

    public int JanelaEmMeses { get; private set; }

    public DateTimeOffset? AlteradaEm { get; private set; }

    public string AlteradaPorNome { get; private set; }

    public static RegraDoFaltoso Padrao() => new() { Id = IdUnico, MinimoDeFaltas = MinimoPadrao, JanelaEmMeses = JanelaPadrao };

    /// <summary>O primeiro dia que conta na janela, a partir de hoje (no calendário da clínica).</summary>
    public DateOnly InicioDaJanela(DateOnly hoje) => hoje.AddMonths(-JanelaEmMeses);

    /// <summary>Faltoso: faltou ao menos o mínimo de vezes dentro da janela.</summary>
    public bool Faltoso(int faltasNaJanela) => faltasNaJanela >= MinimoDeFaltas;

    public void Definir(int minimo, int meses, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (minimo is < 1 or > MinimoMaximo)
        {
            throw new RegraVioladaException($"O número de faltas vai de 1 a {MinimoMaximo}.", "minimo");
        }

        if (meses is < 1 or > JanelaMaxima)
        {
            throw new RegraVioladaException($"A janela vai de 1 a {JanelaMaxima} meses.", "meses");
        }

        MinimoDeFaltas = minimo;
        JanelaEmMeses = meses;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }
}
