using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Profissionais;

/// <summary>Um dia da prévia da semana: quantos horários a grade abre e a faixa ("08:00–18:00, pausa 12:00–14:00").</summary>
public sealed record DiaDaPrevia(DayOfWeek Dia, int Horarios, string Faixa);

/// <summary>A prévia da semana ao vivo do passo Agenda; <paramref name="Erro"/> diz o que corrigir (a mesma frase do motor).</summary>
public sealed record PreviaDaSemana(IReadOnlyList<DiaDaPrevia> Dias, int Total, string? Erro);

/// <summary>
/// As regras do cadastro do profissional completo, sem banco: o que falta (o selo), as sugestões pela especialidade e pelo
/// conselho, os atalhos da grade e a prévia da semana. A tela e o serviço leem daqui (uma regra, um lugar).
/// </summary>
public static class RegrasDoProfissionalCompleto
{
    /// <summary>A duração de quem não tem outra referência.</summary>
    public const int DuracaoPadrao = 30;

    public static readonly IReadOnlyList<DayOfWeek> DiasDaSemana =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    private static readonly DayOfWeek[] SegundaASexta = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    /// <summary>
    /// O que falta: agenda (sem dia de atendimento), acesso (nenhum usuário ligado), preço (a Tabela do particular não tem preço
    /// da consulta que sirva para ele hoje) e repasse (nenhuma regra de repasse vigente hoje).
    /// </summary>
    public static FaltaNoProfissional Falta(bool temGrade, bool temUsuario, bool temPreco, bool temRepasse) =>
        (temGrade ? FaltaNoProfissional.Nada : FaltaNoProfissional.Agenda)
        | (temUsuario ? FaltaNoProfissional.Nada : FaltaNoProfissional.Acesso)
        | (temPreco ? FaltaNoProfissional.Nada : FaltaNoProfissional.Preco)
        | (temRepasse ? FaltaNoProfissional.Nada : FaltaNoProfissional.Repasse);

    /// <summary>Os selos, na ordem dos passos: "Sem agenda", "Sem acesso", "Sem preço", "Sem repasse".</summary>
    public static IReadOnlyList<(FaltaNoProfissional Falta, string Rotulo, PassoDoProfissional Passo)> Selos(FaltaNoProfissional falta) =>
        new (FaltaNoProfissional, string, PassoDoProfissional)[]
        {
            (FaltaNoProfissional.Agenda, "Sem agenda", PassoDoProfissional.Agenda),
            (FaltaNoProfissional.Acesso, "Sem acesso", PassoDoProfissional.Acesso),
            (FaltaNoProfissional.Preco, "Sem preço", PassoDoProfissional.Valores),
            (FaltaNoProfissional.Repasse, "Sem repasse", PassoDoProfissional.Valores),
        }.Where(s => falta.HasFlag(s.Item1)).ToList();

    /// <summary>O CBO sugerido: o mais usado pelos colegas da mesma especialidade; sem colega, o do conselho (CRM 225125, CRP 251510, CRN 223710).</summary>
    public static string? CboSugerido(IEnumerable<GradeParaCopiar> colegas, string? especialidade, string? conselho)
    {
        ArgumentNullException.ThrowIfNull(colegas);
        var daEspecialidade = especialidade is null ? null : colegas
            .Where(c => string.Equals(c.Especialidade, especialidade, StringComparison.OrdinalIgnoreCase) && c.Cbo.Length == 6)
            .GroupBy(c => c.Cbo).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        return daEspecialidade ?? Implantacao.Amplimed.RegrasDaAmplimed.CboDoConselho(conselho);
    }

    /// <summary>A duração sugerida: a mais usada pelos colegas da mesma especialidade, ou 30 minutos.</summary>
    public static int DuracaoSugerida(IEnumerable<GradeParaCopiar> colegas, string? especialidade)
    {
        ArgumentNullException.ThrowIfNull(colegas);
        return especialidade is null ? DuracaoPadrao : colegas
            .Where(c => string.Equals(c.Especialidade, especialidade, StringComparison.OrdinalIgnoreCase))
            .GroupBy(c => c.Agenda.DuracaoEmMinutos).OrderByDescending(g => g.Count()).Select(g => (int?)g.Key).FirstOrDefault() ?? DuracaoPadrao;
    }

    /// <summary>Atalho "Seg a Sex 08–12 / 14–18".</summary>
    public static IReadOnlyList<TurnoInformado> ManhaETarde() =>
        SegundaASexta.Select(d => new TurnoInformado(d, new TimeOnly(8, 0), new TimeOnly(18, 0), new TimeOnly(12, 0), new TimeOnly(14, 0))).ToList();

    /// <summary>Atalho "Usar o horário da clínica": de segunda a sexta, o expediente que o Agendar usa para quem não tem grade.</summary>
    public static IReadOnlyList<TurnoInformado> HorarioDaClinica() =>
        SegundaASexta.Select(d => new TurnoInformado(d, ProcuraDeHorario.ExpedienteDe, ProcuraDeHorario.ExpedienteAte)).ToList();

    /// <summary>Quantos horários a grade abre por dia e na semana, pela mesma conta da agenda (de duração em duração, pulando a pausa).</summary>
    public static PreviaDaSemana Previa(int duracao, IReadOnlyList<TurnoInformado> turnos)
    {
        ArgumentNullException.ThrowIfNull(turnos);
        if (turnos.Count == 0) return new PreviaDaSemana([], 0, "Marque ao menos um dia de atendimento.");
        try
        {
            var agenda = AgendaDoProfissional.Criar(Guid.NewGuid(), duracao,
                turnos.Select(t => new TurnoDaAgenda(t.Dia, t.Inicio, t.Fim, t.PausaDe, t.PausaAte)), null, null, new Autor(null, "prévia"), DateTimeOffset.UnixEpoch);
            var segunda = new DateOnly(2026, 11, 30);
            var dias = agenda.Turnos.Select(t =>
            {
                var data = segunda.AddDays(((int)t.Dia + 6) % 7);
                var faixa = $"{t.Inicio:HH\\:mm}–{t.Fim:HH\\:mm}" + (t.PausaDe is { } de && t.PausaAte is { } ate ? $", pausa {de:HH\\:mm}–{ate:HH\\:mm}" : string.Empty);
                return new DiaDaPrevia(t.Dia, agenda.Horarios(data).Count, faixa);
            }).ToList();
            return new PreviaDaSemana(dias, dias.Sum(d => d.Horarios), null);
        }
        catch (RegraVioladaException e)
        {
            return new PreviaDaSemana([], 0, e.Message);
        }
    }

    /// <summary>Mesma grade (para o editar não regravar o que não mudou).</summary>
    public static bool MesmaAgenda(AgendaInformada a, AgendaDoProfissional? b)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (b is null || b.DuracaoEmMinutos != a.DuracaoEmMinutos || b.Turnos.Count != a.Turnos.Count) return false;
        var codigo = string.IsNullOrWhiteSpace(a.ProcedimentoDaConsulta) ? null : new string(a.ProcedimentoDaConsulta.Where(char.IsAsciiDigit).ToArray());
        if (!string.Equals(codigo, b.ProcedimentoDaConsulta, StringComparison.Ordinal)) return false;
        return a.Turnos.All(t => b.Turnos.Any(x => x.Dia == t.Dia && x.Inicio == t.Inicio && x.Fim == t.Fim && x.PausaDe == t.PausaDe && x.PausaAte == t.PausaAte));
    }
}
