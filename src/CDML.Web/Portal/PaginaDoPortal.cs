using CDML.Aplicacao.Portal;
using Microsoft.AspNetCore.Components;

namespace CDML.Web.Portal;

/// <summary>
/// Base das páginas do portal do paciente: páginas de servidor sem circuito (leves no celular), com a sessão do portal
/// conferida no banco. Sem sessão, vai para a entrada; com a troca de senha pendente, só a tela de nova senha abre.
/// O paciente da sessão é o único que as páginas consultam (<see cref="Sessao"/>.PacienteId).
/// </summary>
public abstract class PaginaDoPortal : ComponentBase
{
    internal const string ChaveDaSessao = "portal:sessao";

    [CascadingParameter] public HttpContext Http { get; set; } = default!;

    [Inject] protected NavigationManager Navegacao { get; set; } = default!;

    [Inject] protected IServicoDoPortalDoPaciente Portal { get; set; } = default!;

    [Inject] protected ILogger<PaginaDoPortal> Log { get; set; } = default!;

    protected SessaoDoPortal? Sessao { get; private set; }

    protected bool EhEnvio => HttpMethods.IsPost(Http.Request.Method);

    /// <summary>A tela de nova senha liga isto: com a troca pendente, ela é a única que abre.</summary>
    protected virtual bool AbreComTrocaPendente => false;

    /// <summary>Sem sessão, a entrada volta a esta página depois de entrar (o link do orçamento).</summary>
    protected virtual bool VoltaDepoisDeEntrar => false;

    protected void IrPara(string endereco) => Navegacao.NavigateTo(endereco);

    protected override async Task OnInitializedAsync()
    {
        Sessao = await SessaoDoPedidoAsync(Http);
        if (Sessao is null)
        {
            // O link do orçamento volta para ele depois da entrada (só esse caminho: EnderecoDoPortal.VoltaSegura).
            var volta = VoltaDepoisDeEntrar ? EnderecoDoPortal.VoltaSegura(Http.Request.Path.Value) : null;
            IrPara(volta is null ? "/portal/entrar" : $"/portal/entrar?volta={Uri.EscapeDataString(volta)}");
            return;
        }

        if (Sessao.TrocarSenha && !AbreComTrocaPendente)
        {
            IrPara(EnderecoDoPortal.NovaSenha(VoltaDepoisDeEntrar ? Http.Request.Path.Value : null));
            return;
        }

        await CarregarAsync(Sessao);
    }

    /// <summary>O que a página lê do paciente da sessão.</summary>
    protected virtual Task CarregarAsync(SessaoDoPortal sessao) => Task.CompletedTask;

    /// <summary>
    /// A sessão deste pedido, conferida UMA vez: o layout e a página inicializam ao mesmo tempo e esperam a MESMA tarefa. Duas
    /// conferências em paralelo usariam o mesmo DbContext do pedido ao mesmo tempo (licoes-do-cdml.md: leituras em paralelo).
    /// </summary>
    internal static Task<SessaoDoPortal?> SessaoDoPedidoAsync(HttpContext http)
    {
        if (http.Items.TryGetValue(ChaveDaSessao, out var guardada) && guardada is Task<SessaoDoPortal?> tarefa) return tarefa;
        var nova = SessaoNoPortal.AtualAsync(http);
        http.Items[ChaveDaSessao] = nova;
        return nova;
    }
}
