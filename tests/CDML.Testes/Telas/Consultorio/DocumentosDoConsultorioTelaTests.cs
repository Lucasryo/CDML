using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// Consultório › Documentos sobre a prévia (hoje 12/11/2026; a pessoa da prévia está ligada à Dra. Lívia Moraes): os pacientes
/// de hoje, a emissão pelo atendimento do dia (o núcleo só emite dentro de um atendimento), a lista dos emitidos com Reimprimir,
/// e a folha A4 de toda impressão.
/// </summary>
public class DocumentosDoConsultorioTelaTests : ContextoDasTelas
{
    /// <summary>Quem atende na prévia é a médica fictícia ("ver como" Profissional); o Master só vê (D042).</summary>
    public DocumentosDoConsultorioTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Servico => Services.GetRequiredService<IConsultorioNaTela>();

    [Fact]
    public void A_tela_lista_os_pacientes_de_hoje_na_largura_toda_e_o_paciente_abre_no_popout_grande()
    {
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll("[data-pacientes-do-dia] tr[data-paciente]").Count > 0);
        t.Find("h1").TextContent.Should().Be("Documentos");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll("[data-detalhe-grande]").Should().BeEmpty("sem paciente escolhido, só a lista (telas-grandes.md)");
        t.FindAll(".documentos-grade, .documentos-pacientes").Should().BeEmpty("o painel estreito ao lado da lista saiu");

