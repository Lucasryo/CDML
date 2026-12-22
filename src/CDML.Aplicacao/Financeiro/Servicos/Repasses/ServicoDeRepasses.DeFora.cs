using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>O que fica fora do repasse, agrupado por motivo e em frase (as frases curtas da linha moram em <see cref="FrasesDoQueFicaFora"/>).</summary>
public sealed partial class ServicoDeRepasses
{
    /// <param name="periodo">"mês" ou "dia": quando entra o que espera o pagamento ou o atendimento.</param>
    /// <param name="nome">O profissional do cálculo: para quem passa o que está no repasse de outro.</param>
    /// <param name="comecaEm">v123 (R3-15): o 1º dia da regra do particular; o sem regra de antes dele é dito como tal, como na linha.</param>
    private static List<ForaDoRepasse> ParticularDeFora(IReadOnlyList<ParticularForaDoRepasse> deFora, string periodo, string nome, DateOnly? comecaEm) =>
        deFora.Where(g => g.Motivo != MotivoDoParticularDeFora.EmRepasseDeOutro).GroupBy(g => (g.Motivo, Antes: FrasesDoQueFicaFora.AntesDaRegra(g, comecaEm)))
            .OrderBy(g => g.Key.Motivo).ThenByDescending(g => g.Key.Antes).Select(g =>
        {
            var n = Atendimentos(g);
            var valor = g.Sum(x => x.Valor);
            var atendimentos = Plural.Contagem(n, "atendimento particular", "atendimentos particulares");
            var frase = g.Key.Motivo switch
            {
                // v123 (R3-15): o mesmo motivo da linha do Dia e do Mês, com a saída (mudar o "Vale desde", não cadastrar regra).
                MotivoDoParticularDeFora.SemRegra when g.Key.Antes =>
                    $"{atendimentos} ({Moeda(valor)}, {Periodo(g.Select(x => x.Data))}) de antes de {comecaEm!.Value:dd/MM/yyyy}, quando a regra começa. " +
                    $"Para {Plural.Palavra(n, "ele entrar", "eles entrarem")}, a regra precisa valer desde {g.Min(x => x.Data):dd/MM/yyyy}: " +
                    "mude o \"Vale desde\" em Repasses › Valores do repasse.",
                // Teste de uso do Master (01/12/2026): a regra vale pela DATA DO ATENDIMENTO, e o mês também traz o particular pago e
                // ainda não repassado de meses antes. Sem dizer isso, "20 sem regra" parecia erro com a regra de 01/12 vigente.
                MotivoDoParticularDeFora.SemRegra =>
                    $"{atendimentos} ({Moeda(valor)}) sem regra do particular na data do atendimento ({Periodo(g.Select(x => x.Data))}) para " +
                    $"{string.Join(", ", g.Select(x => x.ItemSemRegra).Where(p => p is not null).Distinct().Take(3))}. " +
                    $"Para {Plural.Palavra(n, "ele entrar", "eles entrarem")}, a regra precisa valer desde {g.Min(x => x.Data):dd/MM/yyyy}: " +
                    "mude o \"Vale desde\" em Repasses › Valores do repasse.",
                // v123 (R3-16): com o que falta receber (o "A receber" do RDO): o leigo ia ao RDO perguntar quanto.
                MotivoDoParticularDeFora.AguardandoPagamento =>
                    $"{atendimentos} {Plural.Palavra(n, "atendido", "atendidos")} sem pagamento no balcão{(valor > 0 ? $" ({Moeda(valor)})" : null)}. {Plural.Palavra(n, "Entra", "Entram")} no {periodo} em que o paciente pagar.",
                _ => $"{Moeda(valor)} em {atendimentos} {Plural.Palavra(n, "pago", "pagos")} antes, ainda sem atendimento. {Plural.Palavra(n, "Entra", "Entram")} no {periodo} do atendimento.",
            };
            return new ForaDoRepasse(MotivoDeFicarDeFora.SemRegra, n, valor, frase) { DoParticular = true, MotivoDoParticular = g.Key.Motivo, AntesDaRegra = g.Key.Antes };
        }).Concat(deFora.Where(g => g.Motivo == MotivoDoParticularDeFora.EmRepasseDeOutro).OrderBy(g => g.Data).ThenBy(g => g.Paciente, StringComparer.Ordinal).Select(g =>
            // Um aviso por atendimento: a pessoa precisa saber qual é, para saber que fechamento reabrir.
            new ForaDoRepasse(MotivoDeFicarDeFora.SemRegra, 1, g.Valor,
                $"{g.Paciente} · {g.Data:dd/MM/yyyy}. Este atendimento está no repasse de {g.OutroProfissional} fechado em {g.OutroFechadoEm:dd/MM/yyyy}. Reabra aquele fechamento para ele passar para {nome}.")
            { DoParticular = true, MotivoDoParticular = g.Motivo })).ToList();

