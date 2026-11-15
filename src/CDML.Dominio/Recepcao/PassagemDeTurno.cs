using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Os números do dia que a recepção confere ao passar o turno (contagens, nunca valor em dinheiro).</summary>
/// <param name="Recebimentos">Quantos recebimentos a pessoa fez hoje no balcão (sem soma: o caixa fecha às cegas).</param>
/// <param name="RecebimentosPorForma">"Dinheiro: 3 · PIX: 2": quantos por forma, nunca o valor.</param>
public sealed record NumerosDaPassagem(int Agendados, int Atendidos, int Faltas, int Cancelados, int NaClinica, int AChegar, int PendenciasAbertas, int Recebimentos,
    string? RecebimentosPorForma, bool CaixaAberto);

/// <summary>
/// A passagem de turno da recepção: o resumo que a pessoa conferiu ao sair (os números do dia, as pendências em texto e a
/// observação para quem chega). É um registro imutável: corrige-se com uma nova passagem, que aponta a que substitui.
/// </summary>
public sealed class PassagemDeTurno
{
    public const int ObservacaoMaxima = 1000;
    public const int PendenciasMaximo = 2000;

    private PassagemDeTurno()
    {
        RegistradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public DateOnly Data { get; private set; }

    public DateTimeOffset RegistradaEm { get; private set; }

    public Guid? RegistradaPorId { get; private set; }

    public string RegistradaPorNome { get; private set; }

    public int Agendados { get; private set; }

    public int Atendidos { get; private set; }

    public int Faltas { get; private set; }

    public int Cancelados { get; private set; }

    /// <summary>Quantos pacientes ainda estavam na clínica (chegaram e não foram atendidos).</summary>
    public int NaClinica { get; private set; }

    public int AChegar { get; private set; }

    public int PendenciasAbertas { get; private set; }

    public int Recebimentos { get; private set; }

    public string? RecebimentosPorForma { get; private set; }

    public bool CaixaAberto { get; private set; }

    /// <summary>As pendências como estavam, uma por linha (o próximo turno lê o que ficou).</summary>
    public string? Pendencias { get; private set; }

    /// <summary>O recado para o próximo turno. Administrativo, nunca dado de saúde.</summary>
    public string? Observacao { get; private set; }

    /// <summary>A passagem que esta corrige (nula: a primeira).</summary>
    public Guid? SubstituiId { get; private set; }

    public static PassagemDeTurno Registrar(DateOnly hoje, NumerosDaPassagem numeros, IEnumerable<string> pendencias, string? observacao, Guid? substitui, Autor autor,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(numeros);
        ArgumentNullException.ThrowIfNull(pendencias);
        ArgumentNullException.ThrowIfNull(autor);
        var o = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        if (o?.Length > ObservacaoMaxima)
        {
            throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres: resuma.", "observacao");
        }

        if (substitui == Guid.Empty)
        {
            throw new RegraVioladaException("A passagem a corrigir não foi encontrada: recarregue a tela.", "substitui");
        }

        var texto = string.Join('\n', pendencias.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()));
        if (texto.Length > PendenciasMaximo)
        {
            texto = texto[..(PendenciasMaximo - 1)] + "…";
        }

        return new PassagemDeTurno
        {
            Id = Guid.NewGuid(), Data = hoje, RegistradaEm = agora, RegistradaPorId = autor.Id, RegistradaPorNome = autor.Nome, Agendados = numeros.Agendados,
            Atendidos = numeros.Atendidos, Faltas = numeros.Faltas, Cancelados = numeros.Cancelados, NaClinica = numeros.NaClinica, AChegar = numeros.AChegar,
            PendenciasAbertas = numeros.PendenciasAbertas, Recebimentos = numeros.Recebimentos, RecebimentosPorForma = numeros.RecebimentosPorForma,
            CaixaAberto = numeros.CaixaAberto, Pendencias = texto.Length == 0 ? null : texto, Observacao = o, SubstituiId = substitui,
        };
    }

    /// <summary>As pendências, uma por item.</summary>
    public IReadOnlyList<string> ListaDePendencias() => Pendencias is null ? [] : Pendencias.Split('\n');
}
