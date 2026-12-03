using CDML.Aplicacao.Recepcao;
using CDML.Web.Design;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v109 (dono, 03/12/2026: "perguntar sempre quando o paciente está cadastrado com convênio se o pagamento será particular ou convênio
/// no momento da chegada, e com possibilidade de mudar"). A regra da pergunta num lugar só (a tela só liga): pergunta quando o horário é
/// por operadora ANS ou o paciente tem carteirinha ativa de uma no cadastro; nunca vem respondida; sem convênio nenhum, não pergunta.
/// </summary>
public static class PerguntaDoPagamento
{
    public const string Convenio = "convenio";
    public const string Particular = "particular";
    public const string Rotulo = "Como vai pagar hoje?";
    public const string AvisoParaEscolher = "Escolha como vai pagar";
    public const string Lendo = "Lendo o cadastro…";

    /// <summary>A operadora da pergunta: a do horário ou, no particular, a da carteirinha do cadastro. Nula: não pergunta.</summary>
    public static Guid? ConvenioDaPergunta(AgendamentoNaTela a, DadosDaChegada? chegada, IReadOnlyList<ConvenioDaRecepcao> convenios)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(convenios);
        if (!a.Aberto) return null;
        var id = a.ConvenioId ?? (chegada?.AgendamentoId == a.AgendamentoId ? chegada.ConvenioDoCadastroId : null);
        return id is { } x && convenios.Any(c => c.ConvenioId == x && c.EhOperadoraAns) ? x : null;
    }

    /// <summary>
    /// As duas escolhas, lado a lado: o nome da operadora ("Unimed") e "Particular". Design e UX (v109): a pílula responde à pergunta
    /// sem repetir "Convênio", e o nome não quebra em três linhas no celular.
    /// </summary>
    public static IReadOnlyList<Opcao> Escolhas(string nomeDoConvenio) => [new(Convenio, nomeDoConvenio), new(Particular, "Particular")];

    public static string? Valor(PagamentoNaChegada? forma) => forma switch
    {
        PagamentoNaChegada.Convenio => Convenio,
        PagamentoNaChegada.Particular => Particular,
        _ => null,
    };

    public static PagamentoNaChegada De(string? valor) => valor == Particular ? PagamentoNaChegada.Particular : PagamentoNaChegada.Convenio;

    /// <summary>
    /// O seletor depois da resposta: no convênio, só as operadoras ANS (pode trocar por outra); no particular, o particular e os
    /// cartões sem ANS (a tabela deles). Vazio quando não há o que escolher (particular sem cartão cadastrado).
    /// </summary>
    public static List<OpcaoDeEscolha> Opcoes(PagamentoNaChegada forma, IEnumerable<ConvenioDaRecepcao> convenios)
    {
        var todas = RotulosDaRecepcao.EscolhaDoConvenio(convenios);
        var porId = convenios.ToDictionary(c => c.ConvenioId.ToString());
        var doLado = todas.Where(o => forma == PagamentoNaChegada.Convenio
            ? porId.TryGetValue(o.Valor, out var c) && c.EhOperadoraAns
            : o.Valor == Particular || porId.TryGetValue(o.Valor, out var s) && !s.EhOperadoraAns).ToList();
        return forma == PagamentoNaChegada.Particular && doLado.Count == 1 ? [] : doLado;
    }
}
