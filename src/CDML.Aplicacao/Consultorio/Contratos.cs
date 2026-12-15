using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio;

// ───────────────────────────── O consultório: os contratos das telas ─────────────────────────────
//
// As telas do consultório e da ficha do paciente desenham em cima destes tipos; as regras moram no domínio
// (CDML.Dominio.Consultorio) e nos serviços desta pasta. Datas e horas chegam como DateTimeOffset: a tela mostra no fuso
// da clínica (Formato.DataHora/Formato.Hora), sem cortar a data. Dinheiro só aparece em CobrancaDoAtendimento.
//
// LGPD: evolução, prescrição, atestado, pedido de exame e anexos são do PRONTUÁRIO. Só o profissional de saúde lê
// (a permissão Consultorio.VerProntuario E um usuário ligado a um profissional na agenda). Quem não pode recebe a
// versão administrativa: houve atendimento, quando e com quem, nunca o conteúdo.

/// <summary>Uma linha da fila do consultório (os pacientes de hoje do profissional logado que já chegaram).</summary>
/// <param name="AtendimentoId">Nulo enquanto o profissional não chamou nem abriu o atendimento (situação Aguardando).</param>
/// <param name="Particular">Sem convênio: a cobrança vai para o balcão ao finalizar.</param>
/// <param name="EsperaEmMinutos">Desde a chegada até agora (ou até ser chamado).</param>
/// <param name="PodeDevolverAEspera">v120: em atendimento com o próprio usuário e sem nada lançado (<see cref="OQueTemNoAtendimento"/>).</param>
public sealed record LinhaDaFilaDoConsultorio(
    Guid AgendamentoId,
    Guid? AtendimentoId,
    Guid PacienteId,
    string Paciente,
    int? Idade,
    TimeOnly Horario,
    bool SemHorario,
    string Tipo,
    bool Particular,
    string? Convenio,
    SituacaoDoAtendimentoClinico Situacao,
    DateTimeOffset ChegouEm,
    DateTimeOffset? ChamadoEm,
    int Chamadas,
    string? Sala,
    int EsperaEmMinutos,
    int NivelDePrioridade,
    IReadOnlyList<string> Prioridades,
    string? Profissional = null,
    bool DoUsuario = true,
    bool PodeDevolverAEspera = false);

/// <summary>
/// A fila do consultório. <paramref name="Ligado"/> falso: o usuário não está ligado a nenhum profissional (a tela diz
/// <see cref="BaseDoConsultorio.FraseSemProfissional"/> e não mostra lista).
/// </summary>
/// <param name="Todos">A fila de todos os profissionais (quem pode ver todos escolheu "Todos" no seletor).</param>
/// <remarks>
/// Uma regra só para o Meu dia (bug do dono, 19/11: o destaque dizia "Ninguém aguardando" e o cartão "Hoje", "1 aguardando").
/// <b>Aguardando</b> é quem chegou e ainda não foi chamado; chamado e em atendimento contam à parte. O destaque
/// (<see cref="Proximo"/>) e o cartão (<see cref="Aguardando"/>) leem as mesmas <see cref="Linhas"/>, do mesmo profissional em vista.
/// </remarks>
public sealed record FilaDoConsultorio(bool Ligado, Guid? ProfissionalId, string? Profissional, DateOnly Hoje, IReadOnlyList<LinhaDaFilaDoConsultorio> Linhas, bool Todos = false)
{
    /// <summary>Chegou e ainda não foi chamado.</summary>
    public int Aguardando => Linhas.Count(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);

