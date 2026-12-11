using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio;

// ───────────── Consultório v8: documentos, modelos de ficha e atalhos do médico (contratos das telas) ─────────────
//
// LGPD: tudo aqui é do prontuário. Lê quem lê o prontuário (a permissão E um usuário ligado a um profissional); escreve só o
// profissional do atendimento. Os modelos, as frases e os CIDs favoritos são do profissional logado.

/// <summary>O documento como o profissional escreve. Cada tipo usa só o que precisa (o domínio confere).</summary>
/// <param name="Itens">Só na receita de controle especial.</param>
/// <param name="ModeloId">O modelo de onde o texto veio (termo de consentimento), para a trilha.</param>
/// <param name="Medidas">v111, só no laudo: as medidas que o médico informou, guardadas junto do documento.</param>
public sealed record DocumentoInformado(
    TipoDeDocumentoClinico Tipo,
    string? Titulo = null,
    string? Texto = null,
    string? Especialidade = null,
    string? Cid = null,
    bool CidAutorizadoPeloPaciente = false,
    IReadOnlyList<string>? Itens = null,
    Guid? ModeloId = null,
    IReadOnlyList<MedidaDoLaudo>? Medidas = null);

/// <summary>
/// O documento pronto para a tela e para o papel, com quem emitiu e os dados da clínica (da configuração). O paciente vai com
/// nome e CPF, quando há (CFM 2.381/2024; na receita de controle especial, o modelo novo da Anvisa pede nome completo e CPF).
/// </summary>
public sealed record DocumentoClinicoNaTela(
    Guid Id,
    Guid? AtendimentoId,
    TipoDeDocumentoClinico Tipo,
    string Codigo,
    string Titulo,
    string? Texto,
    string? Especialidade,
    string? Cid,
    IReadOnlyList<string> Itens,
    string Paciente,
    int? Idade,
    string? CpfDoPaciente,
    string Profissional,
    string? Conselho,
    ClinicaNoDocumento Clinica,
    DateOnly Data,
    DateTimeOffset EmitidoEm,
    string? NumeroNaCentral = null,
    string? CodigoDeConferencia = null,
    IReadOnlyList<CampoDaFicha>? DadosDoPaciente = null,
    Guid? ProfissionalId = null,
    IReadOnlyList<MedidaDoLaudo>? Medidas = null,
    bool Corrige = false,
    bool Cancelado = false,
    string? SubstituidoPorNumero = null);

/// <summary>
/// A clínica no rodapé de todo documento impresso do consultório: nome, endereço, telefone e CNPJ, da configuração (Configuração ›
/// Clínica). O que a configuração não tem não aparece (nunca um texto no lugar do dado).
/// </summary>
public sealed record ClinicaNoDocumento(string Nome, string? Endereco, string? Telefone, string? Cnpj, string? Cidade = null, string? Uf = null)
{
    /// <summary>"Rio de Janeiro/RJ" (ou só a cidade); nulo sem a cidade. Vai na data da assinatura dos documentos.</summary>
    public string? Local => string.IsNullOrWhiteSpace(Cidade) ? null : string.IsNullOrWhiteSpace(Uf) ? Cidade : $"{Cidade}/{Uf}";

    /// <summary>"Clínica Exemplo · Rua A, 10 · (21) 3000-0000 · CNPJ 00.000.000/0000-00", só com o que existe.</summary>
    public string Rodape => string.Join(" · ", new[] { Nome, Endereco, Telefone, Cnpj is null ? null : $"CNPJ {Cnpj}" }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public static ClinicaNoDocumento De(Dominio.Financeiro.ConfiguracaoDoFinanceiro config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new ClinicaNoDocumento(config.NomeDaClinica ?? config.RazaoSocial ?? "Clínica", config.EnderecoNoRecibo, config.TelefoneDaClinica,
            config.DocumentoDoRecebedor is { } doc ? Dominio.Cadastros.DocumentoFiscal.Ler(doc).Formatado : null, config.CidadeDaClinica, config.UfDaClinica);
    }
}

/// <summary>
/// O código de conferência da receita e do pedido de exame, como o do atestado (AT-) e o da declaração: o prefixo, o ano e o
/// começo do id gravado. Não precisa de coluna nova: o mesmo documento dá sempre o mesmo código, na emissão e na reimpressão.
/// </summary>
public static class CodigosDeConferencia
{
    public static string Receita(Guid prescricaoId, DateTimeOffset emitidaEm) => $"RE-{emitidaEm:yyyy}-{prescricaoId.ToString("N")[..8].ToUpperInvariant()}";

