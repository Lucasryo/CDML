using CDML.Web.Contratos;

namespace CDML.Web.Telas;

/// <summary>
/// O vocabulário do endereço de Contas a receber e de Contas a pagar, num lugar só: quem monta a porta (Painel, fila,
/// pop-out) e quem a lê (a tela) usam as mesmas palavras. É vocabulário, não regra: QUAIS títulos são "vencidos" quem
/// decide é o serviço; aqui só se escreve e se lê o filtro pedido.
/// Sem "situacao" no endereço, vale a lista de partida (em aberto). Valor que não se reconhece é ignorado: a tela abre
/// na lista de partida, sem quebrar.
/// </summary>
public static class Enderecos
{
    public const string Todas = "todas";

    private static readonly (string Palavra, SituacaoDoTitulo Situacao)[] DoTitulo =
    [
        ("aberto", SituacaoDoTitulo.EmAberto), ("vencido", SituacaoDoTitulo.Vencido), ("hoje", SituacaoDoTitulo.VenceHoje),
        ("parcial", SituacaoDoTitulo.RecebidoEmParte), ("recebido", SituacaoDoTitulo.Recebido),
    ];

    private static readonly (string Palavra, SituacaoDaConta Situacao)[] DaConta =
    [
        ("aberto", SituacaoDaConta.EmAberto), ("vencida", SituacaoDaConta.Vencida), ("hoje", SituacaoDaConta.VenceHoje),
        ("aprovacao", SituacaoDaConta.AguardandoAprovacao), ("paga", SituacaoDaConta.Paga),
    ];

    /// <summary>A palavra do endereço para a situação do título; nulo (todas) vira "todas".</summary>
    public static string Palavra(SituacaoDoTitulo? s) => s is null ? Todas : DoTitulo.FirstOrDefault(p => p.Situacao == s).Palavra ?? "aberto";

    /// <summary>A palavra do endereço para a situação da conta; nulo (todas) vira "todas".</summary>
    public static string Palavra(SituacaoDaConta? s) => s is null ? Todas : DaConta.FirstOrDefault(p => p.Situacao == s).Palavra ?? "aberto";

    /// <summary>Lê a situação do endereço de Contas a receber. Sem valor, ou com valor desconhecido: em aberto.</summary>
    public static SituacaoDoTitulo? SituacaoDoTituloEm(string? valor)
    {
        var v = Limpo(valor);
        if (v == Todas) return null;
        if (v is "em-aberto" or "emaberto") return SituacaoDoTitulo.EmAberto;
        foreach (var (palavra, situacao) in DoTitulo) if (palavra == v) return situacao;
        return SituacaoDoTitulo.EmAberto;
    }

    /// <summary>Lê a situação do endereço de Contas a pagar. Sem valor, ou com valor desconhecido: em aberto.</summary>
    public static SituacaoDaConta? SituacaoDaContaEm(string? valor)
    {
        var v = Limpo(valor);
        if (v == Todas) return null;
        if (v is "em-aberto" or "emaberto") return SituacaoDaConta.EmAberto;
        if (v == "vencido") return SituacaoDaConta.Vencida;
        foreach (var (palavra, situacao) in DaConta) if (palavra == v) return situacao;
        return SituacaoDaConta.EmAberto;
    }

    /// <summary>Lê a origem do endereço ("Particular", "Convenio", "OutrasReceitas", sem diferença de maiúscula). Desconhecida: nenhuma.</summary>
    public static OrigemDoTitulo? OrigemEm(string? valor)
    {
        var v = Limpo(valor);
        foreach (var o in Enum.GetValues<OrigemDoTitulo>()) if (o.ToString().Equals(v, StringComparison.OrdinalIgnoreCase)) return o;
        return null;
    }

    /// <summary>A porta para Contas a receber já filtrada. Só entra no endereço o que foge da lista de partida.</summary>
    public static string Receber(SituacaoDoTitulo? situacao = SituacaoDoTitulo.EmAberto, OrigemDoTitulo? origem = null, string? busca = null)
        => Montar("receber", situacao == SituacaoDoTitulo.EmAberto ? null : Palavra(situacao), origem?.ToString(), busca);

    /// <summary>A porta para Contas a pagar já filtrada.</summary>
    public static string Pagar(SituacaoDaConta? situacao = SituacaoDaConta.EmAberto, string? busca = null)
        => Montar("pagar", situacao == SituacaoDaConta.EmAberto ? null : Palavra(situacao), null, busca);

    private static string Montar(string tela, string? situacao, string? origem, string? busca)
    {
        var partes = new List<string>(3);
        if (situacao is not null) partes.Add("situacao=" + situacao);
        if (origem is not null) partes.Add("origem=" + origem);
        if (!string.IsNullOrWhiteSpace(busca)) partes.Add("busca=" + Uri.EscapeDataString(busca.Trim()));
        return partes.Count == 0 ? tela : tela + "?" + string.Join('&', partes);
    }

    private static string Limpo(string? valor) => (valor ?? string.Empty).Trim().ToLowerInvariant();
}
