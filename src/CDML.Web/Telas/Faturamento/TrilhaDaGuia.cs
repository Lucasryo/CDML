using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;
using CDML.Web.Design;

namespace CDML.Web.Telas.Faturamento;

/// <summary>
/// A Trilha da guia (blazor-f1.md §1): Rascunho → Pronta para baixar → Baixada · aguardando pagamento → Paga. Nunca "atual"
/// (o único estado que gira): a etapa que aguarda a pessoa fica em "espera", com o selo "Precisa de você" e a ação
/// (resolver, marcar pronta ou baixar). Só tradução da situação e da conferência que o motor devolveu.
/// </summary>
public static class TrilhaDaGuia
{
    public const string PrecisaDeVoce = "Precisa de você";

    /// <param name="baixaNoPe">O campo do número e o botão de baixar já estão no pé do painel: a etapa só diz que precisa da pessoa, sem repetir o botão.</param>
    public static EstadoTrilha Montar(DetalheDaGuia g, DateOnly? venceEm, bool baixaNoPe = false)
    {
        ArgumentNullException.ThrowIfNull(g);
        var s = g.Situacao;
        var depoisDaBaixa = s is SituacaoDaGuia.Baixada or SituacaoDaGuia.Paga or SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso or SituacaoDaGuia.Perda;
        var cancelada = s == SituacaoDaGuia.Cancelada;

        var rascunho = new EtapaDaTrilha("rascunho", "Rascunho", EstadoDaEtapa.Feita, $"{g.DataDoAtendimento:dd/MM} · {g.Profissional.Nome}".Trim(' ', '·'));

        EtapaDaTrilha pronta;
        if (cancelada)
            pronta = new("pronta", "Pronta para registrar", EstadoDaEtapa.Pendente, "guia cancelada");
        else if (s == SituacaoDaGuia.Rascunho && g.Pendencias.Count > 0)
            pronta = new("pronta", "Pronta para registrar", EstadoDaEtapa.Espera, Formato.Quantos(g.Pendencias.Count, "pendência", "pendências"), PrecisaDeVoce, new AcaoDaEtapa("resolver", "Resolver"));
        else if (s == SituacaoDaGuia.Rascunho)
            pronta = new("pronta", "Pronta para registrar", EstadoDaEtapa.Espera, "conferida, sem pendência", PrecisaDeVoce, new AcaoDaEtapa("pronta", "Marcar pronta"));
        else
            pronta = new("pronta", "Pronta para registrar", EstadoDaEtapa.Feita, g.SenhaDaAutorizacao is { Length: > 0 } senha ? $"senha {senha}" : "conferida");

        EtapaDaTrilha baixada;
        if (s == SituacaoDaGuia.Pronta)
            baixada = new("baixada", "Registrada · aguardando pagamento", EstadoDaEtapa.Espera, "cole o número do portal", PrecisaDeVoce, baixaNoPe ? null : new AcaoDaEtapa("baixar", "Registrar"));
        else if (depoisDaBaixa)
            baixada = new("baixada", "Registrada · aguardando pagamento", EstadoDaEtapa.Feita,
                s == SituacaoDaGuia.Baixada && venceEm is { } v ? $"{g.NumeroNoPortal} · a receber · vence {v:dd/MM}" : $"{g.NumeroNoPortal} · registrada em {g.BaixadaEm:dd/MM}");
        else
            baixada = new("baixada", "Registrada · aguardando pagamento", EstadoDaEtapa.Pendente, cancelada ? null : "entra com o número do portal");

        var paga = s == SituacaoDaGuia.Paga
            ? new EtapaDaTrilha("paga", "Paga", EstadoDaEtapa.Feita, g.ValorPago is { } vp ? $"{Formato.Dinheiro(vp)} da operadora" : null)
            : new EtapaDaTrilha("paga", "Paga", EstadoDaEtapa.Pendente, s == SituacaoDaGuia.Baixada ? "entra com Registrar pagamento, quando a operadora pagar" : null);

        var tipo = g.Tipo == TipoDeGuia.Consulta ? "Consulta" : "SP/SADT";
        return new EstadoTrilha($"Nº {g.Numero}", [rascunho, pronta, baixada, paga], $"{g.Convenio} · {tipo}{(cancelada ? " · cancelada" : string.Empty)}");
    }
}