    /// <summary>O pedido de exame impresso reúne os exames do atendimento: o código é o do atendimento.</summary>
    public static string PedidoDeExame(Guid atendimentoId, DateTimeOffset pedidoEm) => $"EX-{pedidoEm:yyyy}-{atendimentoId.ToString("N")[..8].ToUpperInvariant()}";
}

/// <summary>Um texto pronto do profissional (modelo de laudo, de encaminhamento, de termo, ou frase da evolução).</summary>
/// <param name="Compartilhado">O modelo da evolução que o médico compartilhou com a clínica, ou um modelo da clínica.</param>
/// <param name="DaClinica">v105: modelo de documento DA CLÍNICA (vale para todos; a gestão edita). Vem com Compartilhado ligado.</param>
public sealed record ModeloDeTextoNaTela(Guid Id, TipoDeModeloDeTexto Tipo, string Nome, string Texto, bool Compartilhado = false, bool DaClinica = false);

/// <param name="DaClinica">v105: grava como modelo da clínica (pede <see cref="PermissoesDoConsultorio.ModelosDaClinica"/>).</param>
public sealed record ModeloDeTextoInformado(TipoDeModeloDeTexto Tipo, string? Nome, string? Texto, bool Compartilhado = false, bool DaClinica = false);

/// <summary>Um campo do modelo de ficha como a tela mostra e manda.</summary>
public sealed record CampoNaTela(string Rotulo, TipoDeCampo Tipo, string? Unidade = null);

/// <param name="DaEspecialidade">Vale para todos da especialidade (não só para quem criou).</param>
/// <param name="Meu">Quem está logado criou: só ele altera e arquiva.</param>
public sealed record ModeloDeFichaNaTela(Guid Id, UsoDoModeloDeFicha Uso, string Nome, string? Especialidade, bool Meu, IReadOnlyList<CampoNaTela> Campos)
{
    public bool DaEspecialidade => Especialidade is not null;
}

/// <param name="Especialidade">Preenchida: vale para todos os profissionais dessa especialidade.</param>
public sealed record ModeloDeFichaInformado(UsoDoModeloDeFicha Uso, string? Nome, string? Especialidade, IReadOnlyList<CampoNaTela>? Campos);

public sealed record RespostaNaTela(string Rotulo, TipoDeCampo Tipo, string? Unidade, string? Valor);

/// <summary>A ficha estruturada já gravada no atendimento.</summary>
public sealed record FichaPreenchidaNaTela(Guid Id, UsoDoModeloDeFicha Uso, Guid ModeloId, string Modelo, IReadOnlyList<RespostaNaTela> Respostas, DateTimeOffset AlteradaEm)
{
    public string? Resumo => FichaPreenchida.Resumo(Respostas.Select(r => (r.Rotulo, r.Valor, r.Unidade)));
}

public sealed record CidFavoritoNaTela(Guid Id, string Cid, string? Descricao);

/// <summary>A última receita do paciente antes deste atendimento (para "Repetir a última receita").</summary>
public sealed record ReceitaAnterior(Guid PrescricaoId, IReadOnlyList<string> Itens, string? Orientacoes, string Profissional, DateTimeOffset EmitidaEm);

/// <summary>
/// O que o atendimento precisa além do núcleo: os documentos novos, os modelos que servem ao profissional, as fichas já
/// preenchidas, os CIDs favoritos, as frases prontas e a última receita do paciente.
/// </summary>
/// <param name="Sugerido">O modelo que já vem escolhido ao abrir, por uso: o do profissional, senão o da especialidade.</param>
public sealed record ExtrasDoAtendimento(
    Guid AtendimentoId,
    IReadOnlyList<DocumentoClinicoNaTela> Documentos,
    IReadOnlyList<ModeloDeTextoNaTela> Textos,
    IReadOnlyList<ModeloDeFichaNaTela> ModelosDeFicha,
    IReadOnlyDictionary<UsoDoModeloDeFicha, Guid> Sugerido,
    IReadOnlyList<FichaPreenchidaNaTela> Fichas,
    IReadOnlyList<CidFavoritoNaTela> Cids,
    ReceitaAnterior? UltimaReceita,
    IReadOnlyDictionary<string, string>? JaMedido = null,
    string? EspecialidadeDoProfissional = null)
{
    /// <summary>
    /// O que o sistema já sabe para o modelo da evolução (o medido neste atendimento): pelo nome do campo ("Peso", "Altura", "IMC",
    /// "Glicemia", "Pressão arterial"…). A ficha nova vem com isso; o profissional confere.
    /// </summary>
    public IReadOnlyDictionary<string, string> Medido => JaMedido ?? new Dictionary<string, string>();

    public IEnumerable<ModeloDeTextoNaTela> TextosDe(TipoDeModeloDeTexto tipo) => Textos.Where(t => t.Tipo == tipo);

    public IEnumerable<ModeloDeFichaNaTela> ModelosDe(UsoDoModeloDeFicha uso) => ModelosDeFicha.Where(m => m.Uso == uso);
}

/// <summary>
/// Os modelos do profissional logado, para a tela "Meus modelos". Os textos trazem os dele e, depois, os da clínica (DaClinica).
/// <paramref name="CuidaDaClinica"/> (v105): quem cria e edita os modelos da clínica (Master e Gerente), mesmo sem ser profissional.
/// </summary>
public sealed record ModelosDoProfissional(bool Ligado, string? Profissional, string? Especialidade, IReadOnlyList<ModeloDeFichaNaTela> Fichas,
    IReadOnlyList<ModeloDeTextoNaTela> Textos, IReadOnlyList<CidFavoritoNaTela> Cids, bool CuidaDaClinica = false);

/// <summary>Os atos dos documentos e dos modelos. Toda falha volta em <see cref="Resultado"/>, com a frase e o campo.</summary>
public interface IServicoDosDocumentos
{
    /// <summary>Emite o documento no atendimento do próprio profissional. Devolve o documento pronto para imprimir.</summary>
    Task<Resultado<DocumentoClinicoNaTela>> EmitirAsync(Guid atendimentoId, DocumentoInformado documento, CancellationToken ct = default);

