// PROVISÓRIO (Design, 26/11/2026): os contratos do caixa simples (Shared/CDML/caixa-simples/CONTRATOS.md) enquanto o ramo
// financeiro/caixa-simples não tem o código. Serve para desenhar e conferir as telas na prévia. SAI INTEIRO ao juntar o ramo do
// Financeiro (os tipos verdadeiros moram em CDML.Aplicacao.Recepcao e a ligação em CDML.Web.Contratos/Ligacoes).
#pragma warning disable CA1050, CA1812, CA1822, CA1002, MA0048
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Aplicacao.Recepcao
{
    public enum TipoDoLancamentoDoDia { Entrada = 1, Saida = 2 }

    public enum SituacaoDoLancamento { Valido = 1, EstornoPedido = 2, Estornado = 3 }

    public sealed record LancamentoDoDia(Guid Id, TipoDoLancamentoDoDia Tipo, DateTimeOffset Em, string Descricao, string? Paciente, FormaNoBalcao Forma,
        decimal Valor, string LancadoPor, SituacaoDoLancamento Situacao, Guid? RecebimentoId, string? Categoria, string? NumeroDoComprovante);

    public sealed record TotalPorForma(FormaNoBalcao Forma, decimal Entrou, decimal Saiu)
    {
        public decimal Saldo => Entrou - Saiu;
    }

    public sealed record DiaDasEntradasESaidas(DateOnly Dia, decimal Entrou, decimal Saiu, decimal Saldo, IReadOnlyList<TotalPorForma> PorForma,
        IReadOnlyList<LancamentoDoDia> Lancamentos, IReadOnlyList<string> QuemLancou, bool Fechado, DateTimeOffset? FechadoEm);

    public sealed record FiltroDoDia(DateOnly Dia, string? QuemLancou = null, FormaNoBalcao? Forma = null);

    public sealed record CategoriaDeSaida(Guid Id, string Codigo, string Nome);
}

namespace CDML.Web.Contratos
{
    using CDML.Aplicacao.Recepcao;

    public interface IEntradasESaidasNaTela
    {
        Task<DiaDasEntradasESaidas> DiaAsync(FiltroDoDia filtro, CancellationToken ct = default);

        Task<IReadOnlyList<CategoriaDeSaida>> CategoriasDeSaidaAsync(CancellationToken ct = default);

        /// <summary>Campos: Valor, Forma, Motivo, Categoria.</summary>
        Task<ResultadoDaAcao> LancarSaidaAsync(decimal? valor, FormaNoBalcao? forma, string? motivo, Guid? categoriaId, Guid chave, CancellationToken ct = default);
    }
}

namespace CDML.Web.Provisorio
{
    using CDML.Aplicacao.Recepcao;

    public static class RdoProvisorio
    {
        public static readonly TipoDeRelatorio Rdo = (TipoDeRelatorio)8;
    }

    /// <summary>A prévia provisória: as entradas são os recebimentos reais da prévia (o turno de quem está logado); as saídas ficam em memória.</summary>
    public sealed class EntradasESaidasProvisorias(IBalcaoNaTela balcao, CDML.Aplicacao.Portas.IUsuarioAtual usuario, CDML.Aplicacao.Portas.IRelogio relogio) : IEntradasESaidasNaTela
    {
        private static readonly List<LancamentoDoDia> Saidas = [];
        private static readonly IReadOnlyList<CategoriaDeSaida> Categorias =
        [
            new(Guid.Parse("00000000-0000-0000-0000-000000000999"), "9.99", "Outras despesas"),
            new(Guid.Parse("00000000-0000-0000-0000-000000000501"), "5.01", "Material de escritório"),
            new(Guid.Parse("00000000-0000-0000-0000-000000000502"), "5.02", "Copa e limpeza"),
        ];

