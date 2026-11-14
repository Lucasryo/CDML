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

/// <summary>
/// Uma pendência da conferência, estruturada para a tela: <see cref="Codigo"/> estável (ver
/// <see cref="CodigosDePendencia"/>), <see cref="Texto"/> (a frase que a pessoa lê), <see cref="Campo"/>
/// (qual dado da guia) e <see cref="Acao"/> (o que a tela oferece; ver <see cref="AcoesDePendencia"/>).
/// </summary>
/// <param name="Referencia">O item a que se refere, quando houver (código TUSS do procedimento sem preço).</param>
public sealed record PendenciaDaGuia(string Codigo, string Texto, string Campo, string Acao, string? Referencia = null);

/// <summary>Aviso da conferência: não impede marcar como pronta (guia possivelmente repetida, preço que mudou).</summary>
/// <param name="GuiaRelacionadaId">A outra guia, no aviso de possível repetição.</param>
public sealed record AvisoDaGuia(string Codigo, string Texto, Guid? GuiaRelacionadaId = null);

/// <summary>
/// O que falta para a guia ficar pronta. <see cref="Pendencias"/> são as frases de sempre (as telas que
/// já existem continuam lendo); <see cref="Detalhes"/> traz a mesma lista estruturada, na mesma ordem.
/// <see cref="Avisos"/> não bloqueiam.
/// </summary>
public sealed record ConferenciaDaGuia(Guid GuiaId, decimal Valor, IReadOnlyList<string> Pendencias, IReadOnlyList<PendenciaDaGuia> Detalhes, IReadOnlyList<AvisoDaGuia> Avisos)
{
    public bool PodeFicarPronta => Pendencias.Count == 0;
}

/// <summary>Os códigos estáveis das pendências da conferência.</summary>
public static class CodigosDePendencia
{
    public const string ConvenioPausado = "convenio-pausado";
    public const string ConvenioEncerrado = "convenio-encerrado";
    public const string AtendimentoFuturo = "atendimento-futuro";
    public const string CarteirinhaAusente = "carteirinha-ausente";
    public const string CarteirinhaVencida = "carteirinha-vencida";
    public const string AutorizacaoAusente = "autorizacao-ausente";
    public const string AutorizacaoVencida = "autorizacao-vencida";
    public const string DataDaAutorizacaoAusente = "data-da-autorizacao-ausente";
    public const string ItemSemPreco = "item-sem-preco";
    public const string ConsultaComMaisDeUmItem = "consulta-com-mais-de-um-item";
    public const string TipoDeConsultaAusente = "tipo-de-consulta-ausente";
    public const string TipoDeAtendimentoAusente = "tipo-de-atendimento-ausente";
    public const string ProfissionalIncompleto = "profissional-incompleto";
    public const string ConselhoInvalido = "conselho-invalido";
    public const string UfInvalida = "uf-invalida";
    public const string CboInvalido = "cbo-invalido";
    public const string NumeroNoConselhoLongo = "numero-no-conselho-longo";
    public const string ValorAcimaDoLimite = "valor-acima-do-limite";
}

/// <summary>O que a tela oferece para resolver cada pendência.</summary>
public static class AcoesDePendencia
{
    public const string CompletarCarteirinha = "completar-carteirinha";
    public const string InformarAutorizacao = "informar-autorizacao";
    public const string IncluirPreco = "incluir-preco";
    public const string EscolherTipoDeConsulta = "escolher-tipo-de-consulta";
    public const string EscolherTipoDeAtendimento = "escolher-tipo-de-atendimento";
    public const string CompletarProfissional = "completar-profissional";
    public const string RevisarItens = "revisar-itens";
    public const string CorrigirData = "corrigir-data";
    public const string ReativarConvenio = "reativar-convenio";
    public const string TrocarConvenio = "trocar-convenio";
}

/// <summary>Os códigos estáveis dos avisos da conferência.</summary>
public static class CodigosDeAviso
{
    /// <summary>Outra guia com o mesmo paciente, convênio, procedimento e data.</summary>
    public const string PossivelRepeticao = "possivel-repeticao";

    /// <summary>O preço da tabela mudou desde a última conferência (preço retroativo, por exemplo).</summary>
    public const string PrecoAlterado = "preco-alterado";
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

