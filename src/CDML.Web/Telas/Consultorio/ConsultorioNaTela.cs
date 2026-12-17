using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Contratos;

// O consultório na tela. As formas de leitura são as do núcleo (CDML.Aplicacao.Consultorio, contratos do Raio-X); a regra mora lá.
// A tela só traduz: o ato devolve ResultadoDaAcao (recusado = nada gravado, com a frase junto do campo). LGPD: quem não lê o
// prontuário recebe nulo no atendimento e o histórico administrativo; a tela esconde o bloco, nunca mostra "sem dados".

/// <summary>A chamada feita (para a tela dizer "Chamado para Consultório 2") ou a recusa.</summary>
public sealed record ChamadaNaTela(ResultadoDaAcao Resultado, ChamadaDoConsultorio? Chamada);

/// <summary>A finalização feita (com a cobrança que ficou no balcão) ou a recusa.</summary>
public sealed record FinalizacaoNaTela(ResultadoDaAcao Resultado, AtendimentoFinalizado? Finalizado);

/// <summary>O atestado emitido (para imprimir) ou a recusa.</summary>
public sealed record AtestadoEmitido(ResultadoDaAcao Resultado, AtestadoNaTela? Atestado);

/// <summary>A fila do profissional, o atendimento e a ficha clínica do paciente.</summary>
public interface IConsultorioNaTela
{
    /// <summary>A fila de hoje do profissional logado (quem chegou, chamado, em atendimento, finalizado).</summary>
    Task<FilaDoConsultorio> FilaAsync(CancellationToken ct = default);

    /// <summary>Chama para a sala padrão (o painel da TV mostra o primeiro nome e a sala). Chamar de novo vale.</summary>
    Task<ChamadaNaTela> ChamarAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>O paciente entrou: abre o atendimento. O Id do atendimento volta em <see cref="ResultadoDaAcao.Id"/>.</summary>
    Task<ResultadoDaAcao> IniciarAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>v120: "Abriu por engano? Devolver à espera" (só quem atende, hoje, sem documento pendurado; o texto fica como rascunho).</summary>
    Task<ResultadoDaAcao> DevolverAEsperaAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Nulo se não existe ou se a pessoa não lê o prontuário.</summary>
    Task<AtendimentoNaTela?> AtendimentoAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Campos: Queixa, Anamnese, Texto, Cid e os sinais (PressaoSistolica…).</summary>
    Task<ResultadoDaAcao> SalvarEvolucaoAsync(Guid atendimentoId, EvolucaoInformada evolucao, CancellationToken ct = default);

    Task<FinalizacaoNaTela> FinalizarAsync(Guid atendimentoId, EvolucaoInformada? ultimaVersao, CancellationToken ct = default);

    /// <summary>Campo: Texto.</summary>
    Task<ResultadoDaAcao> AdicionarAdendoAsync(Guid atendimentoId, string? texto, CancellationToken ct = default);

    /// <summary>v118 (A7): os atendimentos do mesmo profissional e dia que podem receber a cópia do registro lançado no paciente errado.</summary>
    Task<IReadOnlyList<DestinoDaCopia>> DestinosDaCopiaAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>v118 (A7): "Lançado no paciente errado". Campos: Motivo, Destino.</summary>
    [CDML.Web.Ligacoes.Grava]   // lacra o registro, tira do prontuário e copia para o paciente certo
    Task<ResultadoDaAcao> MarcarNoPacienteErradoAsync(Guid atendimentoId, string? motivo, Guid? copiarPara, CancellationToken ct = default);

    /// <summary>"Avaliar esta região" no mapa do corpo: grava ou corrige o achado da região (Id = o do achado).</summary>
    Task<ResultadoDaAcao> AvaliarRegiaoAsync(Guid atendimentoId, AvaliacaoDaRegiao avaliacao, CancellationToken ct = default);

