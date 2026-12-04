using CDML.Aplicacao.Portal;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v111: os avisos do paciente pelo portal ("Cheguei", "Vou me atrasar") para os selos da Recepção do dia. Um por tela aberta
/// (escopo do circuito): todas as linhas pedem ao mesmo tempo e recebem a MESMA leitura (uma ida ao banco para o dia inteiro, não uma
/// por linha). A leitura vale enquanto a lista do dia for a mesma (a versão da leitura da tela): só relê quando a tela relê a fila
/// (a agenda avisou que mudou, ou a pessoa gravou algo). O relógio de 30 s da tela não vai ao banco, e os selos também não.
/// Sem a leitura (falha, sem permissão), os selos somem e a recepção segue trabalhando.
/// </summary>
public sealed partial class AvisosDoPacienteNoDia(IServicoDosAvisosDoPaciente servico, ILogger<AvisosDoPacienteNoDia> log)
{
    private static readonly IReadOnlyDictionary<Guid, AvisoDoPacienteNaRecepcao> Nenhum = new Dictionary<Guid, AvisoDoPacienteNaRecepcao>();

    private DateOnly _dia;
    private int _versao;
    private Task<IReadOnlyDictionary<Guid, AvisoDoPacienteNaRecepcao>>? _leitura;

    /// <param name="versao">A versão da leitura da lista na tela: a mesma versão devolve a mesma leitura.</param>
    public Task<IReadOnlyDictionary<Guid, AvisoDoPacienteNaRecepcao>> DoDiaAsync(DateOnly dia, int versao)
    {
        if (_leitura is { } atual && _dia == dia && _versao == versao) return atual;
        (_dia, _versao) = (dia, versao);
        return _leitura = LerAsync(dia);
    }

    private async Task<IReadOnlyDictionary<Guid, AvisoDoPacienteNaRecepcao>> LerAsync(DateOnly dia)
    {
        try
        {
            var lista = await servico.DoDiaNaRecepcaoAsync(dia);
            return lista.GroupBy(v => v.AgendamentoId).ToDictionary(g => g.Key, g => g.First());
        }
#pragma warning disable CA1031 // o selo é apoio: sem a leitura, a Recepção do dia continua inteira
        catch (Exception ex)
        {
            if (ex is not (OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException)) NaoLidos(log, ex);
            return Nenhum;
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Recepção do dia: avisos do paciente não lidos")]
    private static partial void NaoLidos(ILogger log, Exception ex);
}
