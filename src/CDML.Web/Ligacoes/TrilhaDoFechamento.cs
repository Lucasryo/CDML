using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>
/// "Fechar o mês" como Trilha viva: conferir → fechar → pacote do contador. Só traduz o <see cref="FechamentoDoMes"/> que o
/// serviço devolveu em estados (nenhuma regra nova): QUAIS itens estão prontos e se o mês pode fechar quem decide é o
/// serviço. A trilha não leva ação: fechar e reabrir continuam nos botões da tela, cada um com a sua permissão.
/// </summary>
public static class TrilhaDoFechamento
{
    private const string PrecisaDeVoce = "Precisa de você";

    public static EstadoTrilha Montar(FechamentoDoMes f, string? aberta = null)
    {
        ArgumentNullException.ThrowIfNull(f);
        var fechado = f.Estado == EstadoDoMes.Fechado;
        var faltam = f.Itens.Count(i => !i.Pronto);
        var mes = Formato.Mes(f.Ano, f.Mes);
        IReadOnlyList<SubetapaDaTrilha> itens = f.Itens.Select(i => new SubetapaDaTrilha(i.Texto, i.Pronto ? "pronto" : "pendente")).ToList();
        var total = Formato.Quantos(f.Itens.Count, "item conferido", "itens conferidos");

        var conferir = faltam == 0
            ? new EtapaDaTrilha("conferir", "Conferir", EstadoDaEtapa.Feita, total, Subs: itens)
            : fechado
                ? new EtapaDaTrilha("conferir", "Conferir", EstadoDaEtapa.Feita, $"{f.Itens.Count - faltam} de {total}", Subs: itens)
                : new EtapaDaTrilha("conferir", "Conferir", EstadoDaEtapa.Espera, Formato.Quantos(faltam, "item pendente", "itens pendentes"), PrecisaDeVoce, Subs: itens);

        var fechar = fechado
            ? new EtapaDaTrilha("fechar", "Fechar o mês", EstadoDaEtapa.Feita,
                string.Join(" ", new[] { f.FechadoPor is { } quem ? $"por {quem}" : null, f.FechadoEm is { } em ? $"em {Formato.DataHora(em)}" : null }.Where(x => x is not null)) is { Length: > 0 } d ? d : null)
            : faltam == 0
                ? new EtapaDaTrilha("fechar", "Fechar o mês", EstadoDaEtapa.Espera, "os lançamentos do mês param de mudar", PrecisaDeVoce)
                : new EtapaDaTrilha("fechar", "Fechar o mês", EstadoDaEtapa.Pendente);

        var pacote = fechado
            ? new EtapaDaTrilha("pacote", "Pacote do contador", EstadoDaEtapa.Feita, "liberado")
            : new EtapaDaTrilha("pacote", "Pacote do contador", EstadoDaEtapa.Pendente, "depois de fechar");

        return new EstadoTrilha("Fechamento", [conferir, fechar, pacote], mes,
            fechado ? new LinkDaTrilha("Pacote do contador", $"fechamento/pacote?mes={f.Ano:0000}-{f.Mes:00}") : null, aberta);
    }
}
