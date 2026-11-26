using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Como uma data sugerida entrou: no ritmo pedido, trocada (feriado ou horário ocupado) ou sem vaga.</summary>
public enum SituacaoDaSessaoSugerida
{
    /// <summary>No dia do ritmo, no horário pedido.</summary>
    NoRitmo = 1,

    /// <summary>O dia do ritmo é feriado (ou a clínica não abre): foi para o próximo dia que cabe.</summary>
    TrocadaPorFeriado = 2,

    /// <summary>O horário estava ocupado ou bloqueado: foi para o próximo dia que cabe.</summary>
    TrocadaPorConflito = 3,

    /// <summary>Não coube em nenhum dia perto (nem dentro da validade): fica de fora, com o motivo.</summary>
    SemVaga = 4,
}

/// <summary>Uma sessão sugerida: o dia e a hora, e de onde veio (o dia original do ritmo, quando trocada).</summary>
public sealed record SessaoSugerida(int Numero, DateOnly Data, TimeOnly Inicio, SituacaoDaSessaoSugerida Situacao, DateOnly? Original, string? Motivo)
{
    public bool Marcavel => Situacao != SituacaoDaSessaoSugerida.SemVaga;
}

/// <summary>
/// As datas das sessões do pacote (dono, 26/11/2026, fluxo "Vender pacote + marcar as sessões"), num lugar só e sem banco: o
/// ritmo sugerido pelo horário de hoje e as N datas no ritmo, com o feriado e o horário ocupado trocados sozinhos pelo próximo dia
/// que cabe (até 6 dias depois, sem pular para o dia de outra sessão do ritmo), e nada depois da validade do pacote.
/// </summary>
public static class RegrasDasSessoesDoPacote
{
    /// <summary>Até quantos dias depois do dia do ritmo a troca procura.</summary>
    public const int DiasParaTrocar = 6;

    /// <summary>
    /// O ritmo sugerido: o dia de hoje e, se a grade tiver, um segundo dia na semana a 2 a 4 dias dele, o mais perto (terça e quinta,
    /// segunda e quarta; da quinta, a segunda). Sem outro dia na grade, uma vez por semana.
    /// </summary>
    public static IReadOnlyList<DayOfWeek> RitmoSugerido(DayOfWeek hoje, IReadOnlyCollection<DayOfWeek> diasDaGrade)
    {
        ArgumentNullException.ThrowIfNull(diasDaGrade);
        var segundo = diasDaGrade.Where(d => d != hoje)
            .Select(d => (Dia: d, Distancia: ((int)d - (int)hoje + 7) % 7))
            .Where(x => x.Distancia is >= 2 and <= 4)
            .OrderBy(x => x.Distancia)
            .Select(x => (DayOfWeek?)x.Dia).FirstOrDefault();
        return segundo is { } s ? [hoje, s] : [hoje];
    }

    /// <summary>
    /// As <paramref name="quantidade"/> datas a partir de <paramref name="aPartirDe"/> nos <paramref name="dias"/>, às <paramref name="inicio"/>.
    /// <paramref name="conferir"/> diz, para um dia, se o horário cabe (nulo) ou por quê não (e se é feriado).
    /// </summary>
    public static IReadOnlyList<SessaoSugerida> Sugerir(DateOnly aPartirDe, IReadOnlyCollection<DayOfWeek> dias, TimeOnly inicio, int quantidade, DateOnly? validoAte,
        Func<DateOnly, (string? Motivo, bool Feriado)> conferir)
    {
        ArgumentNullException.ThrowIfNull(dias);
        ArgumentNullException.ThrowIfNull(conferir);
        if (dias.Count == 0) throw new RegraVioladaException("Escolha ao menos um dia da semana.", "dias");
        if (quantidade is < 1 or > RegrasDaSerie.Maximo) throw new RegraVioladaException($"De 1 a {RegrasDaSerie.Maximo} sessões.", "quantidade");

        var lista = new List<SessaoSugerida>(quantidade);
        var usados = new HashSet<DateOnly>();
        for (var d = aPartirDe; lista.Count < quantidade; d = d.AddDays(1))
        {
            if (!dias.Contains(d.DayOfWeek)) continue;
            var numero = lista.Count + 1;
            if (validoAte is { } ate && d > ate)
            {
                lista.Add(new SessaoSugerida(numero, d, inicio, SituacaoDaSessaoSugerida.SemVaga, null, $"Depois da validade do pacote ({ate:dd/MM/yyyy})."));
                continue;
            }

            var (motivo, feriado) = conferir(d);
            if (motivo is null)
            {
                usados.Add(d);
                lista.Add(new SessaoSugerida(numero, d, inicio, SituacaoDaSessaoSugerida.NoRitmo, null, null));
                continue;
            }

            DateOnly? troca = null;
            for (var k = 1; k <= DiasParaTrocar && troca is null; k++)
            {
                var e = d.AddDays(k);
                if (validoAte is { } limite && e > limite) break;
                if (usados.Contains(e) || dias.Contains(e.DayOfWeek)) continue; // não cai no dia de outra sessão do ritmo
                if (conferir(e).Motivo is null) troca = e;
            }

            if (troca is { } t)
            {
                usados.Add(t);
                lista.Add(new SessaoSugerida(numero, t, inicio, feriado ? SituacaoDaSessaoSugerida.TrocadaPorFeriado : SituacaoDaSessaoSugerida.TrocadaPorConflito, d, motivo));
            }
            else
            {
                lista.Add(new SessaoSugerida(numero, d, inicio, SituacaoDaSessaoSugerida.SemVaga, null, motivo));
            }
        }

        return lista;
    }
}
