using CDML.Aplicacao.Crm;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Integracoes;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Crm;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Crm;

/// <summary>O modelo do CRM: variáveis de uma lista fechada (sem dado de saúde), nome igual ao da Meta, preenchimento sem branco.</summary>
public class ModeloDoCrmTests
{
    private static readonly Autor Joana = new(null, "Joana Exemplo");

    [Fact]
    public void Preenche_as_variaveis_e_recusa_a_que_falta()
    {
        var m = ModeloDeWhatsAppDoCrm.Criar("crm_confirmacao", "pt_BR", CategoriaDoModeloDoCrm.Utilidade, FinalidadeDoModeloDoCrm.ConfirmacaoDeConsulta,
            "Olá, {{primeiro_nome}}! Consulta em {{data}} às {{ hora }}.", "Confirmo|Preciso remarcar", Joana, DateTimeOffset.UnixEpoch);
        m.Variaveis.Should().Equal("primeiro_nome", "data", "hora");
        m.ListaDeBotoes.Should().Equal("Confirmo", "Preciso remarcar");
        m.Preencher(new Dictionary<string, string> { ["primeiro_nome"] = "Ana", ["data"] = "24/11/2026", ["hora"] = "09:30" })
            .Should().Be("Olá, Ana! Consulta em 24/11/2026 às 09:30.");
        var falta = () => m.Preencher(new Dictionary<string, string> { ["primeiro_nome"] = "Ana", ["data"] = " " });
        falta.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "variaveis" && e.Message.Contains("data") && e.Message.Contains("hora"));
    }

    [Theory]
    [InlineData("Confirmação", "Olá", "nome")]
    [InlineData("crm_ok", "Seu exame de {{exame}}", "corpo")]
    [InlineData("crm_ok", "", "corpo")]
    public void Recusa_nome_fora_da_regra_da_Meta_e_variavel_que_o_sistema_nao_preenche(string nome, string corpo, string campo)
    {
        var criar = () => ModeloDeWhatsAppDoCrm.Criar(nome, "pt_BR", CategoriaDoModeloDoCrm.Utilidade, FinalidadeDoModeloDoCrm.Outro, corpo, null, Joana, DateTimeOffset.UnixEpoch);
        criar.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be(campo);
    }

    [Fact]
    public void Situacao_do_envio_so_anda_para_a_frente_e_reenvio_so_do_que_falhou_ou_ficou_incerto()
    {
        var m = ModeloDeWhatsAppDoCrm.Criar("crm_ok", "pt_BR", CategoriaDoModeloDoCrm.Utilidade, FinalidadeDoModeloDoCrm.Outro, "Olá, {{primeiro_nome}}", null, Joana, DateTimeOffset.UnixEpoch);
        var e = EnvioDeWhatsAppDoCrm.Enfileirar("crm:teste:1", m, "5511900000001", null, null, "{}", "Olá, Ana", Joana, DateTimeOffset.UnixEpoch);
        e.MarcarEnviado("wamid.X", DateTimeOffset.UnixEpoch);
        e.AplicarStatus("read", DateTimeOffset.UnixEpoch.AddMinutes(2), null, null).Should().BeTrue();
        e.AplicarStatus("delivered", DateTimeOffset.UnixEpoch.AddMinutes(1), null, null).Should().BeFalse("o entregue atrasado não volta o lido");
        e.Situacao.Should().Be(SituacaoDoEnvioDoCrm.Lido);
        var reenviar = () => e.PrepararReenvio("o paciente pediu");
        reenviar.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("envio", "o que saiu não se manda de novo");

        var incerto = EnvioDeWhatsAppDoCrm.Enfileirar("crm:teste:2", m, "5511900000001", null, null, "{}", "Olá, Ana", Joana, DateTimeOffset.UnixEpoch);
        incerto.MarcarIncerto("A Meta não respondeu.");
        ((Action)(() => incerto.PrepararReenvio(" "))).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        incerto.PrepararReenvio("O paciente disse que não recebeu");
        incerto.Situacao.Should().Be(SituacaoDoEnvioDoCrm.Enfileirado);
    }

    [Theory]
    [InlineData("Confirmo", IntencaoDaResposta.Confirmou)]
    [InlineData("Preciso remarcar", IntencaoDaResposta.Remarcar)]
    [InlineData("Preciso cancelar", IntencaoDaResposta.Cancelar)]
    [InlineData("Qual o endereço?", IntencaoDaResposta.Outra)]
    public void A_resposta_do_paciente_vira_intencao(string texto, IntencaoDaResposta esperada) =>
        ProcessadorDoWebhookDoWhatsApp.IntencaoDoCrm(texto).Should().Be(esperada);
}

