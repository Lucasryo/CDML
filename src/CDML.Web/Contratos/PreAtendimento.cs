using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

// O pré-atendimento na tela: a autorização prévia do convênio e a ligação recebida (as confirmações e os pedidos dos pacientes
// vêm do WhatsApp: IWhatsAppNaTela). As formas de leitura são as do motor (CDML.Aplicacao.Recepcao.ContratosDoPreAtendimento);
// nenhuma traz valor. As ações devolvem ResultadoDaAcao: recusado = nada gravado, com a frase junto do campo.

public interface IPreAtendimentoNaTela
{
    Task<FilaDeAutorizacoesPrevias> AutorizacoesAsync(CancellationToken ct = default);

    Task<FilaDeAutorizacoesPrevias> AutorizacoesAsync(FiltroDasAutorizacoes filtro, CancellationToken ct = default);

    Task<LigacoesDoDia> LigacoesDoDiaAsync(DateOnly dia, CancellationToken ct = default);

    Task<LigacoesDoPeriodo> LigacoesAsync(FiltroDasLigacoes filtro, CancellationToken ct = default);

    Task<PacienteAoTelefone?> PacienteAoTelefoneAsync(Guid pacienteId, CancellationToken ct = default);

    Task<AvisosDoPreAtendimento> AvisosAsync(CancellationToken ct = default);

    /// <summary>Campo: Protocolo.</summary>
    Task<ResultadoDaAcao> PedirAutorizacaoAsync(Guid agendamentoId, string? protocolo, CancellationToken ct = default);

    /// <summary>Campos: Senha, Data, Validade.</summary>
    Task<ResultadoDaAcao> RegistrarAutorizadaAsync(Guid agendamentoId, DadosDaAutorizacaoPrevia dados, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> RegistrarNegadaAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default);

    /// <summary>Campos: Motivo, Observacao, Paciente.</summary>
    Task<ResultadoDaAcao> RegistrarLigacaoAsync(DadosDaLigacao dados, CancellationToken ct = default);
}

/// <summary>
/// A porta do atalho "Ligação" (um por circuito): o botão da moldura, o Ctrl K e o Pré-atendimento abrem o mesmo painel,
/// que mora uma vez só na moldura. Quem mudou algo no painel (marcou, cancelou, registrou) avisa quem estiver ouvindo.
/// </summary>
public sealed class PortaDaLigacao
{
    public event Action<Guid?>? AoAbrir;

    public event Action? AoGravar;

    /// <summary>Abre o painel da ligação; com o paciente, já nele.</summary>
    public void Abrir(Guid? pacienteId = null) => AoAbrir?.Invoke(pacienteId);

    public void Gravou() => AoGravar?.Invoke();
}