    /// <summary>
    /// Confere o número do portal sem gravar: nulo quando serve; senão a frase (vazio, mais de 20
    /// caracteres, já usado em outra guia do mesmo convênio). Para a dica da tela na baixa.
    /// </summary>
    Task<string?> ConferirNumeroDoPortalAsync(Guid guiaId, string? numero, CancellationToken ct = default);

    Task<Resultado> CorrigirNumeroDoPortalAsync(Guid guiaId, string novoNumero, string motivo, CancellationToken ct = default);

    /// <summary>Retorno da operadora: valor igual ao da guia, paga; menor, glosa em recurso (a diferença fica guardada).</summary>
    Task<Resultado> RegistrarRetornoAsync(Guid guiaId, decimal valorPago, string? motivoDaGlosa = null, DateOnly? data = null, CancellationToken ct = default);

    /// <summary>
    /// Informa a autorização de uma guia ainda não baixada (senha, data e validade do portal). Pede Faturamento.Lancar.
    /// Recusa a senha que já tinha vencido no atendimento (a mesma regra da conferência) e a data futura: informar deixa a autorização em dia.
    /// </summary>
    Task<Resultado> InformarAutorizacaoAsync(Guid guiaId, DadosDaAutorizacao dados, CancellationToken ct = default);

    /// <summary>Dá a glosa como perda. Pede Faturamento.AprovarPerda e motivo.</summary>
    Task<Resultado> DarComoPerdaAsync(Guid guiaId, string motivo, CancellationToken ct = default);
}

/// <summary>A autorização como o portal da operadora mostra. Validade nula = a operadora não deu validade.</summary>
public sealed record DadosDaAutorizacao(string? Senha, DateOnly? Data, DateOnly? Validade);

// ═════════════ Fila de autorizações ═════════════

/// <summary>Como está a senha de autorização de uma guia ainda não baixada.</summary>
public enum SituacaoDaAutorizacao
{
    /// <summary>Falta a senha ou a data da autorização (a conferência pede as duas).</summary>
    SemSenha = 1,

    /// <summary>A senha venceu antes do atendimento: a conferência recusa a guia.</summary>
    Vencida = 2,

    /// <summary>A validade cai de hoje até <see cref="Servicos.FilaDeAutorizacoes.DiasDeSenhaVencendo"/> dias.</summary>
    Vencendo = 3,
    EmDia = 4
}

/// <summary>Uma guia (rascunho ou pronta) cujo convênio exige autorização para algum procedimento dela.</summary>
/// <param name="Procedimento">O primeiro procedimento que exige autorização (descrição, ou o código quando não há).</param>
/// <param name="Pendencia">A frase da conferência quando a autorização impede a guia; nula quando não impede.</param>
/// <param name="DiasParaVencer">Dias de hoje até a validade (negativo: já passou); nulo sem validade informada.</param>
public sealed record LinhaDeAutorizacao(
    Guid GuiaId,
    long Numero,
    SituacaoDaGuia SituacaoDaGuia,
    Guid ConvenioId,
    string Convenio,
    string Paciente,
    DateOnly DataDoAtendimento,
    string Procedimento,
    IReadOnlyList<string> CodigosQueExigem,
    string? Senha,
    DateOnly? DataDaAutorizacao,
    DateOnly? ValidadeDaSenha,
    SituacaoDaAutorizacao Situacao,
    string? Pendencia,
    int? DiasParaVencer);

public sealed record ResumoDasAutorizacoes(int SemSenha, int Vencidas, int Vencendo, int EmDia)
{
    /// <summary>O que pede ação (o contador do menu): sem senha, vencidas e vencendo.</summary>
    public int PedemAcao => SemSenha + Vencidas + Vencendo;
}

public sealed record FilaDasAutorizacoes(IReadOnlyList<LinhaDeAutorizacao> Itens, ResumoDasAutorizacoes Resumo);

// ═════════════ Glosas e recursos ═════════════

