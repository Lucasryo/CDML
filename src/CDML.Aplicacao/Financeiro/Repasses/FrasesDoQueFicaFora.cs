using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Repasses;

/// <summary>
/// v123 (R3-15, R3-16 e R3-14): a frase curta do que fica fora do repasse, num lugar só. O Dia, o Mês e o lote do dia dizem o mesmo
/// motivo com as mesmas palavras ("1 sem pagamento no balcão (R$ 250,00)"): antes o Dia dizia "sem regra" e o Mês "de antes de
/// 17/12/2026" para os mesmos atendimentos, e o sem pagamento não dizia quanto.
/// </summary>
public static class FrasesDoQueFicaFora
{
    /// <summary>
    /// O primeiro dia em que a regra do particular (ou da sessão) do profissional vale; nulo sem regra nenhuma. O atendimento de antes
    /// dele não pede regra nova, pede mudar o "Vale desde".
    /// </summary>
    public static DateOnly? ComecaEm(IEnumerable<RegraDeRepasse> regras) =>
        regras.Where(r => r.Origem != OrigemDaRegra.Convenio).Select(r => (DateOnly?)r.VigenteDe).Min();

    /// <summary>O atendimento sem regra é "de antes da regra" quando o profissional já tem regra que começa depois dele.</summary>
    public static bool AntesDaRegra(ParticularForaDoRepasse fora, DateOnly? comecaEm) =>
        fora.Motivo == MotivoDoParticularDeFora.SemRegra && comecaEm is { } desde && fora.Data < desde;

    /// <summary>"16 antes de 17/12, quando a regra começa (R$ 3.610,00)".</summary>
    public static string AntesDaRegra(int quantos, decimal valor, DateOnly desde) =>
        $"{quantos} antes de {desde:dd/MM}, quando a regra começa{Valor(valor)}";

    /// <summary>"1 sem pagamento no balcão (R$ 250,00)": o valor é o "A receber" do RDO.</summary>
    public static string SemPagamento(int quantos, decimal valor) => $"{quantos} sem pagamento no balcão{Valor(valor)}";

    /// <summary>"3 de convênio (R$ 450,00): entram quando o convênio pagar" (com guia ou ainda sem ela).</summary>
    public static string ConvenioACaminho(int quantos, decimal valor) =>
        $"{quantos} de convênio{Valor(valor)}: {Plural.Palavra(quantos, "entra", "entram")} quando o convênio pagar";

    /// <summary>
    /// O que ficou de fora, por motivo, curto: "1 sem regra de repasse · 1 sem pagamento no balcão (R$ 250,00)". Conta-se o
    /// atendimento (pago em dois recibos é um só); o de antes da regra vem logo depois do "sem regra", na ordem dos motivos.
    /// </summary>
    public static string Curta(IReadOnlyList<ParticularForaDoRepasse> deFora, DateOnly? comecaEm)
    {
        var partes = deFora.Where(x => !AntesDaRegra(x, comecaEm)).GroupBy(x => x.Motivo)
            .Select(g => (Ordem: 2 * (int)g.Key, Texto: PorMotivo(g.Key, g.ToList()))).ToList();
        var antes = deFora.Where(x => AntesDaRegra(x, comecaEm)).ToList();
        if (antes.Count > 0)
        {
            partes.Add((2 * (int)MotivoDoParticularDeFora.SemRegra + 1, AntesDaRegra(Atendimentos(antes), antes.Sum(x => x.Valor), comecaEm!.Value)));
        }

        return string.Join(" · ", partes.OrderBy(p => p.Ordem).Select(p => p.Texto));
    }

    private static string PorMotivo(MotivoDoParticularDeFora motivo, List<ParticularForaDoRepasse> grupo)
    {
        var n = Atendimentos(grupo);
        return motivo switch
        {
            MotivoDoParticularDeFora.SemRegra => $"{n} sem regra de repasse",
            MotivoDoParticularDeFora.AguardandoPagamento => SemPagamento(n, grupo.Sum(x => x.Valor)),
            MotivoDoParticularDeFora.AguardandoAtendimento => $"{n} {Plural.Palavra(n, "pago", "pagos")} sem atendimento",
            _ => $"{n} no repasse de outro profissional",
        };
    }

    private static int Atendimentos(IEnumerable<ParticularForaDoRepasse> deFora) => deFora.Select(x => x.AgendamentoId).Distinct().Count();

    private static string? Valor(decimal valor) => valor > 0 ? $" ({Dinheiro.Formatar(valor)})" : null;
}
