using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Faturamento;

/// <summary>
/// O que a agenda confere do convênio ao MARCAR (marcar, remarcar, encaixe, avulso; nunca na chegada): a trava de consulta (N
/// dias entre consultas pelo mesmo convênio) e a cobertura (o que o plano não cobre, decidido pela clínica). Um por convênio
/// (mesmo id). Sem cadastro, vale o padrão seguro: trava de <see cref="IntervaloPadrao"/> dias e cobertura completa.
/// </summary>
public sealed class RegrasDoConvenioNaAgenda
{
    /// <summary>O padrão seguro quando o intervalo fica em branco. Só o 0 desliga a trava.</summary>
    public const int IntervaloPadrao = 30;
    public const int IntervaloMaximo = 365;

    private RegrasDoConvenioNaAgenda()
    {
        TiposNaoCobertos = [];
        AlteradoPorNome = string.Empty;
    }

    /// <summary>O mesmo id do <see cref="ConvenioDeFaturamento"/>.</summary>
    public Guid Id { get; private set; }

    /// <summary>Dias entre consultas pelo convênio. Nulo: <see cref="IntervaloPadrao"/>. Zero: sem trava.</summary>
    public int? IntervaloEntreConsultasEmDias { get; private set; }

    /// <summary>Os tipos de atendimento do catálogo que o plano NÃO cobre: a marcação pelo plano é recusada; a saída é o particular.</summary>
    public List<Guid> TiposNaoCobertos { get; private set; }

    public DateTimeOffset AlteradoEm { get; private set; }

    public string AlteradoPorNome { get; private set; }

    public int IntervaloEfetivo => Efetivo(IntervaloEntreConsultasEmDias);

    public static int Efetivo(int? intervalo) => intervalo ?? IntervaloPadrao;

    public static RegrasDoConvenioNaAgenda Nova(Guid convenioId) => new() { Id = convenioId };

    public void Definir(int? intervaloEmDias, IEnumerable<Guid>? naoCobertos, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (intervaloEmDias is < 0 or > IntervaloMaximo)
        {
            throw new RegraVioladaException($"O intervalo entre consultas vai de 0 (sem trava) a {IntervaloMaximo} dias; em branco vale {IntervaloPadrao}.", "intervalo");
        }

        IntervaloEntreConsultasEmDias = intervaloEmDias;
        TiposNaoCobertos = (naoCobertos ?? []).Distinct().ToList();
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }
}

/// <summary>
/// A liberação da trava de consulta pela gerência: para este paciente, por este convênio, neste dia, com motivo. Não se apaga
/// (é trilha). A cobertura não tem liberação.
/// </summary>
public sealed class LiberacaoDaTravaDeConsulta
{
    public const int MotivoMaximo = 300;

    private LiberacaoDaTravaDeConsulta()
    {
        Motivo = string.Empty;
        LiberadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ConvenioId { get; private set; }

    public DateOnly Data { get; private set; }

    public string Motivo { get; private set; }

    public Guid? LiberadaPorId { get; private set; }

    public string LiberadaPorNome { get; private set; }

    public DateTimeOffset LiberadaEm { get; private set; }

    public static LiberacaoDaTravaDeConsulta Registrar(Guid pacienteId, Guid convenioId, DateOnly data, string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var m = motivo?.Trim();
        if (string.IsNullOrEmpty(m))
        {
            throw new RegraVioladaException("Diga o motivo da liberação (fica na trilha).", "motivo");
        }

        if (m.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} caracteres: resuma.", "motivo");
        }

        return new LiberacaoDaTravaDeConsulta
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, ConvenioId = convenioId, Data = data, Motivo = m,
            LiberadaPorId = autor.Id, LiberadaPorNome = autor.Nome, LiberadaEm = agora,
        };
    }
}

/// <summary>A regra da trava de consulta, sem banco: a consulta pelo convênio cai dentro do intervalo de outra (para trás ou para frente)?</summary>
public static class RegraDaTravaDeConsulta
{
    /// <summary>A consulta mais próxima que trava <paramref name="data"/> (nula: livre). Intervalo 0 nunca trava.</summary>
    public static DateOnly? QuemTrava(DateOnly data, int intervaloEmDias, IEnumerable<DateOnly> outrasConsultas)
    {
        ArgumentNullException.ThrowIfNull(outrasConsultas);
        if (intervaloEmDias <= 0)
        {
            return null;
        }

        var dentro = outrasConsultas.Where(o => Math.Abs(o.DayNumber - data.DayNumber) < intervaloEmDias).ToList();
        return dentro.Count == 0 ? null : dentro.MinBy(o => Math.Abs(o.DayNumber - data.DayNumber));
    }
}
