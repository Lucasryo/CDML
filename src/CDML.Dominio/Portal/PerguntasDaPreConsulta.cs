using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Portal;

/// <summary>Como a pergunta é respondida no portal.</summary>
public enum TipoDePergunta
{
    /// <summary>Texto livre.</summary>
    Texto = 1,

    /// <summary>Uma das opções da pergunta.</summary>
    Opcoes = 2,

    /// <summary>Não ou sim.</summary>
    SimOuNao = 3,

    /// <summary>Não, ou sim com o complemento ("qual").</summary>
    SimComQual = 4,
}

/// <summary>Uma pergunta da pré-consulta: a chave (que vai para o banco e nunca muda), o texto da tela e o rótulo do resumo.</summary>
/// <param name="Maximo">O tamanho máximo do texto livre (da resposta, ou do complemento no "sim: qual").</param>
public sealed record PerguntaDaPreConsulta(string Chave, string Texto, string NoResumo, TipoDePergunta Tipo, bool Opcional, int Maximo,
    IReadOnlyList<string> Opcoes, string? Exemplo = null, string? RotuloDoQual = null);

/// <summary>A resposta a uma pergunta. <paramref name="Complemento"/>: o "qual" do "sim".</summary>
public sealed record RespostaDaPreConsulta(string Chave, string Valor, string? Complemento = null);

/// <summary>
/// As perguntas da pré-consulta, num lugar só (v111). Nesta versão há um conjunto geral, fixo; <see cref="Para"/> já recebe o tipo
/// do atendimento para que depois possam variar sem mexer em tela nem em serviço. São o que o médico perguntaria nos primeiros
/// minutos: nenhuma classifica urgência, pontua ou sugere algo ao paciente (isto não é triagem).
/// </summary>
public static class PerguntasDaPreConsulta
{
    public const string Motivo = "motivo";
    public const string DesdeQuando = "desde-quando";
    public const string Remedios = "remedios";
    public const string Alergia = "alergia";
    public const string Exames = "exames";
    public const string Mais = "mais";

    public const string Sim = "Sim";
    public const string Nao = "Não";

    private static readonly IReadOnlyList<string> SimNao = [Nao, Sim];

    public static IReadOnlyList<PerguntaDaPreConsulta> Gerais { get; } =
    [
        new(Motivo, "O que traz você à consulta?", "Motivo da consulta", TipoDePergunta.Texto, false, 300, [], "Dor nas costas há uma semana"),
        new(DesdeQuando, "Desde quando?", "Desde quando", TipoDePergunta.Opcoes, false, 0, ["Hoje", "Alguns dias", "Semanas", "Meses", "Mais de um ano"]),
        new(Remedios, "Está usando algum remédio?", "Remédios em uso", TipoDePergunta.Texto, true, 500, [], "Nome e dose, se souber"),
        new(Alergia, "Tem alergia a algum remédio?", "Alergia a remédio", TipoDePergunta.SimComQual, false, 200, SimNao, RotuloDoQual: "Qual remédio?"),
        new(Exames, "Vai trazer exames?", "Vai trazer exames", TipoDePergunta.SimOuNao, false, 0, SimNao),
        new(Mais, "Quer contar mais alguma coisa ao médico?", "Também contou", TipoDePergunta.Texto, true, 1000, []),
    ];

    /// <summary>As perguntas para um tipo de atendimento. Hoje, as gerais para todos.</summary>
    public static IReadOnlyList<PerguntaDaPreConsulta> Para(TipoDeAgendamento tipo) => Gerais;

    public static PerguntaDaPreConsulta? Achar(IReadOnlyList<PerguntaDaPreConsulta> perguntas, string? chave)
    {
        ArgumentNullException.ThrowIfNull(perguntas);
        return perguntas.FirstOrDefault(p => string.Equals(p.Chave, chave, StringComparison.Ordinal));
    }
}
