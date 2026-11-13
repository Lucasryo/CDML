using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento;

// ═════════════ Convênios e tabela de preço ═════════════

/// <summary>Formulário do convênio de faturamento. A contraparte precisa ser do tipo Convênio.</summary>
public sealed record DadosDoConvenioDeFaturamento(
    Guid ContraparteId,
    string RegistroAns,
    Guid CategoriaDeReceitaId,
    int PrazoDeEnvioEmDias = ConvenioDeFaturamento.PrazoPadraoEmDias,
    int PrazoDePagamentoEmDias = ConvenioDeFaturamento.PrazoPadraoEmDias,
    ExigenciaDeAutorizacao ExigeAutorizacao = ExigenciaDeAutorizacao.Nunca,
    IReadOnlyList<string>? ProcedimentosQueExigemAutorizacao = null,
    string? VersaoTiss = null,
    int? PrazoDeRecursoEmDias = null,
    string? CodigoDaClinicaNaOperadora = null);

/// <summary>Preço novo na tabela. Se já houver preço do mesmo código, o anterior termina no dia antes de <paramref name="VigenteDe"/>.</summary>
public sealed record NovoPreco(Guid ConvenioId, string CodigoTuss, string Descricao, decimal Valor, DateOnly VigenteDe, string CodigoTabela = TabelasTiss.TabelaDeProcedimentos);

public interface IServicoDeConvenios
{
    Task<Resultado<Guid>> CriarAsync(DadosDoConvenioDeFaturamento dados, CancellationToken ct = default);

    Task<Resultado> AlterarAsync(Guid convenioId, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default);

    /// <summary>Pausado não aceita guia nova; as existentes seguem.</summary>
    Task<Resultado> PausarAsync(Guid convenioId, CancellationToken ct = default);

    Task<Resultado> ReativarAsync(Guid convenioId, CancellationToken ct = default);

    Task<Resultado> EncerrarAsync(Guid convenioId, DateOnly? em = null, CancellationToken ct = default);

    /// <summary>Só convênio sem nenhuma guia (leva junto a tabela). Com guia, encerre.</summary>
    Task<Resultado> ExcluirAsync(Guid convenioId, CancellationToken ct = default);

    Task<Resultado<Guid>> IncluirPrecoAsync(NovoPreco preco, CancellationToken ct = default);

    Task<Resultado> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default);

    /// <summary>Só preço que nenhuma guia usou.</summary>
    Task<Resultado> ExcluirPrecoAsync(Guid precoId, CancellationToken ct = default);
}

// ═════════════ Guias ═════════════

/// <summary>O que falta para a guia ficar pronta, em frases. Vazio = pode marcar como pronta.</summary>
public sealed record ConferenciaDaGuia(Guid GuiaId, decimal Valor, IReadOnlyList<string> Pendencias)
{
    public bool PodeFicarPronta => Pendencias.Count == 0;
}

/// <summary>Uma guia do lote: o número do portal (numeroGuiaOperadora) e, se o portal mostrou, a senha e as datas da autorização.</summary>
public sealed record BaixaDeGuia(Guid GuiaId, string NumeroNoPortal, string? SenhaDaAutorizacao = null, DateOnly? DataDaAutorizacao = null, DateOnly? ValidadeDaSenha = null);

/// <summary>Baixa em lote: todas as guias com a mesma data; grava inteiro ou não grava.</summary>
public sealed record LoteDeBaixa(DateOnly Data, IReadOnlyList<BaixaDeGuia> Guias);

/// <summary>Resultado da baixa: quantas guias, quanto, e os títulos a receber criados ou somados.</summary>
public sealed record ResumoDaBaixa(int Guias, decimal Valor, IReadOnlyList<Guid> Titulos);

public interface IServicoDeGuias
{
    /// <summary>Cria o rascunho, já numerado. O convênio precisa estar ativo e o paciente ser do tipo Paciente.</summary>
    Task<Resultado<Guid>> CriarAsync(DadosDaGuia dados, CancellationToken ct = default);

    /// <summary>Edita o rascunho (guia pronta volta a rascunho).</summary>
    Task<Resultado> EditarAsync(Guid guiaId, DadosDaGuia dados, CancellationToken ct = default);

    /// <summary>Confere sem gravar: preços da tabela vigente e o que falta, em frases.</summary>
    Task<Resultado<ConferenciaDaGuia>> ConferirAsync(Guid guiaId, CancellationToken ct = default);

    /// <summary>Aplica os preços da tabela, confere e marca como pronta; com pendência, recusa com a lista.</summary>
    Task<Resultado<ConferenciaDaGuia>> MarcarProntaAsync(Guid guiaId, CancellationToken ct = default);

    Task<Resultado> CancelarAsync(Guid guiaId, string motivo, CancellationToken ct = default);

    /// <summary>Baixa com o número do portal e gera (ou soma) o recebível do convênio por competência.</summary>
    Task<Resultado<ResumoDaBaixa>> BaixarAsync(LoteDeBaixa lote, CancellationToken ct = default);

    Task<Resultado> CorrigirNumeroDoPortalAsync(Guid guiaId, string novoNumero, string motivo, CancellationToken ct = default);

    /// <summary>Retorno da operadora: valor igual ao da guia, paga; menor, glosa em recurso (a diferença fica guardada).</summary>
    Task<Resultado> RegistrarRetornoAsync(Guid guiaId, decimal valorPago, string? motivoDaGlosa = null, DateOnly? data = null, CancellationToken ct = default);

    /// <summary>Dá a glosa como perda. Pede Faturamento.AprovarPerda e motivo.</summary>
    Task<Resultado> DarComoPerdaAsync(Guid guiaId, string motivo, CancellationToken ct = default);
}

