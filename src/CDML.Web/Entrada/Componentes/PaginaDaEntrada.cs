using CDML.Web.Entrada.Sessao;
using Microsoft.AspNetCore.Components;

namespace CDML.Web.Entrada.Componentes;

/// <summary>
/// Base das telas de entrada. São páginas de servidor sem circuito (o cookie só se grava numa
/// resposta HTTP); o formulário volta para a própria página, com antiforgery.
/// </summary>
public abstract class PaginaDaEntrada : ComponentBase
{
    [CascadingParameter] public HttpContext Http { get; set; } = default!;

    [Inject] protected NavigationManager Navegacao { get; set; } = default!;

    protected string? Origem => EntradaEmAndamento.Origem(Http);

    protected bool EhEnvio => HttpMethods.IsPost(Http.Request.Method);

    /// <summary>Redireciona (na página de servidor, vira um 302).</summary>
    protected void IrPara(string endereco) => Navegacao.NavigateTo(endereco);

    /// <summary>A entrada pela metade, exigida na etapa certa; se não houver, manda de volta ao começo.</summary>
    protected async Task<EntradaPendente?> ExigirEtapaAsync(params Aplicacao.Acesso.EtapaDaEntrada[] etapas)
    {
        var pendente = await EntradaEmAndamento.LerAsync(Http);
        if (pendente is null)
        {
            IrPara("/entrar?venceu=1");
            return null;
        }

        if (!await EntradaEmAndamento.CarimboValeAsync(Http, pendente))
        {
            await EntradaEmAndamento.EncerrarAsync(Http);
            IrPara("/entrar?venceu=1");
            return null;
        }

        if (!etapas.Contains(pendente.Etapa))
        {
            IrPara(EntradaEmAndamento.Rota(pendente.Etapa));
            return null;
        }

        return pendente;
    }
}
