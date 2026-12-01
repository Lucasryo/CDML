using CDML.Aplicacao.Recursos;

namespace CDML.Web.Entrada;

/// <summary>
/// F3 (teste de uso de 01/12/2026): o ambiente da instalação fora do catálogo (Production, Staging, Development) passava calado. Na
/// partida, um aviso no log diz que as regras gravadas para os ambientes do catálogo não valem aqui; a tela de Recursos o mostra
/// "(desconhecido)". Não impede a partida: os padrões do catálogo e as regras de perfil e de usuário continuam valendo.
/// </summary>
public static partial class AvisoDoAmbienteDosRecursos
{
    /// <summary>Avisa (uma vez, na partida) quando o ambiente está fora do catálogo. Devolve se avisou.</summary>
    public static bool Avisar(AmbienteDosRecursos ambiente, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(ambiente);
        ArgumentNullException.ThrowIfNull(logger);
        if (ambiente.Conhecido) return false;
        ForaDoCatalogo(logger, ambiente.Nome, string.Join(", ", AmbienteDosRecursos.Conhecidos.Select(a => a.Nome)));
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Recursos: ambiente {Ambiente} fora do catálogo ({Catalogo}): as regras por ambiente gravadas para o catálogo não valem aqui.")]
    private static partial void ForaDoCatalogo(ILogger logger, string ambiente, string catalogo);
}
