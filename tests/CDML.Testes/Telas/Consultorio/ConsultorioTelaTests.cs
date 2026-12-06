using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// O consultório e a ficha do paciente sobre a prévia (a recepção da prévia é o motor de verdade; o prontuário fica em memória).
/// Hoje é quinta, 12/11/2026, 10h; a pessoa da prévia está ligada à Dra. Lívia Moraes. O que a tela promete: a fila do dia com
/// "Chamar" e "Atender", a Trilha viva no atendimento, a receita e o atestado prontos para imprimir, o Finalizar que manda a
/// cobrança ao balcão, e a ficha com as abas na URL. A regra é do núcleo (consultorio/nucleo); aqui só a tela.
/// </summary>
public class ConsultorioTelaTests : ContextoDasTelas
{
    /// <summary>Quem atende na prévia é a médica fictícia ("ver como" Profissional); o Master só vê (D042).</summary>
    public ConsultorioTelaTests() => VerComoProfissional();

    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto, Action<ComponentParameterCollectionBuilder<T>>? parametros = null)
        where T : IComponent
    {
        var t = parametros is null ? RenderComponent<T>() : RenderComponent(parametros);
        Esperar(t, () => pronto(t));
        return t;
    }

    private IConsultorioNaTela Servico => Services.GetRequiredService<IConsultorioNaTela>();

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    /// <summary>Abre um atendimento de verdade na prévia: o primeiro paciente que chegou, já em atendimento.</summary>
    private async Task<(Guid AtendimentoId, LinhaDaFilaDoConsultorio Linha)> AtendimentoAbertoAsync()
    {
        var fila = await Servico.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Servico.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return (r.Id!.Value, linha);
    }

    [Fact]
    public void Meu_dia_tem_o_heroi_com_o_proximo_o_hoje_a_linha_do_tempo_e_a_lista_sem_valor()
    {
        var t = Abrir<MeuDia>(x => x.FindAll("tr[data-situacao]").Count > 0);
        t.Find("h1").TextContent.Should().Be("Meu dia");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("toda tela tem o ? que diz para que ela serve");
        t.Find(".recepcao-data").TextContent.Should().StartWith("Dra. Lívia Moraes");
        t.Find("[data-proximo-nome]").TextContent.Should().NotBeNullOrWhiteSpace("quem está na sala, ou chegou primeiro, é o próximo");
        t.FindAll("[data-proximo] .botao--principal").Should().ContainSingle("uma ação cheia no herói");
        t.FindAll("[data-hoje] [data-conta-de]").Select(l => l.GetAttribute("data-conta-de")).Should().Equal("atendido", "aguardando", "em-atendimento", "faltou");
        // Dono, 26/11/2026: só Chamar próximo e Atender à vista; a linha do tempo e os modelos ficam no "Mais" do cabeçalho.
        t.FindAll("[data-proximo] [data-acao=chamar-proximo], [data-proximo] [data-acao=atender-proximo]").Should().HaveCount(2);
        t.FindAll("tbody [data-acao=chamar], tbody [data-acao=evolucoes-do-paciente]").Should().BeEmpty("chamar fora da vez e as evoluções ficam no Mais da linha");
        t.FindAll("[data-linha-do-tempo]").Should().BeEmpty("a linha do tempo só aparece quando pedida");
        t.Find("[data-menu-da-linha=meu-dia]").Click();
        t.Find("[data-item-do-menu=linha-do-tempo]").Click();
        t.WaitForAssertion(() => t.FindAll("[data-linha-do-tempo] [data-trecho=agendamento]").Should().NotBeEmpty("pedida, a linha do tempo mostra um bloco por paciente"));
        t.FindAll("tr[data-situacao=chegou]").Should().NotBeEmpty();
        t.Markup.Should().NotContain("R$", "o Meu dia não mostra dinheiro");
    }

    [Fact]
    public void Chamar_proximo_chama_quem_e_a_vez_e_a_linha_vira_chamado()
    {
        var t = Abrir<MeuDia>(x => x.FindAll("[data-proximo] [data-acao=chamar-proximo]").Count > 0 && x.FindAll("tr[data-situacao=chegou]").Count > 0);
        // A vez é de quem chegou primeiro na fila (RegraDoProximo); quem está na sala continua no destaque.
        var nome = t.Find("tr[data-situacao=chegou] [data-paciente]").TextContent;
        var naSala = t.FindAll("tr[data-situacao=em-atendimento] [data-paciente]").Select(x => x.TextContent).FirstOrDefault();
        NaFila(t, () => t.Find("[data-acao=chamar-proximo]").Click());
        Esperar(t, () => t.FindAll("tr[data-situacao=chamado]").Count > 0);
        t.Find("tr[data-situacao=chamado]").TextContent.Should().Contain(nome).And.Contain("Chamado 10:00", "o selo diz a hora da chamada");
        t.FindAll("tr[data-situacao=chamado] [data-acao=atender]").Should().ContainSingle("chamado, o próximo passo é Atender");
        if (naSala is not null) t.Find("[data-proximo-nome]").TextContent.Should().Be(naSala, "quem está na sala fica no destaque");
        t.FindAll("[data-proximo] [data-acao=chamar-proximo]").Should().ContainSingle("o Chamar próximo continua à mão");
    }

    [Fact]
    public void Chamar_fora_da_vez_fica_no_mais_da_linha_e_a_recepcao_ve_a_chamada()
    {
        var t = Abrir<MeuDia>(x => x.FindAll("tr[data-situacao=chegou] [data-menu-da-linha]").Count > 0);
        var chegaram = t.FindAll("tr[data-situacao=chegou]");
        var linha = chegaram[^1];
        var nome = linha.QuerySelector("[data-paciente]")!.TextContent;
        linha.QuerySelector("[data-menu-da-linha]")!.Click();
        NaFila(t, () => t.Find("[data-item-do-menu=chamar]").Click());
        Esperar(t, () => t.FindAll("tr[data-situacao=chamado]").Any(x => x.TextContent.Contains(nome, StringComparison.Ordinal)));

        // A recepção (o Master da prévia vê a recepção) vê na Recepção do dia quem foi chamado, com a sala.
        VerComoMaster();
        var recepcao = Abrir<CDML.Web.Telas.Recepcao.RecepcaoDoDia>(x => x.FindAll("[data-chamadas-agora]").Count > 0);
        recepcao.Find("[data-chamadas-agora]").TextContent.Should().Contain("chamou").And.Contain(nome);
    }

    [Fact]
    public void Atender_abre_a_tela_do_atendimento()
    {
        var t = Abrir<MeuDia>(x => x.FindAll("[data-acao=atender-proximo]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=atender-proximo]").Click());
        t.WaitForAssertion(() => Nav.Uri.Should().Contain("/consultorio/atendimento/"), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task O_atendimento_tem_a_faixa_do_paciente_a_trilha_viva_e_uma_acao_principal()
    {
        var (id, linha) = await AtendimentoAbertoAsync();
        var t = Abrir<Atendimento>(x => x.FindAll("[data-faixa]").Count > 0, p => p.Add(a => a.Id, id));
        t.Find(".atendimento-faixa__nome").TextContent.Should().Be(linha.Paciente);
        t.FindAll("[data-alergia]").Should().ContainSingle("a alergia aparece em coral na faixa").Which.TextContent.Should().Contain("Dipirona");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Finalizar atendimento");
        t.FindAll("[data-trilha]").Should().ContainSingle("a Trilha viva mostra as etapas do atendimento");
        t.Find("[data-trilha]").TextContent.Should().Contain("Em atendimento").And.Contain("Finalizado");
        t.FindAll("[data-ultima-evolucao]").Should().ContainSingle("o lado mostra a evolução do último atendimento");
        NaFila(t, () => t.Find("#at-modelos").Click());
        t.FindAll("[data-escolha-popout=at-modelos] .campo-escolha__rotulo").Select(m => m.TextContent).Should().Contain("Lombalgia", "os modelos de receita abrem num pop-out de escolha");
        t.Find("[data-escolha-popout=at-modelos]").TextContent.Should().Contain("Ibuprofeno 400 mg", "cada modelo mostra o começo dos itens para reconhecer sem abrir");
    }

    /// <summary>Teste de uso, 24/11/2026 (M2): o "Sinais de hoje" seguia "Nenhum sinal medido" até recarregar e não mostrava pulso,
    /// temperatura nem saturação. Gravada a evolução (a pausa de 1,2 s), o painel mostra os sinais de hoje, com o fora da faixa marcado.</summary>
    [Fact]
    public async Task O_painel_sinais_de_hoje_mostra_o_gravado_e_escrever_a_evolucao_nao_apaga_os_sinais()
    {
        // v116 (dono): os campos de sinais saíram da evolução. O que já foi medido (gravado por outro caminho) aparece no painel, e
        // a evolução, que salva sozinha, não apaga esses sinais ao gravar o texto.
        var (id, _) = await AtendimentoAbertoAsync();
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        (await consultorio.SalvarEvolucaoAsync(id, new EvolucaoInformada(null, null, new SinaisVitais(null, null, 112, 38.2m, 97, null), null, null))).Ok.Should().BeTrue();
        var t = Abrir<Atendimento>(x => x.FindAll("[data-sinais-de-hoje] [data-sinal=saturacao]").Count > 0, p => p.Add(a => a.Id, id));
        t.FindAll("#at-pas, #at-pad, #at-fc, #at-temp, #at-sat, #at-peso").Should().BeEmpty("v116 (dono): os campos de sinais saíram da evolução");
        t.Find("[data-sinal=pulso]").TextContent.Should().Contain("112 bpm");
        t.Find("[data-sinal=pulso]").GetAttribute("data-fora").Should().Be("sim", "112 bpm passa de 100");
        t.Find("[data-sinal=temperatura]").TextContent.Should().Contain("38,2 °C");
        t.Find("[data-sinal=saturacao]").GetAttribute("data-fora").Should().Be("nao");

        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Febre há dois dias; orientada hidratação."));
        // A pausa de 1,2 s grava sozinha; espera o texto chegar ao serviço (o rótulo da tela pode vir da gravação anterior).
        var gravado = (await consultorio.AtendimentoAsync(id))!;
        for (var ate = DateTime.UtcNow + Prazo; gravado.Evolucao != "Febre há dois dias; orientada hidratação." && DateTime.UtcNow < ate;)
        {
            await Task.Delay(100);
            gravado = (await consultorio.AtendimentoAsync(id))!;
        }

        gravado.Evolucao.Should().Be("Febre há dois dias; orientada hidratação.");
        (gravado.Sinais.FrequenciaCardiaca, gravado.Sinais.Temperatura, gravado.Sinais.Saturacao).Should().Be((112, 38.2m, 97), "salvar o texto não apaga os sinais medidos");
    }

    /// <summary>Achado do robô "o dia da clínica" (defeitos.md D2): a evolução digitada sumia ao gerar a receita antes da pausa de 1,2 s.</summary>
    [Fact]
    public async Task Evolucao_digitada_nao_some_ao_gerar_a_receita_logo_em_seguida()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = Abrir<Atendimento>(x => x.FindAll("#at-modelos").Count > 0, p => p.Add(a => a.Id, id));
        NaFila(t, () => t.Find("#at-texto").Input("Cefaleia tensional. Orientada hidratação."));
        UsarModelo(t, "Lombalgia");
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=gerar-receita]").Click());
        Esperar(t, () => t.FindAll("[data-prescricao]").Count == 1);
        t.Find("#at-texto").GetAttribute("value").Should().Be("Cefaleia tensional. Orientada hidratação.", "a receita relê o atendimento, mas não apaga o que foi digitado");
    }

    [Fact]
    public async Task A_receita_sai_do_modelo_e_fica_pronta_para_imprimir()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = Abrir<Atendimento>(x => x.FindAll("#at-modelos").Count > 0, p => p.Add(a => a.Id, id));
        UsarModelo(t, "Lombalgia");
        t.Find("[data-campo-itens]").GetAttribute("value").Should().Contain("Ibuprofeno 400 mg");
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=gerar-receita]").Click());
        Esperar(t, () => t.FindAll("[data-prescricao]").Count == 1);
        var imprimir = t.Find("[data-acao=imprimir-receita]").GetAttribute("href");
        imprimir.Should().StartWith($"consultorio/imprimir/{id}?doc=receita&id=");

        Nav.NavigateTo(imprimir!);
        var pagina = Abrir<Impressao>(x => x.FindAll("[data-documento]").Count > 0, p => p.Add(a => a.Id, id));
        pagina.Find("[data-documento]").GetAttribute("data-documento").Should().Be("receita");
        pagina.FindAll("[data-itens] li").Select(l => l.TextContent).Should().Contain(i => i.StartsWith("Ibuprofeno 400 mg", StringComparison.Ordinal));
    }

    [Fact]
    public async Task B34_a_folha_da_receita_traz_o_numero_e_o_codigo_da_central_e_o_registro_no_conselho()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = Abrir<Atendimento>(x => x.FindAll("#at-modelos").Count > 0, p => p.Add(a => a.Id, id));
        UsarModelo(t, "Lombalgia");
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=gerar-receita]").Click());
        Esperar(t, () => t.FindAll("[data-prescricao]").Count == 1);
        var imprimir = t.Find("[data-acao=imprimir-receita]").GetAttribute("href")!;

        var atendimento = (await Servico.AtendimentoAsync(id))!;
        var receita = atendimento.Prescricoes.Single();
        var central = (await Services.GetRequiredService<IClinicoNaTela>().DocumentosAsync(atendimento.PacienteId))
            .Single(d => d.Tipo == TipoNaCentral.Receita && d.OrigemId == receita.Id);

        Nav.NavigateTo(imprimir.Replace("?", "/2a-via?", StringComparison.Ordinal));
        var pagina = Abrir<Impressao>(x => x.FindAll("[data-conferencia]").Count > 0, p => p.Add(a => a.Id, id).Add(a => a.Copia, "2a-via"));
        pagina.Find("[data-codigo]").TextContent.Should().Contain(central.Numero, "o número do papel é o da central (o que a recepção vê e procura)");
        pagina.Find("[data-conferencia]").TextContent.Should().Be(central.Codigo, "só o código da central passa em 'Conferir documento'");
        pagina.Find("[data-assinatura]").TextContent.Should().Contain("CRM", "receita sai com o registro de quem assina, como o atestado");
        pagina.FindAll("[data-segunda-via]").Should().ContainSingle();
    }

    [Fact]
    public async Task Finalizar_sem_evolucao_recusa_e_com_evolucao_manda_a_cobranca_ao_balcao()
    {
        var (id, linha) = await AtendimentoAbertoAsync();
        var camada = RenderComponent<CamadaDeDialogos>();
        var dialogos = Services.GetRequiredService<Dialogos>();
        var t = Abrir<Atendimento>(x => x.FindAll("[data-acao=finalizar]").Count > 0, p => p.Add(a => a.Id, id));

        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        NaFila(t, () => dialogos.Responder(true));
        Esperar(t, () => t.FindAll("[data-erro-campo]").Count > 0);
        t.Find("[data-erro-campo]").TextContent.Should().Contain("Escreva a evolução");
        t.Find("#at-texto").GetAttribute("aria-invalid").Should().Be("true", "a recusa fica junto do campo Evolução (teste de uso, 24/11/2026: M4)");

        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Dor lombar mecânica, sem sinais de alerta. Analgesia e retorno em 30 dias."));
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        NaFila(t, () => dialogos.Responder(true));
        t.WaitForAssertion(() => Nav.Uri.Should().EndWith("/consultorio"), TimeSpan.FromSeconds(5));

        var fila = await Servico.FilaAsync();
        fila.Linhas.Single(l => l.AgendamentoId == linha.AgendamentoId).Situacao.Should().Be(SituacaoDoAtendimentoClinico.Finalizado);
        var feito = await Servico.AtendimentoAsync(id);
        feito!.Finalizado.Should().BeTrue();
        feito.PodeEditar.Should().BeFalse("depois de finalizar, a correção entra como adendo");
        camada.Dispose();
    }

    [Fact]
    public async Task O_atestado_respeita_o_cid_autorizado_e_imprime_em_pagina_limpa()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = Abrir<Atendimento>(x => x.FindAll("[data-acao=emitir-atestado]").Count > 0, p => p.Add(a => a.Id, id));
        NaFila(t, () => t.Find("#at-dias").Input("2"));
        NaFila(t, () => t.Find("#at-cid-atestado").Input("M54.5"));
        var perguntas = ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=emitir-atestado]").Click());
        Esperar(t, () => t.FindAll("[data-atestado]").Count == 1);
        t.Find("[data-atestado]").TextContent.Should().Contain("2 dias").And.NotContain("M54.5", "sem a autorização do paciente o CID não vai no atestado");
        perguntas.Should().ContainSingle("o atestado numerado não se desfaz: pergunta antes").Which.Should().StartWith("Emitir atestado de 2 dias");
    }

    [Fact]
    public void A_trilha_do_atendimento_gira_so_em_atendimento_e_acende_tudo_ao_finalizar()
    {
        var agora = new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
        var aberto = new AtendimentoNaTela(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", 40, "Dra. Exemplo", new DateOnly(2026, 11, 12), "Consulta", true, null,
            SituacaoDoAtendimentoClinico.EmAtendimento, agora.AddMinutes(-5), agora.AddMinutes(-3), null, null, null, SinaisVitais.Nenhum, null, null, null, [], [], [], [], [], true);
        var trilha = TrilhaDoAtendimento.De(aberto);
        trilha.Etapas.Select(e => e.Id).Should().Equal("chegou", "chamado", "atendimento", "evolucao", "documentos", "finalizado");
        trilha.Etapas.Count(e => e.Estado == EstadoDaEtapa.Atual).Should().Be(1);
        trilha.Etapas.Single(e => e.Estado == EstadoDaEtapa.Atual).Id.Should().Be("atendimento");
        trilha.Etapas.Single(e => e.Id == "finalizado").Detalhe.Should().Be("o que faltar se recebe na saída");

        var fim = aberto with { Situacao = SituacaoDoAtendimentoClinico.Finalizado, FinalizadoEm = agora.AddMinutes(12), Evolucao = "Escrita." };
        TrilhaDoAtendimento.De(fim).Etapas.Where(e => e.Id != "documentos").Should().OnlyContain(e => e.Estado == EstadoDaEtapa.Feita);
    }

    [Fact]
    public async Task A_ficha_tem_as_abas_na_url_a_linha_do_tempo_das_evolucoes_e_os_arquivos()
    {
        var (_, linha) = await AtendimentoAbertoAsync();
        VerComoMaster(); // a ficha completa, com a aba do financeiro, é a do Master
        // A aba Pacotes só aparece para quem tem pacote: vende um pelo motor da prévia (o mesmo da tela), sem semente à parte.
        var pacotes = Services.GetRequiredService<CDML.Web.Contratos.IPacotesNaTela>();
        var catalogo = (await pacotes.CatalogoAsync())[0];
        (await pacotes.VenderAsync(new CDML.Aplicacao.Financeiro.Particular.VendaDePacote(linha.PacienteId, catalogo.Id))).Ok.Should().BeTrue();
        // v102: os pacotes são apoio e chegam DEPOIS da ficha (a aba aparece quando eles chegam).
        var t = Abrir<FichaCompleta>(x => x.FindAll("[data-ficha-cab]").Count > 0 && x.FindAll("#aba-pacotes").Count > 0, p => p.Add(a => a.Id, linha.PacienteId));
        t.Find("[data-nome]").TextContent.Should().Be(linha.Paciente);
        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.GetAttribute("id")).Should().Equal("aba-resumo", "aba-atendimentos", "aba-evolucoes", "aba-arquivos", "aba-financeiro", "aba-pacotes", "aba-crm", "aba-dados");
        t.FindAll("[data-resumo-ultimo] [data-ultima-evolucao]").Should().ContainSingle();
        t.FindAll(".ficha-cab .botao--principal").Should().ContainSingle("uma ação cheia, pelo estado");

        Nav.NavigateTo($"pacientes/{linha.PacienteId}?aba=evolucoes");
        // A linha do tempo única (22/11/2026) ocupa a aba das evoluções: as evoluções estão no fio, com os outros itens.
        var evolucoes = Abrir<FichaCompleta>(x => x.FindAll("[data-linha-do-tempo] [data-item-linha]").Count > 0, p => p.Add(a => a.Id, linha.PacienteId));
        evolucoes.FindAll("[data-item-linha=Evolucao]").Should().HaveCountGreaterThanOrEqualTo(3, "as consultas antigas têm evolução");

        Nav.NavigateTo($"pacientes/{linha.PacienteId}?aba=arquivos");
        var arquivos = Abrir<FichaCompleta>(x => x.FindAll("[data-arquivo]").Count > 0, p => p.Add(a => a.Id, linha.PacienteId));
        NaFila(arquivos, () => arquivos.Find("[data-arquivo]").Click());
        Esperar(arquivos, () => arquivos.FindAll("[data-visor=imagem]").Count == 1);
        arquivos.Find("[data-visor=imagem]").GetAttribute("src").Should().StartWith("data:image/svg+xml;base64,");
        // Pacotes (dono, 25/11/2026): a aba mostra o saldo e as sessões usadas de cada pacote do paciente.
        NaFila(t, () => t.Find("#aba-pacotes").Click());
        Esperar(t, () => t.FindAll("[data-pacotes-da-ficha] [data-pacote]").Count > 0);
        t.FindAll("[data-pacotes-da-ficha] [data-saldo]").Should().NotBeEmpty();
    }

    [Fact]
    public void Pacientes_abre_a_ficha_completa()
    {
        VerComoMaster();
        var t = Abrir<Pacientes>(x => x.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.Find("tr[data-linha]").Click());
        Esperar(t, () => t.FindAll("[data-acao=abrir-ficha]").Count > 0);
        t.Find("[data-acao=abrir-ficha]").GetAttribute("href").Should().StartWith("pacientes/");
    }

    /// <summary>Usa o modelo de receita como o médico: abre "Usar modelo" e clica no modelo pelo nome.</summary>
    private static void UsarModelo(IRenderedComponent<Atendimento> t, string nome)
    {
        NaFila(t, () => t.Find("#at-modelos").Click());
        NaFila(t, () => t.FindAll("[data-escolha-popout=at-modelos] [role=option]").First(o => o.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
    }

    [Fact]
    public async Task A_folha_do_atendimento_e_a_da_evolucao_saem_em_A4_com_as_partes_certas()
    {
        // Dono, 20/11/2026: o atendimento inteiro e a evolução (com os adendos) em folha A4, para imprimir ou salvar em PDF.
        var (id, linha) = await AtendimentoAbertoAsync();
        (await Servico.SalvarEvolucaoAsync(id, new EvolucaoInformada("Dor de garganta", null, new SinaisVitais(120, 80, 76, 37.2m, 98), "Orofaringe hiperemiada.\nConduta sintomática.", "J02.9"))).Ok.Should().BeTrue();
        (await Servico.PrescreverAsync(id, ["Paracetamol 750 mg — 1 comprimido de 8/8 h se dor"], null)).Ok.Should().BeTrue();

        var folha = RenderComponent<FolhaDoAtendimento>(p => p.Add(x => x.Id, id));
        Esperar(folha, () => folha.FindAll("[data-folha=atendimento]").Count == 1);
        folha.Find("[data-paciente]").TextContent.Should().Be(linha.Paciente);
        folha.Find("[data-parte=sinais]").TextContent.Should().Contain("PA 120×80 mmHg").And.Contain("FC 76 bpm");
        folha.Find("[data-parte=evolucao]").TextContent.Should().Contain("Conduta sintomática.");
        folha.FindAll("[data-parte=receitas] li").Should().ContainSingle();
        folha.FindAll("[data-cid]").Should().BeEmpty("o CID da evolução é do prontuário: só o autorizado (do atestado) vai ao papel");
        folha.FindAll("[data-acao=imprimir]").Should().ContainSingle();

        var evolucao = RenderComponent<FolhaDoAtendimento>(p => p.Add(x => x.Id, id).Add(x => x.Parte, "evolucao"));
        Esperar(evolucao, () => evolucao.FindAll("[data-folha=evolucao]").Count == 1);
        evolucao.Find("h2").TextContent.Should().Be("Evolução");
        evolucao.FindAll("[data-parte=receitas]").Should().BeEmpty("a folha da evolução não traz os documentos");
        // Teste de uso, 24/11/2026 (M3): a queixa e os sinais saem também na Evolução em A4, como na impressão de várias evoluções.
        evolucao.Find("[data-parte=queixa]").TextContent.Should().Contain("Dor de garganta");
        evolucao.Find("[data-parte=sinais]").TextContent.Should().Contain("PA 120×80 mmHg");
    }
}

