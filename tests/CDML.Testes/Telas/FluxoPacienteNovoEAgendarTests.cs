using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// O fluxo guiado "Paciente novo + agendar" (catálogo de fluxos, onda 1, dono 26/11/2026), sobre a prévia (quinta, 12/11/2026,
/// 10h): da Agenda, quem (busca ou cadastro na hora) → quando (o próximo livre sugerido) → confirmar (Pago agora ou A receber), e no
/// fim a mensagem do WhatsApp pronta (sem envio), o comprovante e o desfazer.
/// </summary>
public class FluxoPacienteNovoEAgendarTests : ContextoDasTelas
{
    private const string Fluxo = "[data-fluxo=paciente-agendar]";

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<Agenda> AbrirOFluxo()
    {
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".pagina__cab [data-acao=agendar]").Count == 1);
        NaFila(t, () => t.Find(".pagina__cab [data-acao=agendar]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1);
        return t;
    }

    private static void Principal(IRenderedComponent<Agenda> t) => NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());

    /// <summary>Passo 2: com a Dra. Lívia, usa o próximo horário livre sugerido e segue para o passo 3.</summary>
    private static void QuandoComOProximoLivre(IRenderedComponent<Agenda> t)
    {
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-com").Count == 1);
        IrPorParticular(t, "fa-convenio");
        EscolherNoChip(t, "fa-com", "Dra. Lívia Moraes");
        Esperar(t, () => t.FindAll($"{Fluxo} [data-proximo-livre]").Count == 1);
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-usar-horario]").Click());
        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado());
        Principal(t);
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='3'] [data-confirmacao]").Count == 1);
    }

    /// <summary>
    /// v98 (pedido da cliente, 30/11/2026): o campo da hora digitada fica à mão no passo do horário, SEM marcar "É encaixe". Prova
    /// do contrário: com o campo só no modo encaixe (como era), ele não existe aqui e o teste reprova.
    /// </summary>
    [Fact]
    public void Hora_digitada_aparece_sem_o_modo_encaixe()
    {
        var t = AbrirOFluxo();
        NaFila(t, () => t.Find("#ep-busca").Input("Paciente Inventada da Hora"));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-4391"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-com").Count == 1);
        EscolherNoChip(t, "fa-com", "Dra. Lívia Moraes");

        Esperar(t, () => t.FindAll($"{Fluxo} #fa-hora-encaixe").Count == 1);
        t.Find($"{Fluxo} [data-encaixe]").HasAttribute("checked").Should().BeFalse("a hora digitada não pede o modo encaixe");
    }

    /// <summary>
    /// Revisão da Qualidade (30/11): digitar 09:15 e depois clicar no livre leva o livre ao campo. O campo nunca contradiz o "Quando"
    /// do resumo. Prova do contrário: sem preencher o campo no clique, ele continua "09:15" e o teste reprova.
    /// </summary>
    [Fact]
    public async Task Clicar_num_livre_depois_de_digitar_poe_o_livre_no_campo()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        Nav.NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&dia=2026-11-16");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] [data-escolha-de-horario=fa-quando] [data-hora-livre]").Count > 0);
        NaFila(t, () => t.Find($"{Fluxo} #fa-hora-encaixe").Input("09:15"));
        Esperar(t, () => t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Contains("09:15", StringComparison.Ordinal));

        var livre = t.FindAll($"{Fluxo} [data-escolha-de-horario=fa-quando] [data-hora-livre]").First(b => b.GetAttribute("data-hora-livre") != "09:15");
        var hora = livre.GetAttribute("data-hora-livre")!;
        NaFila(t, () => livre.Click());
        Esperar(t, () => t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Contains(hora, StringComparison.Ordinal));
        t.Find($"{Fluxo} #fa-hora-encaixe").GetAttribute("value").Should().Be(hora, "o campo mostra a mesma hora do resumo");
    }

    [Fact]
    public void Paciente_novo_cadastrado_na_hora_agendado_a_receber_com_a_mensagem_pronta_e_o_comprovante()
    {
        var t = AbrirOFluxo();
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado().Should().BeTrue("sem paciente não se segue");
        t.Find($"{Fluxo} [data-motivo-do-botao]").TextContent.Should().Be("Escolha o paciente ou cadastre.");
        t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Should().NotContain("Pago agora", "o pagamento só aparece no passo 3: antes é palpite");

        // Passo 1: a busca não acha; o cadastro na hora, com nome, celular e nascimento, já leva ao passo 2.
        NaFila(t, () => t.Find("#ep-busca").Input("Paciente Inventada do Fluxo"));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-4390"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());

        QuandoComOProximoLivre(t);
        t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Should().Contain("Paciente Inventada do Fluxo").And.Contain("cadastro novo").And.Contain("Dra. Lívia Moraes");

        // Passo 3: A receber no dia.
        NaFila(t, () => t.Find("#fa-pagamento [data-valor=areceber]").Click());
        Esperar(t, () => t.FindAll("[data-a-receber-no-dia]").Count == 1);
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").TextContent.Should().Contain("Agendar");
        Principal(t);
        Esperar(t, () => t.FindAll($"{Fluxo}[data-concluido=true]").Count == 1);

        var fim = t.Find(Fluxo);
        fim.TextContent.Should().Contain("Pronto: Paciente Inventada do Fluxo agendado").And.Contain("Cadastro novo criado").And.Contain("Horário marcado")
            .And.Contain("A receber no dia");
        t.FindAll($"{Fluxo} [data-acao=fluxo-desfazer]").Should().ContainSingle("o horário não pago se desfaz (cancela com motivo)");

        // v100: os exames que o paciente traz, anexados ao horário recém-marcado (opcional, no fim do guia).
        Esperar(t, () => t.FindAll($"{Fluxo} [data-exames-do-agendamento='0']").Count == 1);
        NaFila(t, () => t.FindComponents<Microsoft.AspNetCore.Components.Forms.InputFile>().Single(c => (string?)c.Instance.AdditionalAttributes?["id"] == "fluxo-exames-arquivos")
            .UploadFiles(InputFileContent.CreateFromBinary("%PDF-1.4 fictício"u8.ToArray(), "exame-do-fluxo.pdf", contentType: "application/pdf")));
        Esperar(t, () => t.FindAll($"{Fluxo} [data-exames-do-agendamento='1']").Count == 1);

        // A próxima ação: a mensagem do WhatsApp pronta (nada é enviado) e o comprovante.
        Esperar(t, () => t.FindAll("[data-mensagem-whatsapp]").Count == 1 && t.Find("[data-mensagem-whatsapp]").TextContent.Length > 0);
        t.Find("[data-mensagem-whatsapp]").TextContent.Should().StartWith("Olá, Paciente!").And.Contain("Dra. Lívia Moraes");
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-whatsapp]").Click());
        Esperar(t, () => t.Find($"{Fluxo} [data-acao=fluxo-whatsapp]").TextContent.Contains("Copiada", StringComparison.Ordinal));
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").TextContent.Should().Contain("Imprimir o comprovante");
        Principal(t);
        t.WaitForAssertion(() => Nav.Uri.Should().MatchRegex("/recepcao/agendamento/[0-9a-f-]{36}/comprovante$"), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Paciente_cadastrado_pago_agora_abre_o_recebimento_no_proprio_fluxo_e_a_receber_conclui()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = AbrirOFluxo();
        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado());
        Principal(t);

        QuandoComOProximoLivre(t);
        t.Find("#fa-pagamento [data-valor=pago]").GetAttribute("aria-checked").Should().Be("true", "o particular paga ao marcar: Pago agora já vem escolhido");
        t.FindAll("[data-a-receber-no-dia]").Should().BeEmpty("a dica do A receber só aparece quando ele é escolhido");
        var valor = t.Find($"{Fluxo} [data-valor-do-fluxo]").TextContent;
        valor.Should().Contain("R$", "o preço da tabela aparece no resumo antes de marcar");
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").TextContent.Should().Contain("Agendar e receber R$");
        t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Should().Contain("A pagar agora");
        Principal(t);

        // O recebimento do balcão, embutido no fluxo; "A receber no dia" conclui sem cobrar.
        Esperar(t, () => t.FindAll($"{Fluxo} [data-receber-embutido]").Count == 1);
        var naoAgora = t.FindAll($"{Fluxo} [data-pe-do-receber] button").First(b => b.TextContent.Contains("A receber no dia", StringComparison.Ordinal));
        NaFila(t, () => naoAgora.Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-concluido=true]").Count == 1);
        t.Find(Fluxo).TextContent.Should().Contain($"Pronto: {helena.Nome} agendado").And.Contain("A receber no dia").And.NotContain("Cadastro novo criado");
    }

    /// <summary>
    /// U1 (teste de uso de 01/12/2026): pago agora, o fim do fluxo imprime o RECIBO do pagamento, não o comprovante do agendamento.
    /// O controle (A receber no dia → "Imprimir o comprovante" do agendamento) está em Paciente_novo_cadastrado_na_hora_agendado_a_receber….
    /// </summary>
    [Fact]
    public async Task Pago_agora_termina_com_Imprimir_o_recibo_do_pagamento()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = AbrirOFluxo();
        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado());
        Principal(t);
        QuandoComOProximoLivre(t);
        Principal(t);

        Esperar(t, () => t.FindAll($"{Fluxo} [data-receber-embutido] #aba-dinheiro").Count == 1);
        NaFila(t, () => t.Find($"{Fluxo} [data-receber-embutido] #aba-dinheiro").Click());
        Esperar(t, () => t.FindAll($"{Fluxo} [data-acao=receber]:not([disabled])").Count == 1);
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=receber]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-concluido=true]").Count == 1);

        t.Find($"{Fluxo} [data-acao=fluxo-principal]").TextContent.Should().Contain("Imprimir o recibo").And.NotContain("comprovante");
        Principal(t);
        t.WaitForAssertion(() => Nav.Uri.Should().MatchRegex("/recepcao/comprovante/[0-9a-f-]{36}$", "o recibo do balcão, com as formas e quem recebeu"),
            TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// B2 (v118, "errei, e agora?"): pago ao agendar, o fim do fluxo também tem o Desfazer, que pergunta e cancela o horário devolvendo
    /// o pagamento. Prova do contrário: com o Desfazer só para o não pago (como era), o botão não existe aqui e o teste reprova.
    /// </summary>
    [Fact]
    public async Task Pago_agora_o_Desfazer_pergunta_cancela_e_devolve_o_pagamento()
    {
        var perguntas = ResponderSimATudo();
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = AbrirOFluxo();
        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado());
        Principal(t);
        QuandoComOProximoLivre(t);
        Principal(t);
        Esperar(t, () => t.FindAll($"{Fluxo} [data-receber-embutido] #aba-dinheiro").Count == 1);
        NaFila(t, () => t.Find($"{Fluxo} [data-receber-embutido] #aba-dinheiro").Click());
        Esperar(t, () => t.FindAll($"{Fluxo} [data-acao=receber]:not([disabled])").Count == 1);
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=receber]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-concluido=true]").Count == 1);

        t.FindAll($"{Fluxo} [data-acao=fluxo-desfazer]").Should().ContainSingle("o horário pago também se desfaz");
        t.Find($"{Fluxo} [data-acao=fluxo-desfazer]").TextContent.Trim().Should().Be("Desfazer: cancelar e devolver o pagamento");
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-desfazer]").Click());

        var avisos = Services.GetRequiredService<CDML.Web.Design.Notificacoes>();
        Esperar(t, () => avisos.Itens.Any(n => n.Texto.Contains("cancelado", StringComparison.Ordinal)));
        perguntas.Should().ContainSingle().Which.Should().StartWith("Cancelar o horário de").And.EndWith("e devolver o pagamento?");
        avisos.Itens.Should().Contain(n => n.Texto.Contains("pagamento devolvido", StringComparison.Ordinal), string.Join(" | ", avisos.Itens.Select(n => n.Texto)));
    }

    [Fact]
    public void Voltar_mantem_o_que_ja_foi_escolhido_e_Fechar_recomeca()
    {
        var t = AbrirOFluxo();
        NaFila(t, () => t.Find("#ep-busca").Input("Paciente Inventada Volta"));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1991"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-4391"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2']").Count == 1);
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").Travado().Should().BeTrue("sem horário não se segue");

        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-voltar]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] [data-paciente-escolhido]").Count == 1);

        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-fechar], {Fluxo} [aria-label=Fechar]").Click());
        Esperar(t, () => t.FindAll(Fluxo).Count == 0);
        NaFila(t, () => t.Find(".pagina__cab [data-acao=agendar]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1);
        t.FindAll($"{Fluxo} [data-paciente-escolhido]").Should().BeEmpty("fechar recomeça o fluxo do zero");
    }

    [Theory]
    [InlineData(12, "hoje, 12/11, às 08:20")]
    [InlineData(13, "amanhã, 13/11, às 08:20")]
    [InlineData(16, "seg, 16/11, às 08:20")]
    public void Quando_diz_hoje_amanha_ou_o_dia_da_semana(int dia, string esperado) =>
        RegrasDoFluxoDeAgendar.Quando(new DateOnly(2026, 11, dia), new TimeOnly(8, 20), new DateOnly(2026, 11, 12)).Should().Be(esperado);

    /// <summary>
    /// Rodada v91 (robôs no relógio, sexta 17h): "Marcar as próximas sessões" do pacote propõe a semana seguinte, mesmo horário. Com
    /// esse horário ocupado, o guia abria sem horário e sem o "Repetir", como um Agendar comum. A série continua: a hora fica, o aviso
    /// diz que a data ocupada sai da série (a prévia da série, que mostra a data de fora, é do robô PacotesDeSessoes).
    /// </summary>
    [Fact]
    public async Task Proximas_sessoes_do_pacote_com_a_primeira_data_ocupada_mantem_a_serie_e_avisa()
    {
        var hoje = new RelogioParado().Hoje;
        var grade = await Services.GetRequiredService<IMarcacaoNaTela>().GradeDoDiaAsync(hoje);
        var (coluna, bloco) = grade.Colunas.Where(c => c.TemGrade && c.Livres.Count > 0)
            .SelectMany(c => c.Blocos.Where(b => b.Raias == 1).Select(b => (c, b))).First();
        var t = RenderComponent<FluxoPacienteNovoEAgendar>(p => p
            .Add(x => x.Aberto, true)
            .Add(x => x.PacienteId, bloco.Agendamento.PacienteId)
            .Add(x => x.ProfissionalId, coluna.ProfissionalId)
            .Add(x => x.Dia, hoje)
            .Add(x => x.Hora, bloco.Agendamento.Inicio)
            .Add(x => x.SessoesDoPacote, 3));

        Esperar(t, () => t.FindAll($"{Fluxo} [data-campos-da-serie]").Count == 1);
        t.Find($"{Fluxo} [data-aviso-do-dia]").TextContent.Should().Contain("fica de fora da série");
        t.Find($"{Fluxo} [data-repetir]").HasAttribute("checked").Should().BeTrue("as próximas sessões do pacote são uma série");
        t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Should().Contain(RotulosDaRecepcao.Hora(bloco.Agendamento.Inicio), "a hora da série fica escolhida");
    }

    [Fact]
    public void A_mensagem_de_confirmacao_usa_o_modelo_aprovado_com_o_primeiro_nome()
    {
        var m = RegrasDoFluxoDeAgendar.MensagemDeConfirmacao("Laura Inventada Campos", "Clínica Exemplo", "Dra. Lívia Moraes", new DateOnly(2026, 11, 27), new TimeOnly(8, 20));
        m.Should().Be("Olá, Laura! Seu horário na Clínica Exemplo com Dra. Lívia Moraes está marcado para 27/11/2026, às 08:20. Você confirma a presença? "
            + "Se precisar remarcar ou cancelar, responda esta mensagem e a recepção cuida do seu pedido.", "copiada para o WhatsApp comum, não há botão (B7)");
        RegrasDoFluxoDeAgendar.MensagemDeConfirmacao("Laura", null, "Dr. X", new DateOnly(2026, 11, 27), new TimeOnly(9, 0)).Should().Contain("na clínica com Dr. X");
    }
}
