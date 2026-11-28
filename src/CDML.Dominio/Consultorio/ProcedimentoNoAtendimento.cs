using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// Um procedimento que o profissional fez no atendimento particular (curativo, infiltração, eletrocardiograma), tirado da
/// tabela do particular, com a quantidade. O valor fica congelado na hora de marcar (o preço da tabela pode mudar depois).
/// Enquanto o atendimento está aberto, o profissional tira o que marcou errado: o item fica, como removido, com quem e quando.
/// Finalizado, nada muda: o balcão cobra o que estava marcado.
/// </summary>
public sealed class ProcedimentoNoAtendimento
{
    public const int QuantidadeMaxima = 20;

    private ProcedimentoNoAtendimento()
    {
        Descricao = string.Empty;
        MarcadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AtendimentoId { get; private set; }

    /// <summary>O agendamento do atendimento: é por ele que o balcão acha o que cobrar.</summary>
    public Guid AgendamentoId { get; private set; }

    /// <summary>A linha da tabela do particular de onde saiu o preço.</summary>
    public Guid PrecoDoParticularId { get; private set; }

    public string? Codigo { get; private set; }

    public string Descricao { get; private set; }

    public int Quantidade { get; private set; }

    public decimal ValorUnitario { get; private set; }

    /// <summary>Quantidade × valor unitário, em duas casas.</summary>
    public decimal Valor { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset MarcadoEm { get; private set; }

    public string MarcadoPorNome { get; private set; }

    public DateTimeOffset? RemovidoEm { get; private set; }

    public string? RemovidoPorNome { get; private set; }

    /// <summary>Marca o procedimento feito. Só no atendimento aberto e com um preço da tabela que tenha código de procedimento.</summary>
    public static ProcedimentoNoAtendimento Marcar(AtendimentoClinico atendimento, PrecoDoParticular preco, int quantidade, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(preco);
        ArgumentNullException.ThrowIfNull(autor);
        if (atendimento.Finalizado)
        {
            throw new RegraVioladaException("O atendimento já foi finalizado: o balcão cobra o que estava marcado.", "procedimento");
        }

        if (preco.CodigoDoProcedimento is null)
        {
            throw new RegraVioladaException("Escolha um procedimento da tabela do particular (a consulta já entra sozinha).", "procedimento");
        }

        if (quantidade is < 1 or > QuantidadeMaxima)
        {
            throw new RegraVioladaException($"A quantidade vai de 1 a {QuantidadeMaxima}.", "quantidade");
        }

        return new ProcedimentoNoAtendimento
        {
            Id = Guid.NewGuid(), AtendimentoId = atendimento.Id, AgendamentoId = atendimento.AgendamentoId, PrecoDoParticularId = preco.Id,
            Codigo = preco.CodigoDoProcedimento, Descricao = preco.Descricao, Quantidade = quantidade, ValorUnitario = preco.Valor,
            Valor = RegrasDosProcedimentos.Valor(preco.Valor, quantidade), Ativo = true, MarcadoEm = agora, MarcadoPorNome = autor.Nome,
        };
    }

    /// <summary>Tira o procedimento marcado errado (só no atendimento aberto). O item fica guardado, como removido.</summary>
    public void Remover(AtendimentoClinico atendimento, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(autor);
        if (atendimento.Id != AtendimentoId)
        {
            throw new RegraVioladaException("Este procedimento é de outro atendimento: recarregue a tela.", "procedimento");
        }

        if (atendimento.Finalizado)
        {
            throw new RegraVioladaException("O atendimento já foi finalizado: o balcão cobra o que estava marcado.", "procedimento");
        }

        if (!Ativo)
        {
            throw new RegraVioladaException("Este procedimento já foi tirado.", "procedimento");
        }

        Ativo = false;
        RemovidoEm = agora;
        RemovidoPorNome = autor.Nome;
    }
}

/// <summary>
/// A conta do particular num lugar só: o consultório (ao finalizar) e o balcão (ao receber) somam do mesmo jeito. A consulta
/// vem da tabela do particular pelo agendamento; os procedimentos marcados somam por cima.
/// </summary>
public static class RegrasDosProcedimentos
{
    public static decimal Valor(decimal unitario, int quantidade) => Math.Round(unitario * quantidade, 2, MidpointRounding.AwayFromZero);

    public static decimal Soma(IEnumerable<ProcedimentoNoAtendimento> procedimentos)
    {
        ArgumentNullException.ThrowIfNull(procedimentos);
        return procedimentos.Where(p => p.Ativo).Sum(p => p.Valor);
    }

    /// <summary>
    /// O valor que o balcão propõe: a consulta da tabela mais os procedimentos. Sem preço da consulta e sem procedimento, nulo
    /// (a tabela não sabe; o balcão informa). Sem preço da consulta mas com procedimento, só os procedimentos: a consulta sem
    /// preço continua sendo avisada pelo balcão.
    /// </summary>
    public static decimal? ValorNoBalcao(decimal? consulta, IEnumerable<ProcedimentoNoAtendimento> procedimentos)
    {
        var soma = Soma(procedimentos);
        return consulta is null && soma == 0 ? null : (consulta ?? 0) + soma;
    }

    /// <summary>Os preços da tabela que são procedimento (têm código) e servem para o profissional hoje, o mais específico de cada código.</summary>
    public static IReadOnlyList<PrecoDoParticular> Opcoes(IEnumerable<PrecoDoParticular> precos, Guid profissionalId, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(precos);
        return precos.Where(p => p.CodigoDoProcedimento is not null && p.ConvenioId is null && p.VigenteEm(hoje) && (p.ProfissionalId is null || p.ProfissionalId == profissionalId))
            .GroupBy(p => (p.Tipo, p.CodigoDoProcedimento))
            .Select(g => g.OrderByDescending(p => p.Especificidade).ThenByDescending(p => p.VigenteDe).First())
            .OrderBy(p => p.Descricao, StringComparer.CurrentCulture)
            .ToList();
    }
}

/// <summary>
/// A glicemia capilar medida no atendimento, em mg/dL (o sinal vital que a v7 não tinha). Fica na ficha para o gráfico ao longo
/// do tempo. Dado de saúde: só o profissional de saúde lê. Medida errada se corrige com outra medida (nada se apaga).
/// </summary>
public sealed class GlicemiaNoAtendimento
{
    public const int Minima = 10;
    public const int Maxima = 1000;

    private GlicemiaNoAtendimento()
    {
        MedidaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AtendimentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public int Valor { get; private set; }

    /// <summary>Em jejum (ou não): muda a leitura do número.</summary>
    public bool Jejum { get; private set; }

    public DateTimeOffset MedidaEm { get; private set; }

    public string MedidaPorNome { get; private set; }

    public static GlicemiaNoAtendimento Registrar(AtendimentoClinico atendimento, int valor, bool jejum, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(autor);
        if (atendimento.Finalizado)
        {
            throw new RegraVioladaException("O atendimento já foi finalizado: registre a glicemia no próximo.", "glicemia");
        }

        if (valor is < Minima or > Maxima)
        {
            throw new RegraVioladaException($"A glicemia vai de {Minima} a {Maxima} mg/dL: confira o número.", "glicemia");
        }

        return new GlicemiaNoAtendimento
        {
            Id = Guid.NewGuid(), AtendimentoId = atendimento.Id, PacienteId = atendimento.PacienteId, Valor = valor, Jejum = jejum, MedidaEm = agora, MedidaPorNome = autor.Nome,
        };
    }
}

/// <summary>As contas dos sinais vitais ao longo do tempo (o gráfico só desenha).</summary>
public static class RegrasDosSinais
{
    /// <summary>IMC = peso (kg) ÷ altura (m)², com uma casa. Nulo sem peso ou sem altura.</summary>
    public static decimal? Imc(decimal? pesoKg, int? alturaCm)
    {
        if (pesoKg is not > 0 || alturaCm is not > 0)
        {
            return null;
        }

        var metros = alturaCm.Value / 100m;
        return Math.Round(pesoKg.Value / (metros * metros), 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>A altura que vale para o IMC: a da medida, ou a última medida antes dela (adulto não mede a altura toda vez).</summary>
    public static int? AlturaParaImc(int? daMedida, int? ultimaConhecida) => daMedida ?? ultimaConhecida;
}
