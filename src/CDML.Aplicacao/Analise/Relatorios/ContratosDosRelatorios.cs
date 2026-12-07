using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>Os relatórios da central (Análise › Relatórios). A ordem é a do seletor da tela.</summary>
public enum TipoDeRelatorio
{
    Atendimentos = 1,
    Producao = 2,
    Financeiro = 3,
    Particular = 4,
    Pacientes = 5,
    Convenios = 6,

    /// <summary>A receita prevista da agenda (dono, 25/11/2026): os horários marcados × o preço, separando o já pago do a receber.</summary>
    ReceitaPrevista = 7,

    /// <summary>O RDO, relatório diário de operações (dono, 26/11/2026): dia ou mês, ocupação, produção, faturado × recebido, formas e saídas.</summary>
    Rdo = 8,

    /// <summary>v117 (TOP 5, item 2): descontos, valor fora da tabela e ajustes de valor do período: quem, quanto, para quem e por quê. Só leitura.</summary>
    DescontosEAjustes = 9
}

/// <summary>Particular ou convênio: o filtro de pagamento dos relatórios de atendimento e produção.</summary>
public enum PagamentoDoRelatorio
{
    Todos = 0,
    Particular = 1,
    Convenio = 2,

    /// <summary>v114: só o particular pela tabela de um convênio sem ANS (assistência ou cartão). Também entra em "Particular".</summary>
    Assistencia = 3
}

/// <summary>
/// O pedido de um relatório: o tipo, o período (as duas datas inclusive, até <see cref="CentralDeRelatorios.MaximoDeDias"/>)
/// e os filtros. Filtro nulo é "todos". O filtro que não vale para o relatório escolhido é ignorado e não aparece no resumo.
/// </summary>
/// <param name="TipoDeAtendimentoId">O procedimento da agenda (o tipo de atendimento que a clínica cadastrou).</param>
/// <param name="Forma">A forma de pagamento no balcão (vale no relatório financeiro).</param>
public sealed record PedidoDeRelatorio(
    TipoDeRelatorio Tipo,
    DateOnly Inicio,
    DateOnly Fim,
    Guid? ProfissionalId = null,
    Guid? TipoDeAtendimentoId = null,
    PagamentoDoRelatorio Pagamento = PagamentoDoRelatorio.Todos,
    FormaNoBalcao? Forma = null);

/// <summary>Como uma coluna se lê e se formata (na tela, no CSV e no PDF).</summary>
public enum TipoDaColuna
{
    Texto = 0,
    Inteiro = 1,
    Dinheiro = 2,
    Percentual = 3,
    Data = 4,
    Minutos = 5,
    Dias = 6
}

/// <summary>
/// Uma célula com o próprio tipo, para a tabela em que cada linha é de um tipo (RDO: horários, %, R$ na mesma coluna). O valor
/// segue as regras de célula (nulo = sem dado); quem desenha usa <see cref="FormatoDoRelatorio.Celula"/>, que já entende.
/// </summary>
public sealed record CelulaTipada(object? Valor, TipoDaColuna Tipo);

public sealed record ColunaDoRelatorio(string Rotulo, TipoDaColuna Tipo = TipoDaColuna.Texto);

/// <summary>
/// Uma tabela do relatório. Cada célula é <see cref="string"/>, <see cref="int"/>, <see cref="decimal"/>, <see cref="DateOnly"/>
/// ou nula ("sem dado", nunca zero). <see cref="Total"/> é a linha de total, quando faz sentido somar.
/// </summary>
public sealed record TabelaDoRelatorio(string Titulo, IReadOnlyList<ColunaDoRelatorio> Colunas, IReadOnlyList<IReadOnlyList<object?>> Linhas,
    IReadOnlyList<object?>? Total = null, string? Vazio = null);

/// <summary>Um número de topo do relatório (o valor já no tipo certo; nulo = sem dado) e a linha de apoio.</summary>
public sealed record NumeroDoRelatorio(string Rotulo, object? Valor, TipoDaColuna Tipo, string? Apoio = null);

/// <summary>Uma série de barras por dia ou por grupo, para o gráfico da tela (GraficoDeBarras).</summary>
public sealed record GraficoDoRelatorio(string Descricao, IReadOnlyList<string> Rotulos, IReadOnlyList<string> Series, IReadOnlyList<IReadOnlyList<decimal?>> Grupos);

/// <summary>
/// Um relatório pronto para desenhar e exportar: a tela, o CSV e o PDF leem o mesmo objeto. <see cref="Filtros"/> é o resumo
/// legível dos filtros aplicados; <see cref="Avisos"/> diz o que o relatório não mede (nunca um número inventado).
/// </summary>
public sealed record RelatorioPronto(
    TipoDeRelatorio Tipo,
    string Titulo,
    DateOnly Inicio,
    DateOnly Fim,
    IReadOnlyList<string> Filtros,
    IReadOnlyList<NumeroDoRelatorio> Numeros,
    IReadOnlyList<TabelaDoRelatorio> Tabelas,
    IReadOnlyList<string> Avisos,
    GraficoDoRelatorio? Grafico,
    DateTimeOffset GeradoEm,
    string GeradoPor)
{
    /// <summary>v106: a linha que explica como um número de topo chega ao outro (no RDO, do Faturado ao Recebido); nula quando não há.</summary>
    public string? Ponte { get; init; }
}

public sealed record OpcaoDoRelatorio(Guid Id, string Nome);

/// <summary>
/// O que a pessoa pode pedir: os relatórios que o perfil dela vê e as opções dos filtros. <see cref="SoOProprio"/> é o
/// profissional que vê só a própria agenda: o filtro de profissional vem travado nele.
/// </summary>
public sealed record OpcoesDosRelatorios(IReadOnlyList<TipoDeRelatorio> Disponiveis, IReadOnlyList<OpcaoDoRelatorio> Profissionais,
    IReadOnlyList<OpcaoDoRelatorio> Procedimentos, Guid? SoOProprio, bool VeDinheiro);

/// <summary>A central de relatórios. Só leitura: nada aqui grava.</summary>
public interface ICentralDeRelatorios
{
    Task<OpcoesDosRelatorios> OpcoesAsync(CancellationToken ct = default);

    /// <summary>Monta o relatório. Sem permissão para ele: <see cref="UnauthorizedAccessException"/>.</summary>
    Task<RelatorioPronto> GerarAsync(PedidoDeRelatorio pedido, CancellationToken ct = default);

    /// <summary>O recebido fora do balcão no dia (Contas a receber, convênio, outra receita), a mesma parte do Recebido do RDO. Sem acesso ao RDO: <see cref="UnauthorizedAccessException"/>.</summary>
    Task<decimal> RecebidoForaDoBalcaoAsync(DateOnly dia, CancellationToken ct = default);
}