    /// <summary>
    /// O próximo do destaque: quem está chamado ou em atendimento (ainda é a vez dele), senão o primeiro que aguarda, na ordem
    /// da fila. Os pacientes do próprio usuário vêm antes; quem vê a fila de todos também vê o próximo de outro profissional
    /// (só não chama nem atende por ele). Nulo exatamente quando <see cref="Aguardando"/>, <see cref="Chamados"/> e
    /// <see cref="EmAtendimento"/> são zero.
    /// </summary>
    public LinhaDaFilaDoConsultorio? Proximo =>
        Linhas.OrderByDescending(l => l.DoUsuario).FirstOrDefault(l => l.Situacao is SituacaoDoAtendimentoClinico.Chamado or SituacaoDoAtendimentoClinico.EmAtendimento)
        ?? Linhas.OrderByDescending(l => l.DoUsuario).FirstOrDefault(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);

    public int Chamados => Linhas.Count(l => l.Situacao == SituacaoDoAtendimentoClinico.Chamado);

    public int EmAtendimento => Linhas.Count(l => l.Situacao == SituacaoDoAtendimentoClinico.EmAtendimento);

    public int Finalizados => Linhas.Count(l => l.Situacao == SituacaoDoAtendimentoClinico.Finalizado);
}

/// <summary>O que a chamada devolve para a tela confirmar ("Chamado para Consultório 2") e o painel da TV tocar o som.</summary>
public sealed record ChamadaDoConsultorio(Guid AtendimentoId, string NomeNoPainel, string Sala, int Vezes);

/// <summary>Os sinais vitais, todos opcionais. A tela manda só o que foi medido.</summary>
/// <param name="Temperatura">Em °C, com uma casa (36,5).</param>
/// <param name="Peso">Em kg, com uma casa.</param>
/// <param name="Altura">Em cm.</param>
public sealed record SinaisVitais(
    int? PressaoSistolica = null,
    int? PressaoDiastolica = null,
    int? FrequenciaCardiaca = null,
    decimal? Temperatura = null,
    int? Saturacao = null,
    decimal? Peso = null,
    int? Altura = null)
{
    public static SinaisVitais Nenhum { get; } = new();
}

/// <summary>A evolução como o profissional escreve (rascunho; grava quantas vezes quiser até finalizar).</summary>
public sealed record EvolucaoInformada(string? Queixa, string? Anamnese, SinaisVitais? Sinais, string? Texto, string? Cid);

/// <summary>v118 (A7): um atendimento do mesmo profissional e dia que pode receber a cópia do registro lançado no paciente errado.</summary>
public sealed record DestinoDaCopia(Guid AtendimentoId, string Paciente, TimeOnly Hora, bool Aberto);

/// <summary>v118 (A7): a marca do registro lançado no paciente errado, como a tela mostra (o texto já saiu deste prontuário).</summary>
public sealed record MarcaDePacienteErrado(DateTimeOffset Em, string Por, string Motivo);

/// <summary>Um adendo a uma evolução finalizada: a correção que não apaga o que estava escrito.</summary>
public sealed record AdendoNaTela(Guid Id, string Texto, string Autor, DateTimeOffset Em);

/// <summary>Um item da prescrição, livre: "Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias".</summary>
/// <param name="Conselho">O registro de quem assina (ex.: "CRM 123/RJ"), para o papel; nulo quando o cadastro não tem (B34).</param>
public sealed record PrescricaoNaTela(Guid Id, IReadOnlyList<string> Itens, string? Orientacoes, string Profissional, DateTimeOffset EmitidaEm, string? Conselho = null);

/// <summary>Um modelo de prescrição salvo pelo profissional (só ele vê e usa os seus).</summary>
public sealed record ModeloDePrescricaoNaTela(Guid Id, string Nome, IReadOnlyList<string> Itens, string? Orientacoes);

public sealed record ModeloInformado(string? Nome, IReadOnlyList<string>? Itens, string? Orientacoes);

/// <summary>O atestado. O CID só vai impresso com a autorização do paciente (CFM): <paramref name="CidAutorizadoPeloPaciente"/>.</summary>
public sealed record AtestadoInformado(int Dias, string? Cid, bool CidAutorizadoPeloPaciente, string? Observacao);

