using System.Globalization;

namespace CDML.Dominio.Financeiro;

/// <summary>
/// Modelo de conta que se repete (aluguel, salário, contrato). Gera um título por competência,
/// com a chave "recorrencia:{id}:{aaaa-mm}" que é única no banco: rodar a geração duas vezes não
/// duplica. Alterar a recorrência vale só daqui para a frente: títulos já pagos e meses
/// anteriores à vigência não mudam.
/// </summary>
public sealed class Recorrencia
{
    private readonly List<RateioDoTitulo> _rateio = [];

    private Recorrencia()
    {
        Descricao = string.Empty;
    }

    public Guid Id { get; private set; }

    public NaturezaDoTitulo Natureza { get; private set; }

    public Guid ContraparteId { get; private set; }
    /// <summary>
    /// Só pela mescla de cadastros duplicados de paciente (a MESMA pessoa cadastrada duas vezes, decisão em
    /// docs/decisoes/recepcao.md): o registro passa para o cadastro que fica. Nada mais muda — valor, situação e trilha ficam.
    /// </summary>
    public void TransferirContraparte(Guid contraparteId) => ContraparteId = contraparteId;


    public string Descricao { get; private set; }

    public Guid CategoriaId { get; private set; }

    public decimal Valor { get; private set; }

    /// <summary>Dia do vencimento no mês (1 a 31; em mês mais curto, vira o último dia).</summary>
    public int DiaDoVencimento { get; private set; }

    /// <summary>1 = mensal, 2 = bimestral, 3 = trimestral, 6 = semestral, 12 = anual.</summary>
    public int IntervaloEmMeses { get; private set; }

    /// <summary>Primeira competência (dia 1).</summary>
    public DateOnly Inicio { get; private set; }

    /// <summary>Última competência (dia 1), se tiver fim.</summary>
    public DateOnly? Fim { get; private set; }

    /// <summary>Desde qual competência valem os dados atuais (a última alteração).</summary>
    public DateOnly VigenteDesde { get; private set; }

    /// <summary>Competência (dia 1) desde a qual a recorrência está pausada; nulo quando não está.</summary>
    public DateOnly? PausadaDesde { get; private set; }

    /// <summary>
    /// A geração só considera competências a partir daqui. Começa no início e avança ao reativar:
    /// os meses da pausa não são gerados depois.
    /// </summary>
    public DateOnly GerarAPartirDe { get; private set; }

    public bool Pausada => PausadaDesde is not null;

    public IReadOnlyList<RateioDoTitulo> Rateio => _rateio;

