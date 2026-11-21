using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A confirmação "N horas antes" (dono, 21/11/2026: "24h antes, a clínica define quantas horas") e o "Avisar"/"Lembrar de novo"
/// da Rodada do dia: o mesmo modelo aprovado e a mesma entrega da confirmação automática; só com consentimento e celular; nunca
/// reenvia sozinho; um lembrete à mão no máximo (regras da Meta). Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public partial class WhatsAppNoBancoTests
{
    [FatoComBanco]
    public async Task Com_24_horas_antes_sai_quem_esta_a_menos_de_24_horas_e_so_uma_vez()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Master Exemplo", [CDML.Aplicacao.Integracoes.PermissoesDasIntegracoes.Configurar]);
        (await a.Servico<IServicoDoWhatsApp>().SalvarAsync(new DadosDoWhatsApp(true, new TimeOnly(10, 0), true, 24))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoWhatsApp>().SalvarAsync(new DadosDoWhatsApp(true, new TimeOnly(10, 0), true, 1))).Campo.Should().Be("horasDeAntecedencia");
        (await a.Servico<IServicoDoWhatsApp>().EstadoAsync()).HorasDeAntecedencia.Should().Be(24);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var perto = await MarcarAsync(c, c.ComWhatsApp, Sexta, 9);     // 23 h antes: sai
        var longe = await MarcarAsync(c, c.ComWhatsApp, Sexta, 11);    // 25 h antes: ainda não

        (await RodarAsync(c)).Enviadas.Should().Be(1);
        (await RodarAsync(c)).Enviadas.Should().Be(0, "nunca reenvia sozinho");
        (await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync()).AgendamentoId.Should().Be(perto);
        var dia = await a.Servico<IServicoDoWhatsApp>().ConfirmacoesAsync(Sexta);
        var vai = dia.Itens.Single(i => i.AgendamentoId == longe);
        vai.Estado.Should().Be(EstadoDaConfirmacao.VaiSair);
        vai.Previsto.Should().Contain("11:00 (24 h antes)");
    }

    [FatoComBanco]
    public async Task Avisar_a_mao_respeita_o_consentimento_e_da_um_lembrete_no_maximo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, c.ComWhatsApp, Sexta, 15);
        var semConsentimento = await MarcarAsync(c, c.SemConsentimento, Sexta, 16);
        var whats = a.Servico<IServicoDoWhatsApp>();

        (await whats.AvisarAgoraAsync(semConsentimento)).Valor!.Desfecho.Should().Be(DesfechoDaOferta.SemConsentimento);
        (await whats.AvisarAgoraAsync(ag)).Valor!.Desfecho.Should().Be(DesfechoDaOferta.Enviada, "o aviso");
        (await whats.AvisarAgoraAsync(ag)).Valor!.Frase.Should().Be("Lembrete enviado pelo WhatsApp.");
        (await whats.AvisarAgoraAsync(ag)).Mensagem.Should().Contain("já teve o aviso e o lembrete", "sem spam: um lembrete só");
        (await a.Banco().Set<MensagemDeWhatsApp>().CountAsync(m => m.AgendamentoId == ag)).Should().Be(2);
        (await RodarAsync(c)).Enviadas.Should().Be(0, "o automático vê que o horário já foi avisado");
        (await whats.ConfirmacoesAsync(Sexta)).Itens.Single(i => i.AgendamentoId == ag).Estado.Should().Be(EstadoDaConfirmacao.SemResposta,
            "o lembrete conta como mensagem do mesmo horário");
    }
    [FatoComBanco]
    public async Task Sem_consentimento_nada_sai_e_a_recepcao_registra_o_aceite_com_a_origem()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, c.SemConsentimento, Sexta, 15);
        var whats = a.Servico<IServicoDoWhatsApp>();

        (await whats.ConfirmacoesAsync(Sexta)).Itens.Single(i => i.AgendamentoId == ag).Estado.Should().Be(EstadoDaConfirmacao.SemConsentimento, "a Rodada mostra quem não consentiu");
        (await whats.AvisarAgoraAsync(ag)).Valor!.Desfecho.Should().Be(DesfechoDaOferta.SemConsentimento);
        (await a.Banco().Set<MensagemDeWhatsApp>().CountAsync()).Should().Be(0, "sem consentimento, nada sai");

        (await whats.RegistrarConsentimentoAsync(c.SemConsentimento, " ")).Campo.Should().Be("origem", "o aceite tem origem");
        (await whats.RegistrarConsentimentoAsync(c.SemConsentimento, "Disse na recepção")).Sucesso.Should().BeTrue();
        var pessoa = await a.Banco().Set<CDML.Dominio.Cadastros.Contraparte>().AsNoTracking().SingleAsync(x => x.Id == c.SemConsentimento);
        (pessoa.Consentimento.WhatsApp, pessoa.Consentimento.Origem).Should().Be((true, "Disse na recepção"));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "contraparte.consentimento" && r.Motivo == "Disse na recepção")).Should().Be(1);

        (await whats.ConfirmacoesAsync(Sexta)).Itens.Single(i => i.AgendamentoId == ag).Estado.Should().NotBe(EstadoDaConfirmacao.SemConsentimento);
        (await whats.AvisarAgoraAsync(ag)).Valor!.Desfecho.Should().Be(DesfechoDaOferta.Enviada, "com o aceite registrado, o aviso sai");
    }
}
