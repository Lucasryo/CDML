namespace CDML.Dominio.Financeiro;

/// <summary>
/// Uma linha gravada do fechamento: o procedimento da guia, a base, a regra aplicada e o valor, como
/// foram calculados no dia. Mudar a regra depois não muda o que está aqui.
/// </summary>
public sealed class ItemDoFechamentoDeRepasse
{
    private ItemDoFechamentoDeRepasse()
    {
        CodigoDoProcedimento = string.Empty;
        DescricaoDoProcedimento = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid FechamentoId { get; private set; }

    public Guid GuiaId { get; private set; }

    public long NumeroDaGuia { get; private set; }

    /// <summary>O procedimento dentro da guia. Com <see cref="GuiaId"/>, é único entre todos os fechamentos: nada se repassa duas vezes.</summary>
    public int ItemDaGuiaId { get; private set; }

    public string CodigoDoProcedimento { get; private set; }

    public string DescricaoDoProcedimento { get; private set; }

    public int Quantidade { get; private set; }

    public Guid ConvenioId { get; private set; }

    public DateOnly DataDoAtendimento { get; private set; }

    public BaseDoRepasse Base { get; private set; }

    public decimal ValorBase { get; private set; }

    public Guid RegraId { get; private set; }

    public TipoDeRepasse TipoDaRegra { get; private set; }

    /// <summary>O percentual ou o valor fixo da regra no dia do fechamento.</summary>
    public decimal ValorDaRegra { get; private set; }

    public decimal Valor { get; private set; }

    internal static ItemDoFechamentoDeRepasse De(Guid fechamentoId, LinhaDeRepasse l) => new()
    {
        Id = Guid.NewGuid(),
        FechamentoId = fechamentoId,
        GuiaId = l.GuiaId,
        NumeroDaGuia = l.NumeroDaGuia,
        ItemDaGuiaId = l.ItemDaGuiaId,
        CodigoDoProcedimento = l.CodigoDoProcedimento,
        DescricaoDoProcedimento = l.DescricaoDoProcedimento,
        Quantidade = l.Quantidade,
        ConvenioId = l.ConvenioId,
        DataDoAtendimento = l.DataDoAtendimento,
        Base = l.Base,
        ValorBase = l.ValorBase,
        RegraId = l.RegraId,
        TipoDaRegra = l.TipoDaRegra,
        ValorDaRegra = l.ValorDaRegra,
        Valor = l.Valor,
    };

    public LinhaDeRepasse ComoLinha() => new(GuiaId, NumeroDaGuia, ItemDaGuiaId, CodigoDoProcedimento, DescricaoDoProcedimento, Quantidade, ConvenioId, DataDoAtendimento,
        Base, ValorBase, RegraId, TipoDaRegra, ValorDaRegra, Valor);
}

/// <summary>
/// "Repasse de outubro de 2026 da profissional, fechado por fulana em tal dia": as linhas com de onde
/// veio cada valor, o total e a conta a pagar gerada no mesmo salvamento. Um por profissional e
/// competência. Não se apaga nem se altera.
/// </summary>
public sealed class FechamentoDeRepasse
{
    private readonly List<ItemDoFechamentoDeRepasse> _itens = [];

    private FechamentoDeRepasse()
    {
        FechadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O profissional da clínica (cadastro de profissionais).</summary>
    public Guid ProfissionalId { get; private set; }

    public int Ano { get; private set; }

    public int Mes { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>Quem recebe: o cadastro (contraparte) do profissional no dia do fechamento.</summary>
    public Guid ContraparteId { get; private set; }

    /// <summary>A conta a pagar gerada junto.</summary>
    public Guid TituloId { get; private set; }

    public DateTimeOffset FechadoEm { get; private set; }

    public Guid? FechadoPorId { get; private set; }

    public string FechadoPorNome { get; private set; }

    public IReadOnlyList<ItemDoFechamentoDeRepasse> Itens => _itens;

    /// <summary>O último dia da competência: o repasse considera o que aconteceu até aqui.</summary>
    public static DateOnly FimDaCompetencia(int ano, int mes)
    {
        if (mes is < 1 or > 12 || ano is < 2000 or > 2100)
        {
            throw new RegraVioladaException("Mês inválido.", "mes");
        }

        return new DateOnly(ano, mes, DateTime.DaysInMonth(ano, mes));
    }

    /// <summary>
    /// Por que esta competência ainda não pode ser fechada (frase para a tela), ou nulo quando pode.
    /// Só se fecha mês terminado: o que chegar depois do fechamento iria para o mês seguinte, e a tela
    /// mostraria "fechado" com atendimento do próprio mês ainda de fora.
    /// </summary>
    public static string? ImpedimentoDeData(int ano, int mes, DateOnly hoje)
    {
        var fim = FimDaCompetencia(ano, mes);
        return fim >= hoje
            ? $"{GuardiaoDoPeriodo.NomeDoMes(ano, mes)} ainda não terminou: o repasse fecha a partir de {fim.AddDays(1):dd/MM/yyyy}."
            : null;
    }

    public static FechamentoDeRepasse Fechar(Guid profissionalId, int ano, int mes, CalculoDeRepasse calculo, Guid contraparteId, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(calculo);
        ArgumentNullException.ThrowIfNull(autor);
        if (ImpedimentoDeData(ano, mes, hoje) is { } impedimento)
        {
            throw new RegraVioladaException(impedimento, "mes");
        }

        if (profissionalId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o profissional.", "profissional");
        }

        if (contraparteId == Guid.Empty)
        {
            throw new RegraVioladaException("Informe a quem pagar.", "contraparte");
        }

        if (calculo.Linhas.Count == 0 || calculo.Total <= 0)
        {
            throw new RegraVioladaException("Não há valor de repasse a fechar nesta competência.", "mes");
        }

        var f = new FechamentoDeRepasse
        {
            Id = Guid.NewGuid(),
            ProfissionalId = profissionalId,
            Ano = ano,
            Mes = mes,
            Total = calculo.Total,
            ContraparteId = contraparteId,
            FechadoEm = agora,
            FechadoPorId = autor.Id,
            FechadoPorNome = autor.Nome,
        };
        f._itens.AddRange(calculo.Linhas.Select(l => ItemDoFechamentoDeRepasse.De(f.Id, l)));
        return f;
    }

    /// <summary>Liga a conta a pagar gerada no mesmo salvamento. Só uma vez.</summary>
    public void LigarAoTitulo(Guid tituloId)
    {
        if (TituloId != Guid.Empty)
        {
            throw new RegraVioladaException("Este fechamento já tem a conta a pagar dele.", "titulo");
        }

        TituloId = tituloId;
    }
}
