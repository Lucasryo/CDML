namespace CDML.Aplicacao.Recepcao;

/// <summary>Um dia da agenda de um profissional que mudou (agendou, remarcou, chegou, chamou, atendeu, faltou, cancelou).</summary>
public sealed record MudancaNaAgenda(DateOnly Dia, Guid? ProfissionalId)
{
    /// <summary>A mudança vale para a tela deste dia e deste profissional (sem profissional: vale para o dia todo).</summary>
    public bool Toca(DateOnly dia, Guid? profissionalId) => Dia == dia && (ProfissionalId is null || profissionalId is null || ProfissionalId == profissionalId);
}

/// <summary>
/// v98-2, item 4 (dono, 30/11/2026): a recepção e o médico se atualizam sozinhos, por EVENTO no servidor, sem reler o banco em laço.
/// Quem grava um agendamento (a recepção, o médico, o portal, a tarefa do WhatsApp) publica aqui, depois de o banco confirmar (o
/// interceptador do banco, na Infraestrutura); cada tela aberta ouve e relê só quando o dia dela mudou. Um por servidor (singleton),
/// como o canal do chat; em mais de um servidor, vira um backplane.
/// </summary>
public sealed class AvisosDaAgenda
{
    public event Action<IReadOnlyCollection<MudancaNaAgenda>>? Mudou;

    /// <summary>Avisa cada ouvinte; um ouvinte que falha (circuito fechando) não impede os outros nem a gravação.</summary>
    public void Publicar(IReadOnlyCollection<MudancaNaAgenda> mudancas)
    {
        ArgumentNullException.ThrowIfNull(mudancas);
        if (mudancas.Count == 0 || Mudou is not { } ouvintes) return;
        foreach (var ouvinte in ouvintes.GetInvocationList().Cast<Action<IReadOnlyCollection<MudancaNaAgenda>>>())
        {
            try { ouvinte(mudancas); }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) { }
        }
    }
}
