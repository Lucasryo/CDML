using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Documentos;
using CDML.Web.Telas.Consultorio.Modelos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// Consultório v8 na tela, sobre a prévia (dados fictícios; hoje é 12/11/2026, 10h; a pessoa da prévia é a Dra. Lívia Moraes):
/// os documentos novos saem do atendimento e imprimem em página limpa, a receita de controle especial em 2 vias, a ficha
/// estruturada já vem com o modelo, os atalhos (repetir receita, frase pronta) e o Reimprimir na ficha. v116 (dono): a ficha
/// estruturada, o CID e os CIDs favoritos saíram da tela do atendimento; a ficha se testa no próprio componente (o recurso fica).
/// </summary>
public class DocumentosTelaTests : ContextoDasTelas
{
    public DocumentosTelaTests() => VerComoProfissional(); // quem atende na prévia é a médica fictícia; o Master só vê (D042)

    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto, Action<ComponentParameterCollectionBuilder<T>>? parametros = null)
        where T : IComponent
    {
        var t = parametros is null ? RenderComponent<T>() : RenderComponent(parametros);
        Esperar(t, () => pronto(t));
        return t;
    }

    private IConsultorioNaTela Consultorio => Services.GetRequiredService<IConsultorioNaTela>();

    private IDocumentosNaTela Documentos => Services.GetRequiredService<IDocumentosNaTela>();

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private async Task<(Guid AtendimentoId, LinhaDaFilaDoConsultorio Linha)> AtendimentoAbertoAsync()
    {
        var fila = await Consultorio.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Consultorio.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        await Consultorio.HistoricoAsync(linha.PacienteId);
        return (r.Id!.Value, linha);
    }

    private IRenderedComponent<Atendimento> Atendimento(Guid id) =>
        Abrir<Atendimento>(x => x.FindAll("[data-documentos-v8]").Count > 0 && x.FindAll("[data-campo-evolucao]").Count > 0, p => p.Add(a => a.Id, id));

    /// <summary>A ficha estruturada (o componente, que fica no sistema) sobre o atendimento aberto. Faz o papel de quem a
    /// hospeda: ao salvar, relê os extras e os devolve, como a tela fazia.</summary>
    private async Task<IRenderedComponent<FichasDoAtendimento>> FichaAsync(Guid id)
    {
        var extras = await Documentos.ExtrasAsync(id);
        IRenderedComponent<FichasDoAtendimento>? t = null;
        t = Abrir<FichasDoAtendimento>(x => x.FindAll("[data-ficha-estruturada]").Count > 0,
            p => p.Add(a => a.AtendimentoId, id).Add(a => a.PodeEditar, true).Add(a => a.Extras, extras)
                .Add(a => a.AoSalvar, async () =>
                {
                    var relidos = await Documentos.ExtrasAsync(id);
                    var tela = t ?? throw new InvalidOperationException("A ficha ainda não abriu.");
                    tela.SetParametersAndRender(q => q.Add(a => a.Extras, relidos));
                }));
        return t;
    }

    [Fact]
    public async Task A_ficha_estruturada_o_cid_e_os_cids_favoritos_nao_estao_mais_na_evolucao()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = Atendimento(id);
        t.FindAll("[data-ficha-estruturada]").Should().BeEmpty("v116 (dono): a ficha estruturada saiu da evolução");
        t.FindAll("#at-cid").Should().BeEmpty("v116 (dono): o CID saiu da evolução");
        t.FindAll("[data-cids-favoritos]").Should().BeEmpty();
        t.FindAll("#at-cid-atestado").Should().ContainSingle("o atestado continua com o CID dele");
        t.FindAll("[data-opcao^='ficha:']").Should().BeEmpty("o \"Usar modelo\" não oferece mais os modelos de ficha");
    }

    [Fact]
    public async Task O_laudo_sai_do_modelo_fica_na_lista_e_imprime_em_pagina_limpa()
    {
        var (id, linha) = await AtendimentoAbertoAsync();
        var t = Atendimento(id);
        t.FindAll(".botao--principal").Should().ContainSingle("Finalizar continua a única ação cheia do atendimento");

        NaFila(t, () => t.Find("[data-tipo-doc=Laudo]").Click());
        NaFila(t, () => t.Find("[data-modelo-texto='Relatório para o trabalho']").Click());
        t.Find("[data-campo-texto-doc]").GetAttribute("value").Should().StartWith("Paciente em acompanhamento");
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=emitir-documento]").Click());
        Esperar(t, () => t.FindAll("[data-documento-emitido]").Count == 1);
        t.Find("[data-documento-emitido]").TextContent.Should().Contain("Relatório para o trabalho", "v107: o laudo nasce com o nome do modelo como título").And.Contain("LD-2026-");
        var href = t.Find("[data-acao=imprimir-documento]").GetAttribute("href")!;
        href.Should().StartWith("consultorio/documento/");

        Nav.NavigateTo(href);
        var docId = Guid.Parse(href.Split('/')[^1]);
        var pagina = Abrir<ImpressaoDoDocumento>(x => x.FindAll("[data-documento]").Count > 0, p => p.Add(a => a.Id, docId));
        pagina.Find("[data-documento]").GetAttribute("data-documento").Should().Be(nameof(TipoDeDocumentoClinico.Laudo));
        pagina.Find("[data-paciente]").TextContent.Should().Be(linha.Paciente);
        pagina.Find("[data-texto]").TextContent.Should().Contain("Apto às atividades");
        pagina.FindAll(".botao--principal").Should().ContainSingle().Which.TextContent.Should().Be("Imprimir");
    }

    [Fact]
    public async Task O_cid_do_laudo_so_vai_com_a_concordancia_do_paciente()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = Atendimento(id);
        NaFila(t, () => t.Find("[data-tipo-doc=Encaminhamento]").Click());
        NaFila(t, () => t.Find("#doc-especialidade").Input("Ortopedia"));
        NaFila(t, () => t.Find("[data-campo-texto-doc]").Input("Lombalgia há 8 semanas sem melhora."));
        NaFila(t, () => t.Find("#doc-cid").Input("M54.5"));
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=emitir-documento]").Click());
        Esperar(t, () => t.FindAll("[data-erro-campo]").Count > 0);
        t.Find("[data-form-documento]").TextContent.Should().Contain("autorização do paciente");
        t.FindAll("[data-documento-emitido]").Should().BeEmpty("recusado, nada foi gravado");
    }

    [Fact]
    public async Task A_receita_de_controle_especial_imprime_duas_vias_com_comprador_e_fornecedor()
    {
        var (id, linha) = await AtendimentoAbertoAsync();
        var r = await Documentos.EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.ReceitaDeControleEspecial,
            Itens: ["Sertralina 50 mg, 30 (trinta) comprimidos. Tomar 1 pela manhã."]));
        r.Resultado.Ok.Should().BeTrue(r.Resultado.Mensagem);

        var pagina = Abrir<ImpressaoDoDocumento>(x => x.FindAll("[data-via]").Count > 0, p => p.Add(a => a.Id, r.Documento!.Id));
        pagina.FindAll("[data-via]").Select(v => v.GetAttribute("data-via")).Should().Equal("1ª via · farmácia", "2ª via · paciente");
        pagina.FindAll("[data-via] h2").Should().OnlyContain(h => h.TextContent == "Receita de Controle Especial", "o título que a Anvisa exige");
        pagina.FindAll("[data-comprador]").Should().HaveCount(2);
        pagina.FindAll("[data-fornecedor]").Should().HaveCount(2);
        pagina.FindAll("[data-via] [data-paciente]").Should().OnlyContain(p => p.TextContent == linha.Paciente);
        pagina.FindAll("[data-via] [data-cpf]").Should().HaveCount(2, "o modelo novo pede o CPF do paciente");
        pagina.FindAll("[data-via] > .dados > .dados__par > :is([data-paciente], [data-cpf])").Should()
            .HaveCount(4, "o paciente em linha corrida, cada par inteiro (ParDaFolha, v105), para a via caber numa página");
        pagina.FindAll("[data-via] [data-itens] li").Should().HaveCount(2).And.OnlyContain(li => li.TextContent.StartsWith("Sertralina", StringComparison.Ordinal));
        pagina.Find(".botao--principal").TextContent.Should().Be("Imprimir as 2 vias");
    }

    [Fact]
    public async Task O_termo_nasce_do_modelo_com_o_nome_do_paciente_e_linhas_de_assinatura()
    {
        var (id, linha) = await AtendimentoAbertoAsync();
        var t = Atendimento(id);
        NaFila(t, () => t.Find("[data-tipo-doc=TermoDeConsentimento]").Click());
        NaFila(t, () => t.Find("[data-modelo-texto='Infiltração no joelho']").Click());
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=emitir-documento]").Click());
        Esperar(t, () => t.FindAll("[data-documento-emitido]").Count == 1);

        var extras = (await Documentos.ExtrasAsync(id))!;
        var termo = extras.Documentos.Single();
        termo.Texto.Should().StartWith($"Eu, {linha.Paciente}, autorizo").And.Contain("12/11/2026").And.NotContain("{");
        var pagina = Abrir<ImpressaoDoDocumento>(x => x.FindAll("[data-documento]").Count > 0, p => p.Add(a => a.Id, termo.Id));
        pagina.FindAll("[data-assina-paciente]").Should().ContainSingle("o termo sai com a linha do paciente");
    }

    [Fact]
    public async Task A_ficha_estruturada_ja_vem_com_o_modelo_e_grava_as_respostas()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = await FichaAsync(id);
        // Fase 2: o cartão abre na evolução (modelo da especialidade); a anamnese fica a um clique, e a lista atrás de "Trocar modelo".
        NaFila(t, () => t.Find("[data-uso=Anamnese]").Click());
        t.Find("[data-modelo-atual]").GetAttribute("data-modelo-atual").Should().Be("Primeira consulta", "o modelo da profissional vem escolhido");
        NaFila(t, () => t.Find("[data-acao=trocar-modelo]").Click());
        t.Find("[data-modelo-ficha][aria-pressed=true]").GetAttribute("data-modelo-ficha").Should().Be("Primeira consulta", "o modelo da profissional vem escolhido");
        t.FindAll("[data-modelo-ficha]").Select(m => m.GetAttribute("data-modelo-ficha")).Should().Contain("Check-up adulto", "o modelo da especialidade também serve");

        NaFila(t, () => t.Find("[data-campo='Fuma?'] button").Click());
        NaFila(t, () => t.Find("#ficha-5").Input("98"));
        NaFila(t, () => t.Find("[data-acao=salvar-ficha]").Click());
        Esperar(t, () => t.FindAll("[data-ficha-salva]").Count == 1);

        var ficha = (await Documentos.ExtrasAsync(id))!.Fichas.Single();
        (ficha.Uso, ficha.Modelo).Should().Be((UsoDoModeloDeFicha.Anamnese, "Primeira consulta"));
        ficha.Resumo.Should().Contain("Fuma?: sim").And.Contain("Glicemia capilar: 98 mg/dL");
    }

    [Fact]
    public async Task Os_atalhos_repetem_a_receita_e_poem_a_frase()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = Atendimento(id);

        NaFila(t, () => t.Find("[data-acao=repetir-receita]").Click());
        t.Find("[data-campo-itens]").GetAttribute("value").Should().Contain("Dipirona 500 mg", "a última receita do paciente volta para conferir");
        t.FindAll("[data-prescricao]").Should().BeEmpty("repetir não emite nada sozinho");

        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Dor lombar melhor."));
        NaFila(t, () => t.Find("#at-frases").Click());
        NaFila(t, () => t.FindAll("[data-escolha-popout=at-frases] [role=option]").First(o => o.TextContent.Contains("Exame físico sem alterações.", StringComparison.Ordinal)).Click());
        t.Find("[data-campo-evolucao]").GetAttribute("value").Should().Be("Dor lombar melhor.\nExame físico sem alterações.");
    }

    [Fact]
    public async Task A_ficha_do_paciente_reimprime_os_documentos_do_atendimento()
    {
        var (id, linha) = await AtendimentoAbertoAsync();
        var laudo = await Documentos.EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Relatório fictício para a prévia."));
        laudo.Resultado.Ok.Should().BeTrue();
        (await Consultorio.PrescreverAsync(id, ["Paracetamol 750 mg, 1 comprimido de 6/6 h se dor"], null)).Ok.Should().BeTrue();

        Nav.NavigateTo($"pacientes/{linha.PacienteId}?aba=atendimentos");
        // A linha do atendimento na ficha leva o id do agendamento (como no motor, ConsultasDoConsultorio).
        var t = Abrir<FichaCompleta>(x => x.FindAll($"[data-atendimento='{linha.AgendamentoId}']").Count > 0, p => p.Add(a => a.Id, linha.PacienteId));
        NaFila(t, () => t.Find($"[data-atendimento='{linha.AgendamentoId}'] .ficha-lista__linha").Click());
        Esperar(t, () => t.FindAll("[data-acao=reimprimir]").Count >= 2);
        t.FindAll("[data-acao=reimprimir]").Select(b => b.GetAttribute("href")).Should()
            .Contain($"consultorio/documento/{laudo.Documento!.Id}").And.Contain(h => h!.StartsWith($"consultorio/imprimir/{id}?doc=receita&id=", StringComparison.Ordinal));
    }

    [Fact]
    public void Meus_modelos_tem_as_tres_abas_e_cria_um_modelo_de_ficha()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("consultorio/modelos?aba=fichas");
        var t = Abrir<MeusModelos>(x => x.FindAll("[data-modelo-ficha]").Count > 0);
        // v105: "Documentos e textos" é a primeira aba (o dono não achava onde criar modelo de documento).
        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.GetAttribute("id")).Should().Equal("aba-textos", "aba-fichas", "aba-cids", "aba-kits", "aba-atalhos");
        t.FindAll("[data-da-especialidade]").Should().ContainSingle("o Check-up adulto é da especialidade");

        NaFila(t, () => t.Find("[data-acao=nova-ficha]").Click());
        NaFila(t, () => t.Find("[data-acao=salvar-modelo-ficha]").Click());
        Esperar(t, () => t.FindAll("[data-form-modelo-ficha] [data-erro-campo], [data-form-modelo-ficha] .erro-msg").Count > 0);

        NaFila(t, () => t.Find("#mf-nome").Input("Retorno de hipertensão"));
        NaFila(t, () => t.Find("#mf-c0").Input("Toma o remédio todo dia?"));
        NaFila(t, () => t.Find("#mf-t0").Change(nameof(TipoDeCampo.SimNao)));
        NaFila(t, () => t.Find("#mf-c1").Input("PA em casa"));
        NaFila(t, () => t.Find("#mf-t1").Change(nameof(TipoDeCampo.Texto)));
        NaFila(t, () => t.Find("[data-acao=salvar-modelo-ficha]").Click());
        Esperar(t, () => t.FindAll("[data-modelo-ficha='Retorno de hipertensão']").Count == 1);
    }

    [Fact]
    public async Task O_laudo_sem_atendimento_sai_do_modelo_em_folha_A4_com_o_paciente_no_cabecalho_e_sem_chaves()
    {
        // Frente agenda-e-folhas, item 4 (dono, 20/11/2026): o laudo de Documentos (sem atendimento) sai em A4 como o do atendimento.
        var paciente = (await Services.GetRequiredService<IConsultorioNaTela>().FilaAsync()).Linhas[0];
        var modelo = await Documentos.SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Aptidão física",
            "Atesto que {paciente} está apto para atividade física em {data}. {profissional}."));
        modelo.Ok.Should().BeTrue(modelo.Mensagem);

        var emitido = await Documentos.EmitirSemAtendimentoAsync(paciente.PacienteId, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, ModeloId: modelo.Id));
        emitido.Resultado.Ok.Should().BeTrue(emitido.Resultado.Mensagem);
        emitido.Documento!.AtendimentoId.Should().BeNull();

        var pagina = Abrir<ImpressaoDoDocumento>(x => x.FindAll("[data-documento]").Count > 0, p => p.Add(a => a.Id, emitido.Documento.Id));
        pagina.Find("[data-documento]").GetAttribute("data-documento").Should().Be(nameof(TipoDeDocumentoClinico.Laudo));
        // Dono (27/11): modelo é texto puro (a chave some ao gravar) e o paciente sai no cabeçalho da folha.
        pagina.Find("[data-texto]").TextContent.Should().Contain("Atesto que está apto para atividade física em.").And.NotContain("{").And.NotContain("[falta");
        pagina.Markup.Should().Contain(paciente.Paciente, "o paciente está no cabeçalho da folha");
        pagina.Markup.Should().Contain("Voltar aos documentos", "sem atendimento, a folha volta à tela de documentos");
    }

    [Fact]
    public async Task Modelos_por_especialidade_a_evolucao_abre_no_da_especialidade_troca_grava_e_sai_na_folha_A4()
    {
        // Fase 2 da nova evolução: o catálogo das 12 especialidades; a profissional da prévia é de Clínica geral.
        var (id, _) = await AtendimentoAbertoAsync();
        var t = await FichaAsync(id);
        t.Find("[data-uso=Evolucao]").GetAttribute("aria-pressed").Should().Be("true", "o cartão abre na evolução");
        t.Find("[data-modelo-atual]").GetAttribute("data-modelo-atual").Should().Be("Retorno de lombalgia", "o modelo próprio da profissional continua mandando");

        NaFila(t, () => t.Find("[data-acao=trocar-modelo]").Click());
        NaFila(t, () => t.Find("[data-modelo-ficha='Evolução · Clínica geral']").Click());
        t.Find("[data-modelo-atual]").TextContent.Should().Contain("Evolução · Clínica geral").And.Contain("Modelo sugerido para você.");

        NaFila(t, () => t.Find("[data-acao=trocar-modelo]").Click());
        var nomes = t.FindAll("[data-modelo-ficha]").Select(m => m.GetAttribute("data-modelo-ficha")).ToList();
        nomes.Where(n => n!.StartsWith("Evolução · ", StringComparison.Ordinal)).Should().HaveCount(12, "as 12 especialidades do cadastro");
        NaFila(t, () => t.Find("[data-modelo-ficha='Evolução · Pediatria']").Click());
        t.Find("[data-modelo-atual]").GetAttribute("data-modelo-atual").Should().Be("Evolução · Pediatria");
        t.FindAll("[data-modelo-ficha]").Should().BeEmpty("escolhido, a lista fecha");

        NaFila(t, () => t.FindAll("label").First(l => l.TextContent.StartsWith("Perímetro cefálico", StringComparison.Ordinal)).ParentElement!.QuerySelector("input")!.Input("51"));
        NaFila(t, () => t.Find("[data-campo='Vacinas em dia?'] button").Click());
        NaFila(t, () => t.Find("[data-acao=salvar-ficha]").Click());
        Esperar(t, () => t.FindAll("[data-ficha-salva]").Count == 1);
        var ficha = (await Documentos.ExtrasAsync(id))!.Fichas.Single(f => f.Uso == CDML.Dominio.Consultorio.UsoDoModeloDeFicha.Evolucao);
        ficha.Modelo.Should().Be("Evolução · Pediatria");
        ficha.Resumo.Should().Contain("Perímetro cefálico: 51 cm").And.Contain("Vacinas em dia?: sim");

        Atendimento(id).Find("[data-acao=folha-da-evolucao]").GetAttribute("href").Should().EndWith($"consultorio/atendimento/{id}/folha/evolucao", "uma porta só: a folha A4 que já existe");
        Nav.NavigateTo($"consultorio/atendimento/{id}/folha/evolucao");
        var folha = Abrir<FolhaDoAtendimento>(x => x.FindAll("[data-campos-do-modelo]").Count == 1, p => p.Add(a => a.Id, id).Add(a => a.Parte, "evolucao"));
        folha.Find("[data-modelo-na-folha]").TextContent.Should().Be("Evolução · Pediatria");
        var campos = folha.Find("[data-campos-do-modelo]").TextContent;
        campos.Should().Contain("Perímetro cefálico").And.Contain("51 cm").And.Contain("Vacinas em dia?");
    }
}