public sealed record AtestadoNaTela(
    Guid Id,
    string Codigo,
    string Paciente,
    DateOnly Data,
    int Dias,
    string? Cid,
    string? Observacao,
    string Profissional,
    string? Conselho,
    string Clinica,
    DateTimeOffset EmitidoEm);

/// <summary>
/// Pedido de exame feito pelo profissional. <paramref name="TipoDeAtendimentoId"/> é o exame do catálogo da clínica quando
/// há; o texto vale para o que o catálogo não tem.
/// </summary>
public sealed record PedidoDeExameInformado(Guid? TipoDeAtendimentoId, string? Exame, string? Indicacao);

/// <summary>Um pedido de exame.</summary>
/// <param name="Conselho">O registro de quem pediu, para o papel; nulo quando o cadastro não tem (B34).</param>
public sealed record PedidoDeExameNaTela(Guid Id, string Exame, string? Indicacao, string Profissional, DateTimeOffset PedidoEm, string? Conselho = null);

/// <summary>Que tipo de arquivo foi anexado à ficha.</summary>
/// <param name="AgendamentoId">v100: o horário em que o paciente trouxe o exame (anexado ao agendar ou na recepção).</param>
public sealed record AnexoInformado(Guid PacienteId, Guid? AtendimentoId, TipoDeAnexo Tipo, string? Descricao, DateOnly? DataDoDocumento, string NomeOriginal, string TipoDeConteudo,
    Guid? AgendamentoId = null);

public sealed record AnexoNaTela(Guid Id, TipoDeAnexo Tipo, string Descricao, DateOnly? DataDoDocumento, string NomeOriginal, string TipoDeConteudo, long Tamanho,
    string EnviadoPor, DateTimeOffset EnviadoEm, Guid? AtendimentoId);

/// <summary>O arquivo aberto para baixar ou mostrar. Quem recebe fecha o fluxo.</summary>
public sealed record ArquivoDoAnexo(Stream Conteudo, string NomeOriginal, string TipoDeConteudo);

/// <summary>
/// A cobrança que a finalização deixou no balcão. Só do particular. <paramref name="ValorDaTabela"/> nulo: a tabela do particular
/// não tem preço para este atendimento (o balcão pede o valor a quem pode cobrar fora da tabela). Não é "pago": é "a receber no balcão".
/// </summary>
public sealed record CobrancaDoAtendimento(bool Particular, decimal? ValorDaTabela, string? DescricaoDoPreco, string Frase);

/// <summary>O que a finalização devolve.</summary>
/// <param name="GuiaPendente">Convênio: a guia fica pendente para o faturamento criar (com o motivo).</param>
/// <param name="Sessao">A sessão do pacote baixada no mesmo ato (nulo: não era de pacote).</param>
/// <param name="Insumos">O kit do procedimento que saiu do estoque no mesmo ato (nulo ou vazio: sem kit, ou sem estoque ligado).</param>
public sealed record AtendimentoFinalizado(Guid AtendimentoId, DateTimeOffset FinalizadoEm, CobrancaDoAtendimento? Cobranca, string? GuiaPendente,
    CDML.Aplicacao.Financeiro.Particular.SessaoDebitada? Sessao = null, IReadOnlyList<CDML.Aplicacao.Financeiro.Estoque.InsumoBaixado>? Insumos = null)
{
    /// <summary>
    /// A frase para quem finalizou, num lugar só (tela, ligação e prévia). No convênio, diz que a guia segue com o faturamento
    /// e que o médico não tem mais nada a fazer, em vez do motivo da pendência, que é da recepção (C28).
    /// </summary>
    public string Frase => Cobranca?.Frase
        ?? (GuiaPendente is not null ? "Atendimento finalizado. A guia do convênio segue com o faturamento: você não precisa fazer mais nada." : "Atendimento finalizado.");
}

/// <summary>"Avaliar esta região" no mapa do corpo: o achado, o lado (quando a região tem), o estado e a conduta (opcional).</summary>
public sealed record AvaliacaoDaRegiao(string Regiao, string? Achado, CDML.Dominio.Consultorio.LadoDoCorpo? Lado, CDML.Dominio.Consultorio.EstadoDaRegiao? Estado, string? Conduta = null);