    /// <summary>O mesmo documento sem atendimento (Documentos › Novo documento; dono, 20/11/2026): assina o profissional ligado ao usuário.</summary>
    Task<Resultado<DocumentoClinicoNaTela>> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, CancellationToken ct = default);

    /// <summary>Com quem assina escolhido (documentos profissionais, dono 26/11/2026): outro profissional pede EmitirEmNome; controle especial, nunca.</summary>
    Task<Resultado<DocumentoClinicoNaTela>> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, Guid? assinanteId, CancellationToken ct = default);

    /// <summary>Grava a ficha estruturada (anamnese ou evolução) pelo modelo escolhido. Só enquanto o atendimento está aberto.</summary>
    Task<Resultado<Guid>> PreencherFichaAsync(Guid atendimentoId, Guid modeloId, IReadOnlyDictionary<string, string?> respostas, CancellationToken ct = default);

    Task<Resultado<Guid>> SalvarModeloDeFichaAsync(Guid? modeloId, ModeloDeFichaInformado modelo, CancellationToken ct = default);

    Task<Resultado> ArquivarModeloDeFichaAsync(Guid modeloId, CancellationToken ct = default);

    Task<Resultado<Guid>> SalvarTextoAsync(Guid? modeloId, ModeloDeTextoInformado modelo, CancellationToken ct = default);

    Task<Resultado> ArquivarTextoAsync(Guid modeloId, CancellationToken ct = default);

    Task<Resultado<Guid>> FavoritarCidAsync(string? cid, string? descricao, CancellationToken ct = default);

    Task<Resultado> DesfavoritarCidAsync(Guid favoritoId, CancellationToken ct = default);
}

/// <summary>As leituras dos documentos e dos modelos.</summary>
public interface IConsultasDosDocumentos
{
    /// <summary>Nulo se o atendimento não existe ou se a pessoa não lê o prontuário.</summary>
    Task<ExtrasDoAtendimento?> ExtrasAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>O documento para imprimir ou reimprimir; nulo se não existe ou se a pessoa não lê o prontuário.</summary>
    Task<DocumentoClinicoNaTela?> DocumentoAsync(Guid documentoId, CancellationToken ct = default);

    Task<ModelosDoProfissional> ModelosAsync(CancellationToken ct = default);

    /// <summary>A clínica para o rodapé dos documentos impressos (dado da configuração, não do prontuário).</summary>
    Task<ClinicaNoDocumento> ClinicaAsync(CancellationToken ct = default);
}
