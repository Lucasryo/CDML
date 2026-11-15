using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento;

// Lotes de guias (docs/decisoes/lote-de-guias.md): o arquivo XML TISS das guias já baixadas, por convênio, competência e
// tipo. O sistema GERA o arquivo; a pessoa entrega no portal do convênio e registra a entrega. Nada aqui envia nada.

/// <summary>Um convênio, uma competência e um tipo de guia: o que vira um lote (ou mais de um, a cada 100 guias).</summary>
public sealed record PedidoDeLote(Guid ConvenioId, DateOnly Competencia, TipoDeGuia Tipo);

/// <summary>
/// As guias baixadas que ainda não estão em lote, de um convênio, competência e tipo.
/// </summary>
/// <param name="Lotes">Quantos lotes saem delas (o padrão aceita até 100 guias por lote).</param>
/// <param name="Impedimento">O que falta para gerar o lote deste convênio (frase para a tela); nulo quando dá para gerar.</param>
public sealed record GrupoSemLote(Guid ConvenioId, string Convenio, DateOnly Competencia, TipoDeGuia Tipo, int Guias, decimal Valor, int Lotes, string? Impedimento);

/// <summary>Um lote na lista, sem o arquivo (o arquivo vem por <see cref="IServicoDeLotes.ArquivoAsync"/>).</summary>
public sealed record LoteNaLista(
    Guid LoteId,
    long Numero,
    Guid ConvenioId,
    string Convenio,
    DateOnly Competencia,
    TipoDeGuia Tipo,
    int Guias,
    decimal Valor,
    SituacaoDoLote Situacao,
    DateTimeOffset GeradoEm,
    string GeradoPor,
    string NomeDoArquivo,
    string Hash,
    DateOnly? EntregueEm,
    string? Protocolo,
    string? EntregaRegistradaPor,
    DateTimeOffset? CanceladoEm,
    string? CanceladoPor,
    string? MotivoDoCancelamento);

/// <summary>Os números do topo da aba Lotes. Tudo contado do banco; nada estimado.</summary>
/// <param name="BaixadasSemLote">Guias baixadas que ainda não estão em nenhum lote que vale.</param>
/// <param name="GeradosNoMes">Lotes gerados no mês de hoje (sem os cancelados).</param>
/// <param name="EntreguesNoMes">Lotes com entrega registrada no mês de hoje.</param>
/// <param name="AguardandoEntrega">Lotes gerados que ainda não tiveram a entrega registrada (de qualquer mês).</param>
public sealed record ResumoDosLotes(int BaixadasSemLote, decimal ValorSemLote, int GeradosNoMes, int EntreguesNoMes, int AguardandoEntrega, decimal ValorAguardando);

/// <summary>
/// A aba Lotes inteira. <see cref="ImpedimentoDaClinica"/> não nulo: nenhum lote se gera (falta o CNES ou o nome da clínica) e a
/// frase diz o que cadastrar em Integrações › Dados da clínica.
/// </summary>
public sealed record PainelDosLotes(string? ImpedimentoDaClinica, IReadOnlyList<GrupoSemLote> SemLote, IReadOnlyList<LoteNaLista> Lotes, ResumoDosLotes Resumo);

/// <summary>Uma guia do lote, com o que a pessoa reconhece (paciente, atendimento, número do portal) e o valor que foi no arquivo.</summary>
public sealed record GuiaNoLote(Guid GuiaId, long Numero, string Paciente, DateOnly DataDoAtendimento, string? NumeroNoPortal, decimal Valor);

public sealed record DetalheDoLote(LoteNaLista Lote, IReadOnlyList<GuiaNoLote> Guias);

/// <summary>O que a geração gravou: os lotes, com número e convênio, as guias e o valor.</summary>
public sealed record LotesGerados(IReadOnlyList<LoteNaLista> Lotes)
{
    public int Guias => Lotes.Sum(l => l.Guias);

    public decimal Valor => Lotes.Sum(l => l.Valor);
}

/// <summary>
/// Os lotes de guias para os convênios. Gerar grava inteiro ou não grava: com qualquer falha no padrão TISS, nenhum lote é
/// gravado e a mensagem diz qual guia e o quê (uma linha por falha, depois da primeira linha). Pede Faturamento.Baixar para
/// gerar, registrar a entrega e cancelar; Faturamento.Ver para ler e baixar o arquivo.
/// </summary>
public interface IServicoDeLotes
{
    Task<PainelDosLotes> LerAsync(CancellationToken ct = default);

    /// <summary>O lote com as guias dele; nulo se não existe.</summary>
    Task<DetalheDoLote?> DetalharAsync(Guid loteId, CancellationToken ct = default);

    /// <summary>O arquivo XML exatamente como foi gerado (os bytes do hash); nulo se o lote não existe.</summary>
    Task<ArquivoGerado?> ArquivoAsync(Guid loteId, CancellationToken ct = default);

    /// <summary>Gera os lotes das guias baixadas sem lote dos pedidos (todos, quando a lista vem vazia), num salvamento só.</summary>
    Task<Resultado<LotesGerados>> GerarAsync(IReadOnlyList<PedidoDeLote> pedidos, CancellationToken ct = default);

    /// <summary>A pessoa entregou o arquivo no portal: o dia e o protocolo. Campos: data, protocolo.</summary>
    Task<Resultado> RegistrarEntregaAsync(Guid loteId, DateOnly? data, string? protocolo, CancellationToken ct = default);

    /// <summary>Cancela antes da entrega, com motivo (campo motivo); as guias voltam a poder entrar em outro lote.</summary>
    Task<Resultado> CancelarAsync(Guid loteId, string? motivo, CancellationToken ct = default);
}