    /// <summary>Mapa do corpo, fase 2: o último exame de cada região, as séries e as evoluções antigas. Nulo se não lê o prontuário.</summary>
    Task<MapaDoPaciente?> MapaDoPacienteAsync(Guid atendimentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarResultadoAsync(Guid atendimentoId, ResultadoInformado resultado, CancellationToken ct = default);

    /// <summary>Campos: Itens, Orientacoes. O Id da prescrição volta em Id (para imprimir).</summary>
    /// <summary>A receita. <paramref name="confirmouAlergia"/>: o profissional viu o alerta de alergia e confirmou ("Emitir mesmo assim").</summary>
    Task<ResultadoDaAcao> PrescreverAsync(Guid atendimentoId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia = false, CancellationToken ct = default);

    Task<IReadOnlyList<ModeloDePrescricaoNaTela>> ModelosAsync(CancellationToken ct = default);

    /// <summary>Campos: Nome, Itens.</summary>
    Task<ResultadoDaAcao> SalvarModeloAsync(Guid? modeloId, ModeloInformado modelo, CancellationToken ct = default);

    /// <summary>Campos: Dias, Cid.</summary>
    Task<AtestadoEmitido> EmitirAtestadoAsync(Guid atendimentoId, AtestadoInformado atestado, CancellationToken ct = default);

    Task<DeclaracaoNaTela> EmitirDeclaracaoAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Campos: Exame, Indicacao.</summary>
    Task<ResultadoDaAcao> PedirExameAsync(Guid atendimentoId, PedidoDeExameInformado pedido, CancellationToken ct = default);

    /// <summary>
    /// Documento sem atendimento (Documentos › Novo documento; dono, 20/11/2026): receita, atestado e pedido de exame para o paciente,
    /// com as mesmas regras do atendimento. O Id do resultado é o do documento (a folha abre por ele: FolhaSemAtendimentoAsync).
    /// </summary>
    Task<ResultadoDaAcao> PrescreverSemAtendimentoAsync(Guid pacienteId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia = false, CancellationToken ct = default);

    Task<AtestadoEmitido> EmitirAtestadoSemAtendimentoAsync(Guid pacienteId, AtestadoInformado atestado, CancellationToken ct = default);

    Task<ResultadoDaAcao> PedirExameSemAtendimentoAsync(Guid pacienteId, PedidoDeExameInformado pedido, CancellationToken ct = default);

    /// <summary>Com quem assina escolhido (documentos profissionais, dono 26/11/2026): o Master emite em nome do profissional.</summary>
    Task<ResultadoDaAcao> PrescreverSemAtendimentoAsync(Guid pacienteId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia, Guid? assinanteId, CancellationToken ct = default);

    /// <summary>Com quem assina escolhido (documentos profissionais, dono 26/11/2026): o Master emite em nome do profissional.</summary>
    Task<AtestadoEmitido> EmitirAtestadoSemAtendimentoAsync(Guid pacienteId, AtestadoInformado atestado, Guid? assinanteId, CancellationToken ct = default);

    /// <summary>Com quem assina escolhido (documentos profissionais, dono 26/11/2026): o Master emite em nome do profissional.</summary>
    Task<ResultadoDaAcao> PedirExameSemAtendimentoAsync(Guid pacienteId, PedidoDeExameInformado pedido, Guid? assinanteId, CancellationToken ct = default);

    /// <summary>A folha de um documento emitido sem atendimento ("receita", "atestado" ou "exames"), para a página limpa de impressão.</summary>
    Task<AtendimentoNaTela?> FolhaSemAtendimentoAsync(string documento, Guid documentoId, CancellationToken ct = default);

    /// <summary>Um documento importado de outro sistema (Amplimed), para ler e imprimir; nulo se não existe ou não lê o prontuário.</summary>
    Task<DocumentoImportadoNaTela?> DocumentoImportadoAsync(Guid documentoId, CancellationToken ct = default);

    /// <summary>Campos: Arquivo, Descricao.</summary>
    Task<ResultadoDaAcao> AnexarAsync(AnexoInformado anexo, Stream conteudo, CancellationToken ct = default);

    /// <summary>Completo para quem lê o prontuário; administrativo (só "houve atendimento") para os demais.</summary>
    Task<HistoricoDoPaciente?> HistoricoAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<AnexoNaTela>> AnexosAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Nulo se não existe ou se a pessoa não lê o prontuário. Quem recebe fecha o fluxo.</summary>
    Task<ArquivoDoAnexo?> AbrirAnexoAsync(Guid anexoId, CancellationToken ct = default);

    Task<bool> LeProntuarioAsync(CancellationToken ct = default);

    /// <summary>Campos: Alergias, MedicamentosEmUso.</summary>
    Task<ResultadoDaAcao> SalvarResumoClinicoAsync(Guid pacienteId, ResumoClinicoInformado resumo, CancellationToken ct = default);
}
