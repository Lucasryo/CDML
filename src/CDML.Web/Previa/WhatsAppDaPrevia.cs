using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// O WhatsApp na prévia: o MOTOR de verdade (ServicoDoWhatsApp) sobre os dados fictícios da recepção, com mensagens em todos
/// os estados (lida e confirmada pelo paciente, entregue sem resposta, pediu para remarcar, não enviada, sem consentimento,
/// texto livre de paciente e de número fora do cadastro). O envio da prévia NÃO fala com a Meta: devolve um id de mentira.
/// Telefones fictícios com DDD 99 e números 9000x.
/// </summary>
public static class WhatsAppDaPrevia
{
    public static void Semear(DadosEmMemoria d, DateOnly hoje, ICalendarioDeDiasUteis calendario, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(calendario);
        var autor = new Autor(null, "Joana Matos");
        var config = d.Por(ConfiguracaoDoWhatsApp.Padrao());
        config.Definir(true, new TimeOnly(10, 0), true, new Autor(null, "Dra. Lívia Moraes"), agora.AddDays(-3));

        var pacientes = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).ToList();
        Contraparte? Quem(string inicio) => pacientes.FirstOrDefault(p => p.Nome.StartsWith(inicio, StringComparison.Ordinal));
        var n = 0;
        foreach (var nome in new[] { "Helena", "José", "Rui", "Irene", "Otávio", "Bianca" })
        {
            if (Quem(nome) is not { } c) continue;
            n++;
            c.DefinirContato(null, $"(99) 9000{n}-00{n:D2}", null);
            c.DefinirConsentimento(ConsentimentoDeComunicacao.Registrar(false, true, false, "Ficha assinada na recepção", autor, agora.AddDays(-30)));
        }

        // Irene: celular válido, mas a Meta diz que o número não tem WhatsApp. Dalva e os outros: sem consentimento.
        var amanha = calendario.ProximoDiaUtil(hoje.AddDays(1));
        var ontem = agora.AddDays(-1);
        var agendamentos = d.Ler<Agendamento>().ToList();
        Agendamento? Horario(Contraparte? p, DateOnly dia) => p is null ? null
            : agendamentos.FirstOrDefault(a => a.PacienteId == p.Id && a.Data == dia && a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado);

