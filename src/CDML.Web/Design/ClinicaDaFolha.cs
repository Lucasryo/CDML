using CDML.Aplicacao.Consultorio;

namespace CDML.Web.Design;

/// <summary>
/// Os dados da clínica para as peças da folha A4 (timbre, assinatura e pé da impressão), lidos UMA vez por circuito e
/// compartilhados: as três peças nascem juntas na mesma tela e, cada uma lendo por conta própria, faziam leituras ao mesmo tempo
/// no mesmo DbContext (lição do CDML: nada de leitura em paralelo). Sem o serviço de documentos (teste de componente) ou com falha
/// na leitura, devolve nulo e a folha sai só com o logo.
/// </summary>
public sealed class ClinicaDaFolha(IServiceProvider servicos, ILogger<ClinicaDaFolha> log)
{
    private static readonly Action<ILogger, Exception?> NaoLida =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1, "ClinicaDaFolhaNaoLida"), "Folha A4: configuração da clínica não lida");

    private Task<ClinicaNoDocumento?>? _leitura;

    public Task<ClinicaNoDocumento?> LerAsync() => _leitura ??= LerUmaVezAsync();

    private async Task<ClinicaNoDocumento?> LerUmaVezAsync()
    {
        if (servicos.GetService(typeof(Contratos.IDocumentosNaTela)) is not Contratos.IDocumentosNaTela documentos) return null;
        try { return await documentos.ClinicaAsync(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            NaoLida(log, ex);
            return null;
        }
    }
}