    public bool Ativa { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public string CriadaPorNome { get; private set; } = string.Empty;

    public static Recorrencia Criar(
        NaturezaDoTitulo natureza, Guid contraparteId, string descricao, Guid categoriaId, decimal valor, int diaDoVencimento,
        int intervaloEmMeses, DateOnly inicio, DateOnly? fim, IReadOnlyList<ParteDoRateio>? rateio, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (contraparteId == Guid.Empty)
        {
            throw new RegraVioladaException(natureza == NaturezaDoTitulo.Receber ? "Informe de quem receber." : "Informe a quem pagar.", "contraparte");
        }

        if (intervaloEmMeses is not (1 or 2 or 3 or 6 or 12))
        {
            throw new RegraVioladaException("A repetição é mensal, bimestral, trimestral, semestral ou anual.", "intervalo");
        }

        var r = new Recorrencia
        {
            Id = Guid.NewGuid(),
            Natureza = natureza,
            ContraparteId = contraparteId,
            IntervaloEmMeses = intervaloEmMeses,
            Inicio = Titulo.PrimeiroDia(inicio),
            VigenteDesde = Titulo.PrimeiroDia(inicio),
            GerarAPartirDe = Titulo.PrimeiroDia(inicio),
            Ativa = true,
            CriadaEm = agora,
            CriadaPorNome = autor.Nome,
        };
        r.DefinirDados(descricao, categoriaId, valor, diaDoVencimento, rateio);
        r.DefinirFim(fim);
        return r;
    }

    public static string ChaveDa(Guid recorrenciaId, DateOnly competencia) =>
        $"recorrencia:{recorrenciaId:N}:{competencia.ToString("yyyy-MM", CultureInfo.InvariantCulture)}";

    public string ChaveDa(DateOnly competencia) => ChaveDa(Id, competencia);

    /// <summary>A data combinada de uma competência (antes do ajuste de dia útil).</summary>
    public DateOnly VencimentoDa(DateOnly competencia) =>
        new(competencia.Year, competencia.Month, Math.Min(DiaDoVencimento, DateTime.DaysInMonth(competencia.Year, competencia.Month)));

    /// <summary>Competências que vencem até <paramref name="ate"/> (inclusive), da primeira à última.</summary>
    public IEnumerable<DateOnly> CompetenciasAte(DateOnly ate)
    {
        if (!Ativa || Pausada)
        {
            yield break;
        }

        for (var c = Inicio; (Fim is null || c <= Fim) && VencimentoDa(c) <= ate; c = c.AddMonths(IntervaloEmMeses))
        {
            if (c >= GerarAPartirDe)
            {
                yield return c;
            }
        }
    }

    /// <summary>Altera daqui para a frente: <paramref name="aPartirDe"/> não pode ser mês já passado.</summary>
    public void Alterar(string descricao, Guid categoriaId, decimal valor, int diaDoVencimento, IReadOnlyList<ParteDoRateio>? rateio, DateOnly aPartirDe, DateOnly hoje)
    {
        var desde = Titulo.PrimeiroDia(aPartirDe);
        if (desde < Titulo.PrimeiroDia(hoje))
        {
            throw new RegraVioladaException("A alteração vale do mês atual para a frente: meses passados ficam como estão.", "aPartirDe");
        }

        DefinirDados(descricao, categoriaId, valor, diaDoVencimento, rateio);
        VigenteDesde = desde < Inicio ? Inicio : desde;
    }

    /// <summary>Encerra a recorrência: a última competência gerada é <paramref name="ultimaCompetencia"/>.</summary>
    public void Encerrar(DateOnly ultimaCompetencia)
    {
        var fim = Titulo.PrimeiroDia(ultimaCompetencia);
        if (fim < Inicio)
        {
            Ativa = false;
            Fim = Inicio.AddMonths(-1);
            return;
        }

        Fim = fim;
    }

    /// <summary>Pausa a partir de uma competência (mês atual ou futuro). Nada é gerado enquanto pausada.</summary>
    public void Pausar(DateOnly aPartirDe, DateOnly hoje)
    {
        if (Pausada)
        {
            throw new RegraVioladaException("Esta recorrência já está pausada.", "recorrencia");
        }

        var desde = Titulo.PrimeiroDia(aPartirDe);
        if (desde < Titulo.PrimeiroDia(hoje))
        {
            throw new RegraVioladaException("A pausa vale do mês atual para a frente: meses passados ficam como estão.", "aPartirDe");
        }

        PausadaDesde = desde < Inicio ? Inicio : desde;
    }

    /// <summary>Volta a gerar a partir de uma competência (mês atual ou futuro); os meses da pausa ficam de fora.</summary>
    public void Reativar(DateOnly aPartirDe, DateOnly hoje)
    {
        if (!Pausada)
        {
            throw new RegraVioladaException("Esta recorrência não está pausada.", "recorrencia");
        }

        var desde = Titulo.PrimeiroDia(aPartirDe);
        if (desde < Titulo.PrimeiroDia(hoje) || desde < PausadaDesde)
        {
            throw new RegraVioladaException("A recorrência volta do mês atual para a frente, depois do início da pausa.", "aPartirDe");
        }

        PausadaDesde = null;
        GerarAPartirDe = desde;
    }

    public void Desativar() => Ativa = false;

    public void Ativar() => Ativa = true;

    private void DefinirFim(DateOnly? fim)
    {
        if (fim is { } f && Titulo.PrimeiroDia(f) < Inicio)
        {
            throw new RegraVioladaException("O fim da recorrência vem depois do início.", "fim");
        }

        Fim = fim is null ? null : Titulo.PrimeiroDia(fim.Value);
    }

    private void DefinirDados(string descricao, Guid categoriaId, decimal valor, int dia, IReadOnlyList<ParteDoRateio>? rateio)
    {
        if (string.IsNullOrWhiteSpace(descricao))
        {
            throw new RegraVioladaException("Descreva a conta (por exemplo, \"Aluguel\").", "descricao");
        }

        if (categoriaId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha a categoria do plano de contas.", "categoria");
        }

        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Informe o valor (maior que zero, duas casas).", "valor");
        }

        if (dia is < 1 or > 31)
        {
            throw new RegraVioladaException("O dia do vencimento vai de 1 a 31.", "dia");
        }

        Descricao = descricao.Trim();
        CategoriaId = categoriaId;
        Valor = valor;
        DiaDoVencimento = dia;
        _rateio.Clear();
        _rateio.AddRange(RateioDoTitulo.Validar(rateio));
    }
}