        var nome = t.Find("[data-pacientes-do-dia] tr[data-paciente]").GetAttribute("data-paciente")!;
        NaFila(t, () => t.Find($"tr[data-paciente='{nome}']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-central-de-documentos]").Count == 1);
        t.Find("[data-flutuante=detalhe-grande]").ClassList.Should().Contain("modal--detalhe");
        t.Find("[data-flutuante=detalhe-grande] h2").TextContent.Should().Contain(nome);
    }

    [Fact]
    public async Task Paciente_que_ainda_nao_entrou_abre_o_atendimento_do_dia_e_a_receita_sai_para_reimprimir()
    {
        var fila = await Servico.FilaAsync();
        var aguardando = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"[data-paciente='{aguardando.Paciente}']").Count > 0);

        NaFila(t, () => t.Find($"[data-paciente='{aguardando.Paciente}']").Click());
        Esperar(t, () => t.FindAll("[data-acao=abrir-para-emitir]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=abrir-para-emitir]").Click());
        Esperar(t, () => t.FindAll("[data-tipos]").Count == 1);
        Esperar(t, () => t.FindAll("[data-lista-central], [data-sem-emitidos]").Count == 1);
        var receitasAntes = t.FindAll("[data-documento-central=Receita]").Count;

        NaFila(t, () => t.Find("[data-tipo=receita]").Click());
        t.FindAll("[data-flutuante=detalhe-grande]").Should().BeEmpty("um pop-out por vez: o formulário toma o lugar do detalhe");
        // Paracetamol: a prévia tem alergia a Dipirona em todo paciente (o alerta tem o teste dele, abaixo).
        NaFila(t, () => t.Find("[data-campo-itens]").Input("Paracetamol 750 mg — 1 comprimido de 8/8 h se dor, por 3 dias"));
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=emitir-receita]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=emitir]").Count == 0);
        // O detalhe do paciente volta, e a receita entra na central de documentos, com número, código e a 2ª via (que substitui o antigo "Reimprimir").
        Esperar(t, () => t.FindAll("[data-documento-central=Receita] [data-acao=segunda-via]").Count > 0);
        t.Find("[data-documento-central=Receita] [data-codigo]").TextContent.Should().NotBeNullOrWhiteSpace();
        Esperar(t, () => t.FindAll("[data-documento-central=Receita]").Count == receitasAntes + 1);
    }

    [Fact]
    public async Task Na_receita_do_popout_a_alergia_pede_confirmacao_dentro_da_janela()
    {
        var fila = await Servico.FilaAsync();
        var aguardando = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        (await Servico.IniciarAsync(aguardando.AgendamentoId)).Ok.Should().BeTrue();
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"[data-paciente='{aguardando.Paciente}']").Count > 0);
        NaFila(t, () => t.Find($"[data-paciente='{aguardando.Paciente}']").Click());
        Esperar(t, () => t.FindAll("[data-tipos]").Count == 1);

        NaFila(t, () => t.Find("[data-tipo=receita]").Click());
        t.FindAll("[data-flutuante=emitir] [data-busca-medicamento]").Should().ContainSingle("a busca da base fica dentro do pop-out");
        NaFila(t, () => t.Find("[data-campo-itens]").Input("Dipirona 500 mg — 1 comprimido de 6/6 h se dor"));
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=emitir-receita]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=emitir] [data-alerta-alergia]").Count == 1);
        t.FindAll("[data-flutuante=emitir] .flutua__pe .botao--principal").Should().BeEmpty("com o alerta aberto, a única porta é Emitir mesmo assim ou Revisar");

        NaFila(t, () => t.Find("[data-acao=emitir-mesmo-assim]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=emitir]").Count == 0);
    }

    [Fact]
    public async Task O_tipo_escolhido_abre_o_popout_de_acao_com_resumo_ao_vivo_e_cancelar_fecha()
    {
        var fila = await Servico.FilaAsync();
        var aguardando = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        (await Servico.IniciarAsync(aguardando.AgendamentoId)).Ok.Should().BeTrue();
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"[data-paciente='{aguardando.Paciente}']").Count > 0);
        NaFila(t, () => t.Find($"[data-paciente='{aguardando.Paciente}']").Click());
        Esperar(t, () => t.FindAll("[data-tipos]").Count == 1);

        NaFila(t, () => t.Find("[data-tipo=atestado]").Click());
        var janela = t.Find("[data-flutuante=emitir]");
        janela.ClassList.Should().Contain("modal--acao");
        janela.GetAttribute("role").Should().Be("dialog");
        janela.QuerySelector(".flutua__miniatura").Should().NotBeNull("a miniatura é o ícone do tipo de documento");
        janela.QuerySelectorAll(".botao--principal").Should().ContainSingle("uma ação principal, no rodapé");
        janela.QuerySelector(".flutua__pe .botao--principal")!.TextContent.Should().Contain("Emitir atestado");

        NaFila(t, () => t.Find("#dc-dias").Input("3"));
        t.Find("[data-resumo=dias]").TextContent.Should().Contain("3 dias", "o resumo acompanha o campo");

        NaFila(t, () => t.FindAll(".flutua__pe .botao").First(b => b.TextContent.Contains("Cancelar", StringComparison.Ordinal)).Click());
        t.FindAll("[data-flutuante=emitir]").Should().BeEmpty();
    }

    [Fact]
    public async Task O_filtro_por_tipo_deixa_so_o_tipo_escolhido_entre_os_emitidos()
    {
        var fila = await Servico.FilaAsync();
        var aguardando = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        (await Servico.IniciarAsync(aguardando.AgendamentoId)).Ok.Should().BeTrue();
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"[data-paciente='{aguardando.Paciente}']").Count > 0);
        NaFila(t, () => t.Find($"[data-paciente='{aguardando.Paciente}']").Click());
        const string Linhas = "[data-lista-central] tr[data-documento-central]";
        Esperar(t, () => t.FindAll(Linhas).Count > 0);
        var tipo = t.Find(Linhas).GetAttribute("data-documento-central")!;
        NaFila(t, () => t.Find("#dc-filtro-tipo").Change(tipo));
        t.FindAll(Linhas).Should().NotBeEmpty().And.OnlyContain(tr => tr.GetAttribute("data-documento-central") == tipo);
        var outro = Enum.GetNames<TipoNaCentral>().First(n => n != tipo);
        NaFila(t, () => t.Find("#dc-filtro-tipo").Change(outro));
        t.FindAll(Linhas).Should().OnlyContain(tr => tr.GetAttribute("data-documento-central") == outro);
    }

    [Fact]
    public void Toda_impressao_ocupa_a_folha_A4()
    {
        var raiz = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(raiz, "CDML.sln"))) raiz = Path.GetDirectoryName(raiz)!;
        var css = File.ReadAllText(Path.Combine(raiz, "src", "CDML.Web", "wwwroot", "css", "impressao-a4.css"));
        // Documento, não página da web (dono, 23/11/2026): A4 com margens reais e caixas de margem (sem o cabeçalho e o rodapé do
        // navegador; "Página X de Y" e o pé da clínica).
        css.Should().Contain("size: A4;").And.Contain("margin: 18mm 20mm 24mm;").And.Contain("@top-center").And.Contain("counter(pages)");
        css.Should().NotContain("termica", "a senha de chegada saiu: não há mais papel de 80 mm");
        var app = File.ReadAllText(Path.Combine(raiz, "src", "CDML.Web", "Components", "App.razor"));
        app.Split('\n').Last(l => l.Contains("rel=\"stylesheet\"", StringComparison.Ordinal)).Should().Contain("impressao-a4.css", "a folha A4 vence as regras de impressão de cada tela");
    }

    // ───── Novo documento: o fluxo guiado com a folha A4 ao vivo (Documentos profissionais, dono, 26/11/2026) ─────

    private static void Proximo(Bunit.IRenderedComponent<EmissaoDeDocumentos> t) => NaFila(t, () => t.Find("[data-fluxo=novo-documento] [data-acao=fluxo-principal]").Click());

    private static string Onde(Bunit.IRenderedComponent<EmissaoDeDocumentos> t) => t.Find("[data-fluxo-onde]").TextContent;

    [Fact]
    public async Task Novo_documento_vem_com_o_paciente_e_o_atestado_sai_pela_previa_na_folha_A4_com_a_impressao_aberta()
    {
        var nome = (await Servico.FilaAsync()).Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando).Paciente;
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"tr[data-paciente='{nome}']").Count > 0);
        NaFila(t, () => t.Find($"tr[data-paciente='{nome}']").Click());
        Esperar(t, () => t.FindAll("[data-acao=novo-documento-do-paciente]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=novo-documento-do-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=novo-documento]").Count == 1);
        t.FindAll("[data-flutuante=detalhe-grande]").Should().BeEmpty("um pop-out por vez");

        // O paciente que a tela já sabe: o fluxo começa no Tipo, e a folha ao lado já tem o nome dele.
        Onde(t).Should().Contain("Tipo e modelo").And.Contain(nome);
        Esperar(t, () => t.FindAll("[data-folha-ao-lado] [data-paciente]").Count == 1);
        t.Find("[data-folha-ao-lado] [data-paciente]").TextContent.Should().Be(nome);

        NaFila(t, () => t.Find("[data-fluxo-pilulas=nd-tipo] [data-valor=atestado]").Click());
        Proximo(t);
        t.Find("#nd-dias").GetAttribute("value").Should().Be("1", "um dia é o comum");
        // A folha ao vivo é a do atestado: a mesma frase da impressão.
        t.Find("[data-folha-ao-lado] [data-documento=atestado]").TextContent.Should().Contain("1 (um) dia");
        Proximo(t);
        Onde(t).Should().Contain("Prévia");
        t.FindAll("[data-folha-viva] [data-documento=atestado]").Should().ContainSingle("a prévia é a folha da impressão");

        Proximo(t); // Emitir e imprimir
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        t.WaitForAssertion(() => nav.Uri.Should().Contain("consultorio/imprimir/documento/").And.Contain("doc=atestado").And.Contain("imprimir=1"), TimeSpan.FromSeconds(5));

        var id = Guid.Parse(nav.Uri.Split("documento/")[1].Split('?')[0]);
        var folha = RenderComponent<CDML.Web.Telas.Consultorio.Impressao>(p => p.Add(x => x.DocumentoId, id));
        Esperar(folha, () => folha.FindAll("[data-documento=atestado]").Count == 1);
        folha.Find("[data-paciente]").TextContent.Should().Be(nome);
        folha.Markup.Should().Contain("Voltar aos documentos", "sem atendimento, volta à tela de documentos");
    }

    [Fact]
    public void Novo_documento_sem_paciente_nao_anda_e_diz_por_que()
    {
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll("[data-acao=novo-documento]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=novo-documento]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=novo-documento]").Count == 1);
        Onde(t).Should().Contain("Passo 1 de").And.Contain("Paciente");
        t.Find("[data-fluxo=novo-documento] [data-acao=fluxo-principal]").HasAttribute("disabled").Should().BeTrue("sem o paciente, o fluxo espera");
        t.Markup.Should().Contain("Escolha o paciente.");
    }

    [Fact]
    public async Task O_texto_insere_o_campo_da_ficha_e_a_previa_destaca_o_que_falta()
    {
        var nome = (await Servico.FilaAsync()).Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando).Paciente;
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"tr[data-paciente='{nome}']").Count > 0);
        NaFila(t, () => t.Find($"tr[data-paciente='{nome}']").Click());
        Esperar(t, () => t.FindAll("[data-acao=novo-documento-do-paciente]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=novo-documento-do-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=novo-documento]").Count == 1);
        NaFila(t, () => t.Find("[data-fluxo-pilulas=nd-tipo] [data-valor=laudo]").Click());
        Proximo(t);
        Esperar(t, () => t.FindAll("[data-inserir-campo] [data-marcador=cpf]").Count == 1);
        t.FindAll("[data-inserir-campo] [data-marcador=dias]").Should().BeEmpty("os dias de afastamento são só do atestado");

        // O texto com o marcador: a folha ao vivo mostra o valor da ficha ou, sem ele, "falta … na ficha".
        NaFila(t, () => t.Find("#nd-texto").Input("Paciente {nome}, CPF {cpf}, avaliado nesta data."));
        var folha = t.Find("[data-folha-ao-lado] [data-texto]").TextContent;
        folha.Should().Contain(nome).And.NotContain("{nome}");
        var semCpf = t.FindAll("[data-folha-ao-lado] [data-campo-faltando=cpf]").Count == 1;
        if (semCpf) t.Find("[data-folha-ao-lado] [data-campo-faltando=cpf]").TextContent.Should().Be("falta CPF na ficha");
        else folha.Should().NotContain("{cpf}").And.NotContain("[falta");
    }

    [Fact]
    public async Task Endereco_que_falta_na_ficha_aparece_na_folha_e_a_previa_avisa_com_o_atalho()
    {
        // Qualidade, 26/11/2026: a ficha escreve "endereco" (constante) e o menu "endereço"; os dois são o mesmo campo.
        var bento = (await Servico.FilaAsync()).Linhas.FirstOrDefault(l => l.Paciente == "Bento Arruda Lins");
        bento.Should().NotBeNull("a prévia tem Bento Arruda Lins sem endereço na ficha");
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll("tr[data-paciente='Bento Arruda Lins']").Count > 0);
        NaFila(t, () => t.Find("tr[data-paciente='Bento Arruda Lins']").Click());
        Esperar(t, () => t.FindAll("[data-acao=novo-documento-do-paciente]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=novo-documento-do-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=novo-documento]").Count == 1);
        NaFila(t, () => t.Find("[data-fluxo-pilulas=nd-tipo] [data-valor=laudo]").Click());
        Proximo(t);
        NaFila(t, () => t.Find("#nd-texto").Input("Residente em {endereço}."));
        t.Find("[data-folha-ao-lado] [data-campo-faltando=endereco]").TextContent.Should().Be("falta endereço na ficha");
        Proximo(t);
        Onde(t).Should().Contain("Prévia");
        t.FindAll("[data-previa-falta]").Should().ContainSingle("a prévia avisa o que sai escrito \"falta\"");
        t.FindAll("[data-previa-falta] [data-acao=completar-ficha]").Should().ContainSingle("com o atalho para completar a ficha");
    }

    [Fact]
    public void O_Master_emite_em_nome_e_escolhe_quem_assina()
    {
        VerComoMaster();
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll("[data-acao=novo-documento]").Count == 1);
        var botao = t.Find("[data-acao=novo-documento]");
        botao.HasAttribute("disabled").Should().BeFalse("o Master emite em nome do profissional (permissão nova, dono 26/11/2026)");
    }
}
