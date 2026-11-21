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

        public List<string> Textos { get; } = [];

        public Task<RespostaDoWhatsApp> EnviarTextoAsync(string para, string texto, string chaveDeIdempotencia, CancellationToken ct = default)
        {
            Textos.Add(texto);
            return Task.FromResult(new RespostaDoWhatsApp(DesfechoExterno.Sucesso, $"wamid.TEXTO{Textos.Count}", null));
        }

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

    private static readonly Dictionary<string, string> Variaveis = new()
    {
        ["primeiro_nome"] = "Ana", ["clinica"] = "Clínica Exemplo", ["profissional"] = "Dra. Exemplo", ["data"] = "24/11/2026", ["hora"] = "09:30",
    };

    private static ServicoDoWhatsAppDoCrm Servico(AmbienteComBanco a, IEnvioDeTemplateDoWhatsApp envio, bool recursoLigado = true) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, envio, new RecursosFalsos(recursoLigado));

    private static Guid _paciente;

    /// <summary>A paciente fictícia com celular e consentimento de WhatsApp (data e origem), como a Meta exige.</summary>
    private static async Task<Guid> PacienteComConsentimentoAsync(AmbienteComBanco a, bool consentiu = true)
    {
        var id = await a.ContraparteAsync("Ana Fictícia CRM");
        var banco = a.Banco();
        var c = await banco.Set<CDML.Dominio.Cadastros.Contraparte>().SingleAsync(x => x.Id == id);
        c.DefinirContato(null, "(11) 90000-0101", null);
        if (consentiu) c.DefinirConsentimento(CDML.Dominio.Cadastros.ConsentimentoDeComunicacao.Registrar(false, true, false, "Ficha assinada na recepção (teste)", new Autor(null, "Joana"), DateTimeOffset.UnixEpoch));
        await banco.SaveChangesAsync();
        return id;
    }

    private static async Task<AmbienteComBanco> ComModelosAsync(IEnvioDeTemplateDoWhatsApp envio, bool consentiu = true, bool aceitaConvites = true)
    {
        var a = await AmbienteComBanco.CriarAsync();
        Gestora(a);
        _paciente = await PacienteComConsentimentoAsync(a, consentiu);
        if (aceitaConvites)
        {
            var banco = a.Banco();
            var preferencia = PreferenciaDeRetencao.Nova(_paciente);
            preferencia.RegistrarAceite(true, "Ficha assinada na recepção (teste)", new Autor(null, "Joana"), DateTimeOffset.UnixEpoch);
            banco.Add(preferencia);
            await banco.SaveChangesAsync();
        }

        var criados = await Servico(a, envio).CriarModelosSugeridosAsync();
        criados.Valor.Should().Be(2, "convite de retorno e convite para voltar");
        (await Servico(a, envio).CriarModelosSugeridosAsync()).Valor.Should().Be(0, "não duplica");
        return a;
    }

    /// <summary>A gestora fictícia: agenda (enfileira a confirmação) e configura as integrações (modelos e reenvio).</summary>
    private static void Gestora(AmbienteComBanco a) =>
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.Agendar, PermissoesDasIntegracoes.Configurar]);

    private static readonly Guid Agendamento = Guid.Parse("0f0e0d0c-0b0a-4909-8807-060504030201");

    private static MensagemDoCrm Pedido(string chave) =>
        new(Guid.NewGuid(), _paciente, Agendamento, "(11) 90000-0101", ModeloDoCrm.Retorno, Variaveis, chave);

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
        e.Texto.Should().StartWith("Olá, Ana! Está na hora do seu retorno com Dra. Exemplo na Clínica Exemplo.");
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
            .Which.Should().Match<TemplateDoWhatsApp>(t => t.Nome == "crm_convite_de_retorno" && t.Idioma == "pt_BR" && t.Para == "5511900000101"
                && t.ChaveDeIdempotencia == "crm:confirmacao:repetida" && t.Valores.Count == 3);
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
        var voltar = (await s.ModelosAsync()).Single(m => m.Finalidade == FinalidadeDoModeloDoCrm.Reativacao);
        (await s.DefinirAtivoAsync(voltar.Id, false)).Sucesso.Should().BeTrue();
        (await s.EnviarAsync(Pedido("k1") with { Modelo = ModeloDoCrm.Reativacao })).Should().Match<EnvioDoCrm>(r => r.Desfecho == DesfechoExterno.Recusado && r.Motivo!.Contains("Modelos do WhatsApp"));
        (await s.EnviarAsync(Pedido("k2") with { Para = "123" })).Motivo.Should().Contain("celular");
        (await s.EnviarAsync(Pedido("k3") with { Variaveis = new Dictionary<string, string> { ["primeiro_nome"] = "Ana" } })).Motivo.Should().Contain("Falta preencher");
        (await a.Banco().Set<EnvioDeWhatsAppDoCrm>().CountAsync()).Should().Be(0, "nada pela metade");
    }

    [FatoComBanco]
    public async Task O_webhook_aplica_o_status_e_a_resposta_ao_CRM_fica_no_envio_sem_mexer_na_agenda()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio);
        var r = await Servico(a, envio).EnviarAsync(Pedido("crm:confirmacao:webhook"));
        var idNaMeta = r.IdExterno!;
        var processador = new ProcessadorDoWebhookDoWhatsApp(a.Servico<IDadosDoFinanceiro>(), a.Relogio);

        var lote = new LoteDoWebhookDoWhatsApp(
            [new StatusDoWhatsApp(idNaMeta, "delivered", DateTimeOffset.Now, "crm:confirmacao:webhook", null)],
            [new RecebidaDoWhatsApp("wamid.RESPCRM1", "5511900000101", DateTimeOffset.Now, TipoDaMensagemRecebida.Botao, "Preciso remarcar", idNaMeta)]);
        await processador.ProcessarAsync(lote);
        await processador.ProcessarAsync(lote); // a Meta reentrega: nada muda

        var gravado = await a.Banco().Set<EnvioDeWhatsAppDoCrm>().SingleAsync(e => e.ChaveDeIdempotencia == "crm:confirmacao:webhook");
        (gravado.Situacao, gravado.Intencao, gravado.EntregueEm is not null).Should().Be((SituacaoDoEnvioDoCrm.Respondido, IntencaoDaResposta.Remarcar, true));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "crm.resposta")).Should().Be(1, "a reentrega não registra de novo");
    }

    [FatoComBanco]
    public async Task A_confirmacao_da_consulta_nao_passa_pelo_CRM_uma_verdade_so()
    {
        var simulado = new EnvioFalso(real: false);
        await using var a = await ComModelosAsync(simulado);
        var pedido = Pedido("crm:confirmacao:agenda") with { Modelo = ModeloDoCrm.ConfirmacaoDeConsulta };
        (await Servico(a, simulado).EnviarAsync(pedido)).Should().Match<EnvioDoCrm>(r => r.Desfecho == DesfechoExterno.Sucesso && r.Simulado && r.Motivo == ServicoDoWhatsAppDoCrm.ConfirmacaoPelaAgenda);
        var real = new EnvioFalso(real: true);
        (await Servico(a, real).EnviarAsync(pedido)).Desfecho.Should().Be(DesfechoExterno.Recusado);
        (simulado.Chamadas.Count, real.Chamadas.Count).Should().Be((0, 0));
        (await a.Banco().Set<EnvioDeWhatsAppDoCrm>().CountAsync()).Should().Be(0, "o CRM não guarda estado de confirmação");
        var modelo = await Servico(a, real).SalvarModeloAsync(null, new ModeloDoCrmInformado("crm_confirmacao_paralela", "pt_BR", CategoriaDoModeloDoCrm.Utilidade,
            FinalidadeDoModeloDoCrm.ConfirmacaoDeConsulta, "Olá, {{primeiro_nome}}! Confirma?", "Confirmo"));
        (modelo.Sucesso, modelo.Campo).Should().Be((false, "finalidade"));
    }

    [FatoComBanco]
    public async Task Sem_consentimento_de_WhatsApp_nada_sai_e_diz_por_que()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio, consentiu: false);
        var r = await Servico(a, envio).EnviarAsync(Pedido("crm:sem-consentimento"));
        (r.Desfecho, r.Motivo).Should().Be((DesfechoExterno.Recusado, "Sem o consentimento do paciente para WhatsApp: registre na ficha (com a data e como ele autorizou) antes de mandar."));
        envio.Chamadas.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task PARAR_tira_o_consentimento_sozinho_e_o_proximo_envio_e_recusado()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio);
        var processador = new ProcessadorDoWebhookDoWhatsApp(a.Servico<IDadosDoFinanceiro>(), a.Relogio);
        await processador.ProcessarAsync(new LoteDoWebhookDoWhatsApp([],
            [new RecebidaDoWhatsApp("wamid.PARAR1", "5511900000101", DateTimeOffset.Now, TipoDaMensagemRecebida.Texto, " Parar! ", null)]));
        var c = await a.Banco().Set<CDML.Dominio.Cadastros.Contraparte>().SingleAsync(x => x.Id == _paciente);
        c.Consentimento.WhatsApp.Should().BeFalse("o paciente pediu para parar");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "whatsapp.saida")).Should().Be(1);
        (await Servico(a, envio).EnviarAsync(Pedido("crm:depois-de-parar"))).Desfecho.Should().Be(DesfechoExterno.Recusado);
        envio.Chamadas.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Convite_no_maximo_um_a_cada_7_dias_e_ate_3_mensagens_em_24h_por_numero()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio);
        (await Servico(a, envio).EnviarAsync(Pedido("crm:freq:1"))).Desfecho.Should().Be(DesfechoExterno.Sucesso);
        (await Servico(a, envio).EnviarAsync(Pedido("crm:freq:2") with { Modelo = ModeloDoCrm.Reativacao })).Motivo.Should().Contain("nos últimos 7 dias");

        await using var b = await ComModelosAsync(envio);
        var banco = b.Banco();
        for (var i = 0; i < ServicoDoWhatsAppDoCrm.MaximoEm24Horas; i++)
        {
            banco.Add(EnvioDeWhatsAppDoCrm.EnfileirarTexto($"crm:texto:freq{i}", "5511900000101", _paciente, "Resposta na conversa (teste)", new Autor(null, "Joana"), b.Relogio.Agora.AddHours(-1)));
        }

        await banco.SaveChangesAsync();
        (await Servico(b, envio).EnviarAsync(Pedido("crm:freq:demais"))).Motivo.Should().Contain("últimas 24 horas");
    }

    [FatoComBanco]
    public async Task Convite_so_para_quem_aceitou_receber_convites()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio, aceitaConvites: false);
        (await Servico(a, envio).EnviarAsync(Pedido("crm:convite:1"))).Motivo.Should().Contain("aceitou receber convites", "marketing pede o aceite de convites");
        envio.Chamadas.Should().BeEmpty();
    }

    // ───────────── A caixa de conversas ─────────────

    private static async Task RecebidaAsync(AmbienteComBanco a, string id, string telefone, string texto, DateTimeOffset quando, Guid? pacienteId)
    {
        var banco = a.Banco();
        banco.Add(MensagemRecebidaDoWhatsApp.Registrar(id, telefone, TipoDaMensagemRecebida.Texto, texto, quando, null, pacienteId, RespostaDoPaciente.Nenhuma,
            "Mensagem do paciente (teste).", true));
        await banco.SaveChangesAsync();
    }

    [FatoComBanco]
    public async Task A_lista_junta_por_paciente_conta_as_nao_lidas_e_busca_por_nome_ou_final_do_numero()
    {
        var envio = new EnvioFalso(real: false);
        await using var a = await ComModelosAsync(envio);
        await Servico(a, envio).EnviarAsync(Pedido("crm:conversa:1"));
        await RecebidaAsync(a, "wamid.C1", "5511900000101", "Posso levar acompanhante?", a.Relogio.Agora.AddHours(1), _paciente);
        await RecebidaAsync(a, "wamid.C2", "5511900000101", "Obrigada!", a.Relogio.Agora.AddHours(2), _paciente);
        await RecebidaAsync(a, "wamid.C3", "5511988887777", "Vocês atendem sábado?", a.Relogio.Agora.AddHours(-2), null);
        var s = Servico(a, envio);

        var caixa = await s.ConversasAsync(null, FiltroDasConversas.Todas, soNaoLidas: false);
        var lista = caixa.Conversas;
        (caixa.Todas, caixa.NaoLidas).Should().Be((2, 2));
        lista.Should().HaveCount(2, "uma conversa por paciente e uma pelo número fora do cadastro");
        var ana = lista[0];
        (ana.Nome, ana.NaoLidas, ana.UltimaMensagem, ana.UltimaDoPaciente, ana.Aberta).Should().Be(("Ana Fictícia CRM", 2, "Obrigada!", true, true));
        ana.TelefoneMascarado.Should().NotContain("900000101", "o número aparece mascarado");
        lista[1].Nome.Should().Be("Número fora do cadastro");
        (await s.ConversasAsync("ana", FiltroDasConversas.Todas, false)).Conversas.Should().ContainSingle(c => c.PacienteId == _paciente);
        (await s.ConversasAsync("7777", FiltroDasConversas.Todas, false)).Conversas.Should().ContainSingle(c => c.PacienteId == null);

        (await s.MarcarLidaAsync(ana.Chave)).Sucesso.Should().BeTrue();
        (await s.ConversasAsync(null, FiltroDasConversas.Todas, false)).Conversas.Single(c => c.Chave == ana.Chave).NaoLidas.Should().Be(0);
    }

    [FatoComBanco]
    public async Task A_conversa_aberta_traz_os_baloes_em_ordem_com_a_situacao_e_a_janela_de_24h()
    {
        var envio = new EnvioFalso(real: false);
        await using var a = await ComModelosAsync(envio);
        await Servico(a, envio).EnviarAsync(Pedido("crm:conversa:2"));
        await RecebidaAsync(a, "wamid.C4", "5511900000101", "Confirmo, obrigada", a.Relogio.Agora.AddHours(1), _paciente);
        var c = (await Servico(a, envio).ConversaAsync(ServicoDoWhatsAppDoCrm.ChaveDoPaciente(_paciente)))!;
        c.Mensagens.Select(m => m.DoPaciente).Should().Equal(false, true);
        c.Mensagens[0].Situacao.Should().Be("Simulada: nada saiu");
        c.Mensagens[0].Origem.Should().Be("Convite de retorno", "o balão mostra o nome humano, não a chave técnica");
        c.JanelaAte.Should().Be(a.Relogio.Agora.AddHours(25));
        (c.Consentiu, c.Simulado).Should().Be((true, true));
    }

    [FatoComBanco]
    public async Task Texto_livre_so_nas_24h_e_sai_simulado_fora_disso_so_modelo()
    {
        var envio = new EnvioFalso(real: false);
        await using var a = await ComModelosAsync(envio);
        var chave = ServicoDoWhatsAppDoCrm.ChaveDoPaciente(_paciente);
        await RecebidaAsync(a, "wamid.C5", "5511900000101", "Oi, tudo bem?", a.Relogio.Agora.AddHours(-30), _paciente);
        var s = Servico(a, envio);

        var fora = await s.ResponderAsync(chave, "Olá! Tudo certo.");
        (fora.Sucesso, fora.Campo).Should().Be((false, "texto"));
        fora.Mensagem.Should().Contain("modelo aprovado");

        await RecebidaAsync(a, "wamid.C6", "5511900000101", "Ainda tem horário amanhã?", a.Relogio.Agora.AddHours(-1), _paciente);
        var dentro = await Servico(a, envio).ResponderAsync(chave, "Temos às 14h. Quer marcar?");
        dentro.Sucesso.Should().BeTrue(dentro.Mensagem);
        (dentro.Valor!.Simulado, dentro.Valor.Texto).Should().Be((true, "Temos às 14h. Quer marcar?"));
        envio.Textos.Should().BeEmpty("sem a API, nada sai");
        (await Servico(a, envio).ConversaAsync(chave))!.Mensagens[^1].Should().Match<MensagemNaConversa>(m => !m.DoPaciente && m.Origem == null);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "crm.conversa.resposta")).Should().Be(1);

        var modelo = (await Servico(a, envio).ConversaAsync(chave))!.Modelos.First(m => m.Nome == "crm_convite_para_voltar");
        var comModelo = await Servico(a, envio).ResponderComModeloAsync(chave, modelo.Id, Variaveis);
        comModelo.Sucesso.Should().BeTrue(comModelo.Mensagem);
        comModelo.Valor!.Simulado.Should().BeTrue();
        envio.Chamadas.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Responder_pede_consentimento_e_com_a_API_ligada_o_texto_sai_pela_Meta()
    {
        var envio = new EnvioFalso(real: true);
        await using var a = await ComModelosAsync(envio, consentiu: false);
        var chave = ServicoDoWhatsAppDoCrm.ChaveDoPaciente(_paciente);
        await RecebidaAsync(a, "wamid.C7", "5511900000101", "Oi", a.Relogio.Agora.AddHours(-1), _paciente);
        (await Servico(a, envio).ResponderAsync(chave, "Olá!")).Campo.Should().Be("consentimento");

        var banco = a.Banco();
        var c = await banco.Set<CDML.Dominio.Cadastros.Contraparte>().SingleAsync(x => x.Id == _paciente);
        c.DefinirConsentimento(CDML.Dominio.Cadastros.ConsentimentoDeComunicacao.Registrar(false, true, false, "Ficha (teste)", new Autor(null, "Joana"), DateTimeOffset.UnixEpoch));
        await banco.SaveChangesAsync();
        var r = await Servico(a, envio).ResponderAsync(chave, "Olá!");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (r.Valor!.Simulado, r.Valor.IdNaMeta).Should().Be((false, "wamid.TEXTO1"));
        envio.Textos.Should().Equal("Olá!");
    }

    [FatoComBanco]
    public async Task Assumir_transferir_e_encerrar_mudam_as_abas_e_o_paciente_que_escreve_reabre()
    {
        var envio = new EnvioFalso(real: false);
        await using var a = await ComModelosAsync(envio);
        await RecebidaAsync(a, "wamid.C8", "5511900000101", "Bom dia!", a.Relogio.Agora.AddHours(-1), _paciente);
        var chave = ServicoDoWhatsAppDoCrm.ChaveDoPaciente(_paciente);
        var s = Servico(a, envio);
        (await s.ConversasAsync(null, FiltroDasConversas.Minhas, false)).Conversas.Should().BeEmpty();
        (await s.AssumirAsync(chave)).Sucesso.Should().BeTrue();
        var minhas = await Servico(a, envio).ConversasAsync(null, FiltroDasConversas.Minhas, false);
        minhas.Conversas.Should().ContainSingle().Which.Should().Match<ConversaNaLista>(c => c.Responsavel == "Renata Gestora" && c.Situacao == "Em atendimento");

        var outra = (await Servico(a, envio).EquipeAsync()).FirstOrDefault(p => p.Nome != "Renata Gestora");
        if (outra is not null)
        {
            (await Servico(a, envio).TransferirAsync(chave, outra.Id)).Sucesso.Should().BeTrue();
            (await Servico(a, envio).ConversaAsync(chave))!.Responsavel.Should().Be(outra.Nome);
        }

        (await Servico(a, envio).TransferirAsync(chave, Guid.NewGuid())).Campo.Should().Be("responsavel");
        (await Servico(a, envio).EncerrarAsync(chave)).Sucesso.Should().BeTrue();
        var depois = await Servico(a, envio).ConversasAsync(null, FiltroDasConversas.Todas, false);
        (depois.Todas, depois.Encerradas).Should().Be((0, 1));
        (await Servico(a, envio).ConversasAsync(null, FiltroDasConversas.Encerradas, false)).Conversas.Single().Situacao.Should().Be("Encerrada");

        await RecebidaAsync(a, "wamid.C9", "5511900000101", "Esqueci de perguntar uma coisa", a.Relogio.Agora.AddMinutes(30), _paciente);
        (await Servico(a, envio).ConversasAsync(null, FiltroDasConversas.Todas, false)).Todas.Should().Be(1, "o paciente escreveu depois de encerrada: volta sozinha");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao.StartsWith("crm.conversa."))).Should().Be(outra is null ? 2 : 3, "assumir, transferir (se houver outra pessoa) e encerrar ficam na trilha");
    }

    [FatoComBanco]
    public async Task A_ficha_ao_lado_traz_o_acompanhamento_o_que_resolver_e_o_resumo_sem_dado_clinico()
    {
        var envio = new EnvioFalso(real: false);
        await using var a = await ComModelosAsync(envio, consentiu: false);
        await RecebidaAsync(a, "wamid.C10", "5511900000101", "Preciso falar com vocês", a.Relogio.Agora.AddHours(-2), _paciente);
        var chave = ServicoDoWhatsAppDoCrm.ChaveDoPaciente(_paciente);
        var c = (await Servico(a, envio).ConversaAsync(chave))!;
        var f = c.Ficha!;
        (f.Nome, f.MensagensLiberadas, f.Sessoes, f.Convenio).Should().Be(("Ana Fictícia CRM", false, 0, (string?)null));
        f.TelefoneMascarado.Should().NotContain("900000101");
        f.ParaResolver.Should().Contain(p => p.StartsWith("Responder:", StringComparison.Ordinal)).And.Contain(p => p.Contains("consentimento", StringComparison.Ordinal));
        (c.Fila, c.Situacao).Should().Be(("Relacionamento", "Nova"));
        var resumo = await Servico(a, envio).ResumoAsync(chave);
        resumo.Should().Contain(l => l.StartsWith("Janela de 24 h aberta", StringComparison.Ordinal)).And.Contain(l => l.StartsWith("Sem o consentimento", StringComparison.Ordinal))
            .And.Contain("Ninguém assumiu a conversa ainda.");
    }

    [Theory]
    [InlineData("PARAR", true)]
    [InlineData("sair.", true)]
    [InlineData("Parar de receber", true)]
    [InlineData("Paro na esquina", false)]
    public void Palavras_de_saida(string texto, bool sai) => ServicoDoWhatsAppDoCrm.PedeParaSair(texto).Should().Be(sai);
}
