using System.Globalization;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro;

/// <summary>Um pedaço da frase do bloco "O sistema notou". <see cref="Destaque"/> marca o número que a tela realça.</summary>
public sealed record TrechoDoDestaque(string Texto, bool Destaque = false);

/// <summary>A frase do dia, já escolhida e escrita. <see cref="Tipo"/> é a chave estável de qual regra falou.</summary>
public sealed record DestaqueDoDia(string Tipo, IReadOnlyList<TrechoDoDestaque> Trechos)
{
    public const string Vencido = "vencido";
    public const string VenceHoje = "vence-hoje";
    public const string FaltaParaOPrevisto = "falta-para-o-previsto";

    /// <summary>A frase inteira, sem marcação (leitor de tela, teste, registro).</summary>
    public string Texto => string.Concat(Trechos.Select(t => t.Texto));
}

/// <summary>Os números que a regra lê. São os mesmos que o painel já mostra; nada é lido a mais.</summary>
public sealed record NumerosDoDia(DateOnly Hoje, TotalComQuantidade AReceberVencido, TotalComQuantidade AReceberHoje, decimal RecebidoNoMes, decimal PrevistoNoMes);

/// <summary>
/// A regra do bloco "O sistema notou" do Painel: UMA frase, escolhida por prioridade fixa. Não é previsão nem
/// modelo: é uma escolha entre três fatos que o painel já tem.
/// <list type="number">
/// <item>Há valor a receber vencido: fala do total e de há quantos dias venceu o mais antigo.</item>
/// <item>Senão, há valor a receber vencendo hoje: fala dele.</item>
/// <item>Senão, o recebido do mês está abaixo do previsto do mês: fala de quanto falta.</item>
/// </list>
/// Sem nenhum dos três, não há frase (nulo) e a tela não mostra o bloco. Nunca um palpite.
/// </summary>
public static class RegraDoDestaqueDoDia
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static DestaqueDoDia? Escolher(NumerosDoDia n)
    {
        ArgumentNullException.ThrowIfNull(n);
        if (n.AReceberVencido.Valor > 0 && n.AReceberVencido.Quantidade > 0)
        {
            var v = n.AReceberVencido;
            var trechos = new List<TrechoDoDestaque>
            {
                new("Há "), new(Dinheiro.Formatar(v.Valor), true), new(" a receber em atraso, em "),
                new(Plural.Contagem(v.Quantidade, "título", "títulos"), true),
            };
            // Sem a data do mais antigo (ou com data que não é passado), a frase para no total: não se inventa o prazo.
            if (v.MaisAntigo is { } antigo && antigo < n.Hoje)
            {
                var dias = n.Hoje.DayNumber - antigo.DayNumber;
                trechos.Add(new(v.Quantidade == 1 ? ". Venceu há " : ". O mais antigo venceu há "));
                trechos.Add(new(Plural.Contagem(dias, "dia", "dias"), true));
                trechos.Add(new($", em {antigo.ToString("dd/MM", PtBr)}."));
            }
            else
            {
                trechos.Add(new("."));
            }

            return new(DestaqueDoDia.Vencido, trechos);
        }

        if (n.AReceberHoje.Valor > 0 && n.AReceberHoje.Quantidade > 0)
        {
            var h = n.AReceberHoje;
            return new(DestaqueDoDia.VenceHoje,
            [
                new(Plural.Palavra(h.Quantidade, "Vence hoje ", "Vencem hoje ")), new(Dinheiro.Formatar(h.Valor), true), new(" a receber, em "),
                new(Plural.Contagem(h.Quantidade, "título", "títulos"), true), new("."),
            ]);
        }

        if (n.PrevistoNoMes > 0 && n.RecebidoNoMes < n.PrevistoNoMes)
        {
            var mes = n.Hoje.ToString("MMMM", PtBr).ToLower(PtBr);
            return new(DestaqueDoDia.FaltaParaOPrevisto,
            [
                new("Faltam "), new(Dinheiro.Formatar(n.PrevistoNoMes - n.RecebidoNoMes), true), new($" para o recebido de {mes} alcançar o previsto de "),
                new(Dinheiro.Formatar(n.PrevistoNoMes), true), new("."),
            ]);
        }

        return null;
    }
}
