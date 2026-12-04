namespace CDML.Aplicacao.Recursos;

/// <summary>
/// O recurso lido por um serviço da aplicação (o motor), não por uma tela (Chefe, 01/12/2026, véspera dos recebimentos reais): sem o
/// serviço de recursos ou com a leitura falhando, vale o padrão de todo recurso, LIGADO. A ação nunca falha porque o recurso não
/// foi lido; o cancelamento segue (a operação foi abandonada).
/// </summary>
public static class RecursoNoMotor
{
    public static async Task<bool> LigadoAsync(IServicoDeRecursos? recursos, string chave, CancellationToken ct)
    {
        if (recursos is null) return true;
        try
        {
            return await recursos.EstaLigadoAsync(chave, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // qualquer falha da leitura vira o padrão (ligado): o recurso é apoio, a ação é o que importa
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
#pragma warning restore CA1031
    }

    /// <summary>
    /// v111: a pergunta de uma rotina de fundo, que não tem ninguém na tela: vale o ambiente desta instalação (e o padrão). O
    /// mesmo cuidado: sem o serviço, ou com a leitura falhando, LIGADO (a rotina não para porque o recurso não foi lido).
    /// </summary>
    public static async Task<bool> LigadoNoAmbienteAsync(IServiceProvider servicos, string chave, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        try
        {
            return servicos.GetService(typeof(IServicoDeRecursos)) is not IServicoDeRecursos recursos
                || await recursos.EstaLigadoParaAsync(chave, null, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // qualquer falha (montar o serviço ou ler) vira o padrão: ligado
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
#pragma warning restore CA1031
    }
}
