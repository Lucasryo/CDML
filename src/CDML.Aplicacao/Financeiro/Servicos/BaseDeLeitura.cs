using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>Parcela com os dados do título, da contraparte e da categoria: a forma comum das listas e relatórios.</summary>
public sealed class ParcelaComTitulo
{
    public Guid ParcelaId { get; init; }

    public Guid TituloId { get; init; }

    public NaturezaDoTitulo Natureza { get; init; }

    public DateOnly Vencimento { get; init; }

    public DateOnly Competencia { get; init; }

    public decimal Valor { get; init; }

    public decimal ValorBaixado { get; init; }

    public int Numero { get; init; }

    public int Total { get; init; }

    public Guid ContraparteId { get; init; }

    public string Contraparte { get; init; } = string.Empty;

    public TipoDeContraparte TipoDeContraparte { get; init; }

    public string Descricao { get; init; } = string.Empty;

    public string? Documento { get; init; }

    public Guid CategoriaId { get; init; }

    public string Categoria { get; init; } = string.Empty;

    public bool Cancelado { get; init; }

    public Guid? RecorrenciaId { get; init; }

    public OrigemDoTitulo Origem { get; init; }

    public DateTimeOffset? AprovadaEm { get; init; }

    public DateTimeOffset? RecusadaEm { get; init; }
}

/// <summary>Consultas reaproveitadas pelas leituras, relatórios e exportação. Toda regra de "aberto", "vencido" e rótulo mora aqui.</summary>
internal static class BaseDeLeitura
{
    public static IQueryable<ParcelaComTitulo> Parcelas(IDadosDoFinanceiro dados) =>
        from p in dados.Ler<Parcela>()
        join t in dados.Ler<Titulo>() on p.TituloId equals t.Id
        join c in dados.Ler<Contraparte>() on t.ContraparteId equals c.Id
        join g in dados.Ler<Categoria>() on t.CategoriaId equals g.Id
        select new ParcelaComTitulo
        {
            ParcelaId = p.Id,
            TituloId = t.Id,
            Natureza = t.Natureza,
            Vencimento = p.Vencimento,
            Competencia = t.Competencia,
            Valor = p.Valor,
            ValorBaixado = p.ValorBaixado,
            Numero = p.Numero,
            Total = dados.Ler<Parcela>().Count(o => o.TituloId == t.Id),
            ContraparteId = c.Id,
            Contraparte = c.Nome,
            TipoDeContraparte = c.Tipo,
            Descricao = t.Descricao,
            Documento = t.Documento,
            CategoriaId = g.Id,
            Categoria = g.Nome,
            Cancelado = t.CanceladoEm != null,
            RecorrenciaId = t.RecorrenciaId,
            Origem = t.Origem,
            AprovadaEm = p.AprovadaEm,
            RecusadaEm = p.RecusadaEm,
        };

    /// <summary>
    /// O filtro da lista de títulos (natureza, vencimento, contraparte, categoria, origem e busca), sem a
    /// situação. A lista e os totais dos chips usam este mesmo filtro.
    /// </summary>
    public static IQueryable<ParcelaComTitulo> Filtrar(IQueryable<ParcelaComTitulo> q, FiltroDeTitulos filtro)
    {
        q = q.Where(p => p.Natureza == filtro.Natureza);
        if (filtro.VencimentoDe is { } de)
        {
            q = q.Where(p => p.Vencimento >= de);
        }

        if (filtro.VencimentoAte is { } ate)
        {
            q = q.Where(p => p.Vencimento <= ate);
        }

        if (filtro.TipoDeContraparte is { } tipo)
        {
            q = q.Where(p => p.TipoDeContraparte == tipo);
        }

        if (filtro.ContraparteId is { } contraparte)
        {
            q = q.Where(p => p.ContraparteId == contraparte);
        }

        if (filtro.CategoriaId is { } categoria)
        {
            q = q.Where(p => p.CategoriaId == categoria);
        }

        if (filtro.Origem is { } origem)
        {
            q = q.Where(p => p.Origem == origem);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Busca))
        {
            var termo = filtro.Busca.Trim().ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // Expressão traduzida para SQL (upper do PostgreSQL).
            q = q.Where(p => p.Contraparte.ToUpper().Contains(termo) || p.Descricao.ToUpper().Contains(termo) || (p.Documento != null && p.Documento.ToUpper().Contains(termo)));
#pragma warning restore CA1304, CA1311, CA1862
        }