/// <summary>Um achado por região, como a tela e a folha mostram (o nome e a ordem vêm do catálogo das regiões).</summary>
public sealed record AchadoPorRegiaoNaTela(Guid Id, string Regiao, string Nome, int Ordem, string Achado, CDML.Dominio.Consultorio.LadoDoCorpo? Lado,
    CDML.Dominio.Consultorio.EstadoDaRegiao Estado, string? Conduta, string Autor, DateTimeOffset Em, bool Adendo = false);

/// <summary>Um atendimento aberto na tela do consultório, com tudo o que foi registrado nele.</summary>
public sealed record AtendimentoNaTela(
    Guid Id,
    Guid AgendamentoId,
    Guid PacienteId,
    string Paciente,
    int? Idade,
    string Profissional,
    DateOnly Data,
    string Tipo,
    bool Particular,
    string? Convenio,
    SituacaoDoAtendimentoClinico Situacao,
    DateTimeOffset? ChamadoEm,
    DateTimeOffset? IniciadoEm,
    DateTimeOffset? FinalizadoEm,
    string? Queixa,
    string? Anamnese,
    SinaisVitais Sinais,
    string? Evolucao,
    string? Cid,
    DateTimeOffset? EvolucaoAlteradaEm,
    IReadOnlyList<AdendoNaTela> Adendos,
    IReadOnlyList<PrescricaoNaTela> Prescricoes,
    IReadOnlyList<AtestadoNaTela> Atestados,
    IReadOnlyList<PedidoDeExameNaTela> Exames,
    IReadOnlyList<AnexoNaTela> Anexos,
    bool PodeEditar,
    IReadOnlyList<string>? Condicoes = null,
    IReadOnlyList<AchadoPorRegiaoNaTela>? Achados = null,
    bool PodeAdendar = false,
    CDML.Dominio.Recepcao.SexoDoPaciente Sexo = CDML.Dominio.Recepcao.SexoDoPaciente.NaoInformado,
    Guid? ProfissionalId = null,
    MarcaDePacienteErrado? PacienteErrado = null,
    bool PodeDevolverAEspera = false)
{
    /// <summary>v118 (A7): quem atendeu marca o finalizado feito aqui como lançado no paciente errado (uma vez).</summary>
    public bool PodeMarcarPacienteErrado => PodeAdendar && PacienteErrado is null;

    /// <summary>
    /// O exame físico por região (mapa do corpo), na ordem do corpo: o assinado e, depois dele, cada adendo (Adendo = true),
    /// na ordem em que foram gravados. Nada se apaga. Vazio quando nada foi avaliado.
    /// </summary>
    public IReadOnlyList<AchadoPorRegiaoNaTela> ExamePorRegiao => Achados ?? [];

    /// <summary>O estado de hoje de cada região: o último registro (o adendo mais novo, ou o assinado). É o que o mapa pinta e numera.</summary>
    public IReadOnlyList<AchadoPorRegiaoNaTela> ExameAtualPorRegiao =>
        ExamePorRegiao.GroupBy(x => x.Regiao).Select(g => g.OrderBy(x => x.Em).Last()).OrderBy(x => x.Ordem).ToList();

    /// <summary>O número da região na folha e no mapa pequeno (1, 2, 3…), o mesmo para o assinado e os adendos dela.</summary>
    public int NumeroDa(string regiao) => ExameAtualPorRegiao.Select((x, i) => (x, i)).FirstOrDefault(t => t.x.Regiao == regiao).i + 1;

    /// <summary>Depois de finalizada, a evolução não muda: a correção entra como adendo.</summary>
    public bool Finalizado => Situacao == SituacaoDoAtendimentoClinico.Finalizado;
}

