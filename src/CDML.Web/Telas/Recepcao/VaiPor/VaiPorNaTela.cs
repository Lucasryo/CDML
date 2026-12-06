using CDML.Aplicacao.Recepcao;
using CDML.Web.Design;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v114 (dono, 05/12/2026, com a cliente): a clínica atende quase tudo por uma assistência sem ANS (particular por outra tabela de
/// preço) e as telas nasciam em "Particular" com a escolha escondida: o valor saía errado. A regra do campo "Vai por" num lugar só;
/// o desenho é o <see cref="CampoVaiPor"/>.
/// </summary>
public static class VaiPorNaTela
{
    public const string Rotulo = "Vai por";
    public const string Particular = PerguntaDoPagamento.Particular;

    /// <summary>Até aqui as opções ficam lado a lado, em botões grandes; com mais, o campo abre a lista com busca.</summary>
    public const int LadoALado = 4;

    public const string SeloDaUltimaVez = "da última vez";

    public const string DicaDaUltimaVez = "Veio por aqui da última vez. Troque se hoje for diferente.";
    public const string FaltaEscolher = "Escolha por onde vai: particular, assistência ou convênio.";

    /// <summary>O valor do campo: o id do convênio ou da assistência, ou "particular".</summary>
    public static string Valor(Guid? vaiPor) => vaiPor?.ToString() ?? Particular;

    /// <summary>O id escolhido; nulo no particular (e sem escolha).</summary>
    public static Guid? Id(string? valor) => Guid.TryParse(valor, out var g) ? g : null;

    /// <summary>As opções lado a lado: "Particular" e o nome de cada um.</summary>
    public static IReadOnlyList<Opcao> Curtas(IEnumerable<OpcaoDeEscolha> opcoes) => [.. opcoes.Select(o => new Opcao(o.Valor, o.Rotulo))];

    /// <summary>
    /// O nome de por onde o atendimento vai, para a linha da Recepção do dia, o cartão da Agenda e os resumos: "Particular", o nome
    /// do convênio ou o da assistência sem ANS (sem o prefixo "Particular · " que a leitura traz: a assistência é o que a recepção fala).
    /// </summary>
    public static string Nome(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.Convenio is not { Length: > 0 } nome) return "Particular";
        const string prefixo = "Particular · ";
        return a.ConvenioId is null && nome.StartsWith(prefixo, StringComparison.Ordinal) && nome.Length > prefixo.Length ? nome[prefixo.Length..] : nome;
    }

    /// <summary>O nome do escolhido agora no campo (ainda não gravado): o da lista; sem ele, o do horário.</summary>
    public static string Nome(Guid? escolhido, IEnumerable<ConvenioDaRecepcao> convenios, AgendamentoNaTela a) =>
        escolhido is not { } id ? "Particular" : convenios.FirstOrDefault(c => c.ConvenioId == id)?.Nome ?? (a?.VaiPor == id ? Nome(a) : "Convênio");
}
