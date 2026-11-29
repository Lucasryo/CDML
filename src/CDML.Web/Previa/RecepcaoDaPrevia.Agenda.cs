using CDML.Aplicacao.Portas;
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
/// A agenda de verdade na prévia: os tipos de atendimento (com preparo), uma fonoaudióloga com série de sessões, os dias úteis
/// à frente com a agenda cheia e horários livres, um encaixe por cima de outro horário, tentativas de contato, faltas e a lista
/// de espera com quem combina com as vagas. Tudo fictício. Os serviços são os do motor.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    private static readonly TimeSpan Fuso = TimeSpan.FromHours(-3);

    public IMarcacaoNaTela Marcacao(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new MarcacaoSobreOMotor(new ServicoDaAgenda(dados, usuario, relogio, _calendario), new ConsultasDaRecepcao(dados, usuario, relogio, _calendario));
    }

    private static void SemearAgendaDeVerdade(DadosEmMemoria d, DateOnly hoje, ICalendarioDeDiasUteis calendario, Autor autor, DateTimeOffset agora)
    {
        // Tipos de atendimento (texto de preparo da clínica, igual para todos; nenhum dado do paciente).
        TipoDeAtendimentoDaAgenda Tipo(string nome, TipoDeAgendamento natureza, int duracao, string? especialidade, string? preparo) =>
            d.Por(TipoDeAtendimentoDaAgenda.Criar(nome, natureza, duracao, especialidade, null, preparo, autor, agora));
        var consulta = Tipo("Consulta", TipoDeAgendamento.Consulta, 30, null, "Traga documento com foto, os exames dos últimos seis meses e, se for por convênio, a carteirinha.");
        var retorno = Tipo("Retorno", TipoDeAgendamento.Retorno, 30, null, "Traga os exames pedidos na consulta.");
        // Os exames vêm do catálogo inicial (sem preparo nem TUSS: a clínica preenche); na prévia, um preparo fictício de exemplo.
        var ultrassom = DoCatalogo(d, "Ultrassonografia");
        ultrassom.Alterar(ultrassom.Nome, ultrassom.Natureza, 20, "Ginecologia", null, "Jejum de 8 horas. Na véspera, jantar leve, sem refrigerante. Chegue 15 minutos antes.",
            autor, agora);
        var eletro = DoCatalogo(d, "Eletrocardiograma");
        eletro.Alterar(eletro.Nome, eletro.Natureza, eletro.DuracaoEmMinutos, null, null, "Evite creme no peito no dia do exame.", autor, agora);
        var fono = Tipo("Sessão de fonoaudiologia", TipoDeAgendamento.Consulta, 60, "Fonoaudiologia", "Venha com roupa confortável. Traga a lista de palavras da semana.");
        var psico = Tipo("Sessão de psicologia", TipoDeAgendamento.Consulta, 50, "Psicologia", "Chegue 10 minutos antes.");

        // Uma fonoaudióloga com grade à tarde (nome longo: a grade mostra o nome inteiro na dica).
        var marina = d.Por(ProfissionalDaClinica.Criar("Fga. Marina Albuquerque Sampaio", "CREFONO", "100205", "SP", "223810", "Fonoaudiologia", null, agora));
        DayOfWeek[] util = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        d.Por(AgendaDoProfissional.Criar(marina.Id, 60, util.Select(dia => new TurnoDaAgenda(dia, new TimeOnly(13, 0), new TimeOnly(19, 0), null, null)), null, null, autor, agora));

        var profissionais = d.Ler<ProfissionalDaClinica>().ToDictionary(p => p.Nome);
        var livia = profissionais["Dra. Lívia Moraes"];
        var caio = profissionais["Dr. Caio Bittencourt"];
        var teresa = profissionais["Dra. Teresa Aguiar"];
        var agendas = d.Ler<AgendaDoProfissional>().ToDictionary(a => a.Id);
        var bloqueios = d.Ler<BloqueioDaAgenda>().ToList();

        // Mais pacientes fictícios para encher a agenda.
        var n = 40;
        Guid Paciente(string nome, int ano)
        {
            n++;
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, nome, Cpf($"8{n:D2}517{n:D2}3"[..9]), agora);
            c.DefinirContato(null, $"(00) 9{n:D4}-{2000 + n:D4}", null);
            d.Por(c);
            d.Por(CDML.Dominio.Recepcao.Paciente.Criar(c, new FichaInformada(null, new DateOnly(ano, 1 + (n % 12), 1 + (n % 27)), SexoDoPaciente.NaoInformado,
                null, null, null, null, null, null), hoje, autor, agora));
            return c.Id;
        }

        var novos = new[]
        {
            Paciente("Beatriz Montenegro Vasconcelos", 1987), Paciente("Caetano Rios Amaral", 1975), Paciente("Eduarda Fontes Salgado", 2001),
            Paciente("Fábio Quintela Moura", 1969), Paciente("Giovana Teles Arruda", 1992), Paciente("Hugo Brandão Siqueira", 1983),
            Paciente("Joana d'Arc Prudente Lacerda", 1958), Paciente("Kátia Ventura Malta", 1979), Paciente("Leandro Cunha Esteves", 1996),
            Paciente("Mirela Godói Tavares", 1990),
        };
        var pacientes = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).Select(c => c.Id).ToList();

        bool Livre(Guid profissional, DateOnly dia, TimeOnly inicio, int duracao) =>
            !d.Ler<Agendamento>().Any(a => a.ProfissionalId == profissional && a.Data == dia && a.Ocupa && a.Inicio < inicio.AddMinutes(duracao) && a.Fim > inicio)
            && !bloqueios.Any(b => b.Cobre(profissional, dia, inicio, inicio.AddMinutes(duracao)));

        Agendamento Marcar(Guid paciente, ProfissionalDaClinica p, DateOnly dia, TimeOnly inicio, TipoDeAtendimentoDaAgenda tipo, Guid? convenio = null,
            bool encaixe = false, Guid? serie = null) =>
            d.Por(Agendamento.Marcar(paciente, p.Id, dia, inicio, tipo.DuracaoEmMinutos, tipo.Natureza, convenio, encaixe, null, null, autor, agora, tipo.Id, serie));

        // Os próximos dias úteis com a agenda cheia: de 60 a 70% dos horários da grade, de forma fixa (a mesma a cada abertura).
        var i = 0;
        var dias = new List<DateOnly>();
        for (var dia = hoje.AddDays(1); dias.Count < 10; dia = dia.AddDays(1))
        {
            if (calendario.EhDiaUtil(dia)) dias.Add(dia);
        }

        foreach (var dia in dias)
        {
            foreach (var (p, tipos, ocupacao) in new[] { (livia, new[] { consulta, retorno, eletro }, 7), (caio, new[] { ultrassom }, 6), (teresa, new[] { consulta, retorno }, 6) })
            {
                if (!agendas.TryGetValue(p.Id, out var agenda)) continue;
                foreach (var (inicio, _) in agenda.Horarios(dia))
                {
                    i++;
                    if ((dia.DayNumber * 7 + i * 13) % 10 >= ocupacao) continue;
                    var tipo = tipos[i % tipos.Length];
                    if (!Livre(p.Id, dia, inicio, tipo.DuracaoEmMinutos)) continue;
                    var a = Marcar(pacientes[(i * 5) % pacientes.Count], p, dia, inicio, tipo);
                    if (dia == dias[0] ? i % 3 != 0 : i % 4 == 0) a.Confirmar(autor, agora);
                }
            }
        }

        // Um encaixe por cima de outro horário (fica lado a lado na grade).
        var diaDoEncaixe = dias[1];
        var ocupado = d.Ler<Agendamento>().Where(a => a.ProfissionalId == livia.Id && a.Data == diaDoEncaixe && a.Ocupa).OrderBy(a => a.Inicio).FirstOrDefault();
        if (ocupado is not null) Marcar(novos[0], livia, diaDoEncaixe, ocupado.Inicio.AddMinutes(10), retorno, encaixe: true);

        // A série: 10 sessões semanais de fonoaudiologia às segundas e quartas, 14:00, a partir da segunda desta semana; as que
        // caem em feriado ficaram de fora (o pedido guarda quantas couberam).
        var segunda = hoje.AddDays(-(((int)hoje.DayOfWeek + 6) % 7));
        var datas = RegrasDaSerie.Datas(segunda, [DayOfWeek.Monday, DayOfWeek.Wednesday], 1, 10);
        var cabem = datas.Where(x => calendario.EhDiaUtil(x) && Livre(marina.Id, x, new TimeOnly(14, 0), 60)).ToList();
        var serie = d.Por(SerieDeAgendamentos.Criar(novos[1], marina.Id, fono.Id, datas[0], new TimeOnly(14, 0), [DayOfWeek.Monday, DayOfWeek.Wednesday], 1, 10,
            Math.Max(1, cabem.Count), autor, agora));
        foreach (var dia in cabem)
        {
            var a = Marcar(novos[1], marina, dia, new TimeOnly(14, 0), fono, serie: serie.Id);
            if (dia < hoje)
            {
                a.RegistrarChegada(dia, autor, new DateTimeOffset(dia.ToDateTime(new TimeOnly(13, 52)), Fuso));
                a.MarcarAtendido(autor, new DateTimeOffset(dia.ToDateTime(new TimeOnly(15, 0)), Fuso));
            }
        }

        // A tarde da fonoaudióloga nos próximos dias, com algumas sessões avulsas.
        foreach (var dia in dias.Take(6))
        {
            foreach (var h in new[] { 13, 16, 17 })
            {
                if ((dia.DayNumber + h) % 3 == 0 || !Livre(marina.Id, dia, new TimeOnly(h, 0), 60)) continue;
                Marcar(novos[2 + ((dia.DayNumber + h) % 6)], marina, dia, new TimeOnly(h, 0), fono);
            }
        }

        // A coleta (sangue, urina e fezes, biópsia) ocupa alguém: a agenda de coleta da técnica, de manhã, de 10 em 10 minutos, com
        // a duração de cada tipo do catálogo. A recepção marca como qualquer horário (decisão do dono, 16/11/2026).
        var sangue = DoCatalogo(d, "Exame de sangue");
        var urina = DoCatalogo(d, "Urina e fezes");
        var biopsia = DoCatalogo(d, "Análise de biópsia");
        var silvia = d.Por(ProfissionalDaClinica.Criar("Téc. Sílvia Arantes Prado", "COREN", "100206", "SP", "322205", "Coleta de exames", null, agora));
        d.Por(AgendaDoProfissional.Criar(silvia.Id, 10, util.Select(dia => new TurnoDaAgenda(dia, new TimeOnly(7, 0), new TimeOnly(10, 0), null, null)), null, null, autor, agora));
        // A partir do segundo dia útil: o próximo é o das confirmações pelo WhatsApp, que a prévia semeia com os horários de lá.
        foreach (var dia in dias.Skip(1).Take(5))
        {
            var k = 0;
            for (var inicio = new TimeOnly(7, 0); inicio < new TimeOnly(10, 0); inicio = inicio.AddMinutes(10))
            {
                k++;
                if ((dia.DayNumber + k) % 3 == 0) continue;
                var tipo = k % 6 == 0 ? biopsia : k % 2 == 0 ? urina : sangue;
                if (inicio.AddMinutes(tipo.DuracaoEmMinutos) > new TimeOnly(10, 0) || !Livre(silvia.Id, dia, inicio, tipo.DuracaoEmMinutos)) continue;
                var a = Marcar(pacientes[(k * 7 + dia.DayNumber) % pacientes.Count], silvia, dia, inicio, tipo);
                if (dia == dias[1] && k % 2 == 1) a.Confirmar(autor, agora);
            }
        }

        // Tentativas de contato no primeiro dia útil à frente.
        var deAmanha = d.Ler<Agendamento>().Where(a => a.Data == dias[0] && a.Situacao == SituacaoDoAgendamento.Agendado).OrderBy(a => a.Inicio).Take(3).ToList();
        if (deAmanha.Count > 0)
        {
            d.Por(ContatoDoAgendamento.Registrar(deAmanha[0], MeioDoContato.Telefone, ResultadoDoContato.NaoAtendeu, null, autor, agora.AddHours(-20)));
            d.Por(ContatoDoAgendamento.Registrar(deAmanha[0], MeioDoContato.WhatsApp, ResultadoDoContato.DeixouRecado, "Mensagem para retornar a ligação", autor, agora.AddHours(-2)));
        }

        if (deAmanha.Count > 1)
        {
            d.Por(ContatoDoAgendamento.Registrar(deAmanha[1], MeioDoContato.Telefone, ResultadoDoContato.PediuParaRemarcar, "Prefere a semana que vem", autor, agora.AddHours(-1)));
        }

        // Faltas de antes (só o número aparece ao marcar).
        foreach (var (paciente, diasAtras) in new[] { (novos[3], 14), (novos[3], 35), (novos[6], 21) })
        {
            var dia = hoje.AddDays(-diasAtras);
            var a = d.Por(Agendamento.Marcar(paciente, livia.Id, dia, new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor,
                agora.AddDays(-diasAtras - 7), consulta.Id));
            a.RegistrarFalta(autor, new DateTimeOffset(dia.ToDateTime(new TimeOnly(9, 40)), Fuso), dia.ToDateTime(new TimeOnly(23, 0)));
        }

        // A lista de espera: quem combina com as vagas da Dra. Lívia (manhã), do ultrassom do Dr. Caio (qualquer hora) e da tarde da Dra.
        // Teresa; e quem espera o psicólogo à noite. v95 (dono: "Retirar todo vínculo de especialidade"): todo pedido da prévia tem
        // profissional; o "qualquer profissional" combina com toda vaga.
        var convenio = d.Ler<ConvenioDeFaturamento>().First().Id;
        PedidoDeEspera Esperar(Guid paciente, Guid? profissional, string? especialidade, TipoDeAtendimentoDaAgenda? tipo, PeriodoDoDia periodos, DayOfWeek[]? diasDaSemana,
            Guid? conv, PrioridadeDaEspera prioridade, string? obs, int diasAtras) =>
            d.Por(PedidoDeEspera.Incluir(paciente, profissional, especialidade, tipo?.Id, periodos, diasDaSemana, conv, prioridade, obs, autor, agora.AddDays(-diasAtras)));
        var urgente = Esperar(novos[4], livia.Id, null, consulta, PeriodoDoDia.Manha, null, convenio, PrioridadeDaEspera.Urgente, "Prefere ser avisada por telefone", 3);
        Esperar(novos[5], livia.Id, null, retorno, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null, 12);
        var ultra = Esperar(novos[7], caio.Id, null, ultrassom, PeriodoDoDia.Qualquer, null, convenio, PrioridadeDaEspera.Alta, null, 6);
        Esperar(novos[8], teresa.Id, null, consulta, PeriodoDoDia.Tarde, [DayOfWeek.Wednesday, DayOfWeek.Friday], null, PrioridadeDaEspera.Normal, null, 20);
        var rafael = profissionais["Psic. Rafael Queiroz"].Id;
        Esperar(novos[9], rafael, null, psico, PeriodoDoDia.Noite, [DayOfWeek.Saturday], null, PrioridadeDaEspera.Normal, "Só pode à noite, no sábado", 30);
        Esperar(pacientes[2], rafael, null, psico, PeriodoDoDia.Noite, [DayOfWeek.Tuesday, DayOfWeek.Thursday], null, PrioridadeDaEspera.Alta, null, 9);

        // Quem já recusou uma vaga continua na lista, com o registro.
        urgente.RegistrarRecusa();
        d.Por(OfertaDeVaga.Registrar(urgente, livia.Id, dias[0], new TimeOnly(16, 0), ResultadoDaOferta.Recusou, "Só pode de manhã", autor, agora.AddDays(-1)));
        ultra.RegistrarRecusa();
        d.Por(OfertaDeVaga.Registrar(ultra, caio.Id, dias[0], new TimeOnly(11, 40), ResultadoDaOferta.Recusou, null, autor, agora.AddDays(-2)));
    }
}
