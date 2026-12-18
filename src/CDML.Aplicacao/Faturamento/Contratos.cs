using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento;

// ═════════════ Convênios e tabela de preço ═════════════

/// <summary>Formulário do convênio de faturamento. A contraparte precisa ser do tipo Convênio.</summary>
/// <param name="EhOperadoraAns">v92: falso para cartão ou assistência sem registro na ANS (sem guia TISS; cobrado como particular pela tabela dele).</param>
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
    string? CodigoDaClinicaNaOperadora = null,
    bool EhOperadoraAns = true);

/// <summary>Preço novo na tabela. Se já houver preço do mesmo código, o anterior termina no dia antes de <paramref name="VigenteDe"/>.</summary>
public sealed record NovoPreco(Guid ConvenioId, string CodigoTuss, string Descricao, decimal Valor, DateOnly VigenteDe, string CodigoTabela = TabelasTiss.TabelaDeProcedimentos);

public interface IServicoDeConvenios
{
    Task<Resultado<Guid>> CriarAsync(DadosDoConvenioDeFaturamento dados, CancellationToken ct = default);

    /// <summary>
    /// B45: cadastra o convênio (contraparte do tipo Convênio, com nome e CNPJ) e configura o faturamento dele no MESMO salvamento,
    /// sem sair de Convênios e preços. O <see cref="DadosDoConvenioDeFaturamento.ContraparteId"/> de <paramref name="dados"/> é ignorado.
    /// Faturamento.Configurar.
    /// </summary>
    Task<Resultado<Guid>> CriarComCadastroAsync(string nome, string? cnpj, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default);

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

    /// <summary>v95 "Juntar convênios": o que vai mudar, com as contagens e o que impede (nada é gravado). Faturamento.Ver.</summary>
    Task<PreviaDaJuncao> PreverJuncaoAsync(Guid sai, Guid fica, CancellationToken ct = default);

    /// <summary>
    /// v95 "Juntar convênios" (dono, 29/11/2026: dois cadastros para o mesmo convênio): num salvamento só, com trilha, o que é do
    /// convênio que SAI passa ao que FICA (preços do particular e do convênio, agendamentos, carteirinhas, guias, autorizações e
    /// regras de repasse); preço da mesma chave que o que fica já tem vai para o histórico (fica o do que fica); o que sai é
    /// encerrado com o nome "(juntado em …)". <paramref name="ficaEhOperadoraAns"/>: como o que fica passa a ser. Faturamento.Configurar.
    /// </summary>
    Task<Resultado> JuntarAsync(Guid sai, Guid fica, bool ficaEhOperadoraAns, CancellationToken ct = default);
}

/// <summary>A prévia de "Juntar convênios": o que passa do convênio que sai para o que fica. Impedimentos: por que não dá (vazio: dá).</summary>
/// <param name="PrecosParaOHistorico">Dos <paramref name="Precos"/>, os que o convênio que fica já tem na mesma chave: vão ao histórico.</param>
public sealed record PreviaDaJuncao(Guid SaiId, string Sai, bool SaiEhOperadoraAns, Guid FicaId, string Fica, bool FicaEhOperadoraAns,
    int Precos, int PrecosParaOHistorico, int Agendamentos, int Carteirinhas, int Guias, int Autorizacoes, int RegrasDeRepasse,
    IReadOnlyList<string> Impedimentos)
{
    public bool PodeJuntar => Impedimentos.Count == 0;

    /// <summary>v114: o que os horários impedem, conforme o que fica seja (ou não) operadora ANS: a tela mostra antes e trava o botão.</summary>
    public IReadOnlyList<string> ImpedimentosSeOperadora { get; init; } = [];

    public IReadOnlyList<string> ImpedimentosSeNaoOperadora { get; init; } = [];

    public int Total => Precos + Agendamentos + Carteirinhas + Guias + Autorizacoes + RegrasDeRepasse;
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

    /// <summary>
    /// Dá a glosa (a parte ainda em aberto) como perda. Pede Faturamento.AprovarPerda e motivo. O recebível não muda: a glosa já
    /// foi abatida no retorno. Recusa enquanto o recurso está enviado e sem resposta.
    /// </summary>
    Task<Resultado> DarComoPerdaAsync(Guid guiaId, string motivo, CancellationToken ct = default);

    /// <summary>
    /// Prepara o recurso da glosa (ou reescreve a justificativa enquanto ele está em preparo). Pede Faturamento.Baixar.
    /// Campo: justificativa (até 500 caracteres). O sistema não envia nada ao convênio.
    /// </summary>
    Task<Resultado> PrepararRecursoAsync(Guid guiaId, string justificativa, CancellationToken ct = default);

    /// <summary>Registra que a pessoa recorreu no portal do convênio: data (não futura) e protocolo copiado do portal. Pede Faturamento.Baixar.</summary>
    Task<Resultado> RegistrarEnvioDoRecursoAsync(Guid guiaId, DateOnly data, string protocolo, CancellationToken ct = default);

    /// <summary>
    /// Registra a resposta do convênio ao recurso. O recuperado volta ao recebível do convênio no mesmo salvamento (acréscimo com
    /// trilha), até o que a glosa abateu. Acatado inteiro: guia paga; em parte ou negado: o resto continua em recurso até a gestora
    /// dar como perda. Pede Faturamento.Baixar. Campos: data, resultado, valorRecuperado.
    /// </summary>
    Task<Resultado> RegistrarRespostaDoRecursoAsync(Guid guiaId, RespostaDoRecurso resposta, CancellationToken ct = default);
}

