using System.Collections.Concurrent;
using CDML.Aplicacao.Cadastros.Profissionais;

namespace CDML.Web.Design;

/// <summary>
/// v107: a assinatura digitalizada de cada profissional para a folha A4, lida UMA vez por circuito e profissional (a folha, a prévia
/// do fluxo e as 2 vias do controle especial pedem a mesma). O serviço é o contrato pelo PorOperacao: cada leitura no próprio escopo,
/// nada em paralelo no DbContext do circuito. A imagem vai na página como data:, sem endereço: só quem já está na tela, com sessão, a
/// vê. Sem o serviço (teste de componente) ou com falha, nula: a folha sai com a linha, como antes.
/// </summary>
public sealed class AssinaturasDaFolha(IServiceProvider servicos, ILogger<AssinaturasDaFolha> log)
{
    private static readonly Action<ILogger, Guid, Exception?> NaoLida =
        LoggerMessage.Define<Guid>(LogLevel.Warning, new EventId(1, "AssinaturaNaoLida"), "Folha A4: assinatura do profissional {Id} não lida");

    private readonly ConcurrentDictionary<Guid, Task<string?>> _lidas = new();

    public Task<string?> DataUrlAsync(Guid profissionalId) => _lidas.GetOrAdd(profissionalId, LerAsync);

    /// <summary>Depois de enviar ou remover no cadastro: a próxima folha lê de novo.</summary>
    public void Esquecer(Guid profissionalId) => _lidas.TryRemove(profissionalId, out _);

    private async Task<string?> LerAsync(Guid profissionalId)
    {
        if (servicos.GetService(typeof(IAssinaturaDoProfissional)) is not IAssinaturaDoProfissional servico) return null;
        try
        {
            return (await servico.ImagemAsync(profissionalId))?.DataUrl;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            NaoLida(log, profissionalId, ex);
            _lidas.TryRemove(profissionalId, out _);
            return null;
        }
    }
}