/// <summary>Uma guia glosada: em recurso ou dada como perda.</summary>
/// <param name="PrazoDoRecurso">Retorno da operadora + prazo de recurso do convênio; nulo quando o convênio não tem prazo cadastrado (nunca um palpite).</param>
/// <param name="DiasParaOPrazo">Dias de hoje até o prazo (negativo: venceu); nulo sem prazo ou depois da perda.</param>
/// <param name="PedeAcao">Em recurso com o prazo vencido ou vencendo em até <see cref="Servicos.FilaDeGlosas.DiasDePrazoVencendo"/> dias.</param>
/// <param name="PerdaEm">Quando a glosa foi dada como perda (da trilha); nulo enquanto em recurso.</param>
public sealed record LinhaDeGlosa(
    Guid GuiaId,
    long Numero,
    SituacaoDaGuia Situacao,
    Guid ConvenioId,
    string Convenio,
    string Paciente,
    DateOnly DataDoAtendimento,
    decimal ValorBaixado,
    decimal ValorPago,
    decimal ValorGlosado,
    string? Motivo,
    DateOnly? RetornoEm,
    DateOnly? PrazoDoRecurso,
    int? DiasParaOPrazo,
    bool PedeAcao,
    string? MotivoDaPerda,
    string? PerdaAprovadaPor,
    DateOnly? PerdaEm)
{
    public bool EmRecurso => Situacao is SituacaoDaGuia.EmRecurso or SituacaoDaGuia.Glosada;

    public bool PrazoVencido => EmRecurso && DiasParaOPrazo < 0;
}

/// <summary>Os números do topo de Glosas e recursos. Tudo somado das guias; nada estimado.</summary>
/// <param name="GlosadoNoMes">Valor glosado nos retornos registrados no mês de hoje (em recurso ou já dado como perda).</param>
/// <param name="PrazoVencendo">Em recurso com o prazo de hoje até o limite de dias (não conta o que já venceu).</param>
/// <param name="SemPrazo">Em recurso em convênio sem prazo de recurso cadastrado.</param>
/// <param name="PerdasNoAno">Valor das glosas dadas como perda no ano de hoje.</param>
public sealed record ResumoDasGlosas(
    decimal GlosadoNoMes,
    int GuiasGlosadasNoMes,
    decimal EmRecurso,
    int GuiasEmRecurso,
    int ConveniosEmRecurso,
    int PrazoVencendo,
    int PrazoVencido,
    int SemPrazo,
    decimal PerdasNoAno,
    int GuiasPerdidasNoAno,
    int Perdas)
{
    /// <summary>O que pede ação (o contador do menu): em recurso com prazo vencendo ou vencido.</summary>
    public int PedemAcao => PrazoVencendo + PrazoVencido;
}

public sealed record FilaDeGlosasERecursos(IReadOnlyList<LinhaDeGlosa> Itens, ResumoDasGlosas Resumo);

// ═════════════ Leituras ═════════════

/// <summary>
/// Filtro da lista e dos totais. Período do painel: <see cref="AtendimentoDe"/>/<see cref="AtendimentoAte"/>
/// pela data do atendimento, ou <see cref="BaixadaDe"/>/<see cref="BaixadaAte"/> pela data da baixa
/// (use <c>ILeiturasDoPainel.IntervaloDe</c> para as abas Hoje, Mês e 30 dias).
/// <see cref="SoComPendencia"/>: só rascunho ou pronta que tenha alguma pendência na conferência.
/// </summary>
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
    TipoDeGuia? Tipo = null,
    bool SoComPendencia = false,
    DateOnly? BaixadaDe = null,
    DateOnly? BaixadaAte = null);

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
    bool PrazoDeEnvioVencido,
    int QuantidadeDePendencias = 0);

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
    DateTimeOffset CriadaEm,
    IReadOnlyList<PendenciaDaGuia>? PendenciasDetalhadas = null,
    IReadOnlyList<AvisoDaGuia>? Avisos = null);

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
/// <param name="IncluidoPor">Quem incluiu o preço, e quando (<paramref name="IncluidoEm"/>).</param>
/// <param name="EncerradoPor">Quem fechou a vigência (preço novo ou encerramento à mão), e quando (<paramref name="EncerradoEm"/>).</param>
public sealed record LinhaDaTabela(Guid PrecoId, string CodigoTuss, string CodigoTabela, string Descricao, decimal Valor, DateOnly VigenteDe, DateOnly? VigenteAte, bool VigenteHoje, bool Usado, string? IncluidoPor = null, DateTimeOffset? IncluidoEm = null, string? EncerradoPor = null, DateTimeOffset? EncerradoEm = null);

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

    /// <summary>
    /// A fila das senhas de autorização: guias em rascunho ou prontas cujo convênio exige autorização para algum procedimento,
    /// da que mais pede ação (sem senha, vencida, vencendo) à que está em dia. O resumo conta as quatro situações.
    /// </summary>
    Task<FilaDasAutorizacoes> ListarAutorizacoesAsync(CancellationToken ct = default);

    /// <summary>
    /// As guias glosadas (em recurso e dadas como perda) com o prazo do recurso, da que vence primeiro à que vence por último
    /// (sem prazo cadastrado no fim), e os números do topo.
    /// </summary>
    Task<FilaDeGlosasERecursos> ListarGlosasAsync(CancellationToken ct = default);

    /// <summary>
    /// A auditoria das guias em rascunho e prontas: cada uma passa pela conferência inteira (a mesma do detalhe da guia) e o
    /// resultado vem agrupado por regra e convênio, com as guias que cada regra segura. Só leitura: nada é gravado.
    /// </summary>
    Task<ResultadoDaAuditoria> AuditarGuiasAsync(CancellationToken ct = default);

    /// <summary>
    /// Glosa (glosado sobre apresentado) e prazo real de pagamento (da baixa ao retorno registrado, contra o prazo do cadastro),
    /// geral e por convênio, das guias não canceladas com retorno registrado no intervalo (as duas datas inclusive).
    /// </summary>
    Task<IndicadoresDosConvenios> IndicadoresDosConveniosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);
}