/// <summary>A resposta do convênio ao recurso. Valor nulo: acatado = a glosa em aberto inteira; negado = zero; em parte = obrigatório.</summary>
public sealed record RespostaDoRecurso(DateOnly Data, ResultadoDoRecurso Resultado, decimal? ValorRecuperado);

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
/// <param name="PrazoDoRecurso">Retorno + prazo do convênio. Só vale enquanto o recurso não foi enviado: depois do envio, o prazo foi cumprido.</param>
/// <param name="PedeAcao">Na vez da clínica (sem recurso ou em preparo) com o prazo vencido ou vencendo em até <see cref="Servicos.FilaDeGlosas.DiasDePrazoVencendo"/> dias.</param>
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
    DateOnly? PerdaEm,
    RecursoNaLinha? Recurso = null,
    decimal ValorRecuperado = 0m,
    decimal ValorAbatidoDoTitulo = 0m)
{
    /// <summary>A glosa ainda não resolvida: continua em recurso (com ou sem recurso preparado, enviado ou respondido em parte).</summary>
    public bool EmRecurso => Situacao is SituacaoDaGuia.EmRecurso or SituacaoDaGuia.Glosada;

    public bool PrazoVencido => EmRecurso && DiasParaOPrazo < 0;

    /// <summary>A parte da glosa que ainda não voltou (o que o recurso disputa, ou o que a perda deu por perdido).</summary>
    public decimal GlosaEmAberto => ValorGlosado - ValorRecuperado;

    /// <summary>A vez é da clínica: glosa em recurso sem recurso ou com ele em preparo (aba "Para agir").</summary>
    public bool ParaAgir => EmRecurso && (Recurso is null || Recurso.Etapa == EtapaDoRecurso.EmPreparo);

    /// <summary>Recurso enviado, sem resposta (aba "Aguardando o convênio").</summary>
    public bool AguardandoConvenio => Recurso?.Etapa == EtapaDoRecurso.Enviado;

    /// <summary>O convênio respondeu ao recurso (aba "Respondidas").</summary>
    public bool Respondida => Recurso?.Etapa == EtapaDoRecurso.Respondido;
}

/// <summary>O recurso da glosa como a fila mostra: os três passos, com quem fez cada um.</summary>
public sealed record RecursoNaLinha(
    EtapaDoRecurso Etapa,
    string Justificativa,
    decimal ValorRecorrido,
    string PreparadoPor,
    DateTimeOffset PreparadoEm,
    DateOnly? EnviadoEm,
    string? Protocolo,
    string? EnvioRegistradoPor,
    DateOnly? RespondidoEm,
    ResultadoDoRecurso? Resultado,
    decimal? ValorRecuperado,
    string? RespostaRegistradaPor)
{
    public static RecursoNaLinha De(RecursoDeGlosa r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new(r.Etapa, r.Justificativa, r.ValorRecorrido, r.PreparadoPorNome, r.PreparadoEm, r.EnviadoEm, r.Protocolo, r.EnvioRegistradoPorNome,
            r.RespondidoEm, r.Resultado, r.ValorRecuperado, r.RespostaRegistradaPorNome);
    }
}