        MensagemDeWhatsApp? Mensagem(Contraparte? p, DateOnly dia, DateTimeOffset quando)
        {
            if (Horario(p, dia) is not { } a) return null;
            var m = MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.ConfirmacaoDeHorario, RegraDaConfirmacaoPorWhatsApp.Chave(a.Id, a.Data, a.Inicio),
                ModelosDoWhatsApp.Confirmacao.NomePadrao, TelefoneCelular.Normalizar(p!.Telefone) ?? "5599900000000", a.Id, a.PacienteId, a.ProfissionalId, null,
                a.Data, a.Inicio, Autor.Sistema, quando);
            return d.Por(m);
        }

        // Para amanhã (o envio de hoje, às 10h); os de hoje saíram ontem, às 10h.
        var hoje10 = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(10, 1)), TimeSpan.FromHours(-3));
        var envio = hoje10.AddDays(-1);
        if (Mensagem(Quem("Helena"), amanha, hoje10) is { } mh)
        {
            mh.RegistrarAceite("wamid.PREVIA-helena", hoje10);
            mh.AplicarStatus("delivered", hoje10.AddMinutes(1), null, null);
            mh.RegistrarResposta(RespostaDoPaciente.Confirmou, hoje10.AddMinutes(14));
            Horario(Quem("Helena"), amanha)!.Confirmar(ProcessadorDoWebhookDoWhatsApp.PeloPaciente, hoje10.AddMinutes(14));
            d.Por(MensagemRecebidaDoWhatsApp.Registrar("wamid.PREVIA-r1", "5599900010001", TipoDaMensagemRecebida.Botao, ModelosDoWhatsApp.BotaoConfirmo,
                hoje10.AddMinutes(14), mh, null, RespostaDoPaciente.Confirmou, "Horário confirmado pelo paciente.", false));
        }

        if (Mensagem(Quem("José"), amanha, hoje10) is { } mj)
        {
            mj.RegistrarAceite("wamid.PREVIA-jose", hoje10);
            mj.AplicarStatus("delivered", hoje10.AddMinutes(2), null, null);
        }

        if (Mensagem(Quem("Rui"), amanha, hoje10) is { } mr)
        {
            mr.RegistrarAceite("wamid.PREVIA-rui", hoje10);
            mr.AplicarStatus("read", hoje10.AddMinutes(30), null, null);
            mr.RegistrarResposta(RespostaDoPaciente.PediuRemarcar, hoje10.AddMinutes(31));
            d.Por(MensagemRecebidaDoWhatsApp.Registrar("wamid.PREVIA-r2", "5599900030003", TipoDaMensagemRecebida.Botao, ModelosDoWhatsApp.BotaoRemarcar,
                hoje10.AddMinutes(31), mr, null, RespostaDoPaciente.PediuRemarcar,
                "Pediu para remarcar: ligue e remarque na agenda. O horário continua marcado até a recepção mudar.", true));
        }

        if (Mensagem(Quem("Irene"), amanha, hoje10) is { } mi)
        {
            mi.RegistrarRecusa("A Meta recusou: código 131026: o número não recebe WhatsApp (não tem conta ou não aceitou os termos).", hoje10);
        }

        // Os de hoje (o envio de ontem).
        if (Mensagem(Quem("Bianca"), hoje, envio) is { } mb)
        {
            mb.RegistrarAceite("wamid.PREVIA-bianca", envio);
            mb.AplicarStatus("delivered", envio.AddMinutes(1), null, null);
            mb.RegistrarResposta(RespostaDoPaciente.Confirmou, envio.AddMinutes(40));
        }

        // Texto livre: de paciente e de número que não está no cadastro; e uma já resolvida.
        d.Por(MensagemRecebidaDoWhatsApp.Registrar("wamid.PREVIA-r3", "5599900050005", TipoDaMensagemRecebida.Texto,
            "Bom dia! Posso levar meu filho junto na consulta?", agora.AddMinutes(-40), null, Quem("Otávio")?.Id, RespostaDoPaciente.Nenhuma,
            "Mensagem do paciente: leia e ligue de volta se precisar (o sistema não responde pelo WhatsApp).", true));
        d.Por(MensagemRecebidaDoWhatsApp.Registrar("wamid.PREVIA-r4", "5599988887777", TipoDaMensagemRecebida.Texto,
            "Vocês atendem sábado?", agora.AddMinutes(-95), null, null, RespostaDoPaciente.Nenhuma,
            "Mensagem de um número que não está no cadastro: leia e, se precisar, ligue de volta.", true));
        var resolvida = d.Por(MensagemRecebidaDoWhatsApp.Registrar("wamid.PREVIA-r5", "5599900020002", TipoDaMensagemRecebida.Texto,
            "Vou chegar uns 10 minutos atrasado.", ontem, null, Quem("José")?.Id, RespostaDoPaciente.Nenhuma,
            "Mensagem do paciente: leia e ligue de volta se precisar (o sistema não responde pelo WhatsApp).", true));
        resolvida.Resolver(autor, ontem.AddMinutes(12));
    }

    /// <summary>O envio da prévia: nunca fala com a Meta. Diz que está ligado para a tela mostrar o estado de uso.</summary>
    public sealed class EnvioDaPrevia : IEnvioDeWhatsApp
    {
        public ModoDoEnvioDeWhatsApp Modo => ModoDoEnvioDeWhatsApp.CloudApi;

        public bool Configurado => true;

        public IReadOnlyList<string> Pendencias => [];

        public string? NumeroExibido => "(99) 4000-0000";

        public string NomeDoModelo(FinalidadeDaMensagem finalidade) => ModelosDoWhatsApp.De(finalidade).NomePadrao;

        public Task<RespostaDoWhatsApp> EnviarConfirmacaoAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) =>
            Task.FromResult(new RespostaDoWhatsApp(DesfechoExterno.Sucesso, "wamid.PREVIA-" + Guid.NewGuid().ToString("N")[..12], null));

        public Task<RespostaDoWhatsApp> EnviarOfertaDeVagaAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) => EnviarConfirmacaoAsync(pedido, ct);
    }
}
