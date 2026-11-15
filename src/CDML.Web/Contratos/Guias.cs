using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;

namespace CDML.Web.Contratos;

/// <summary>Tom do prazo de envio: vencido, perto (até 3 dias antes do prazo do convênio) ou longe. A cor segue o prazo de envio do convênio, não os dias desde o atendimento. Só Rascunho e Pronta têm prazo.</summary>
public enum TomDoPrazo
{
    Nenhum,
    Longe,
    Perto,
    Vencido
}

/// <summary>A ação da linha, pela situação e pela conferência (ux-texto-f1.md §4, "Botão na linha").</summary>
public enum AcaoDaGuia
{
    Nenhuma,
    Resolver,
    MarcarPronta,
    Baixar,
    RegistrarPagamento
}

/// <summary>
/// Uma guia como a lista a desenha: a linha do motor e o que a ligação juntou para a tela (pendências do rascunho,
/// tom e texto do prazo, vencimento do recebível da guia baixada e a ação da linha).
/// </summary>
public sealed record GuiaNaLista(
    LinhaDaGuia Linha,
    IReadOnlyList<string> Pendencias,
    TomDoPrazo Prazo,
    string? TextoDoPrazo,
    DateOnly? VenceEm,
    AcaoDaGuia Acao)
{
    public Guid Id => Linha.GuiaId;
}

/// <summary>A página da lista com o total do filtro e quantas guias há na clínica (para separar "vazio" de "filtro vazio").</summary>
public sealed record ListaDeGuiasNaTela(IReadOnlyList<GuiaNaLista> Itens, int Total, int NumeroDaPagina, int TamanhoDaPagina, decimal ValorDoFiltro, int TotalNaClinica);

/// <summary>Um procedimento da tabela do convênio com o preço vigente hoje.</summary>
public sealed record ProcedimentoDoConvenio(string CodigoTuss, string Descricao, decimal Valor);

/// <summary>Uma guia a conferir no lote (ou na linha): o id e o número que a pessoa colou.</summary>
public sealed record NumeroAConferir(Guid GuiaId, string Numero);

/// <summary>
/// As guias na tela. A regra mora no motor (IServicoDeGuias, IConsultasDoFaturamento, IServicoDeCadastrosDoFaturamento); a
/// ligação só junta leituras e traduz respostas. A dica do número no portal é a do motor (ConferirNumeroDoPortalAsync); só a
/// repetição dentro do próprio lote (que ainda não está gravado) é comparada aqui, e o motor a recusa de novo ao baixar.
/// </summary>
public interface IGuiasNaTela
{
    Task<IReadOnlyList<TotalPorSituacaoDaGuia>> TotaisAsync(FiltroDeGuias filtro, CancellationToken ct = default);

    /// <summary>Quantos rascunhos do filtro têm pendência na conferência (o apoio do chip Rascunho: "3 com pendência").</summary>
    Task<int> RascunhosComPendenciaAsync(FiltroDeGuias filtro, CancellationToken ct = default);

    Task<ListaDeGuiasNaTela> ListarAsync(FiltroDeGuias filtro, CancellationToken ct = default);

    Task<DetalheDaGuia?> DetalheAsync(Guid guiaId, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeConvenio>> ConveniosAsync(CancellationToken ct = default);

    /// <summary>Uma dica por número, na mesma ordem; nula = o número está certo ("✓"). Não grava nada.</summary>
    Task<IReadOnlyList<string?>> ConferirNumerosAsync(IReadOnlyList<NumeroAConferir> numeros, CancellationToken ct = default);

    /// <summary>Baixa (uma guia ou o lote inteiro): tudo ou nada. A mensagem de sucesso já diz o recebível.</summary>
    Task<ResultadoDaAcao> BaixarAsync(DateOnly data, IReadOnlyList<NumeroAConferir> guias, CancellationToken ct = default);

    Task<ResultadoDaAcao> CorrigirNumeroAsync(Guid guiaId, string novoNumero, string motivo, CancellationToken ct = default);

    Task<ResultadoDaAcao> MarcarProntaAsync(Guid guiaId, CancellationToken ct = default);

    /// <summary>
    /// O retorno da operadora. Valor igual ao da guia: paga. Menor: glosa, que pede o motivo (campo MotivoDaGlosa) e leva a
    /// guia para recurso. Quem decide é o motor; a mensagem de sucesso diz qual dos dois aconteceu.
    /// </summary>
    Task<ResultadoDaAcao> RegistrarPagamentoAsync(Guid guiaId, decimal valorPago, DateOnly data, string? motivoDaGlosa = null, CancellationToken ct = default);

    // ───── Nova guia ─────

    Task<IReadOnlyList<OpcaoDeLista>> PacientesAsync(string? busca, CancellationToken ct = default);

    /// <summary>O que o cadastro sabe para a nova guia (carteirinha ativa no convênio, profissional com conselho e CBO); nulo se o paciente não existe.</summary>
    Task<PreenchimentoDaGuia?> PreencherAsync(Guid pacienteId, Guid? convenioId, Guid? profissionalId, CancellationToken ct = default);

    /// <summary>Os profissionais ativos do cadastro do faturamento.</summary>
    Task<IReadOnlyList<ItemDeProfissional>> ProfissionaisAsync(CancellationToken ct = default);

    Task<IReadOnlyList<ProcedimentoDoConvenio>> ProcedimentosAsync(Guid convenioId, CancellationToken ct = default);

    /// <summary>Cria o rascunho, já numerado; <see cref="ResultadoDaAcao.Id"/> é a guia.</summary>
    Task<ResultadoDaAcao> CriarAsync(DadosDaGuia dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> EditarAsync(Guid guiaId, DadosDaGuia dados, CancellationToken ct = default);

    /// <summary>A conferência viva (sem gravar). Nula quando não deu para ler.</summary>
    Task<ConferenciaDaGuia?> ConferirAsync(Guid guiaId, CancellationToken ct = default);

    Task<ResultadoDaAcao> CancelarAsync(Guid guiaId, string motivo, CancellationToken ct = default);
}