/// <summary>Os números do topo de Glosas e recursos. Tudo somado das guias; nada estimado.</summary>
/// <param name="GlosadoNoMes">Valor glosado nos retornos registrados no mês de hoje (em recurso ou já dado como perda).</param>
/// <param name="EmRecurso">Glosa em aberto das guias em recurso (o recuperado em parte já saiu).</param>
/// <param name="RecuperadoNoAno">O que os recursos respondidos no ano de hoje recuperaram.</param>
/// <param name="RespondidoNoAno">O que foi recorrido nesses mesmos recursos (base do percentual recuperado).</param>
/// <param name="PrazoVencendo">Em recurso com o prazo de hoje até o limite de dias (não conta o que já venceu).</param>
/// <param name="SemPrazo">Em recurso em convênio sem prazo de recurso cadastrado.</param>
/// <param name="PerdasNoAno">Glosa em aberto das guias dadas como perda no ano de hoje (o recuperado em parte não é perda).</param>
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
    int Perdas,
    decimal RecuperadoNoAno = 0m,
    decimal RespondidoNoAno = 0m)
{
    /// <summary>Recuperado sobre o que foi recorrido, nos recursos respondidos no ano, em % inteiro (meio para longe do zero); nulo sem resposta no ano.</summary>
    public int? PercentualRecuperado => RespondidoNoAno > 0 ? (int)Math.Round(RecuperadoNoAno * 100m / RespondidoNoAno, MidpointRounding.AwayFromZero) : null;

    /// <summary>O que pede ação (o contador do menu): em recurso com prazo vencendo ou vencido.</summary>
    public int PedemAcao => PrazoVencendo + PrazoVencido;
}

public sealed record FilaDeGlosasERecursos(IReadOnlyList<LinhaDeGlosa> Itens, ResumoDasGlosas Resumo)
{
    public int ParaAgir => Itens.Count(l => l.ParaAgir);

    public int AguardandoConvenio => Itens.Count(l => l.AguardandoConvenio);

    public int Respondidas => Itens.Count(l => l.Respondida);
}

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
    int GuiasNaoBaixadas,
    bool EhOperadoraAns = true);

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

    /// <summary>As guias ainda não baixadas no portal perto do prazo de envio do convênio (vencendo ou vencidas).</summary>
    Task<PrazosDeEnvio> PrazosDeEnvioAsync(CancellationToken ct = default);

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
    IReadOnlyList<ConvenioNosIndicadores> Convenios)
{
    /// <summary>
    /// v122 (A29): os atendimentos de convênio do período, com ou sem resposta do convênio (D070: atendido na agenda, pela data do
    /// horário). A aba Convênios conta e mostra estes também: o convênio que ainda não respondeu não some.
    /// </summary>
    public IReadOnlyList<AtendidosDoConvenio> Atendidos { get; init; } = [];

    /// <summary>Quantos convênios a aba mostra: os com atendimento no período e os com resposta, sem repetir.</summary>
    public int ConveniosNoPeriodo => Atendidos.Select(a => a.ConvenioId).Union(Convenios.Select(c => c.ConvenioId)).Count();
}

/// <param name="ComGuia">Desses atendimentos, quantos já têm guia.</param>
public sealed record AtendidosDoConvenio(Guid ConvenioId, string Nome, int Atendimentos, int ComGuia);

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

/// <summary>Uma guia perto do prazo de envio: o prazo é a data do atendimento mais o prazo do convênio.</summary>
public sealed record GuiaNoPrazoDeEnvio(Guid GuiaId, long Numero, string Paciente, string Convenio, DateOnly Atendimento, DateOnly Prazo, CDML.Dominio.Faturamento.SituacaoDoPrazoDeEnvio Situacao);

/// <summary>As guias que pedem baixa no portal antes que o convênio deixe de aceitar (as vencidas primeiro).</summary>
public sealed record PrazosDeEnvio(int Vencidas, int Vencendo, IReadOnlyList<GuiaNoPrazoDeEnvio> Guias)
{
    public int PedemAcao => Vencidas + Vencendo;
}