// ═════════════ Auditoria das guias ═════════════

/// <summary>
/// O que uma regra da conferência faz com a guia. O motor só distingue dois efeitos: a pendência bloqueia (a guia não fica
/// pronta) e o aviso pede atenção (não bloqueia). Não há severidade intermediária.
/// </summary>
public enum EfeitoDaRegra
{
    Bloqueia = 1,
    Atencao = 2
}

/// <summary>Uma guia segura por uma regra, com a frase da conferência para ela (a mesma do detalhe da guia).</summary>
public sealed record GuiaNaAuditoria(Guid GuiaId, long Numero, string Paciente, DateOnly DataDoAtendimento, decimal Valor, string Frase);

/// <summary>Uma regra da conferência num convênio, com as guias que ela segura (cada guia uma vez).</summary>
/// <param name="Codigo">O código estável (<see cref="CodigosDePendencia"/> ou <see cref="CodigosDeAviso"/>).</param>
/// <param name="Regra">A regra em uma frase geral (<see cref="Servicos.AuditoriaDasGuias.Regra"/>).</param>
public sealed record AchadoDaAuditoria(string Codigo, string Regra, EfeitoDaRegra Efeito, Guid ConvenioId, string Convenio, IReadOnlyList<GuiaNaAuditoria> Guias)
{
    public decimal Valor => Guias.Sum(g => g.Valor);
}

/// <summary>Os números do topo da auditoria: contados das guias em rascunho e prontas, nada estimado.</summary>
/// <param name="SemPendencia">Guias sem nenhuma pendência (podem ficar ou já estão prontas).</param>
/// <param name="JaProntas">Das sem pendência, as que já foram marcadas como prontas.</param>
/// <param name="ComAviso">Guias com algum aviso (não bloqueia), com ou sem pendência.</param>
public sealed record ResumoDaAuditoria(int Conferidas, int Convenios, int SemPendencia, decimal ValorSemPendencia, int JaProntas, int ComPendencia, decimal ValorComPendencia, int ComAviso);

public sealed record ResultadoDaAuditoria(ResumoDaAuditoria Resumo, IReadOnlyList<AchadoDaAuditoria> Achados);

// ═════════════ Indicadores dos convênios (Análise) ═════════════

/// <summary>Um convênio nos indicadores, pelas guias com retorno registrado no período.</summary>
/// <param name="Apresentado">Soma do valor baixado (cobrado) das guias com retorno.</param>
/// <param name="PercentualDeGlosa">Glosado sobre apresentado, em %, com uma casa (meio para longe do zero); nulo sem valor apresentado.</param>
/// <param name="PrazoRealEmDias">Média dos dias da baixa ao retorno registrado, arredondada ao inteiro (meio para longe do zero).</param>
public sealed record ConvenioNosIndicadores(Guid ConvenioId, string Nome, int GuiasComRetorno, decimal Apresentado, decimal Glosado, decimal? PercentualDeGlosa, int PrazoRealEmDias, int PrazoCombinadoEmDias)
{
    /// <summary>Dias além do combinado (negativo: paga antes).</summary>
    public int Atraso => PrazoRealEmDias - PrazoCombinadoEmDias;
}

