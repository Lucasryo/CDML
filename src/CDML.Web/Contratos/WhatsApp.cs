using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

/// <summary>A resposta do teste: Ok falso = nada foi tentado (número inválido, sem permissão), com o erro no campo "Numero".</summary>
public sealed record ResultadoDoTesteDoWhatsApp(bool Ok, TesteDoWhatsApp? Teste, string Mensagem, IReadOnlyDictionary<string, string> Erros)
{
    public string? Erro(string campo) => Erros.TryGetValue(campo, out var e) ? e : null;
}

/// <summary>O pedido encerrado e a vaga que abriu (cancelou agora), para oferecer a quem espera.</summary>
public sealed record PedidoNaTela(ResultadoDaAcao Resultado, VagaPedida? VagaAberta);

/// <summary>
/// O WhatsApp oficial nas telas: a aba WhatsApp de Integrações (administração), e o selo do agendamento na agenda e na fila.
/// Só tradução: as regras estão no motor (<see cref="IServicoDoWhatsApp"/>).
/// </summary>
public interface IWhatsAppNaTela
{
    Task<EstadoDoWhatsApp> EstadoAsync(CancellationToken ct = default);

    Task<ResultadoDaAcao> SalvarAsync(bool confirmacaoLigada, TimeOnly? hora, bool ofertaDeVagaLigada, CancellationToken ct = default) =>
        SalvarAsync(confirmacaoLigada, hora, ofertaDeVagaLigada, null, ct);

    /// <summary>Com a antecedência: "N horas antes" da consulta (nula: no dia útil anterior, na hora escolhida).</summary>
    Task<ResultadoDaAcao> SalvarAsync(bool confirmacaoLigada, TimeOnly? hora, bool ofertaDeVagaLigada, int? horasDeAntecedencia, CancellationToken ct = default);

    Task<ResultadoDoTesteDoWhatsApp> EnviarTesteAsync(string? numero, CancellationToken ct = default);

    Task<IReadOnlyList<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(CancellationToken ct = default);

    Task<ListaFiltrada<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(FiltroDosPedidos filtro, CancellationToken ct = default);

    Task<ResultadoDaAcao> ResolverAsync(Guid mensagemRecebidaId, CancellationToken ct = default);

    /// <summary>Fecha o pedido de remarcar ou cancelar (cancelar o horário, manter). A vaga que abriu volta para oferecer a quem espera.</summary>
    [Ligacoes.Grava]   // fecha o pedido e libera a vaga (revisão da Qualidade do 497ccb75)
    Task<PedidoNaTela> ResolverPedidoAsync(Guid mensagemRecebidaId, DesfechoDoPedido desfecho, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, PedidoAbertoDoHorario>> PedidosAbertosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default);

    Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, CancellationToken ct = default);

    /// <summary>"Avisar" / "Lembrar de novo" (Rodada do dia): a confirmação do horário agora, à mão. A frase diz a verdade (enviado, só em arquivo, recusado, não sei).</summary>
    Task<ResultadoDaAcao> AvisarAgoraAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Regras da Meta: registra que o paciente aceita mensagens pelo WhatsApp (com a origem), pela recepção.</summary>
    Task<ResultadoDaAcao> RegistrarConsentimentoAsync(Guid pacienteId, string? origem, CancellationToken ct = default);

    Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, FiltroDasConfirmacoes filtro, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, SeloDoWhatsApp>> SelosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default);

    Task<int> PendentesAsync(CancellationToken ct = default);
}
