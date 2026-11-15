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
/// O pré-atendimento na prévia: dois convênios que pedem autorização (um "só nos procedimentos", com o código do ultrassom e do
/// eletrocardiograma; outro "sempre"), exames e consultas de convênio nos próximos dias em todos os estados da autorização (a
/// pedir, aguardando, autorizada, negada, vence antes do dia), mais tentativas de confirmação no próximo dia útil e as ligações
/// de hoje. Tudo fictício; os serviços são os do motor.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IPreAtendimentoNaTela PreAtendimento(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var whatsApp = new CDML.Aplicacao.Recepcao.WhatsApp.ServicoDoWhatsApp(dados, usuario, relogio, _calendario, new WhatsAppDaPrevia.EnvioDaPrevia());
        var servico = new ServicoDoPreAtendimento(dados, usuario, relogio, _calendario, whatsApp);
        return new PreAtendimentoSobreOMotor(servico, servico);
    }

    private const string CodigoDoUltrassom = "40901122";
    private const string CodigoDoEletro = "40101010";

    private static void SemearPreAtendimento(DadosEmMemoria d, DateOnly hoje, ICalendarioDeDiasUteis calendario, Autor autor, DateTimeOffset agora,
        DateTimeOffset agoraReal)
    {
        // Os convênios que pedem autorização (é cadastro do convênio: o código da recepção não sabe nome de operadora).
        var nomes = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Convenio).ToDictionary(c => c.Id, c => c.Nome);
        var convenios = d.Ler<ConvenioDeFaturamento>().ToDictionary(c => nomes[c.ContraparteId]);
        var vitalis = convenios["Vitalis"];
        var costa = convenios["Costa Verde"];
        vitalis.Alterar(vitalis.RegistroAns, vitalis.PrazoDeEnvioEmDias, vitalis.PrazoDePagamentoEmDias, ExigenciaDeAutorizacao.SoNosProcedimentos,
            [CodigoDoUltrassom, CodigoDoEletro], vitalis.CategoriaDeReceitaId);
        costa.Alterar(costa.RegistroAns, costa.PrazoDeEnvioEmDias, costa.PrazoDePagamentoEmDias, ExigenciaDeAutorizacao.Sempre, null, costa.CategoriaDeReceitaId);

        var tipos = d.Ler<TipoDeAtendimentoDaAgenda>().ToDictionary(t => t.Nome);
        var ultrassom = tipos["Ultrassom de abdome"];
        var eletro = tipos["Eletrocardiograma"];
        var consulta = tipos["Consulta"];
        ultrassom.Alterar(ultrassom.Nome, ultrassom.Natureza, ultrassom.DuracaoEmMinutos, ultrassom.Especialidade, CodigoDoUltrassom, ultrassom.InstrucoesDePreparo, autor, agora);
        eletro.Alterar(eletro.Nome, eletro.Natureza, eletro.DuracaoEmMinutos, eletro.Especialidade, CodigoDoEletro, eletro.InstrucoesDePreparo, autor, agora);

        var profissionais = d.Ler<ProfissionalDaClinica>().ToDictionary(p => p.Nome);
        var caio = profissionais["Dr. Caio Bittencourt"];
        var livia = profissionais["Dra. Lívia Moraes"];
        var agendas = d.Ler<AgendaDoProfissional>().ToDictionary(a => a.Id);
        var bloqueios = d.Ler<BloqueioDaAgenda>().ToList();
        var pacientes = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).GroupBy(c => c.Nome).ToDictionary(g => g.Key, g => g.First().Id);

        // Carteirinhas de quem vai por estes convênios (números fictícios).
        void Carteirinha(string paciente, Guid convenio, string numero) =>
            d.Por(CarteirinhaDoPaciente.Criar(pacientes[paciente], convenio, numero, hoje.AddYears(1), autor, agora));
        Carteirinha("Kátia Ventura Malta", vitalis.Id, "VIT-70011-2");
        Carteirinha("Hugo Brandão Siqueira", vitalis.Id, "VIT-70012-9");
        Carteirinha("Giovana Teles Arruda", costa.Id, "CV-880120");
        Carteirinha("Leandro Cunha Esteves", costa.Id, "CV-880121");
        Carteirinha("Fábio Quintela Moura", vitalis.Id, "VIT-70013-5");

        var dias = new List<DateOnly>();
        for (var dia = hoje.AddDays(1); dias.Count < 6; dia = dia.AddDays(1))
        {
            if (calendario.EhDiaUtil(dia)) dias.Add(dia);
        }

        bool Livre(Guid profissional, DateOnly dia, TimeOnly inicio, int duracao) =>
            !d.Ler<Agendamento>().Any(a => a.ProfissionalId == profissional && a.Data == dia && a.Ocupa && a.Inicio < inicio.AddMinutes(duracao) && a.Fim > inicio)
            && !bloqueios.Any(b => b.Cobre(profissional, dia, inicio, inicio.AddMinutes(duracao)));

        // Marca no primeiro horário livre da grade do dia (de trás para a frente, para não brigar com a agenda cheia da manhã).
        Agendamento? Marcar(string paciente, ProfissionalDaClinica p, DateOnly dia, TipoDeAtendimentoDaAgenda tipo, Guid convenio)
        {
            if (!agendas.TryGetValue(p.Id, out var agenda)) return null;
            foreach (var (inicio, _) in agenda.Horarios(dia).Reverse())
            {
                if (!Livre(p.Id, dia, inicio, tipo.DuracaoEmMinutos)) continue;
                return d.Por(Agendamento.Marcar(pacientes[paciente], p.Id, dia, inicio, tipo.DuracaoEmMinutos, tipo.Natureza, convenio, false, tipo.CodigoDoProcedimento,
                    null, autor, agora.AddDays(-5), tipo.Id));
            }

            return null;
        }

        AutorizacaoDoAgendamento Pedir(Agendamento a, string? protocolo, int horasAtras) =>
            d.Por(AutorizacaoDoAgendamento.Pedir(a, a.CodigoDoProcedimento, protocolo, autor, agora.AddHours(-horasAtras)));

        // Amanhã: um ultrassom a pedir (urgente), um aguardando o convênio e uma consulta "sempre" já autorizada.
        Marcar("Kátia Ventura Malta", caio, dias[0], ultrassom, vitalis.Id);
        if (Marcar("Hugo Brandão Siqueira", caio, dias[0], ultrassom, vitalis.Id) is { } h) Pedir(h, "VT-2026-118342", 26);
        if (Marcar("Giovana Teles Arruda", livia, dias[0], consulta, costa.Id) is { } g)
        {
            Pedir(g, null, 48).Autorizar(g, "CV77120", hoje.AddDays(-1), hoje.AddDays(29), autor, agora.AddHours(-30));
        }

        // Depois de amanhã: negada (falta o pedido médico) e um eletro a pedir.
        if (Marcar("Fábio Quintela Moura", caio, dias[1], ultrassom, vitalis.Id) is { } f)
        {
            Pedir(f, "VT-2026-118401", 50).Negar(f, "Falta o pedido médico com a indicação do exame.", autor, agora.AddHours(-4));
        }

        Marcar("Hugo Brandão Siqueira", livia, dias[2], eletro, vitalis.Id);

        // Vence antes do dia: autorizada para um dia e o paciente remarcou para depois da validade.
        if (Marcar("Leandro Cunha Esteves", livia, dias[1], consulta, costa.Id) is { } l)
        {
            Pedir(l, null, 72).Autorizar(l, "CV77188", hoje.AddDays(-2), dias[1], autor, agora.AddHours(-70));
            foreach (var (inicio, _) in agendas[livia.Id].Horarios(dias[4]).Reverse())
            {
                if (!Livre(livia.Id, dias[4], inicio, l.DuracaoEmMinutos)) continue;
                l.Remarcar(dias[4], inicio, l.DuracaoEmMinutos, false);
                break;
            }
        }

        // Mais à frente, sem pressa: a pedir.
        Marcar("Kátia Ventura Malta", caio, dias[5], ultrassom, vitalis.Id);
        Marcar("Giovana Teles Arruda", livia, dias[5], consulta, costa.Id);

        // A confirmação do próximo dia útil: mais tentativas (número errado, confirmou por telefone, não atendeu agora há pouco).
        var abertos = d.Ler<Agendamento>().Where(a => a.Data == dias[0] && a.Situacao == SituacaoDoAgendamento.Agendado && !a.SemHorario)
            .Where(a => !d.Ler<ContatoDoAgendamento>().Any(c => c.AgendamentoId == a.Id)).OrderByDescending(a => a.Inicio).ToList();
        if (abertos.Count > 3)
        {
            d.Por(ContatoDoAgendamento.Registrar(abertos[0], MeioDoContato.Telefone, ResultadoDoContato.NumeroErrado, "Atendeu outra pessoa", autor, agoraReal.AddMinutes(-50)));
            d.Por(ContatoDoAgendamento.Registrar(abertos[1], MeioDoContato.Telefone, ResultadoDoContato.NaoAtendeu, null, autor, agoraReal.AddMinutes(-30)));
            d.Por(ContatoDoAgendamento.Registrar(abertos[2], MeioDoContato.Telefone, ResultadoDoContato.NaoAtendeu, null, autor, agoraReal.AddHours(-5)));
            var confirmou = abertos[3];
            d.Por(ContatoDoAgendamento.Registrar(confirmou, MeioDoContato.Telefone, ResultadoDoContato.Confirmou, null, autor, agoraReal.AddMinutes(-15)));
            confirmou.Confirmar(autor, agoraReal.AddMinutes(-15));
        }

        // As ligações de hoje (o indicador): do começo do expediente até agora.
        var inicioDoDia = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(8, 0)), Fuso);
        var quem = pacientes.Values.ToList();
        var motivos = new[]
        {
            MotivoDaLigacao.Agendar, MotivoDaLigacao.Confirmar, MotivoDaLigacao.Agendar, MotivoDaLigacao.Remarcar, MotivoDaLigacao.Convenio, MotivoDaLigacao.Informacao,
            MotivoDaLigacao.Agendar, MotivoDaLigacao.ResultadoOuDocumento, MotivoDaLigacao.Cancelar, MotivoDaLigacao.Agendar, MotivoDaLigacao.Recado, MotivoDaLigacao.Informacao,
        };
        for (var i = 0; i < motivos.Length; i++)
        {
            var quando = inicioDoDia.AddMinutes(18 + i * 23);
            if (quando > agoraReal && i > 3) break;
            var paciente = motivos[i] == MotivoDaLigacao.Informacao ? (Guid?)null : quem[(i * 7) % quem.Count];
            var obs = motivos[i] switch
            {
                MotivoDaLigacao.Informacao => "Quis saber se atende o convênio da empresa nova",
                MotivoDaLigacao.Recado => "Pede retorno da Dra. sobre o horário de sexta",
                _ => null,
            };
            d.Por(LigacaoRecebida.Registrar(paciente, motivos[i], null, obs, autor, quando));
        }
    }
}