/// <summary>
/// A fila de saída do CRM sobre um PostgreSQL de verdade (dados fictícios). O envio real é um falso: nenhum teste vai à rede.
/// </summary>
public class CrmWhatsAppNoBancoTests
{
    private sealed class EnvioFalso(bool real, DesfechoExterno desfecho = DesfechoExterno.Sucesso) : IEnvioDeTemplateDoWhatsApp
    {
        public List<TemplateDoWhatsApp> Chamadas { get; } = [];

        public bool Real => real;

        public IReadOnlyList<string> Pendencias => real ? [] : ["Falta configurar a API (teste)."];

        public Task<RespostaDoWhatsApp> EnviarAsync(TemplateDoWhatsApp modelo, CancellationToken ct = default)
        {
            Chamadas.Add(modelo);
            return Task.FromResult(desfecho switch
            {
                DesfechoExterno.Sucesso => new RespostaDoWhatsApp(DesfechoExterno.Sucesso, $"wamid.TESTE{Chamadas.Count}", null),
                DesfechoExterno.Recusado => new RespostaDoWhatsApp(DesfechoExterno.Recusado, null, "Número sem WhatsApp (teste)."),
                _ => new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null, "Sem conexão com a Meta (teste)."),
            });
        }
    }

    private sealed class RecursosFalsos(bool ligado) : CDML.Aplicacao.Recursos.IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(ligado);
        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => Task.FromResult(ligado);
        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
    }

    private sealed class RespostasCapturadas : IRegistroDaRespostaDoCrm
    {
        public List<(Guid AgendamentoId, RespostaDaConfirmacao Resposta, string Origem)> Recebidas { get; } = [];

        public Task RegistrarRespostaDaConfirmacaoAsync(Guid agendamentoId, RespostaDaConfirmacao resposta, string origem, CancellationToken ct = default)
        {
            Recebidas.Add((agendamentoId, resposta, origem));
            return Task.CompletedTask;
        }
    }

    private static readonly Dictionary<string, string> Variaveis = new()
    {
        ["primeiro_nome"] = "Ana", ["clinica"] = "Clínica Exemplo", ["profissional"] = "Dra. Exemplo", ["data"] = "24/11/2026", ["hora"] = "09:30",
    };

    private static ServicoDoWhatsAppDoCrm Servico(AmbienteComBanco a, IEnvioDeTemplateDoWhatsApp envio, bool recursoLigado = true) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, envio, new RecursosFalsos(recursoLigado));

    private static async Task<AmbienteComBanco> ComModelosAsync(IEnvioDeTemplateDoWhatsApp envio)
    {
        var a = await AmbienteComBanco.CriarAsync();
        Gestora(a);
        var criados = await Servico(a, envio).CriarModelosSugeridosAsync();
        criados.Valor.Should().Be(2, "confirmação e lembrete");
        (await Servico(a, envio).CriarModelosSugeridosAsync()).Valor.Should().Be(0, "não duplica");
        return a;
    }

    /// <summary>A gestora fictícia: agenda (enfileira a confirmação) e configura as integrações (modelos e reenvio).</summary>
    private static void Gestora(AmbienteComBanco a) =>
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Agendar, PermissoesDasIntegracoes.Configurar]);

    private static readonly Guid Agendamento = Guid.Parse("0f0e0d0c-0b0a-4909-8807-060504030201");

    private static MensagemDoCrm Pedido(string chave) =>
        new(Guid.NewGuid(), null, Agendamento, "(11) 90000-0101", ModeloDoCrm.ConfirmacaoDeConsulta, Variaveis, chave);

    [FatoComBanco]
    public async Task Sem_a_API_configurada_o_envio_fica_simulado_e_nada_vai_a_rede()
    {
        var envio = new EnvioFalso(real: false);
        await using var a = await ComModelosAsync(envio);
        var s = Servico(a, envio);
        s.Simulado.Should().BeTrue();
        var r = await s.EnviarAsync(Pedido("crm:confirmacao:simulado"));
        (r.Desfecho, r.Simulado, r.IdExterno).Should().Be((DesfechoExterno.Sucesso, true, (string?)null));
        var e = (await s.SituacaoAsync("crm:confirmacao:simulado"))!;
        (e.Situacao, e.Simulado, e.AgendamentoId).Should().Be((SituacaoDoEnvioDoCrm.Enviado, true, (Guid?)Agendamento));
        e.Texto.Should().StartWith("Olá, Ana! Sua consulta na Clínica Exemplo com Dra. Exemplo está marcada para 24/11/2026, às 09:30.");
        envio.Chamadas.Should().BeEmpty("sem a API configurada, nada sai");
        (await s.ModoAsync()).Should().Match<ModoDoCrm>(m => m.Simulado && !m.ApiConfigurada && m.Pendencias.Count > 0);
    }

    [FatoComBanco]
    public async Task Com_o_recurso_desligado_fica_simulado_mesmo_com_a_API_configurada()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio);
        (await Servico(a, envio, recursoLigado: false).EnviarAsync(Pedido("crm:confirmacao:desligado"))).Simulado.Should().BeTrue();
        envio.Chamadas.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task A_mesma_chave_e_o_mesmo_envio_e_nunca_sai_duas_vezes()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio);
        var primeiro = await Servico(a, envio).EnviarAsync(Pedido("crm:confirmacao:repetida"));
        (primeiro.Desfecho, primeiro.Simulado, primeiro.IdExterno).Should().Be((DesfechoExterno.Sucesso, false, "wamid.TESTE1"));
        var segundo = await Servico(a, envio).EnviarAsync(Pedido("crm:confirmacao:repetida"));
        segundo.Should().Be(primeiro, "a mesma chave devolve o mesmo desfecho");
        envio.Chamadas.Should().ContainSingle("a mesma confirmação nunca sai duas vezes")
            .Which.Should().Match<TemplateDoWhatsApp>(t => t.Nome == "crm_confirmacao_de_consulta" && t.Idioma == "pt_BR" && t.Para == "5511900000101"
                && t.ChaveDeIdempotencia == "crm:confirmacao:repetida" && t.Valores.Count == 5);
        (await a.Banco().Set<EnvioDeWhatsAppDoCrm>().CountAsync(e => e.ChaveDeIdempotencia == "crm:confirmacao:repetida")).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Nao_sei_da_Meta_fica_incerto_sem_repetir_e_o_reenvio_e_manual_com_motivo()
    {
        var envio = new EnvioFalso(real: true, DesfechoExterno.NaoSeSabe);
        await using var a = await ComModelosAsync(envio);
        (await Servico(a, envio).EnviarAsync(Pedido("crm:confirmacao:incerta"))).Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        var e = (await Servico(a, envio).SituacaoAsync("crm:confirmacao:incerta"))!;
        (e.Situacao, e.Incerto).Should().Be((SituacaoDoEnvioDoCrm.Enfileirado, true));
        (await Servico(a, envio).EnviarAsync(Pedido("crm:confirmacao:incerta"))).Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        envio.Chamadas.Should().ContainSingle("um não sei nunca é repetido sozinho, nem com o mesmo pedido de novo");

        (await Servico(a, envio).ReenviarAsync(e.Id, "")).Campo.Should().Be("motivo");
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.Agendar]);
        (await Servico(a, envio).ReenviarAsync(e.Id, "O paciente não recebeu")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Gestora(a);
        var reenvio = await Servico(a, envio).ReenviarAsync(e.Id, "O paciente não recebeu");
        reenvio.Sucesso.Should().BeTrue(reenvio.Mensagem);
        envio.Chamadas.Should().HaveCount(2);
        (await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao == "crm.reenvio").Select(x => x.Motivo).SingleAsync()).Should().Be("O paciente não recebeu");
    }

    [FatoComBanco]
    public async Task Sem_modelo_cadastrado_o_simulado_segue_e_o_real_recusa()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        Gestora(a);
        var simulado = await Servico(a, new EnvioFalso(real: false)).EnviarAsync(Pedido("crm:sem-modelo:1"));
        (simulado.Desfecho, simulado.Simulado).Should().Be((DesfechoExterno.Sucesso, true), "sem a API, o fluxo do CRM segue em simulação");
        var real = await Servico(a, new EnvioFalso(real: true)).EnviarAsync(Pedido("crm:sem-modelo:2"));
        (real.Desfecho, real.Motivo).Should().Be((DesfechoExterno.Recusado, "Não há modelo ativo do WhatsApp para isto: cadastre em Integrações › Modelos do WhatsApp."));
        (await a.Banco().Set<EnvioDeWhatsAppDoCrm>().CountAsync()).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Recusa_sem_modelo_ativo_telefone_invalido_e_variavel_faltando()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio);
        var s = Servico(a, envio);
        (await s.EnviarAsync(Pedido("k1") with { Modelo = ModeloDoCrm.Reativacao })).Should().Match<EnvioDoCrm>(r => r.Desfecho == DesfechoExterno.Recusado && r.Motivo!.Contains("Modelos do WhatsApp"));
        (await s.EnviarAsync(Pedido("k2") with { Para = "123" })).Motivo.Should().Contain("celular");
        (await s.EnviarAsync(Pedido("k3") with { Variaveis = new Dictionary<string, string> { ["primeiro_nome"] = "Ana" } })).Motivo.Should().Contain("Falta preencher");
        (await a.Banco().Set<EnvioDeWhatsAppDoCrm>().CountAsync()).Should().Be(0, "nada pela metade");
    }

    [FatoComBanco]
    public async Task O_webhook_aplica_o_status_e_devolve_a_resposta_ao_CRM_uma_vez()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio);
        var r = await Servico(a, envio).EnviarAsync(Pedido("crm:confirmacao:webhook"));
        var idNaMeta = r.IdExterno!;
        var respostas = new RespostasCapturadas();
        var processador = new ProcessadorDoWebhookDoWhatsApp(a.Servico<IDadosDoFinanceiro>(), a.Relogio, respostas);

        var lote = new LoteDoWebhookDoWhatsApp(
            [new StatusDoWhatsApp(idNaMeta, "delivered", DateTimeOffset.Now, "crm:confirmacao:webhook", null)],
            [new RecebidaDoWhatsApp("wamid.RESPCRM1", "5511900000101", DateTimeOffset.Now, TipoDaMensagemRecebida.Botao, "Preciso remarcar", idNaMeta)]);
        await processador.ProcessarAsync(lote);
        await processador.ProcessarAsync(lote); // a Meta reentrega: nada muda

        var gravado = await a.Banco().Set<EnvioDeWhatsAppDoCrm>().SingleAsync(e => e.ChaveDeIdempotencia == "crm:confirmacao:webhook");
        (gravado.Situacao, gravado.Intencao, gravado.EntregueEm is not null).Should().Be((SituacaoDoEnvioDoCrm.Respondido, IntencaoDaResposta.Remarcar, true));
        respostas.Recebidas.Should().ContainSingle("a reentrega não chama o CRM de novo")
            .Which.Should().Be((Agendamento, RespostaDaConfirmacao.QuerRemarcar, "whatsapp"));
    }
}
