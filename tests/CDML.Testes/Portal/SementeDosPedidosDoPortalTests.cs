using System.Reflection;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Integracoes.Calendario;
using CDML.Web.Previa;
using FluentAssertions;

namespace CDML.Testes.Portal;

/// <summary>
/// Rodada v88 (Qualidade): o robô PedidoPeloPortal caiu no CI de sábado, 03h30. A semente pôs o pedido da Helena que espera a
/// recepção no "próximo dia útil" (segunda = hoje + 2), às 16h, dentro do bloqueio "Manutenção do ar-condicionado" da mesma
/// semente; a recepção não conseguia aceitar ("Agenda bloqueada neste horário"). Todo pedido da semente que espera resposta
/// tem de estar num horário que a regra da agenda aceita, em qualquer dia da semana.
/// </summary>
public class SementeDosPedidosDoPortalTests
{
    private static readonly ICalendarioDeDiasUteis Calendario = new CalendarioBancario(new SemFeriadosLocais());

    public static TheoryData<string> Dias()
    {
        var dados = new TheoryData<string>();
        for (var i = 0; i < 7; i++) dados.Add(new DateOnly(2026, 11, 23).AddDays(i).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        return dados;
    }

    [Theory]
    [MemberData(nameof(Dias))]
    public void Pedido_da_semente_que_espera_resposta_cai_num_horario_que_a_agenda_aceita(string diaIso)
    {
        var hoje = DateOnly.Parse(diaIso, System.Globalization.CultureInfo.InvariantCulture);
        var semear = typeof(RecepcaoDaPrevia).GetMethod("Semear", BindingFlags.NonPublic | BindingFlags.Static, [typeof(DateOnly), typeof(DateTimeOffset), typeof(ICalendarioDeDiasUteis)])
            ?? throw new InvalidOperationException("RecepcaoDaPrevia.Semear(DateOnly, DateTimeOffset, ICalendarioDeDiasUteis) mudou de assinatura.");
        var agora = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(3, 30)), TimeSpan.FromHours(-3));
        var d = (DadosEmMemoria)semear.Invoke(null, [hoje, agora, Calendario])!;

        var abertos = d.Ler<PedidoDeAgendamento>().Where(p => p.Situacao == SituacaoDoPedidoDoPortal.Pendente).ToList();
        abertos.Should().NotBeEmpty("a semente deixa pedidos esperando a recepção");
        foreach (var p in abertos)
        {
            var agenda = d.Ler<AgendaDoProfissional>().First(a => a.Id == p.ProfissionalId);
            var doDia = d.Ler<Agendamento>().Where(a => a.ProfissionalId == p.ProfissionalId && a.Data == p.Data).ToList();
            var bloqueios = d.Ler<BloqueioDaAgenda>().Where(b => b.Ativo && b.De <= p.Data && b.Ate >= p.Data).ToList();
            RegrasDaAgenda.HorariosLivres(agenda, p.Data, doDia, bloqueios, null, DateTime.MinValue).Select(h => h.Inicio)
                .Should().Contain(p.Inicio, $"o pedido de {p.Data:dd/MM/yyyy} às {p.Inicio:HH\\:mm} (hoje {hoje:ddd dd/MM}) tem de poder ser aceito");
        }
    }
}
