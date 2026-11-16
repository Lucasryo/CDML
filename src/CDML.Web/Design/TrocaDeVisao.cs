namespace CDML.Web.Design;

/// <summary>
/// "A pessoa mudou o que a lista mostra" (aba, filtro, busca): a lista volta à página 1 (docs/design-system/listas.md).
/// Quem avisa são os componentes da escolha (Abas, Filtro, Busca, BarraDeFiltros), antes de entregar a escolha à tela;
/// quem escuta é a lista (TabelaExtrato). Assim nenhuma tela precisa lembrar de zerar a página: a regra mora num lugar.
/// Um por circuito (scoped). Sem ele registrado (teste de um componente solto), ninguém avisa e nada quebra.
/// </summary>
public sealed class TrocaDeVisao
{
    /// <summary>Disparado quando a visão muda.</summary>
    public event Action? Trocou;

    public void Avisar() => Trocou?.Invoke();

    /// <summary>Avisa pelo provedor de serviços, se o aviso estiver registrado.</summary>
    public static void Avisar(IServiceProvider? servicos) => (servicos?.GetService(typeof(TrocaDeVisao)) as TrocaDeVisao)?.Avisar();
}
