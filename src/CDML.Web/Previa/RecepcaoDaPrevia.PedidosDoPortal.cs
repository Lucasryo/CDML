using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>
/// Os pedidos de agendamento do portal na prévia (dono, 22/11/2026): o motor de verdade sobre os dados fictícios, sem e-mail e
/// com o WhatsApp simulado. A semente deixa um pedido em cada estado para a Helena (esperando, proposta, recusado, expirado) e
/// outro esperando a recepção, para a lista, o bloco na agenda e o portal terem o que mostrar.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public CDML.Aplicacao.Portal.IServicoDosPedidosDoPortal PedidosDoPortal(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Aplicacao.Portal.ServicoDosPedidosDoPortal(dados, usuario, relogio, _calendario,
            new CDML.Aplicacao.Portal.AvisoDoPedidoAoPaciente(dados, null, new CDML.Aplicacao.Crm.EnvioSimuladoDoCrm()),
            sp.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>());
    }

    private static void SemearPedidosDoPortal(DadosEmMemoria d, DateOnly hoje, CDML.Aplicacao.Portas.ICalendarioDeDiasUteis calendario, DateTimeOffset agora)
    {
        var recepcao = new Autor(null, "Joana Matos");
        var pacientes = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).ToList();
        // Há duas "Helena Prado Nunes" na prévia (homônimas): a dos pedidos é a do celular do WhatsApp da semente, (99) 90001-0001.
        var helena = pacientes.FirstOrDefault(c => c.Nome == "Helena Prado Nunes" && (c.Telefone ?? string.Empty).Contains("90001", StringComparison.Ordinal))
            ?? pacientes.FirstOrDefault(c => c.Nome == "Helena Prado Nunes") ?? pacientes.FirstOrDefault();
        var outra = pacientes.FirstOrDefault(c => c.Nome == "Bianca Furtado Reis") ?? pacientes.Skip(1).FirstOrDefault();
        var agendas = d.Ler<AgendaDoProfissional>().Where(a => !a.PorOrdemDeChegada).ToList();
        var nomes = d.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).ToDictionary(p => p.Id, p => p.Nome);
        var agenda = agendas.FirstOrDefault(a => nomes.TryGetValue(a.Id, out var n) && n == "Dra. Lívia Moraes") ?? agendas.FirstOrDefault(a => nomes.ContainsKey(a.Id));
        var outraAgenda = agendas.FirstOrDefault(a => a.Id != agenda?.Id && nomes.ContainsKey(a.Id)) ?? agenda;
        if (helena is null || outra is null || agenda is null || outraAgenda is null) return;

        var usados = new List<(Guid Prof, DateOnly Dia, TimeOnly Inicio)>();

        // Um horário livre de verdade da grade (sem agendamento e sem outro pedido da semente), a partir do dia pedido.
        (DateOnly Dia, TimeOnly Inicio)? Livre(AgendaDoProfissional a, DateOnly desde, int minimoDeHora = 9)
        {
            for (var dia = desde; dia <= desde.AddDays(20); dia = dia.AddDays(1))
            {
                if (!calendario.EhDiaUtil(dia)) continue;
                var doDia = d.Ler<Agendamento>().Where(x => x.ProfissionalId == a.Id && x.Data == dia).ToList();
                // Rodada v88 (Qualidade): com os bloqueios da semente. Sem eles, no sábado o "próximo dia útil" do pedido caía no dia do
                // bloqueio "Manutenção do ar-condicionado" (hoje + 2, 16h–17h) e a recepção não conseguia aceitar ("Agenda bloqueada").
                var bloqueios = d.Ler<BloqueioDaAgenda>().Where(b => b.Ativo && b.De <= dia && b.Ate >= dia).ToList();
                var livre = RegrasDaAgenda.HorariosLivres(a, dia, doDia, bloqueios, null, dia < hoje ? DateTime.MinValue : agora.DateTime)
                    .FirstOrDefault(h => h.Inicio.Hour >= minimoDeHora && !usados.Contains((a.Id, dia, h.Inicio)));
                if (livre != default)
                {
                    usados.Add((a.Id, dia, livre.Inicio));
                    return (dia, livre.Inicio);
                }
            }

            return null;
        }

        PedidoDeAgendamento? Pedido(Contraparte p, AgendaDoProfissional a, DateOnly desde, DateTimeOffset criado, int horas = 24, int hora = 9)
        {
            if (Livre(a, desde, hora) is not { } h) return null;
            return d.Por(PedidoDeAgendamento.Criar(p.Id, a.Id, TipoDeAgendamento.Consulta, h.Dia, h.Inicio, a.DuracaoEmMinutos, horas, "Portal do paciente", criado));
        }

        var amanha = calendario.ProximoDiaUtil(hoje.AddDays(1));
        // Esperando a recepção: um da Helena (o bloco "Pedido do portal" aparece no próximo dia útil) e um de outra paciente.
        Pedido(helena, agenda, amanha, agora.AddHours(-3), hora: 10);
        Pedido(outra, outraAgenda, amanha, agora.AddHours(-1), hora: 11);

        // Proposta: a Helena pediu de manhã; a recepção propôs a tarde de outro dia.
        if (Pedido(helena, outraAgenda, amanha.AddDays(2), agora.AddHours(-20), horas: 48) is { } proposto && Livre(outraAgenda, amanha.AddDays(3), 14) is { } tarde)
        {
            proposto.Propor(outraAgenda.Id, TipoDeAgendamento.Consulta, tarde.Dia, tarde.Inicio, outraAgenda.DuracaoEmMinutos, "Às 14h a doutora atende", 24, recepcao, agora.AddHours(-2));
        }

        // Recusado (com o motivo que o paciente vê) e expirado (ninguém respondeu no prazo).
        if (Pedido(helena, agenda, hoje.AddDays(-3), agora.AddDays(-4), horas: 48) is { } recusado)
        {
            recusado.Recusar("A doutora estará em congresso neste dia", recepcao, agora.AddDays(-3));
        }

        if (Pedido(helena, agenda, hoje.AddDays(-6), agora.AddDays(-7), horas: 24) is { } expirado)
        {
            expirado.Expirar(agora.AddDays(-5));
        }
    }
}
