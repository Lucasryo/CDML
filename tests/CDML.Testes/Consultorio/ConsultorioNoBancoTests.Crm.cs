using CDML.Aplicacao.Crm;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Crm;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// O núcleo do CRM (dono, 21/11/2026) no banco de verdade: a agenda entra sozinha na linha do tempo (uma vez só) e anda a etapa;
/// a confirmação sai pela porta simulada e a resposta confirma na agenda; o lead (sem paciente) e o funil configurável. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static IServicoDoCrm Crm(Cenario c) => c.A.Servico<IServicoDoCrm>();

    [FatoComBanco]
    public async Task A_agenda_entra_no_crm_uma_vez_e_anda_a_etapa()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ChegouAsync(c, 14);
        Recepcao(c);

        var primeira = await Crm(c).SincronizarAsync([c.Paciente]);
        primeira.Sucesso.Should().BeTrue(primeira.Mensagem);
        primeira.Valor.Should().BeGreaterThanOrEqualTo(2, "marcou e chegou");
        (await Crm(c).SincronizarAsync([c.Paciente])).Valor.Should().Be(0, "relida, a agenda não duplica a linha do tempo");

        var d = (await Crm(c).DoPacienteAsync(c.Paciente))!;
        d.Contato.Etapa.Should().Be("Compareceu", "chegou depois de marcar: o fato mais novo anda a etapa");
        d.Linha.Select(i => i.Tipo).Should().Contain([TipoDeInteracao.ConsultaMarcada, TipoDeInteracao.Compareceu])
            .And.NotContain(TipoDeInteracao.MudancaDeEtapa, "relacionamento, não funil: a etapa não aparece na linha do tempo");
        d.Contato.Origem.Should().Be("Agenda");
        (await a.Banco().Set<ContatoDoCrm>().CountAsync(x => x.PacienteId == c.Paciente)).Should().Be(1);
    }

    [FatoComBanco]
    public async Task A_confirmacao_sai_simulada_e_a_resposta_confirma_na_agenda()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ChegouAsync(c, 14);
        Recepcao(c);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var ag = marcado.Valor!.AgendamentoId;

        // Regras da Meta e LGPD: sem consentimento para WhatsApp, nada sai (a mesma regra da confirmação automática). O consentimento
        // entra pelo cadastro, como na clínica, com a origem.
        var cadastros = a.Servico<CDML.Aplicacao.Cadastros.IServicoDeContrapartes>();
        a.Usuario.EntrarComoGestor();
        (await cadastros.RegistrarConsentimentoAsync(c.Paciente, new CDML.Aplicacao.Cadastros.ConsentimentoInformado(false, false, false, "balcão"))).Sucesso.Should().BeTrue();
        Recepcao(c);
        (await Crm(c).PedirConfirmacaoAsync(ag)).Mensagem.Should().StartWith("Sem consentimento para WhatsApp");
        a.Usuario.EntrarComoGestor();
        var consentiu = await cadastros.RegistrarConsentimentoAsync(c.Paciente, new CDML.Aplicacao.Cadastros.ConsentimentoInformado(false, true, false, "balcão"));
        consentiu.Sucesso.Should().BeTrue(consentiu.Mensagem);
        Recepcao(c);

        var pedido = await Crm(c).PedirConfirmacaoAsync(ag);
        pedido.Sucesso.Should().BeTrue(pedido.Mensagem);
        (pedido.Valor!.Simulado, pedido.Valor.Desfecho).Should().Be((true, CDML.Aplicacao.Portas.DesfechoExterno.Sucesso), "sem chave, nada sai de verdade");
        (await Crm(c).PedirConfirmacaoAsync(ag)).Mensagem.Should().Contain("já foi pedida", "não se pede duas vezes sem resposta");

        // A resposta chega pelo webhook do WhatsApp (Financeiro CDML), sem pessoa logada, pela porta IRegistroDaRespostaDoCrm.
        a.Usuario.Entrar("Webhook", [], Guid.NewGuid());
        await a.Servico<IRegistroDaRespostaDoCrm>().RegistrarRespostaDaConfirmacaoAsync(ag, RespostaDaConfirmacao.Confirmou, "whatsapp");
        Recepcao(c);
        (await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == ag)).Situacao.Should().Be(SituacaoDoAgendamento.Confirmado, "a resposta pelo WhatsApp confirma NA agenda");
        var d = (await Crm(c).DoPacienteAsync(c.Paciente))!;
        d.Linha.Should().Contain(i => i.Tipo == TipoDeInteracao.PedidoDeConfirmacao && i.Envio!.StartsWith("Simulado", StringComparison.Ordinal));
        d.Linha.Should().Contain(i => i.Tipo == TipoDeInteracao.RespostaDaConfirmacao && i.Texto.Contains("pelo WhatsApp", StringComparison.Ordinal));
        d.Linha.Count(i => i.Tipo == TipoDeInteracao.Confirmou).Should().Be(1, "a sincronização não repete a confirmação que a resposta já registrou");
        d.Contato.Etapa.Should().Be("Agendado", "a consulta nova (marcada depois da chegada) anda a etapa para Agendado");
    }

    [FatoComBanco]
    public async Task O_lead_confere_tudo_de_uma_vez_e_o_funil_se_configura()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);

        var ruim = await Crm(c).CriarContatoAsync(new DadosDoContato(" ", "123", "sem-arroba", null, null, null));
        ruim.Erros.Select(e => e.Campo).Should().BeEquivalentTo(["nome", "telefone", "email"]);
        var lead = await Crm(c).CriarContatoAsync(new DadosDoContato("Helena Exemplo", "(21) 99999-0000", null, "Instagram", null, ["cardiologia", "Cardiologia"]));
        lead.Sucesso.Should().BeTrue(lead.Mensagem);
        var d = (await Crm(c).ContatoAsync(lead.Valor))!;
        (d.Contato.Etapa, d.Contato.Telefone, d.Contato.Etiquetas.Count).Should().Be(("Novo", "21999990000", 1));

        (await Crm(c).RegistrarAsync(lead.Valor, TipoDeInteracao.Ligacao, "Ligou pedindo valores.")).Sucesso.Should().BeTrue();
        (await Crm(c).ContatoAsync(lead.Valor))!.Contato.Etapa.Should().Be("Contatado", "ligação a quem está em Novo anda para Contatado");

        var nova = await Crm(c).CriarEtapaAsync("Orçamento enviado");
        nova.Sucesso.Should().BeTrue(nova.Mensagem);
        var painel = await Crm(c).PainelAsync();
        painel.Etapas.Select(e => e.Nome).Should().Equal("Novo", "Contatado", "Agendado", "Compareceu", "Retorno", "Orçamento enviado", "Perdido");
        (await Crm(c).MoverAsync(lead.Valor, nova.Valor)).Sucesso.Should().BeTrue();
        (await Crm(c).AtivarEtapaAsync(nova.Valor, false)).Sucesso.Should().BeTrue();
        (await Crm(c).MoverAsync(lead.Valor, painel.Etapas[0].Id)).Sucesso.Should().BeTrue();
        (await Crm(c).MoverAsync(lead.Valor, nova.Valor)).Mensagem.Should().Contain("desligada");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao.StartsWith("crm."))).Should().BeGreaterThan(3);
    }

    [FatoComBanco]
    public async Task Quem_so_ve_a_recepcao_le_o_crm_mas_nao_opera()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ChegouAsync(c, 14);
        a.Usuario.Entrar("Leitora Exemplo", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
        (await Crm(c).PainelAsync()).Should().NotBeNull();
        (await Crm(c).CriarContatoAsync(new DadosDoContato("Helena Exemplo", "(21) 99999-0000", null, null, null, null))).Sucesso.Should().BeFalse();
        (await a.Banco().Set<ContatoDoCrm>().CountAsync()).Should().Be(0, "quem só lê não cria nem sincroniza");
    }
}
