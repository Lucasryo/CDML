using CDML.Aplicacao.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v91 (sem grade): os testes que montavam a grade de um profissional passam a definir o horário da clínica, que vale para todos.
/// Sem pausa: o horário da clínica é um turno só por dia.
/// </summary>
internal static class HorarioDaClinicaDeTeste
{
    public static readonly DayOfWeek[] SegASex = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    public static Task DefinirAsync(AmbienteComBanco a, IReadOnlyList<DayOfWeek> dias, int abre, int fecha, int duracao = 30) =>
        a.Usuario.ComAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var r = await a.Servico<IServicoDaFila>().DefinirHorarioDaClinicaAsync(new HorarioDaClinicaNaTela(dias, new TimeOnly(abre, 0), new TimeOnly(fecha, 0), duracao));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        });
}
