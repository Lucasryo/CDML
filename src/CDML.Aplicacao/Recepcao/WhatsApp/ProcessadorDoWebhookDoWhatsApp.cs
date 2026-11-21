using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.WhatsApp;

/// <summary>O que um lote do webhook mudou (para o registro do servidor; nenhum dado de paciente).</summary>
public sealed record ResumoDoWebhook(int StatusAplicados, int StatusIgnorados, int Recebidas, int Repetidas, int Confirmados, int Pendencias);

/// <summary>
/// O que a Meta conta pelo webhook, já com a assinatura conferida. Idempotente: a Meta reentrega o mesmo evento (a documentação
/// diz que repete por até 7 dias e que pode duplicar), e a segunda entrega não faz nada de novo:
/// <list type="bullet">
/// <item>status só avançam (<see cref="MensagemDeWhatsApp.AplicarStatus"/>); o mesmo status de novo não muda nada;</item>
/// <item>cada mensagem recebida tem o id da Meta único no banco: a segunda vez é ignorada.</item>
/// </list>
/// "Confirmo" confirma o agendamento em nome do paciente ("Paciente, por WhatsApp", na trilha), só se o horário ainda é o que
/// a mensagem levou e ainda está agendado. "Preciso remarcar" e "Preciso cancelar" viram PEDIDO para a secretária (decisão do
/// dono, 15/11/2026): o horário continua marcado, com o selo, até ela cancelar, remarcar ou manter. Texto livre e qualquer
/// resposta a horário que mudou viram pendência de leitura. O sistema NÃO remarca nem cancela sozinho.
/// </summary>
public sealed class ProcessadorDoWebhookDoWhatsApp(IDadosDoFinanceiro dados, IRelogio relogio, CDML.Aplicacao.Crm.IRegistroDaRespostaDoCrm? crm = null)
{
    /// <summary>Quem assina o que o paciente fez pelo WhatsApp (não há login: é a resposta dele, pelo número cadastrado).</summary>
    public static readonly Autor PeloPaciente = new(null, "Paciente, por WhatsApp");

    public async Task<ResumoDoWebhook> ProcessarAsync(LoteDoWebhookDoWhatsApp lote, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lote);
        int aplicados = 0, ignorados = 0, recebidas = 0, repetidas = 0, confirmados = 0, pendencias = 0;
        foreach (var s in lote.Status)
        {
            if (await AplicarStatusAsync(s, ct).ConfigureAwait(false))
            {
                aplicados++;
            }
            else
            {
                ignorados++;
            }
        }

        foreach (var r in lote.Recebidas)
        {
            var feita = await ReceberAsync(r, ct).ConfigureAwait(false);
            if (feita is null)
            {
                repetidas++;
                continue;
            }

            recebidas++;
            if (feita.Interpretacao == RespostaDoPaciente.Confirmou && !feita.PedeAcao)
            {
                confirmados++;
            }

            if (feita.PedeAcao)
            {
                pendencias++;
            }
        }

