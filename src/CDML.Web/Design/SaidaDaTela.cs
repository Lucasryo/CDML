namespace CDML.Web.Design;

/// <summary>
/// v101 (CI ac37419d): a pessoa saiu da tela no meio de uma leitura (o robô abre e sai; a pessoa troca de tela depressa). O escopo da
/// conexão já foi descartado (ObjectDisposedException) ou a leitura foi cancelada (OperationCanceledException): ninguém vê a tela, não
/// é defeito e não vai ao registro como aviso nem como falha. Antes, a Agenda resolvia um serviço DEPOIS de um await e a parte da
/// tela "quebrava" no registro ("fail: ParteSegura"). Regra: serviço opcional se resolve antes do primeiro await; a leitura de apoio
/// pega a exceção com <see cref="Avisar"/>.
/// </summary>
public static partial class SaidaDaTela
{
    /// <summary>A exceção é de quem já saiu da tela (escopo descartado ou leitura cancelada).</summary>
    public static bool Saiu(Exception ex) => ex is ObjectDisposedException or OperationCanceledException;

    /// <summary>
    /// Para o filtro do catch de uma leitura de apoio: registra o aviso (com <paramref name="oQue"/>) quando é falha de verdade e
    /// fica em silêncio quando a pessoa saiu da tela. Sempre pega a exceção: <c>catch (Exception ex) when (SaidaDaTela.Avisar(...))</c>.
    /// </summary>
    public static bool Avisar(ILogger log, Exception ex, string oQue)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (!Saiu(ex)) Aviso(log, ex, oQue);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{OQue}")]
    private static partial void Aviso(ILogger log, Exception ex, string oQue);
}