// ═════════════ Leituras ═════════════

public sealed record FiltroDeGuias(
    SituacaoDaGuia? Situacao = null,
    Guid? ConvenioId = null,
    DateOnly? Competencia = null,
    DateOnly? AtendimentoDe = null,
    DateOnly? AtendimentoAte = null,
    bool SoComPrazoDeEnvioVencido = false,
    string? Busca = null,
    int Pagina = 1,
    int TamanhoDaPagina = 25,
    TipoDeGuia? Tipo = null);

/// <summary>Uma linha da lista de guias. <see cref="Numero"/> é o numeroGuiaPrestador; <see cref="NumeroNoPortal"/>, o numeroGuiaOperadora.</summary>
/// <param name="DiasSemBaixa">Rascunho ou pronta: dias desde o atendimento ("há N dias sem baixa"); nulo depois da baixa.</param>
/// <param name="PrazoDeEnvio">Último dia para baixar no portal (atendimento + prazo de envio do convênio).</param>
public sealed record LinhaDaGuia(
    Guid GuiaId,
    long Numero,
    TipoDeGuia Tipo,
    Guid ConvenioId,
    string Convenio,
    string Paciente,
    DateOnly DataDoAtendimento,
    DateOnly Competencia,
    decimal Valor,
    SituacaoDaGuia Situacao,
    string RotuloDaSituacao,
    string? NumeroNoPortal,
    DateOnly? BaixadaEm,
    DateOnly PrazoDeEnvio,
    int? DiasSemBaixa,
    bool PrazoDeEnvioVencido);

public sealed record ListaDeGuias(Pagina<LinhaDaGuia> Pagina, decimal ValorDoFiltro);

public sealed record ItemNaGuia(string CodigoTuss, string CodigoTabela, string Descricao, int Quantidade, decimal? ValorUnitario, decimal Valor);

public sealed record DetalheDaGuia(
    Guid GuiaId,
    long Numero,
    TipoDeGuia Tipo,
    Guid ConvenioId,
    string Convenio,
    Guid PacienteId,
    string Paciente,
    string? Carteirinha,
    DateOnly? ValidadeDaCarteirinha,
    DateOnly DataDoAtendimento,
    DateOnly Competencia,
    ProfissionalDaGuia Profissional,
    string? SenhaDaAutorizacao,
    DateOnly? DataDaAutorizacao,
    DateOnly? ValidadeDaSenha,
    TipoDeConsulta? TipoDeConsulta,
    TipoDeAtendimento? TipoDeAtendimento,
    bool AtendimentoRecemNato,
    IndicacaoDeAcidente IndicacaoDeAcidente,
    RegimeDeAtendimento RegimeDeAtendimento,
    CaraterDoAtendimento CaraterDoAtendimento,
    string? IndicacaoClinica,
    string? Observacao,
    IReadOnlyList<ItemNaGuia> Itens,
    decimal Valor,
    SituacaoDaGuia Situacao,
    string RotuloDaSituacao,
    string? NumeroNoPortal,
    DateOnly? BaixadaEm,
    string? BaixadaPor,
    Guid? TituloId,
    decimal? ValorPago,
    decimal? ValorGlosado,
    string? MotivoDaGlosa,
    string? MotivoDaPerda,
    IReadOnlyList<string> Pendencias,
    IReadOnlyList<EventoDoHistorico> Historico,
    string CriadaPor,
    DateTimeOffset CriadaEm);

public sealed record ItemDeConvenio(
    Guid ConvenioId,
    Guid ContraparteId,
    string Nome,
    string RegistroAns,
    string VersaoTiss,
    int? PrazoDeRecursoEmDias,
    string? CodigoDaClinicaNaOperadora,
    SituacaoDoConvenio Situacao,
    DateOnly? EncerradoEm,
    int PrazoDeEnvioEmDias,
    int PrazoDePagamentoEmDias,
    ExigenciaDeAutorizacao ExigeAutorizacao,
    IReadOnlyList<string> ProcedimentosQueExigemAutorizacao,
    Guid CategoriaDeReceitaId,
    string CategoriaDeReceita,
    int PrecosVigentes,
    int GuiasNaoBaixadas);

/// <summary>Uma linha da tabela de preço (vigentes e histórico).</summary>
/// <param name="Usado">Alguma guia usou este preço (então não se exclui; encerra-se).</param>
public sealed record LinhaDaTabela(Guid PrecoId, string CodigoTuss, string CodigoTabela, string Descricao, decimal Valor, DateOnly VigenteDe, DateOnly? VigenteAte, bool VigenteHoje, bool Usado);

public sealed record DetalheDoConvenio(ItemDeConvenio Convenio, IReadOnlyList<LinhaDaTabela> Tabela);

public sealed record TotalPorSituacaoDaGuia(SituacaoDaGuia Situacao, string Rotulo, int Quantidade, decimal Valor);

public interface IConsultasDoFaturamento
{
    Task<ListaDeGuias> ListarGuiasAsync(FiltroDeGuias filtro, CancellationToken ct = default);

    Task<DetalheDaGuia?> ObterGuiaAsync(Guid guiaId, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeConvenio>> ListarConveniosAsync(bool incluirEncerrados = false, CancellationToken ct = default);

    Task<DetalheDoConvenio?> ObterConvenioAsync(Guid convenioId, CancellationToken ct = default);

    /// <summary>Quantidade e valor por situação, com o filtro da lista (a situação do filtro é ignorada). Todas as situações vêm, inclusive com zero.</summary>
    Task<IReadOnlyList<TotalPorSituacaoDaGuia>> TotaisPorSituacaoAsync(FiltroDeGuias filtro, CancellationToken ct = default);
}