        return q;
    }

    public static IQueryable<ParcelaComTitulo> Abertas(IQueryable<ParcelaComTitulo> q) => q.Where(p => !p.Cancelado && p.ValorBaixado < p.Valor);

    /// <summary>Entra no "sentido de entrada": entrada original, ou estorno de uma saída.</summary>
    public static IQueryable<Movimento> Entradas(IQueryable<Movimento> q) =>
        q.Where(m => (m.Tipo != TipoDeMovimento.Estorno && m.Valor > 0) || (m.Tipo == TipoDeMovimento.Estorno && m.Valor < 0));

    public static IQueryable<Movimento> Saidas(IQueryable<Movimento> q) =>
        q.Where(m => (m.Tipo != TipoDeMovimento.Estorno && m.Valor < 0) || (m.Tipo == TipoDeMovimento.Estorno && m.Valor > 0));

    /// <summary>
    /// O que entrou na clínica no período: as entradas sem transferências (estorno descontado). É a regra ÚNICA do "Entrou"
    /// do Início, dos Indicadores e do Fluxo, e do "Entrou na clínica" do relatório de Produção (G23).
    /// </summary>
    public static IQueryable<Movimento> EntrouNoPeriodo(IQueryable<Movimento> q, DateOnly inicio, DateOnly fim) =>
        Entradas(SemTransferencias(q.Where(m => m.Data >= inicio && m.Data <= fim)));

    /// <summary>
    /// v122 (R2-1, R2-7): o que já aconteceu. Lançamento com data à frente (estorno ou conta lançada para amanhã) não entra no saldo
    /// nem no "Entrou" de hoje: a mesma regra do "Saldo hoje" da Projeção de caixa (<c>SaldoAteAsync(null, hoje)</c>).
    /// </summary>
    public static IQueryable<Movimento> AteHoje(IQueryable<Movimento> q, DateOnly hoje) => q.Where(m => m.Data <= hoje);

    /// <summary>Movimentos que mudam o dinheiro da clínica (transferência só muda de lugar).</summary>
    public static IQueryable<Movimento> SemTransferencias(IQueryable<Movimento> q) => q.Where(m => m.TransferenciaId == null);

    public static string Rotulo(NaturezaDoTitulo natureza, SituacaoDaParcela situacao, DateOnly vencimento, DateOnly hoje, SituacaoDaAprovacao aprovacao)
    {
        var receber = natureza == NaturezaDoTitulo.Receber;
        if (situacao is SituacaoDaParcela.Aberta or SituacaoDaParcela.Vencida && aprovacao == SituacaoDaAprovacao.Aguardando)
        {
            return "Aguardando aprovação";
        }

        if (situacao is SituacaoDaParcela.Aberta or SituacaoDaParcela.Vencida && aprovacao == SituacaoDaAprovacao.Recusada)
        {
            return "Recusada pelo gestor";
        }

        return situacao switch
        {
            SituacaoDaParcela.Cancelada => receber ? "Cancelado" : "Cancelada",
            SituacaoDaParcela.Quitada => receber ? "Recebido" : "Paga",
            SituacaoDaParcela.EmParte => receber ? "Recebido em parte" : "Paga em parte",
            SituacaoDaParcela.Vencida => receber ? "Vencido" : "Vencida",
            _ => vencimento == hoje ? "Vence hoje" : "Em aberto",
        };
    }

    public static SituacaoDaAprovacao Aprovacao(ParcelaComTitulo p, decimal? limite)
    {
        if (p.RecusadaEm is not null)
        {
            return SituacaoDaAprovacao.Recusada;
        }

        if (p.Natureza != NaturezaDoTitulo.Pagar || limite is null || p.Valor <= limite)
        {
            return SituacaoDaAprovacao.NaoExige;
        }

        return p.AprovadaEm is null ? SituacaoDaAprovacao.Aguardando : SituacaoDaAprovacao.Aprovada;
    }

    public static LinhaDeTitulo ParaLinha(ParcelaComTitulo p, DateOnly hoje, decimal? limite)
    {
        var situacao = Parcela.CalcularSituacao(p.Valor, p.ValorBaixado, p.Vencimento, p.Cancelado, hoje);
        // v115 (dono, 06/12/2026): o paciente paga no ato; conta de paciente vencida não existe. A linha dele segue em aberto.
        var pacienteVencido = p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte == TipoDeContraparte.Paciente && situacao == SituacaoDaParcela.Vencida;
        if (pacienteVencido) situacao = SituacaoDaParcela.Aberta;
        var aprovacao = Aprovacao(p, limite);
        var saldo = p.Cancelado ? 0 : p.Valor - p.ValorBaixado;
        return new LinhaDeTitulo(p.ParcelaId, p.TituloId, p.Natureza, p.Vencimento, p.Vencimento.DayNumber - hoje.DayNumber, p.ContraparteId, p.Contraparte, p.TipoDeContraparte,
            p.Descricao, p.Documento, p.Categoria, p.Numero, p.Total, p.RecorrenciaId is not null, p.Valor, p.ValorBaixado, saldo, situacao,
            !pacienteVencido && !p.Cancelado && saldo > 0 && p.Vencimento < hoje, Rotulo(p.Natureza, situacao, p.Vencimento, hoje, aprovacao), aprovacao);
    }
}