/// <summary>O resumo clínico do paciente, sempre no topo da ficha (só para o profissional de saúde).</summary>
public sealed record ResumoClinico(
    DateOnly? UltimaConsulta,
    string? UltimoProfissional,
    string? Alergias,
    string? MedicamentosEmUso,
    DateTimeOffset? AtualizadoEm,
    string? AtualizadoPor);

public sealed record ResumoClinicoInformado(string? Alergias, string? MedicamentosEmUso);

/// <summary>O tipo de cada item do histórico, para o ícone e o filtro da linha do tempo.</summary>
public enum TipoNoHistorico
{
    Atendimento = 1,
    Evolucao = 2,
    Adendo = 3,
    Prescricao = 4,
    Atestado = 5,
    PedidoDeExame = 6,
    Anexo = 7,

    /// <summary>Laudo, encaminhamento, termo de consentimento ou receita de controle especial (v8).</summary>
    Documento = 8,

    /// <summary>A ficha estruturada de anamnese ou de evolução (v8).</summary>
    Ficha = 9,

    /// <summary>O procedimento feito (ou não realizado) na Sala de procedimentos, com quem registrou (linha do tempo, 22/11/2026).</summary>
    ProcedimentoNaSala = 10,

    /// <summary>A avaliação de uma região no mapa do corpo 3D (linha do tempo, 22/11/2026).</summary>
    AvaliacaoNoMapa = 11,

    /// <summary>A falta a um horário marcado. Administrativa: todos que veem o histórico veem a falta (linha do tempo, 22/11/2026).</summary>
    Falta = 12,

    /// <summary>Receita, documento ou pedido de exame que veio de outro sistema (importação da Amplimed, 23/11/2026): só leitura.</summary>
    DocumentoImportado = 13,
}

/// <summary>Um documento importado de outro sistema, para ler e imprimir (só leitura; não conta como emitido no CDML).</summary>
public sealed record DocumentoImportadoNaTela(Guid Id, Guid PacienteId, string Paciente, int? Idade, CDML.Dominio.Consultorio.TipoDeDocumentoImportado Tipo,
    string Titulo, string Texto, DateTimeOffset Em, string Profissional, string Selo, string? Registro = null);

/// <summary>
/// Um item da linha do tempo do paciente. Para quem não lê o prontuário, só itens Atendimento chegam, e
/// <paramref name="Detalhe"/> vem nulo ("houve atendimento").
/// </summary>
/// <param name="Titulo">"Consulta com Dra. Ana Exemplo", "Prescrição (3 itens)", "Exame: hemograma".</param>
/// <param name="Detalhe">O trecho clínico (início da evolução, itens da prescrição); nulo na versão administrativa.</param>
/// <param name="EmAberto">Atendimento ainda não finalizado (o "O que mudou" compara só com o último FINALIZADO).</param>
public sealed record ItemDoHistorico(TipoNoHistorico Tipo, Guid Id, Guid? AtendimentoId, DateTimeOffset Em, string Titulo, string? Detalhe, string Autor,
    bool EmAberto = false);

/// <summary>
/// O histórico do paciente, em ordem de data (o mais novo primeiro). <paramref name="Prontuario"/> falso: versão administrativa
/// (sem resumo clínico, sem evolução, sem prescrição e sem anexos).
/// </summary>
public sealed record HistoricoDoPaciente(Guid PacienteId, string Paciente, bool Prontuario, ResumoClinico? Resumo, IReadOnlyList<ItemDoHistorico> Itens);

/// <summary>Os atos do consultório. Toda falha volta em <see cref="Resultado"/>, com a frase e o campo.</summary>
public interface IServicoDoConsultorio
{
    /// <summary>Chama o paciente (painel da TV, pela sala) e abre o atendimento, se ainda não existe. Chamar de novo vale.</summary>
    /// <param name="salaId">Nula: a sala padrão do profissional.</param>
    Task<Resultado<ChamadaDoConsultorio>> ChamarAsync(Guid agendamentoId, Guid? salaId, CancellationToken ct = default);

