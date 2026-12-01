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
}