    /// <summary>
    /// v122 (R2-3): um por atendimento e motivo, com o valor dele somado (pago em dois recibos são duas entradas do mesmo
    /// atendimento): a linha do mês diz quantos e quanto.
    /// </summary>
    private static List<ParticularForaDoRepasse> DoMes(IEnumerable<ParticularForaDoRepasse> deFora, MotivoDoParticularDeFora motivo) =>
        deFora.Where(x => x.Motivo == motivo).GroupBy(x => x.AgendamentoId).Select(g => g.First() with { Valor = g.Sum(x => x.Valor) }).ToList();

    /// <summary>v122 (A13): quantos atendimentos (agendamentos distintos) há num grupo do que ficou de fora.</summary>
    internal static int Atendimentos(IEnumerable<ParticularForaDoRepasse> deFora) => deFora.Select(x => x.AgendamentoId).Distinct().Count();

    /// <summary>"12/11/2026" ou "de 03/11 a 28/11/2026": os dias dos atendimentos de um grupo.</summary>
    private static string Periodo(IEnumerable<DateOnly> dias)
    {
        var lista = dias.ToList();
        var (de, ate) = (lista.Min(), lista.Max());
        return de == ate ? $"{de:dd/MM/yyyy}" : de.Year == ate.Year ? $"de {de:dd/MM} a {ate:dd/MM/yyyy}" : $"de {de:dd/MM/yyyy} a {ate:dd/MM/yyyy}";
    }

    private static List<ForaDoRepasse> DeFora(IReadOnlyList<GuiaForaDoRepasse> deFora) =>
        deFora.GroupBy(g => g.Motivo).OrderBy(g => g.Key).Select(g =>
        {
            var n = g.Count();
            var valor = g.Sum(x => x.ValorDaGuia);
            var guias = Plural.Contagem(n, "guia", "guias");
            var frase = g.Key switch
            {
                MotivoDeFicarDeFora.SemRegra =>
                    $"{guias} ({Moeda(valor)}) sem regra de repasse para {string.Join(", ", g.Select(x => x.ProcedimentoSemRegra).Where(p => p is not null).Distinct().Take(3))}. " +
                    $"Defina o valor em Repasses › Valores do repasse para {Plural.Palavra(n, "ela entrar", "elas entrarem")}.",
                MotivoDeFicarDeFora.AguardandoPagamento =>
                    $"{Moeda(valor)} em {guias} ainda não {Plural.Palavra(n, "foi pago", "foram pagos")} pelo convênio. {Plural.Palavra(n, "Entra", "Entram")} no repasse do mês em que o convênio pagar.",
                _ => $"{Moeda(valor)} em {guias} com glosa em recurso. {Plural.Palavra(n, "Entra", "Entram")} no repasse quando o recurso terminar.",
            };
            return new ForaDoRepasse(g.Key, n, valor, frase);
        }).ToList();
}
