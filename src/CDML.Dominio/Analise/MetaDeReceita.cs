using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Analise;

/// <summary>De que período é a meta. Semanal e mensal são independentes: uma não soma nem divide a outra.</summary>
public enum TipoDeMeta
{
    Semanal = 1,
    Mensal = 2
}

/// <summary>
/// O período de uma meta, a regra num lugar só. Semana: de segunda a domingo (a semana do calendário brasileiro de
/// trabalho; feriado não encurta a semana, só deixa de contar como dia útil). Mês: do dia 1 ao último dia do mês.
/// </summary>
public static class PeriodoDaMeta
{
    public static (DateOnly Inicio, DateOnly Fim) De(TipoDeMeta tipo, DateOnly dia)
    {
        if (tipo == TipoDeMeta.Mensal)
        {
            var inicio = new DateOnly(dia.Year, dia.Month, 1);
            return (inicio, inicio.AddMonths(1).AddDays(-1));
        }

        // DayOfWeek: domingo = 0. Segunda volta 0 dias; domingo volta 6.
        var segunda = dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7));
        return (segunda, segunda.AddDays(6));
    }
}

/// <summary>
/// A meta de receita de uma semana ou de um mês, informada pela gerência. Uma por tipo e período (índice único). Alterar
/// não apaga o valor antigo: cada definição e cada alteração viram uma <see cref="AlteracaoDeMetaDeReceita"/>, com quem,
/// quando, de quanto, para quanto e por quê. Meta de período já terminado não muda.
/// </summary>
public sealed class MetaDeReceita
{
    /// <summary>Teto de sanidade (um dígito a mais que qualquer clínica): evita o zero a mais digitado sem querer.</summary>
    public const decimal ValorMaximo = 99_999_999.99m;

    public const int MotivoMaximo = 300;

    private MetaDeReceita()
    {
        DefinidaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public TipoDeMeta Tipo { get; private set; }

    public DateOnly Inicio { get; private set; }

    public DateOnly Fim { get; private set; }

    public decimal Valor { get; private set; }

    public DateTimeOffset DefinidaEm { get; private set; }

    public Guid? DefinidaPorId { get; private set; }

    public string DefinidaPorNome { get; private set; }

    public DateTimeOffset? AlteradaEm { get; private set; }

    public string? AlteradaPorNome { get; private set; }

    /// <summary>Define a meta do período que contém <paramref name="dia"/>. Devolve a meta e a primeira linha do histórico.</summary>
    public static (MetaDeReceita Meta, AlteracaoDeMetaDeReceita Historico) Definir(TipoDeMeta tipo, DateOnly dia, decimal valor, Autor autor, DateTimeOffset agora, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Escolha se a meta é da semana ou do mês.", "tipo");
        }

        var (inicio, fim) = PeriodoDaMeta.De(tipo, dia);
        ConferirPeriodo(fim, hoje);
        ConferirValor(valor);
        var meta = new MetaDeReceita
        {
            Id = Guid.NewGuid(),
            Tipo = tipo,
            Inicio = inicio,
            Fim = fim,
            Valor = valor,
            DefinidaEm = agora,
            DefinidaPorId = autor.Id,
            DefinidaPorNome = autor.Nome,
        };
        return (meta, AlteracaoDeMetaDeReceita.Nova(meta.Id, null, valor, null, autor, agora));
    }

    /// <summary>Muda o valor. O motivo é obrigatório: quem lê o histórico precisa saber por que a meta mudou.</summary>
    public AlteracaoDeMetaDeReceita Alterar(decimal valor, string? motivo, Autor autor, DateTimeOffset agora, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirPeriodo(Fim, hoje);
        ConferirValor(valor);
        if (valor == Valor)
        {
            throw new RegraVioladaException("A meta já é esse valor: nada mudou.", "valor");
        }

        var limpo = motivo?.Trim();
        if (string.IsNullOrEmpty(limpo))
        {
            throw new RegraVioladaException("Diga por que a meta mudou (por exemplo, \"agenda reduzida por feriado\"). Fica no histórico.", "motivo");
        }

        if (limpo.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} caracteres: resuma.", "motivo");
        }

        var historico = AlteracaoDeMetaDeReceita.Nova(Id, Valor, valor, limpo, autor, agora);
        Valor = valor;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
        return historico;
    }

    private static void ConferirPeriodo(DateOnly fim, DateOnly hoje)
    {
        if (fim < hoje)
        {
            throw new RegraVioladaException("Esse período já terminou: a meta de um período encerrado não muda.", "periodo");
        }
    }

    private static void ConferirValor(decimal valor)
    {
        if (valor <= 0m)
        {
            throw new RegraVioladaException("Informe a meta em reais, maior que zero.", "valor");
        }

        if (!Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("A meta vai em reais e centavos, com até duas casas.", "valor");
        }

        if (valor > ValorMaximo)
        {
            throw new RegraVioladaException("Esse valor passa do limite de uma meta: confira se não sobrou um zero.", "valor");
        }
    }
}

/// <summary>
/// Uma linha do histórico da meta: a definição (de = nulo) ou uma alteração. Nunca se altera nem se apaga; é gravada no
/// mesmo salvamento da meta. Quem assina é quem fez login.
/// </summary>
public sealed class AlteracaoDeMetaDeReceita
{
    private AlteracaoDeMetaDeReceita()
    {
        PorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid MetaId { get; private set; }

    /// <summary>O valor antes; nulo na definição.</summary>
    public decimal? ValorAnterior { get; private set; }

    public decimal ValorNovo { get; private set; }

    public string? Motivo { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public Guid? PorId { get; private set; }

    public string PorNome { get; private set; }

    internal static AlteracaoDeMetaDeReceita Nova(Guid metaId, decimal? anterior, decimal novo, string? motivo, Autor autor, DateTimeOffset agora) => new()
    {
        Id = Guid.NewGuid(),
        MetaId = metaId,
        ValorAnterior = anterior,
        ValorNovo = novo,
        Motivo = motivo,
        Em = agora,
        PorId = autor.Id,
        PorNome = autor.Nome,
    };
}
