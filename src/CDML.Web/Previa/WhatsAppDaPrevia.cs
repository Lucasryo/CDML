using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// O WhatsApp na prévia: o MOTOR de verdade (ServicoDoWhatsApp) sobre os dados fictícios da recepção, com a confirmação de
/// amanhã em todos os estados (confirmou, entregue e lida sem resposta, pediu para remarcar, pediu para cancelar, pedido já
/// mantido pela recepção, não enviada, "não sei", sem consentimento, sem celular) e as mensagens livres (de paciente e de número
/// fora do cadastro). A prévia simula o envio LIGADO (a clínica ainda não cadastrou o número na Meta: na instalação real, nasce
/// desligado); para ver a tela desligada, desligue em Integrações › WhatsApp. O envio da prévia NÃO fala com a Meta: devolve um
/// id de mentira. Telefones fictícios com DDD 99 e números 9000x.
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
                "Pediu para remarcar. O horário continua marcado até a recepção remarcar ou manter.", true));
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

    /// <summary>
    /// Os pedidos e os outros estados da confirmação de amanhã, sobre a agenda já cheia (depois da agenda de verdade e do
    /// pré-atendimento): pediu para cancelar, pediu para remarcar (o de Rui já existe), pedido mantido pela recepção, lida sem
    /// resposta, "não sei" e sem celular. Quem recebe ganha consentimento e celular fictícios.
    /// </summary>
    public static void SemearPedidos(DadosEmMemoria d, DateOnly hoje, ICalendarioDeDiasUteis calendario, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(calendario);
        var amanha = calendario.ProximoDiaUtil(hoje.AddDays(1));
        var hoje10 = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(10, 1)), TimeSpan.FromHours(-3));
        var joana = new Autor(null, "Joana Matos");
        var comMensagem = d.Ler<MensagemDeWhatsApp>().Where(m => m.AgendamentoId != null).Select(m => m.AgendamentoId!.Value).ToHashSet();
        var pacientes = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).ToDictionary(c => c.Id);
        var livres = d.Ler<Agendamento>().Where(a => a.Data == amanha && a.Situacao == SituacaoDoAgendamento.Agendado && !a.SemHorario && !comMensagem.Contains(a.Id))
            .GroupBy(a => a.PacienteId).Select(g => g.OrderBy(a => a.Inicio).First()).OrderBy(a => a.Inicio).ToList();
        var n = 20;
        Agendamento? Proximo()
        {
            if (livres.Count == 0) return null;
            var a = livres[0];
            livres.RemoveAt(0);
            return a;
        }

        (Agendamento A, MensagemDeWhatsApp M)? ComMensagem()
        {
            if (Proximo() is not { } a) return null;
            n++;
            var c = pacientes[a.PacienteId];
            c.DefinirContato(null, $"(99) 900{n:D2}-00{n:D2}", null);
            c.DefinirConsentimento(ConsentimentoDeComunicacao.Registrar(false, true, false, "Ficha assinada na recepção", joana, agora.AddDays(-20)));
            var m = d.Por(MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.ConfirmacaoDeHorario, RegraDaConfirmacaoPorWhatsApp.Chave(a.Id, a.Data, a.Inicio),
                ModelosDoWhatsApp.Confirmacao.NomePadrao, TelefoneCelular.Normalizar(c.Telefone) ?? "5599900000000", a.Id, a.PacienteId, a.ProfissionalId, null,
                a.Data, a.Inicio, Autor.Sistema, hoje10));
            return (a, m);
        }

        void Pedido((Agendamento A, MensagemDeWhatsApp M)? x, RespostaDoPaciente resposta, string botao, int minutos, bool manter = false)
        {
            if (x is not { } p) return;
            p.M.RegistrarAceite($"wamid.PREVIA-p{n}", hoje10);
            p.M.AplicarStatus("read", hoje10.AddMinutes(minutos - 2), null, null);
            p.M.RegistrarResposta(resposta, hoje10.AddMinutes(minutos));
            var efeito = resposta == RespostaDoPaciente.PediuCancelar
                ? "Pediu para cancelar. O horário continua marcado até a recepção cancelar ou manter."
                : "Pediu para remarcar. O horário continua marcado até a recepção remarcar ou manter.";
            var r = d.Por(MensagemRecebidaDoWhatsApp.Registrar($"wamid.PREVIA-pr{n}", TelefoneCelular.Normalizar(pacientes[p.A.PacienteId].Telefone) ?? "5599900000000",
                TipoDaMensagemRecebida.Botao, botao, hoje10.AddMinutes(minutos), p.M, null, resposta, efeito, true));
            if (manter) r.Fechar(DesfechoDoPedido.Mantido, joana, hoje10.AddMinutes(minutos + 40));
        }

        // Os pedidos: dois de cancelar (um para resolver na hora, outro para ver a agenda com o selo) e um de remarcar.
        Pedido(ComMensagem(), RespostaDoPaciente.PediuCancelar, ModelosDoWhatsApp.BotaoCancelar, 22);
        Pedido(ComMensagem(), RespostaDoPaciente.PediuRemarcar, ModelosDoWhatsApp.BotaoRemarcar, 48);
        Pedido(ComMensagem(), RespostaDoPaciente.PediuCancelar, ModelosDoWhatsApp.BotaoCancelar, 63);
        // Pediu para remarcar, a recepção falou com ele e manteve.
        Pedido(ComMensagem(), RespostaDoPaciente.PediuRemarcar, ModelosDoWhatsApp.BotaoRemarcar, 15, manter: true);

        // Lida sem resposta; "não sei" (a Meta não respondeu a tempo: nunca é reenviada).
        if (ComMensagem() is { } lida)
        {
            lida.M.RegistrarAceite($"wamid.PREVIA-l{n}", hoje10);
            lida.M.AplicarStatus("read", hoje10.AddMinutes(55), null, null);
        }

        if (ComMensagem() is { } naoSei) naoSei.M.RegistrarSemConfirmacao("A Meta não respondeu em 10 segundos.");

        // Sem celular: consentiu, mas só tem telefone fixo.
        if (Proximo() is { } fixo)
        {
            var c = pacientes[fixo.PacienteId];
            c.DefinirContato(null, "(99) 3200-0099", null);
            c.DefinirConsentimento(ConsentimentoDeComunicacao.Registrar(false, true, false, "Ficha assinada na recepção", joana, agora.AddDays(-20)));
        }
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

        public string NomeDoModeloDeRetencao(ModeloDaRetencao modelo) => ModelosDoWhatsApp.De(modelo).NomePadrao;

        public Task<RespostaDoWhatsApp> EnviarConviteDeRetencaoAsync(PedidoDeConviteDeWhatsApp pedido, CancellationToken ct = default) =>
            Task.FromResult(new RespostaDoWhatsApp(DesfechoExterno.Sucesso, "wamid.PREVIA-" + Guid.NewGuid().ToString("N")[..12], null));
    }
}