        return new ResumoDoWebhook(aplicados, ignorados, recebidas, repetidas, confirmados, pendencias);
    }

    private async Task<bool> AplicarStatusAsync(StatusDoWhatsApp s, CancellationToken ct)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            var mensagem = await AcharAsync(s.IdNaMeta, s.ChaveDoNegocio, ct).ConfigureAwait(false);
            if (mensagem is null)
            {
                // Não é das mensagens da agenda: pode ser um envio do CRM (fila de saída própria, mesma chave na Meta).
                return await AplicarStatusDoCrmAsync(s, ct).ConfigureAwait(false);
            }

            var antes = mensagem.Situacao;
            if (!mensagem.AplicarStatus(s.Status, s.Quando, s.IdNaMeta, s.Motivo))
            {
                dados.Descartar();
                return false;
            }

            // Na trilha só o que muda a vida de alguém: falhou, ou um "não sei" que se resolveu. Entregue/lida ficam na própria mensagem.
            if (mensagem.Situacao == SituacaoDaMensagem.Falhou || antes == SituacaoDaMensagem.SemConfirmacao)
            {
                dados.Adicionar(RegistroDeAuditoria.Novo($"whatsapp.status.{s.Status}", mensagem.AgendamentoId is null ? nameof(MensagemDeWhatsApp) : nameof(Agendamento),
                    mensagem.AgendamentoId ?? mensagem.Id, $"WhatsApp para {mensagem.TelefoneMascarado}: {MensagemDeWhatsApp.Rotulo(mensagem.Situacao)}"
                        + (mensagem.Motivo is { } m ? $" ({m})" : string.Empty), null, Autor.Sistema, relogio.Agora));
            }

            try
            {
                await dados.SalvarAsync(ct).ConfigureAwait(false);
                return true;
            }
            catch (GravacaoConcorrenteException) when (tentativa < 3)
            {
                dados.Descartar();
            }
        }
    }

    // ───────────── O CRM (21/11/2026): a mesma Meta, a fila de saída própria ─────────────

    private async Task<bool> AplicarStatusDoCrmAsync(StatusDoWhatsApp s, CancellationToken ct)
    {
        var envio = !string.IsNullOrWhiteSpace(s.IdNaMeta)
            ? await dados.PrimeiroAsync(dados.Consultar<CDML.Dominio.Crm.EnvioDeWhatsAppDoCrm>().Where(e => e.IdNaMeta == s.IdNaMeta), ct).ConfigureAwait(false)
            : null;
        if (envio is null && !string.IsNullOrWhiteSpace(s.ChaveDoNegocio))
        {
            envio = await dados.PrimeiroAsync(dados.Consultar<CDML.Dominio.Crm.EnvioDeWhatsAppDoCrm>().Where(e => e.ChaveDeIdempotencia == s.ChaveDoNegocio), ct).ConfigureAwait(false);
        }

        if (envio is null || !envio.AplicarStatus(s.Status, s.Quando, s.IdNaMeta, s.Motivo))
        {
            dados.Descartar();
            return false;
        }

        if (envio.Situacao == CDML.Dominio.Crm.SituacaoDoEnvioDoCrm.Falhou)
        {
            dados.Adicionar(RegistroDeAuditoria.Novo("crm.status.failed", nameof(CDML.Dominio.Crm.EnvioDeWhatsAppDoCrm), envio.Id,
                $"WhatsApp do CRM para {envio.ParaMascarado}: falhou", envio.Motivo, Autor.Sistema, relogio.Agora));
        }

        try
        {
            await dados.SalvarAsync(ct).ConfigureAwait(false);
            return true;
        }
        catch (GravacaoConcorrenteException)
        {
            dados.Descartar();
            return false;
        }
    }

    private async Task<MensagemRecebidaDoWhatsApp?> RegistrarSaidaAsync(RecebidaDoWhatsApp r, MensagemDeWhatsApp? respondida, CancellationToken ct)
    {
        var numero = TelefoneCelular.Normalizar(r.De);
        var candidatos = numero is null ? [] : await dados.ListarAsync(dados.Consultar<Contraparte>().Where(c => c.Telefone != null), ct).ConfigureAwait(false);
        var donos = candidatos.Where(c => TelefoneCelular.Normalizar(c.Telefone) == numero).ToList();
        foreach (var c in donos.Where(c => c.Consentimento.WhatsApp))
        {
            var antes = c.Consentimento;
            c.DefinirConsentimento(ConsentimentoDeComunicacao.Registrar(antes.Email, false, antes.Sms,
                antes.Email || antes.Sms ? "Pediu para parar pelo WhatsApp" : null, PeloPaciente, relogio.Agora));
            dados.Adicionar(RegistroDeAuditoria.Novo("whatsapp.saida", nameof(Contraparte), c.Id,
                $"{TelefoneCelular.Mascarar(r.De)} pediu para parar de receber pelo WhatsApp: consentimento retirado", r.Texto, PeloPaciente, relogio.Agora));
        }

        const string efeito = "Pediu para parar de receber: o WhatsApp deste número foi desligado (nada mais sai até o paciente autorizar de novo).";
        var recebida = MensagemRecebidaDoWhatsApp.Registrar(r.IdNaMeta, r.De, r.Tipo, r.Texto, r.Quando, respondida, respondida?.PacienteId ?? donos.FirstOrDefault()?.Id,
            RespostaDoPaciente.Nenhuma, efeito, false);
        dados.Adicionar(recebida);
        try
        {
            await dados.SalvarAsync(ct).ConfigureAwait(false);
            return recebida;
        }
        catch (RegistroRepetidoException)
        {
            dados.Descartar();
            return null;
        }
    }

    /// <summary>A intenção pelo botão que o paciente tocou nos modelos do CRM (os botões do cadastro do modelo).</summary>
    public static CDML.Dominio.Crm.IntencaoDaResposta IntencaoDoCrm(string? texto)
    {
        var t = (texto ?? string.Empty).Trim().ToLowerInvariant();
        return t switch
        {
            _ when t.StartsWith("confirm", StringComparison.Ordinal) || t is "sim" or "ok" => CDML.Dominio.Crm.IntencaoDaResposta.Confirmou,
            _ when t.Contains("remarc", StringComparison.Ordinal) || t.Contains("outro hor", StringComparison.Ordinal) => CDML.Dominio.Crm.IntencaoDaResposta.Remarcar,
            _ when t.Contains("cancel", StringComparison.Ordinal) || t.Contains("não vou", StringComparison.Ordinal) => CDML.Dominio.Crm.IntencaoDaResposta.Cancelar,
            _ => CDML.Dominio.Crm.IntencaoDaResposta.Outra,
        };
    }

    private async Task<MensagemRecebidaDoWhatsApp?> ReceberDoCrmAsync(RecebidaDoWhatsApp r, CDML.Dominio.Crm.EnvioDeWhatsAppDoCrm envio, CancellationToken ct)
    {
        var intencao = IntencaoDoCrm(r.Texto);
        envio.RegistrarResposta(intencao, r.Texto, r.Quando);
        var efeito = intencao switch
        {
            CDML.Dominio.Crm.IntencaoDaResposta.Confirmou => "Confirmou pelo CRM.",
            CDML.Dominio.Crm.IntencaoDaResposta.Remarcar => "Pediu para remarcar pelo CRM. O horário continua marcado até a recepção agir.",
            CDML.Dominio.Crm.IntencaoDaResposta.Cancelar => "Pediu para cancelar pelo CRM. O horário continua marcado até a recepção agir.",
            _ => "Respondeu ao CRM: leia e ligue de volta se precisar.",
        };
        var pedeAcao = intencao != CDML.Dominio.Crm.IntencaoDaResposta.Confirmou;
        var recebida = MensagemRecebidaDoWhatsApp.Registrar(r.IdNaMeta, r.De, r.Tipo, r.Texto, r.Quando, null, envio.PacienteId, RespostaDoPaciente.Nenhuma, efeito, pedeAcao);
        dados.Adicionar(recebida);
        dados.Adicionar(RegistroDeAuditoria.Novo("crm.resposta", nameof(CDML.Dominio.Crm.EnvioDeWhatsAppDoCrm), envio.Id,
            $"Resposta de {TelefoneCelular.Mascarar(r.De)} ao WhatsApp do CRM: {efeito}", null, PeloPaciente, relogio.Agora));
        try
        {
            await dados.SalvarAsync(ct).ConfigureAwait(false);
        }
        catch (RegistroRepetidoException)
        {
            dados.Descartar();
            return null;
        }

        // A resposta vai ao núcleo do CRM (confirma na agenda; remarcar/cancelar viram tarefa da recepção). Sem horário, fica só aqui.
        if (crm is not null && envio.AgendamentoId is { } agendamentoId)
        {
            var resposta = intencao switch
            {
                CDML.Dominio.Crm.IntencaoDaResposta.Confirmou => CDML.Aplicacao.Crm.RespostaDaConfirmacao.Confirmou,
                CDML.Dominio.Crm.IntencaoDaResposta.Remarcar => CDML.Aplicacao.Crm.RespostaDaConfirmacao.QuerRemarcar,
                CDML.Dominio.Crm.IntencaoDaResposta.Cancelar => CDML.Aplicacao.Crm.RespostaDaConfirmacao.QuerCancelar,
                _ => (CDML.Aplicacao.Crm.RespostaDaConfirmacao?)null,
            };
            if (resposta is { } rr)
            {
                await crm.RegistrarRespostaDaConfirmacaoAsync(agendamentoId, rr, "whatsapp", ct).ConfigureAwait(false);
            }
        }

        return recebida;
    }

    private async Task<MensagemDeWhatsApp?> AcharAsync(string? idNaMeta, string? chave, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(idNaMeta))
        {
            var pelaMeta = await dados.PrimeiroAsync(dados.Consultar<MensagemDeWhatsApp>().Where(m => m.IdNaMeta == idNaMeta), ct).ConfigureAwait(false);
            if (pelaMeta is not null)
            {
                return pelaMeta;
            }
        }

        return string.IsNullOrWhiteSpace(chave)
            ? null
            : await dados.PrimeiroAsync(dados.Consultar<MensagemDeWhatsApp>().Where(m => m.ChaveDeIdempotencia == chave), ct).ConfigureAwait(false);
    }

    /// <summary>Registra a mensagem do paciente e faz o que ela pede. Nulo: já recebida antes (reentrega da Meta).</summary>
    private async Task<MensagemRecebidaDoWhatsApp?> ReceberAsync(RecebidaDoWhatsApp r, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.IdNaMeta) ||
            await dados.ExisteAsync(dados.Ler<MensagemRecebidaDoWhatsApp>().Where(x => x.IdNaMeta == r.IdNaMeta), ct).ConfigureAwait(false))
        {
            return null;
        }

        var respondida = string.IsNullOrWhiteSpace(r.EmRespostaA) ? null
            : await dados.PrimeiroAsync(dados.Consultar<MensagemDeWhatsApp>().Where(m => m.IdNaMeta == r.EmRespostaA), ct).ConfigureAwait(false);
        // Regra da Meta (saída, opt-out): "PARAR"/"SAIR" escrito pelo paciente tira o consentimento de WhatsApp na hora, sozinho,
        // com trilha. O botão "Parar de receber" do convite da retenção segue o caminho dele (para só os convites, não a confirmação).
        if (respondida is null && CDML.Aplicacao.Crm.ServicoDoWhatsAppDoCrm.PedeParaSair(r.Texto))
        {
            return await RegistrarSaidaAsync(r, respondida, ct).ConfigureAwait(false);
        }

        if (respondida is null && !string.IsNullOrWhiteSpace(r.EmRespostaA)
            && await dados.PrimeiroAsync(dados.Consultar<CDML.Dominio.Crm.EnvioDeWhatsAppDoCrm>().Where(e => e.IdNaMeta == r.EmRespostaA), ct).ConfigureAwait(false) is { } doCrm)
        {
            return await ReceberDoCrmAsync(r, doCrm, ct).ConfigureAwait(false);
        }
        var agora = relogio.Agora;
        var interpretacao = r.Tipo == TipoDaMensagemRecebida.Botao && respondida is not null
            ? ModelosDoWhatsApp.Interpretar(respondida.Finalidade, r.Texto)
            : RespostaDoPaciente.Nenhuma;

        string efeito;
        var pedeAcao = true;
        Guid? pacienteId = respondida?.PacienteId;
        if (respondida?.Finalidade == FinalidadeDaMensagem.Teste)
        {
            efeito = "Resposta à mensagem de teste: nada a fazer.";
            pedeAcao = false;
        }
        else if (interpretacao == RespostaDoPaciente.Nenhuma)
        {
            pacienteId ??= await PacientePeloTelefoneAsync(r.De, ct).ConfigureAwait(false);
            efeito = pacienteId is null
                ? "Mensagem de um número que não está no cadastro: leia e, se precisar, ligue de volta."
                : "Mensagem do paciente: leia e ligue de volta se precisar (o sistema não responde pelo WhatsApp).";
        }
        else if (respondida!.Finalidade == FinalidadeDaMensagem.ConviteDeRetencao)
        {
            // O convite de retenção: a resposta vai para o convite; "Parar de receber" tira o paciente de todas as regras na hora.
            respondida.RegistrarResposta(interpretacao, r.Quando);
            (efeito, pedeAcao) = await ResponderAoConviteAsync(respondida, interpretacao, r.Quando, agora, ct).ConfigureAwait(false);
        }
        else if (respondida.Resposta != RespostaDoPaciente.Nenhuma && respondida.Resposta != interpretacao)
        {
            // Confirmou e depois pediu para cancelar (ou o contrário): vale o pedido mais novo, para a secretária decidir.
            efeito = $"Mudou a resposta (antes: {Rotulo(respondida.Resposta)}; agora: {Rotulo(interpretacao)})."
                + (interpretacao is RespostaDoPaciente.PediuRemarcar or RespostaDoPaciente.PediuCancelar
                    ? " O horário continua marcado até a recepção agir." : " Fale com o paciente.");
        }
        else if (respondida.Resposta == interpretacao)
        {
            efeito = $"Tocou de novo em \"{r.Texto}\": nada muda.";
            pedeAcao = false;
        }
        else
        {
            respondida.RegistrarResposta(interpretacao, r.Quando);
            (efeito, pedeAcao) = interpretacao switch
            {
                RespostaDoPaciente.Confirmou => await ConfirmarAsync(respondida, agora, ct).ConfigureAwait(false),
                RespostaDoPaciente.PediuRemarcar => ("Pediu para remarcar. O horário continua marcado até a recepção remarcar ou manter.", true),
                RespostaDoPaciente.PediuCancelar => ("Pediu para cancelar. O horário continua marcado até a recepção cancelar ou manter.", true),
                RespostaDoPaciente.AceitouVaga => ("Quer o horário oferecido: marque na agenda, se ainda estiver livre, e avise o paciente.", true),
                _ => ("Não pode no horário oferecido: ofereça ao próximo da lista de espera.", true),
            };
        }

        var recebida = MensagemRecebidaDoWhatsApp.Registrar(r.IdNaMeta, r.De, r.Tipo, r.Texto, r.Quando, respondida, pacienteId, interpretacao, efeito, pedeAcao);
        dados.Adicionar(recebida);
        dados.Adicionar(RegistroDeAuditoria.Novo("whatsapp.recebida", recebida.AgendamentoId is null ? nameof(MensagemRecebidaDoWhatsApp) : nameof(Agendamento),
            recebida.AgendamentoId ?? recebida.Id, $"Mensagem de {TelefoneCelular.Mascarar(r.De)} pelo WhatsApp: {efeito}", null, PeloPaciente, agora));
        try
        {
            await dados.SalvarAsync(ct).ConfigureAwait(false);
            return recebida;
        }
        catch (RegistroRepetidoException)
        {
            // Duas entregas do mesmo evento ao mesmo tempo: a outra gravou primeiro.
            dados.Descartar();
            return null;
        }
        catch (GravacaoConcorrenteException)
        {
            // A recepção mexeu no agendamento no mesmo instante: a Meta reentrega o evento e ele é refeito sobre o estado novo.
            dados.Descartar();
            throw;
        }
    }

    /// <summary>
    /// A resposta ao convite de retenção. "Quero agendar" vira pedido para a recepção (a Retenção mostra "Quer agendar" e
    /// o sino): ligar e marcar. "Agora não" não pede nada (a regra espera o intervalo). "Parar de receber" tira o paciente de
    /// todas as regras no mesmo salvamento, sem depender de ninguém (é direito do titular). Tocar de novo não muda nada.
    /// </summary>
    private async Task<(string Efeito, bool PedeAcao)> ResponderAoConviteAsync(MensagemDeWhatsApp m, RespostaDoPaciente resposta, DateTimeOffset quando,
        DateTimeOffset agora, CancellationToken ct)
    {
        var convite = await dados.PrimeiroAsync(dados.Consultar<ConviteDeRetencao>().Where(c => c.MensagemId == m.Id), ct).ConfigureAwait(false);
        var regra = convite is null ? null
            : await dados.PrimeiroAsync(dados.Ler<RegraDeRetencao>().Where(x => x.Id == convite.RegraId).Select(x => x.Nome), ct).ConfigureAwait(false);
        var daRegra = regra is null ? string.Empty : $" (convite \"{regra}\")";
        var noConvite = resposta switch
        {
            RespostaDoPaciente.QuerAgendar => RespostaAoConvite.QuerAgendar,
            RespostaDoPaciente.AgoraNao => RespostaAoConvite.AgoraNao,
            _ => RespostaAoConvite.PararDeReceber,
        };
        var mudou = convite?.RegistrarResposta(noConvite, quando) ?? true;
        if (resposta == RespostaDoPaciente.PararDeReceber)
        {
            if (m.PacienteId is not { } paciente)
            {
                return ("Pediu para parar de receber, mas o paciente não foi encontrado: tire-o da retenção pela tela.", true);
            }

            var preferencia = await dados.PrimeiroAsync(dados.Consultar<PreferenciaDeRetencao>().Where(p => p.Id == paciente), ct).ConfigureAwait(false);
            if (preferencia is null)
            {
                preferencia = PreferenciaDeRetencao.Nova(paciente);
                dados.Adicionar(preferencia);
            }

            if (preferencia.NaoReceberMais(MotivoDeNaoReceber.PediuPeloWhatsApp, null, PeloPaciente, agora))
            {
                dados.Adicionar(RegistroDeAuditoria.Novo("retencao.nao-receber", nameof(PreferenciaDeRetencao), paciente,
                    $"O paciente pediu pelo WhatsApp para não receber mais convites{daRegra}: saiu de todas as regras de retenção", null, PeloPaciente, agora));
            }

            return ("Pediu para não receber mais convites: saiu de todas as regras de retenção. Nada a fazer.", false);
        }

        if (!mudou)
        {
            return ($"Tocou de novo em \"{(resposta == RespostaDoPaciente.QuerAgendar ? ModelosDoWhatsApp.BotaoQueroAgendar : ModelosDoWhatsApp.BotaoAgoraNao)}\": nada muda.", false);
        }

        return resposta == RespostaDoPaciente.QuerAgendar
            ? ($"Quer agendar{daRegra}: ligue para o paciente e marque o horário.", true)
            : ($"Agora não{daRegra}: a regra espera o intervalo para convidar de novo. Nada a fazer.", false);
    }

    private async Task<(string Efeito, bool PedeAcao)> ConfirmarAsync(MensagemDeWhatsApp m, DateTimeOffset agora, CancellationToken ct)
    {
        var a = m.AgendamentoId is { } id
            ? await dados.PrimeiroAsync(dados.Consultar<Agendamento>().Where(x => x.Id == id), ct).ConfigureAwait(false)
            : null;
        if (a is null)
        {
            return ("Confirmou, mas o horário não foi encontrado: fale com o paciente.", true);
        }

        var mesmoHorario = a.Data == m.DataDoHorario && a.Inicio == m.HoraDoHorario;
        if (mesmoHorario && a.Situacao == SituacaoDoAgendamento.Agendado)
        {
            a.Confirmar(PeloPaciente, agora);
            dados.Adicionar(RegistroDeAuditoria.Novo("agenda.confirmado", nameof(Agendamento), a.Id,
                $"Presença confirmada pelo paciente, por WhatsApp, para {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}", null, PeloPaciente, agora));
            return ("Horário confirmado pelo paciente.", false);
        }

        if (mesmoHorario && a.Situacao == SituacaoDoAgendamento.Confirmado)
        {
            return ("Confirmou; o horário já estava confirmado.", false);
        }

        return (a.Situacao == SituacaoDoAgendamento.Cancelado
            ? "Confirmou um horário que já foi cancelado: avise o paciente."
            : !mesmoHorario
                ? $"Confirmou o horário antigo ({m.DataDoHorario:dd/MM} às {m.HoraDoHorario:HH\\:mm}); o horário mudou: confirme o novo com o paciente."
                : $"Confirmou, mas o horário está \"{Agendamento.Rotulo(a.Situacao).ToLowerInvariant()}\": confira.", true);
    }

    /// <summary>O paciente pelo celular de quem mandou (texto livre sem contexto). Só quando um paciente só tem aquele número.</summary>
    private async Task<Guid?> PacientePeloTelefoneAsync(string de, CancellationToken ct)
    {
        var numero = TelefoneCelular.Normalizar(de);
        if (numero is null)
        {
            return null;
        }

        var final = numero[^8..];
        var candidatos = await dados.ListarAsync(dados.Ler<Contraparte>()
            .Where(c => c.Tipo == TipoDeContraparte.Paciente && c.Telefone != null && c.Telefone.Replace("-", "").Replace(" ", "").Contains(final))
            .Select(c => new { c.Id, c.Telefone }), ct).ConfigureAwait(false);
        var achados = candidatos.Where(c => TelefoneCelular.Normalizar(c.Telefone) == numero).Select(c => c.Id).Distinct().ToList();
        return achados.Count == 1 ? achados[0] : null;
    }

    private static string Rotulo(RespostaDoPaciente r) => r switch
    {
        RespostaDoPaciente.Confirmou => "confirmou",
        RespostaDoPaciente.PediuRemarcar => "pediu para remarcar",
        RespostaDoPaciente.PediuCancelar => "pediu para cancelar",
        RespostaDoPaciente.AceitouVaga => "quer o horário",
        RespostaDoPaciente.RecusouVaga => "não pode",
        RespostaDoPaciente.QuerAgendar => "quer agendar",
        RespostaDoPaciente.AgoraNao => "agora não",
        RespostaDoPaciente.PararDeReceber => "parar de receber",
        _ => "nenhuma",
    };
}