    /// <summary>Começa o atendimento (o paciente entrou). Abre o atendimento se ainda não existe; devolve o id.</summary>
    Task<Resultado<Guid>> IniciarAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// v120: "Abriu por engano? Devolver à espera". Só o profissional do atendimento, hoje, sem nada lançado (documento, receita,
    /// mapa): o paciente volta a aguardar com a chegada e o texto fica como rascunho; a trilha guarda quem e quando. Com lançamento, recusa com a saída.
    /// </summary>
    Task<Resultado> DevolverAEsperaAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Grava a evolução (rascunho). Só enquanto não finalizado.</summary>
    Task<Resultado> SalvarEvolucaoAsync(Guid atendimentoId, EvolucaoInformada evolucao, CancellationToken ct = default);

    /// <summary>
    /// Finaliza: a evolução fica imutável, o agendamento passa a atendido e, no particular, a cobrança fica no balcão (no convênio,
    /// a guia fica pendente para o faturamento). Tudo num salvamento só; o duplo clique não finaliza duas vezes.
    /// </summary>
    Task<Resultado<AtendimentoFinalizado>> FinalizarAsync(Guid atendimentoId, EvolucaoInformada? ultimaVersao, CancellationToken ct = default);

    /// <summary>Acrescenta um adendo à evolução finalizada (quem e quando ficam gravados).</summary>
    Task<Resultado<Guid>> AdicionarAdendoAsync(Guid atendimentoId, string? texto, CancellationToken ct = default);

    /// <summary>
    /// v118 (A7): para onde copiar o registro lançado no paciente errado: os outros atendimentos do MESMO profissional no mesmo dia
    /// (abertos recebem no fim da evolução; finalizados, como adendo).
    /// </summary>
    Task<Resultado<IReadOnlyList<DestinoDaCopia>>> DestinosDaCopiaAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>
    /// v118 (A7): "Lançado no paciente errado". Só quem atendeu, no finalizado feito aqui, com motivo. O conteúdo é lacrado
    /// (nada se apaga), sai do prontuário deste paciente e, com <paramref name="copiarPara"/>, vai ao paciente certo. Tudo num
    /// salvamento, com trilha (sem o texto clínico).
    /// </summary>
    Task<Resultado> MarcarNoPacienteErradoAsync(Guid atendimentoId, string? motivo, Guid? copiarPara, CancellationToken ct = default);

    Task<Resultado<Guid>> PrescreverAsync(Guid atendimentoId, IReadOnlyList<string>? itens, string? orientacoes, CancellationToken ct = default);

    /// <summary>
    /// A receita com o alerta de alergia: item que bate com alergia ativa devolve falha no campo "alergia" até o profissional
    /// confirmar (<paramref name="confirmouAlergia"/>); confirmado, emite e a trilha registra.
    /// </summary>
    Task<Resultado<Guid>> PrescreverAsync(Guid atendimentoId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia, CancellationToken ct = default);

    Task<Resultado<Guid>> SalvarModeloAsync(Guid? modeloId, ModeloInformado modelo, CancellationToken ct = default);

    /// <summary>Tira o modelo da lista (não apaga as prescrições feitas com ele).</summary>
    Task<Resultado> ArquivarModeloAsync(Guid modeloId, CancellationToken ct = default);

    Task<Resultado<AtestadoNaTela>> EmitirAtestadoAsync(Guid atendimentoId, AtestadoInformado atestado, CancellationToken ct = default);

    /// <summary>A declaração de comparecimento, pela mesma regra da recepção (chegada e saída do agendamento, sem dado clínico).</summary>
    Task<Resultado<DeclaracaoDeComparecimento>> EmitirDeclaracaoAsync(Guid atendimentoId, CancellationToken ct = default);

    Task<Resultado<Guid>> PedirExameAsync(Guid atendimentoId, PedidoDeExameInformado pedido, CancellationToken ct = default);