        public async Task<DiaDasEntradasESaidas> DiaAsync(FiltroDoDia filtro, CancellationToken ct = default)
        {
            var entradas = filtro.Dia == relogio.Hoje
                ? (await balcao.TurnoAsync(ct)).Recebimentos.Select(r => new LancamentoDoDia(r.RecebimentoId, TipoDoLancamentoDoDia.Entrada, r.RecebidoEm, r.Referente, r.Paciente,
                    Forma(r.Formas), r.Total, usuario.Nome, r.Situacao switch { SituacaoDoRecebimento.Estornado => SituacaoDoLancamento.Estornado, SituacaoDoRecebimento.EstornoPedido => SituacaoDoLancamento.EstornoPedido, _ => SituacaoDoLancamento.Valido },
                    r.RecebimentoId, null, r.NumeroFormatado)).ToList()
                : [];
            var todos = entradas.Concat(Saidas.Where(s => DateOnly.FromDateTime(s.Em.ToOffset(TimeSpan.FromHours(-3)).DateTime) == filtro.Dia)).ToList();
            var validos = todos.Where(l => l.Situacao != SituacaoDoLancamento.Estornado).ToList();
            var porForma = new[] { FormaNoBalcao.Dinheiro, FormaNoBalcao.Pix, FormaNoBalcao.CartaoDeDebito, FormaNoBalcao.CartaoDeCredito }
                .Select(f => new TotalPorForma(f, validos.Where(l => l.Forma == f && l.Tipo == TipoDoLancamentoDoDia.Entrada).Sum(l => l.Valor),
                    validos.Where(l => l.Forma == f && l.Tipo == TipoDoLancamentoDoDia.Saida).Sum(l => l.Valor))).ToList();
            var entrou = porForma.Sum(f => f.Entrou);
            var saiu = porForma.Sum(f => f.Saiu);
            var filtrados = todos.Where(l => (filtro.QuemLancou is null || l.LancadoPor == filtro.QuemLancou) && (filtro.Forma is null || l.Forma == filtro.Forma))
                .OrderByDescending(l => l.Em).ToList();
            var fechado = filtro.Dia < relogio.Hoje;
            return new DiaDasEntradasESaidas(filtro.Dia, entrou, saiu, entrou - saiu, porForma, filtrados, todos.Select(l => l.LancadoPor).Distinct().ToList(),
                fechado, fechado ? new DateTimeOffset(filtro.Dia.AddDays(1).ToDateTime(new TimeOnly(0, 5)), TimeSpan.FromHours(-3)) : null);
        }

        public Task<IReadOnlyList<CategoriaDeSaida>> CategoriasDeSaidaAsync(CancellationToken ct = default) => Task.FromResult(Categorias);

        public Task<ResultadoDaAcao> LancarSaidaAsync(decimal? valor, FormaNoBalcao? forma, string? motivo, Guid? categoriaId, Guid chave, CancellationToken ct = default)
        {
            var erros = new Dictionary<string, string>();
            if (valor is not > 0) erros["Valor"] = "Informe o valor da saída (maior que zero).";
            if (forma is null) erros["Forma"] = "Escolha a forma.";
            if (string.IsNullOrWhiteSpace(motivo)) erros["Motivo"] = "Diga o motivo: fica na trilha e no RDO.";
            if (categoriaId is null) erros["Categoria"] = "Escolha a categoria.";
            if (erros.Count > 0) return Task.FromResult(new ResultadoDaAcao(false, "A saída não foi lançada.", erros));
            if (Saidas.Any(s => s.Id == chave)) return Task.FromResult(ResultadoDaAcao.Feito("Saída lançada."));
            var cat = Categorias.First(c => c.Id == categoriaId);
            Saidas.Add(new LancamentoDoDia(chave, TipoDoLancamentoDoDia.Saida, relogio.Agora, motivo!.Trim(), null, forma!.Value, valor!.Value, usuario.Nome,
                SituacaoDoLancamento.Valido, null, $"{cat.Codigo} {cat.Nome}", null));
            return Task.FromResult(ResultadoDaAcao.Feito($"Saída de {CDML.Web.Design.Formato.Dinheiro(valor.Value)} lançada."));
        }

        private static FormaNoBalcao Forma(string formas) => formas.ToLowerInvariant() switch
        {
            var f when f.StartsWith("pix", StringComparison.Ordinal) => FormaNoBalcao.Pix,
            var f when f.Contains("débito", StringComparison.Ordinal) => FormaNoBalcao.CartaoDeDebito,
            var f when f.Contains("crédito", StringComparison.Ordinal) => FormaNoBalcao.CartaoDeCredito,
            _ => FormaNoBalcao.Dinheiro,
        };
    }
}
#pragma warning restore CA1050, CA1812, CA1822, CA1002, MA0048
