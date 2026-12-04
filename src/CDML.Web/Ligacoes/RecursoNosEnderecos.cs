using CDML.Aplicacao.Recursos;

namespace CDML.Web.Ligacoes;

/// <summary>
/// v111 (dono, 03/12/2026: "desligado some de verdade"): o endereço de arquivo (fora das telas) de um recurso desligado em
/// Configuração › Recursos responde 404, como se não existisse. Vale para quem pede (usuário, perfil e ambiente; o paciente do
/// portal, só o ambiente). Leitura que falha: ligado (<see cref="RecursoNoMotor"/>).
/// </summary>
public static class RecursoNosEnderecos
{
    public static RouteHandlerBuilder SeORecursoEstiverLigado(this RouteHandlerBuilder endereco, string chave)
    {
        ArgumentNullException.ThrowIfNull(endereco);
        return endereco.AddEndpointFilter(async (contexto, proximo) =>
            await LigadoAsync(contexto.HttpContext, chave) ? await proximo(contexto) : Results.NotFound());
    }

    public static Task<bool> LigadoAsync(HttpContext http, string chave)
    {
        ArgumentNullException.ThrowIfNull(http);
        return RecursoNoMotor.LigadoAsync(http.RequestServices.GetService<IServicoDeRecursos>(), chave, http.RequestAborted);
    }
}