    /// <summary>
    /// "Avaliar esta região" (mapa do corpo, dono 20/11/2026): grava ou corrige o achado da região na evolução do atendimento. Só o
    /// profissional do atendimento (Master e Gerente só leem); depois de finalizado, a correção entra como adendo.
    /// </summary>
    Task<Resultado<Guid>> AvaliarRegiaoAsync(Guid atendimentoId, AvaliacaoDaRegiao avaliacao, CancellationToken ct = default);

    /// <summary>Mapa do corpo, fase 2: lança o resultado de um exame do paciente (o tipo diz a região e a medida da série).</summary>
    Task<Resultado<Guid>> RegistrarResultadoAsync(Guid atendimentoId, ResultadoInformado resultado, CancellationToken ct = default);

    /// <summary>
    /// Documentos sem atendimento (Documentos › Novo documento; dono, 20/11/2026): receita, atestado e pedido de exame para um
    /// paciente, assinados pelo profissional ligado ao usuário. As mesmas regras do atendimento (alergia, CID com autorização,
    /// número e código da Central, trilha); Master e Gerente não emitem (GestaoNaoAssina).
    /// </summary>
    Task<Resultado<Guid>> PrescreverSemAtendimentoAsync(Guid pacienteId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia, CancellationToken ct = default);

    /// <summary>Com quem assina escolhido (documentos profissionais, dono 26/11/2026): outro profissional pede EmitirEmNome.</summary>
    Task<Resultado<Guid>> PrescreverSemAtendimentoAsync(Guid pacienteId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia, Guid? assinanteId, CancellationToken ct = default);

    Task<Resultado<AtestadoNaTela>> EmitirAtestadoSemAtendimentoAsync(Guid pacienteId, AtestadoInformado atestado, CancellationToken ct = default);

    /// <summary>Com quem assina escolhido (documentos profissionais, dono 26/11/2026): outro profissional pede EmitirEmNome.</summary>
    Task<Resultado<AtestadoNaTela>> EmitirAtestadoSemAtendimentoAsync(Guid pacienteId, AtestadoInformado atestado, Guid? assinanteId, CancellationToken ct = default);

    Task<Resultado<Guid>> PedirExameSemAtendimentoAsync(Guid pacienteId, PedidoDeExameInformado pedido, CancellationToken ct = default);

    /// <summary>Com quem assina escolhido (documentos profissionais, dono 26/11/2026): outro profissional pede EmitirEmNome.</summary>
    Task<Resultado<Guid>> PedirExameSemAtendimentoAsync(Guid pacienteId, PedidoDeExameInformado pedido, Guid? assinanteId, CancellationToken ct = default);

    /// <summary>Guarda o arquivo (pela porta de arquivos) e o registra na ficha do paciente.</summary>
    Task<Resultado<Guid>> AnexarAsync(AnexoInformado anexo, Stream conteudo, CancellationToken ct = default);

    Task<Resultado> SalvarResumoClinicoAsync(Guid pacienteId, ResumoClinicoInformado resumo, CancellationToken ct = default);
}

/// <summary>As leituras do consultório e da ficha do paciente.</summary>
public interface IConsultasDoConsultorio
{
    /// <summary>A fila de hoje do profissional logado.</summary>
    Task<FilaDoConsultorio> FilaAsync(CancellationToken ct = default);

    /// <summary>O atendimento com tudo o que foi registrado; nulo se não existe ou se a pessoa não lê o prontuário.</summary>
    Task<AtendimentoNaTela?> AtendimentoAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>A folha de um documento emitido sem atendimento ("receita", "atestado" ou "exames"), só com ele, para a impressão.</summary>
    Task<AtendimentoNaTela?> FolhaSemAtendimentoAsync(string documento, Guid documentoId, CancellationToken ct = default);

