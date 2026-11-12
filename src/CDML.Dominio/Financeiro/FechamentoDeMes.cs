using System.Globalization;

namespace CDML.Dominio.Financeiro;

/// <summary>
/// "Outubro de 2026 fechado por fulano em tal dia." Com o mês fechado, nada com data nele é criado,
/// alterado ou estornado: a correção entra num mês aberto, como ajuste. Reabrir é do gestor, com
/// motivo; o registro antigo fica (reaberto em, por quem, por quê) e fechar de novo cria outro.
/// </summary>
public sealed class FechamentoDeMes
{
    private FechamentoDeMes()
    {
        FechadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public int Ano { get; private set; }

    public int Mes { get; private set; }

    public DateTimeOffset FechadoEm { get; private set; }

    public Guid? FechadoPorId { get; private set; }

    public string FechadoPorNome { get; private set; }

    public DateTimeOffset? ReabertoEm { get; private set; }

    public string? ReabertoPorNome { get; private set; }

    public string? MotivoDaReabertura { get; private set; }

    public bool Vigente => ReabertoEm is null;

    public static FechamentoDeMes Fechar(int ano, int mes, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (mes is < 1 or > 12 || ano is < 2000 or > 2100)
        {
            throw new RegraVioladaException("Mês inválido.", "mes");
        }

        var ultimoDia = new DateOnly(ano, mes, DateTime.DaysInMonth(ano, mes));
        if (ultimoDia >= hoje)
        {
            throw new RegraVioladaException($"{GuardiaoDoPeriodo.NomeDoMes(ano, mes)} ainda não terminou: só dá para fechar um mês a partir do dia seguinte ao último dia dele.", "mes");
        }

        return new FechamentoDeMes { Id = Guid.NewGuid(), Ano = ano, Mes = mes, FechadoEm = agora, FechadoPorId = autor.Id, FechadoPorNome = autor.Nome };
    }

    public void Reabrir(string motivo, Autor gestor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(gestor);
        if (!Vigente)
        {
            throw new RegraVioladaException("Este mês já foi reaberto.", "mes");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo da reabertura: fica na trilha e o contador pode perguntar.", "motivo");
        }

        ReabertoEm = agora;
        ReabertoPorNome = gestor.Nome;
        MotivoDaReabertura = motivo.Trim();
    }
}

/// <summary>A checagem do período fechado, num lugar só: todo lançamento passa por aqui.</summary>
public static class GuardiaoDoPeriodo
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string NomeDoMes(int ano, int mes)
    {
        var nome = PtBr.DateTimeFormat.GetMonthName(mes);
        return char.ToUpper(nome[0], PtBr) + nome[1..] + " de " + ano.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Recusa a data se o mês dela está entre os fechados, com a frase que diz o que fazer.</summary>
    public static void Conferir(DateOnly data, IEnumerable<(int Ano, int Mes)> mesesFechados, string campo = "data")
    {
        ArgumentNullException.ThrowIfNull(mesesFechados);
        if (mesesFechados.Contains((data.Year, data.Month)))
        {
            var mes = NomeDoMes(data.Year, data.Month);
            throw new PeriodoFechadoException(
                $"{mes} está fechado: não dá para lançar com data de {data:dd/MM/yyyy}. Lance a correção como ajuste com data num mês aberto, ou peça ao gestor para reabrir {mes.ToLower(PtBr)}.",
                campo);
        }
    }
}
