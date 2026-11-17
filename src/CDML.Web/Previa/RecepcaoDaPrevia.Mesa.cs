using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// A mesa da secretária na prévia: a presença de cada profissional (chegou, em pausa), uma fonoaudióloga atrasada sem aviso
/// (pede ação), um clínico geral que avisou que não vem (com os pacientes afetados em todos os estados: avisado, sem resposta,
/// cancelado e pendente). Tudo fictício e relativo à hora em que a prévia sobe.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IMesaNaTela Mesa(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new MesaSobreOMotor(new ServicoDaMesa(dados, usuario, relogio, _calendario, new ConsultasDaRecepcao(dados, usuario, relogio, _calendario)));
    }

    private static void SemearMesa(DadosEmMemoria d, DateOnly hoje, DateTimeOffset agoraReal, Autor autor, DateTimeOffset agora)
    {
        var profissionais = d.Ler<ProfissionalDaClinica>().ToDictionary(p => p.Nome);
        var livia = profissionais["Dra. Lívia Moraes"];
        var caio = profissionais["Dr. Caio Bittencourt"];
        var marina = profissionais["Fga. Marina Albuquerque Sampaio"];
        var porNome = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).GroupBy(c => c.Nome).ToDictionary(g => g.Key, g => g.First().Id);
        Guid[] daFono = [porNome["Giovana Teles Arruda"], porNome["Hugo Brandão Siqueira"], porNome["Kátia Ventura Malta"]];
        Guid[] doClinico = [porNome["Leandro Cunha Esteves"], porNome["Mirela Godói Tavares"], porNome["Eduarda Fontes Salgado"], porNome["Fábio Quintela Moura"],
            porNome["Joana d'Arc Prudente Lacerda"]];
        var minutoDoDia = agoraReal.Hour * 60 + agoraReal.Minute;
        DateTimeOffset Em(int minutos) => new(hoje.ToDateTime(TimeOnly.MinValue).AddMinutes(Math.Clamp(minutos, 0, 23 * 60 + 59)), agoraReal.Offset);
        TimeOnly Hora(int minutos) => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Clamp(minutos, 0, 23 * 60 + 29) / 10 * 10));

        // Um segundo clínico geral (como a Dra. Lívia: a remarcação "mesma especialidade" tem destino), com grade todos os dias
        // (a prévia cai em qualquer dia): é quem avisou que não vem hoje.
        var helio = d.Por(ProfissionalDaClinica.Criar("Dr. Hélio Prates", "CRM", "100206", "SP", "225125", "Clínica geral", null, agora));
        var todos = Enum.GetValues<DayOfWeek>();
        d.Por(AgendaDoProfissional.Criar(helio.Id, 30, todos.Select(dia => new TurnoDaAgenda(dia, new TimeOnly(7, 0), new TimeOnly(19, 0), null, null)), "10101012", null,
            autor, agora));

        // A presença de quem já chegou (só o que já aconteceu: a prévia pode subir cedo).
        if (minutoDoDia >= 7 * 60 + 48)
        {
            d.Por(PresencaDoProfissional.Registrar(livia.Id, hoje, MovimentoDoProfissional.Chegou, Em(7 * 60 + 48), null, [], autor, Em(7 * 60 + 50)));
        }

        if (minutoDoDia >= 7 * 60 + 55)
        {
            var chegou = d.Por(PresencaDoProfissional.Registrar(caio.Id, hoje, MovimentoDoProfissional.Chegou, Em(7 * 60 + 55), "Chegou pelo estacionamento", [], autor,
                Em(7 * 60 + 56)));
            if (minutoDoDia - 12 > 7 * 60 + 55)
            {
                d.Por(PresencaDoProfissional.Registrar(caio.Id, hoje, MovimentoDoProfissional.SaiuParaPausa, Em(minutoDoDia - 12), null, [chegou], autor, Em(minutoDoDia - 12)));
            }
        }

        // A fonoaudióloga: sessões hoje a partir de 25 min atrás, e nenhuma chegada registrada (atrasada sem aviso: pede ação).
        var fono = d.Ler<TipoDeAtendimentoDaAgenda>().FirstOrDefault(t => t.Nome == "Sessão de fonoaudiologia");
        for (var k = 0; k < 3; k++)
        {
            // A prévia também sobe de noite: sessão que passaria da meia-noite não entra (a agenda recusa, e com razão).
            // (Hora() limita a 23h20: a conta é sobre o horário de verdade, não sobre o minuto pedido.)
            var inicio = Hora(minutoDoDia - 25 + k * 60);
            if (minutoDoDia - 25 + (k * 60) + 60 > 24 * 60 || inicio.ToTimeSpan().TotalMinutes + 60 >= 24 * 60) break;
            if (d.Ler<Agendamento>().Any(a => a.ProfissionalId == marina.Id && a.Data == hoje && a.Inicio == inicio)) continue;
            var a = d.Por(Agendamento.Marcar(daFono[k], marina.Id, hoje, inicio, 60, TipoDeAgendamento.Consulta, null, true, null, null, autor,
                agora, fono?.Id));
            if (k == 0) a.RegistrarChegada(hoje, autor, Em(minutoDoDia - 10));
        }

        // O clínico que não vem: quatro pacientes de hoje, cada um num estado (cancelado, avisado, sem resposta, pendente).
        var doHelio = new List<Agendamento>();
        for (var k = 0; k < 5; k++)
        {
            var inicio = Hora(minutoDoDia + 20 + k * 40);
            doHelio.Add(d.Por(Agendamento.Marcar(doClinico[k], helio.Id, hoje, inicio, 30, k == 2 ? TipoDeAgendamento.Retorno : TipoDeAgendamento.Consulta,
                null, false, null, null, autor, agora)));
        }

        doHelio[1].Confirmar(autor, agora);
        var horarios = doHelio.Select(a => new HorarioDoProfissionalNoDia(a.Id, a.PacienteId, a.Inicio, a.DuracaoEmMinutos, a.Situacao, a.SemHorario)).ToList();
        var registrado = Em(Math.Max(0, minutoDoDia - 40));
        var imprevisto = d.Por(ImprevistoDoProfissional.Registrar(helio.Id, hoje, TipoDeImprevisto.NaoVem, null, null, "Ligou cedo: problema de família", null,
            RegrasDoImprevisto.Afetados(TipoDeImprevisto.NaoVem, null, null, null, horarios), new Autor(null, "Joana Matos"), registrado));
        var bloqueio = d.Por(BloqueioDaAgenda.Criar(helio.Id, hoje, hoje, null, null, $"Imprevisto: {imprevisto.Descricao()}", new Autor(null, "Joana Matos"), registrado));
        imprevisto.LigarBloqueio(bloqueio.Id);
        var primeiro = imprevisto.Afetado(doHelio[0].Id);
        primeiro.RegistrarAviso(MeioDoContato.Telefone, true, autor, registrado.AddMinutes(8));
        doHelio[0].Cancelar("O Dr. Hélio não atende hoje (imprevisto); a paciente prefere ligar depois para marcar", autor, registrado.AddMinutes(9));
        primeiro.Decidir(DecisaoSobreAfetado.Cancelado, doHelio[0].MotivoDoCancelamento, autor, registrado.AddMinutes(9));
        imprevisto.Afetado(doHelio[1].Id).RegistrarAviso(MeioDoContato.Telefone, true, autor, registrado.AddMinutes(12));
        d.Por(ContatoDoAgendamento.Registrar(doHelio[1], MeioDoContato.Telefone, ResultadoDoContato.Avisado, "Dr. Hélio Prates: não vem hoje", autor, registrado.AddMinutes(12)));
        imprevisto.Afetado(doHelio[2].Id).RegistrarAviso(MeioDoContato.Telefone, false, autor, registrado.AddMinutes(15));
        d.Por(ContatoDoAgendamento.Registrar(doHelio[2], MeioDoContato.Telefone, ResultadoDoContato.NaoAtendeu, "Dr. Hélio Prates: não vem hoje", autor, registrado.AddMinutes(15)));
    }
}