    /// <summary>O histórico do paciente: completo para o profissional de saúde, administrativo para os demais.</summary>
    Task<HistoricoDoPaciente?> HistoricoAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Um documento importado de outro sistema, inteiro; nulo se não existe ou se quem lê não lê o prontuário (a leitura fica registrada).</summary>
    Task<DocumentoImportadoNaTela?> DocumentoImportadoAsync(Guid documentoId, CancellationToken ct = default);

    Task<IReadOnlyList<AnexoNaTela>> AnexosAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Abre o arquivo; nulo se não existe ou se a pessoa não lê o prontuário.</summary>
    Task<ArquivoDoAnexo?> AbrirAnexoAsync(Guid anexoId, CancellationToken ct = default);

    /// <summary>Os modelos de prescrição do profissional logado.</summary>
    Task<IReadOnlyList<ModeloDePrescricaoNaTela>> ModelosAsync(CancellationToken ct = default);


    /// <summary>Verdadeiro quando a pessoa logada lê o prontuário (a tela esconde o que não pode mostrar).</summary>
    Task<bool> LeProntuarioAsync(CancellationToken ct = default);

    /// <summary>
    /// O mapa do corpo ligado aos dados do paciente deste atendimento: o último exame de cada região, as séries em número e as
    /// evoluções antigas com o exame por região. Nulo se a pessoa não lê o prontuário.
    /// </summary>
    Task<MapaDoPaciente?> MapaDoPacienteAsync(Guid atendimentoId, CancellationToken ct = default);
}

/// <summary>Um resultado de exame informado pelo médico (o laudo de fora, o eco, a glicemia).</summary>
public sealed record ResultadoInformado(Guid TipoDeExameId, DateOnly? RealizadoEm, decimal? Valor, string? Resumo, string? LaudadoPor = null);

/// <summary>O último exame de uma região: o resultado lançado ou, sem resultado, o pedido (SoPedido).</summary>
public sealed record ExameDaRegiao(Guid Id, string Regiao, string Exame, DateOnly Data, string? Autor, string? Resumo, decimal? Valor, string? Unidade, bool SoPedido);

public sealed record PontoDaSerie(DateOnly Data, decimal Valor);

/// <summary>A série em número de um exame numa região, com a linha de referência (mínima, como a FE, ou máxima, como a glicemia).</summary>
public sealed record SerieDaRegiao(string Regiao, string Exame, string Medida, string? Unidade, decimal? Referencia, bool ReferenciaEhMinima, IReadOnlyList<PontoDaSerie> Pontos)
{
    public PontoDaSerie Ultimo => Pontos[^1];

    /// <summary>O último valor passa da referência (abaixo do mínimo ou acima do máximo).</summary>
    public bool ForaDaReferencia => Referencia is { } r && Pontos.Count > 0 && (ReferenciaEhMinima ? Ultimo.Valor < r : Ultimo.Valor > r);
}

/// <summary>Uma evolução antiga do paciente com as regiões avaliadas naquele dia (o histórico que acende o mapa).</summary>
public sealed record EvolucaoNoMapa(Guid AtendimentoId, DateTimeOffset Em, string Profissional, string? Queixa, IReadOnlyList<AchadoPorRegiaoNaTela> Achados);

/// <summary>Um exame do cadastro ligado ao mapa (para lançar o resultado): a região ("corpo" para o sistêmico, como a glicemia) e a medida.</summary>
public sealed record ExameNoMapa(Guid Id, string Nome, string Regiao, string? Medida, string? Unidade);

public sealed record MapaDoPaciente(IReadOnlyList<ExameDaRegiao> Exames, IReadOnlyList<SerieDaRegiao> Series, IReadOnlyList<EvolucaoNoMapa> Evolucoes,
    IReadOnlyList<ExameNoMapa> Tipos)
{
    public static readonly MapaDoPaciente Vazio = new([], [], [], []);

    public ExameDaRegiao? UltimoDe(string regiao) => Exames.FirstOrDefault(e => e.Regiao == regiao);

    public IEnumerable<SerieDaRegiao> SeriesDe(string regiao) => Series.Where(s => s.Regiao == regiao);
}