/// <summary>
/// Glosa e prazo real de pagamento, geral e por convênio, das guias com retorno registrado entre <see cref="De"/> e
/// <see cref="Ate"/>. Sem nenhuma guia com retorno, <see cref="PercentualDeGlosa"/> e <see cref="PrazoRealEmDias"/> são nulos:
/// a tela mostra estado vazio, nunca zero.
/// </summary>
public sealed record IndicadoresDosConvenios(DateOnly De, DateOnly Ate, int GuiasComRetorno, decimal Apresentado, decimal Glosado, decimal? PercentualDeGlosa, int? PrazoRealEmDias,
    IReadOnlyList<ConvenioNosIndicadores> Convenios);

// ═════════════ Cadastros do faturamento: carteirinhas e profissionais ═════════════

public sealed record DadosDaCarteirinha(Guid PacienteId, Guid ConvenioId, string Numero, DateOnly? Validade);

/// <param name="Vencida">A validade já passou (hoje).</param>
public sealed record ItemDeCarteirinha(Guid CarteirinhaId, Guid PacienteId, Guid ConvenioId, string Convenio, string Numero, DateOnly? Validade, bool Vencida, bool Ativa);

/// <summary>Formulário do profissional da clínica. Conselho e UF pela sigla; CBO com 6 números.</summary>
public sealed record DadosDoProfissional(string Nome, string Conselho, string NumeroNoConselho, string UfDoConselho, string Cbo, string? Especialidade = null, Guid? ContraparteId = null);

public sealed record ItemDeProfissional(Guid ProfissionalId, string Nome, string Conselho, string NumeroNoConselho, string UfDoConselho, string Cbo, string? Especialidade, Guid? ContraparteId, bool Ativo);

/// <summary>
/// O que o cadastro sabe para a nova guia (regra de UX 3: preenche o que sabe; o que não sabe fica vazio).
/// <see cref="ConvenioId"/>: o pedido, ou o único convênio em que o paciente tem carteirinha ativa; nulo se houver mais de um.
/// <see cref="Carteirinha"/>: a carteirinha ativa mais recente do paciente nesse convênio; nula se não houver.
/// <see cref="Profissional"/>: do cadastro, quando o profissional foi escolhido.
/// </summary>
public sealed record PreenchimentoDaGuia(
    Guid PacienteId,
    string PacienteNome,
    Guid? ConvenioId,
    string? Carteirinha,
    DateOnly? ValidadeDaCarteirinha,
    IReadOnlyList<ItemDeCarteirinha> Carteirinhas,
    ProfissionalDaGuia? Profissional);

public interface IServicoDeCadastrosDoFaturamento
{
    /// <summary>Faturamento.Lancar. O paciente precisa ser contraparte do tipo Paciente.</summary>
    Task<Resultado<Guid>> IncluirCarteirinhaAsync(DadosDaCarteirinha dados, CancellationToken ct = default);

    Task<Resultado> AlterarCarteirinhaAsync(Guid carteirinhaId, string numero, DateOnly? validade, CancellationToken ct = default);

    /// <summary>Carteirinha trocada se desativa; não se apaga.</summary>
    Task<Resultado> DefinirCarteirinhaAtivaAsync(Guid carteirinhaId, bool ativa, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeCarteirinha>> ListarCarteirinhasAsync(Guid pacienteId, bool incluirInativas = false, CancellationToken ct = default);

    /// <summary>Faturamento.Configurar.</summary>
    Task<Resultado<Guid>> CriarProfissionalAsync(DadosDoProfissional dados, CancellationToken ct = default);

    Task<Resultado> AlterarProfissionalAsync(Guid profissionalId, DadosDoProfissional dados, CancellationToken ct = default);

    Task<Resultado> DefinirProfissionalAtivoAsync(Guid profissionalId, bool ativo, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeProfissional>> ListarProfissionaisAsync(bool incluirInativos = false, CancellationToken ct = default);

    /// <summary>Preenche a nova guia pelo cadastro: carteirinha do paciente no convênio e dados do profissional.</summary>
    Task<PreenchimentoDaGuia?> PreencherNovaGuiaAsync(Guid pacienteId, Guid? convenioId = null, Guid? profissionalId = null, CancellationToken ct = default);
}
