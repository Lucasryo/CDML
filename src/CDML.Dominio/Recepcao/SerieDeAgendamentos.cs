using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// Uma série de agendamentos (10 sessões semanais de psicologia, fisioterapia às segundas e quartas): o pedido como a recepção
/// fez e quantos couberam. Cada sessão é um <see cref="Agendamento"/> comum com o Id da série; cancelar a série cancela as
/// sessões ainda por acontecer (cada uma guarda o motivo). Nada se apaga.
/// </summary>
public sealed class SerieDeAgendamentos
{
    private SerieDeAgendamentos()
    {
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public Guid? TipoDeAtendimentoId { get; private set; }

    public DateOnly PrimeiraData { get; private set; }

    public TimeOnly Inicio { get; private set; }

    /// <summary>Os dias da semana, como bits (<see cref="RegrasDaSerie.Bits"/>).</summary>
    public int DiasDaSemana { get; private set; }

    /// <summary>1: toda semana; 2: semana sim, semana não.</summary>
    public int ACadaSemanas { get; private set; }

    public int QuantidadePedida { get; private set; }

    public int QuantidadeMarcada { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public string CriadaPorNome { get; private set; }

    public DateTimeOffset? CanceladaEm { get; private set; }

    public string? CanceladaPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public static SerieDeAgendamentos Criar(Guid pacienteId, Guid profissionalId, Guid? tipoDeAtendimentoId, DateOnly primeiraData, TimeOnly inicio,
        IReadOnlyCollection<DayOfWeek> dias, int aCadaSemanas, int quantidadePedida, int quantidadeMarcada, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        RegrasDaSerie.ConferirPedido(dias, aCadaSemanas, quantidadePedida);
        if (quantidadeMarcada < 1)
        {
            throw new RegraVioladaException("Nenhuma sessão da série cabe na agenda: nada foi marcado. Escolha outro horário ou outros dias.", "serie");
        }

        return new SerieDeAgendamentos
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, ProfissionalId = profissionalId, TipoDeAtendimentoId = tipoDeAtendimentoId, PrimeiraData = primeiraData,
            Inicio = inicio, DiasDaSemana = RegrasDaSerie.Bits(dias), ACadaSemanas = aCadaSemanas, QuantidadePedida = quantidadePedida,
            QuantidadeMarcada = quantidadeMarcada, CriadaEm = agora, CriadaPorNome = autor.Nome,
        };
    }

    /// <summary>Marca a série como cancelada (as sessões, quem chama cancela uma a uma, cada uma com o motivo).</summary>
    public void Cancelar(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (CanceladaEm is not null)
        {
            throw new RegraVioladaException("Esta série já foi cancelada.", "serie");
        }

        CanceladaEm = agora;
        CanceladaPorNome = autor.Nome;
        MotivoDoCancelamento = motivo;
    }
}

/// <summary>As regras da série num lugar só: as datas que o pedido gera e os limites do pedido.</summary>
public static class RegrasDaSerie
{
    public const int Maximo = 52;

    public static void ConferirPedido(IReadOnlyCollection<DayOfWeek> dias, int aCadaSemanas, int quantidade)
    {
        ArgumentNullException.ThrowIfNull(dias);
        if (dias.Count == 0)
        {
            throw new RegraVioladaException("Marque ao menos um dia da semana para a série.", "dias");
        }

        if (aCadaSemanas is not (1 or 2))
        {
            throw new RegraVioladaException("A série repete toda semana ou a cada duas semanas.", "frequencia");
        }

        if (quantidade is < 2 or > Maximo)
        {
            throw new RegraVioladaException($"Uma série tem de 2 a {Maximo} sessões.", "quantidade");
        }
    }

    /// <summary>
    /// As datas da série, em ordem: a partir de <paramref name="primeira"/> (inclusive), nos dias da semana pedidos, toda semana
    /// ou a cada duas (contando a semana da primeira data como a primeira), até somar <paramref name="quantidade"/>.
    /// </summary>
    public static IReadOnlyList<DateOnly> Datas(DateOnly primeira, IReadOnlyCollection<DayOfWeek> dias, int aCadaSemanas, int quantidade)
    {
        ConferirPedido(dias, aCadaSemanas, quantidade);
        var segundaDaPrimeira = primeira.AddDays(-(((int)primeira.DayOfWeek + 6) % 7));
        var lista = new List<DateOnly>();
        for (var d = primeira; lista.Count < quantidade; d = d.AddDays(1))
        {
            var semana = (d.DayNumber - segundaDaPrimeira.DayNumber) / 7;
            if (semana % aCadaSemanas == 0 && dias.Contains(d.DayOfWeek))
            {
                lista.Add(d);
            }
        }

        return lista;
    }

    /// <summary>
    /// v89 ("Repetir" no guia do Agendar): "até a data" vira a quantidade de sessões, contando as datas da MESMA regra (<see cref="Datas"/>)
    /// até <paramref name="ultimo"/>, inclusive. Quem confere o mínimo e o máximo continua sendo <see cref="ConferirPedido"/>.
    /// </summary>
    public static int QuantidadeAte(DateOnly primeira, IReadOnlyCollection<DayOfWeek> dias, int aCadaSemanas, DateOnly ultimo)
    {
        ArgumentNullException.ThrowIfNull(dias);
        if (dias.Count == 0 || aCadaSemanas is not (1 or 2) || ultimo < primeira) return 0;
        return Datas(primeira, dias, aCadaSemanas, Maximo).Count(d => d <= ultimo);
    }

    /// <summary>Os dias da semana como bits (domingo = 1, segunda = 2, …, sábado = 64). Zero: nenhum.</summary>
    public static int Bits(IEnumerable<DayOfWeek> dias) => (dias ?? []).Aggregate(0, (b, d) => b | (1 << (int)d));

    public static IReadOnlyList<DayOfWeek> DosBits(int bits) =>
        Enumerable.Range(0, 7).Where(i => (bits & (1 << i)) != 0).Select(i => (DayOfWeek)i).OrderBy(d => ((int)d + 6) % 7).ToList();
}
