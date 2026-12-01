using AngleSharp.Dom;
using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Moldura;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Clinico;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// As telas do núcleo clínico sobre a prévia (dados fictícios): alergias e problemas estruturados, a busca de medicamento e o
/// alerta de alergia na receita, a central de documentos (número, código, 2ª via, cancelar com motivo), a conferência pelo código
/// e o registro LGPD de quem leu o prontuário. A regra é do núcleo (consultorio/clinico-nucleo); aqui só a tela.
/// </summary>
public class ClinicoTelaTests : ContextoDasTelas
{
    /// <summary>Quem atende na prévia é a médica fictícia ("ver como" Profissional); o Master só vê (D042).</summary>
    public ClinicoTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Consultorio => Services.GetRequiredService<IConsultorioNaTela>();

    private IClinicoNaTela Clinico => Services.GetRequiredService<IClinicoNaTela>();

    private async Task<(Guid AtendimentoId, Guid PacienteId)> AtendimentoAbertoAsync()
    {
        var fila = await Consultorio.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Consultorio.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return (r.Id!.Value, linha.PacienteId);
    }

    private static void Digitar(IRenderedFragment t, string seletor, string texto) => NaFila(t, () => t.Find(seletor).Input(texto));

    [Fact]
    public void Alergias_e_problemas_mostram_os_ativos_e_guardam_o_que_saiu_do_alerta()
    {
        var paciente = Guid.NewGuid();
        var t = RenderComponent<AlergiasEProblemas>(p => p.Add(x => x.PacienteId, paciente).Add(x => x.PodeEditar, true));
        Esperar(t, () => t.FindAll("[data-problemas-ativos] li").Count > 0);

        var ativos = t.FindAll("[data-problemas-ativos] li");
        ativos[0].GetAttribute("data-problema").Should().Be("Alergia", "a alergia vem primeiro");
        ativos[0].TextContent.Should().Contain("Dipirona").And.Contain("grave");
        t.Find("[data-fora-do-alerta] summary").TextContent.Should().Contain("(2)", "resolvido e engano saem do alerta, sem apagar");

        // Adicionar: sem descrição, a frase fica junto do campo; com descrição, entra ativo.
        NaFila(t, () => t.Find("[data-acao=adicionar-problema]").Click());
        NaFila(t, () => t.Find("[data-form-problema]").Submit());
        Esperar(t, () => t.Markup.Contains("Alergia a quê?", StringComparison.Ordinal));
        Digitar(t, "#cl-descricao", "Penicilina");
        NaFila(t, () => t.Find("[data-form-problema]").Submit());
        Esperar(t, () => t.FindAll("[data-problemas-ativos] li").Any(l => l.TextContent.Contains("Penicilina", StringComparison.Ordinal)));

        // Registrado por engano pede o motivo.
        var penicilina = t.FindAll("[data-problemas-ativos] li").First(l => l.TextContent.Contains("Penicilina", StringComparison.Ordinal));
        NaFila(t, () => penicilina.QuerySelector("[data-acao=engano]")!.Click());
        NaFila(t, () => t.Find("[data-form-engano]").Submit());
        Esperar(t, () => t.Markup.Contains("Diga por que foi engano", StringComparison.Ordinal));
        Digitar(t, "[data-form-engano] input", "Era de outro paciente");
        NaFila(t, () => t.Find("[data-form-engano]").Submit());
        Esperar(t, () => !t.FindAll("[data-problemas-ativos] li").Any(l => l.TextContent.Contains("Penicilina", StringComparison.Ordinal)));
        t.Find("[data-fora-do-alerta]").TextContent.Should().Contain("Penicilina").And.Contain("Era de outro paciente");
    }

    [Fact]
    public void Problema_ativo_mostra_o_CID_o_inicio_e_o_selo_acompanhar_e_o_Adicionar_os_recebe()
    {
        // Painel do paciente (fase 2): o problema traz o CID, desde quando (informado pelo médico) e o selo "acompanhar".
        var t = RenderComponent<AlergiasEProblemas>(p => p.Add(x => x.PacienteId, Guid.NewGuid()).Add(x => x.PodeEditar, true));
        Esperar(t, () => t.FindAll("[data-problemas-ativos] li").Count > 0);
        var has = t.FindAll("[data-problemas-ativos] li").First(l => l.TextContent.Contains("Hipertensão", StringComparison.Ordinal));
        has.QuerySelector("[data-cid-do-problema]")!.TextContent.Should().Be(" · I10");
        has.TextContent.Should().Contain("desde 03/");
        has.QuerySelector("[data-acompanhar-problema]").Should().NotBeNull();

        NaFila(t, () => t.Find("[data-acao=adicionar-problema]").Click());
        NaFila(t, () => t.Find("[data-tipo-problema=problema]").Click());
        Digitar(t, "#cl-descricao", "Diabetes tipo 2");
        Digitar(t, "#cl-cid", "E119");
        NaFila(t, () => t.Find("#cl-desde").Change("01/01/2099"));
        NaFila(t, () => t.Find("[data-form-problema]").Submit());
        Esperar(t, () => t.Markup.Contains("O início não pode ser depois de hoje", StringComparison.Ordinal));

        NaFila(t, () => t.Find("#cl-desde").Change("01/06/2021"));
        NaFila(t, () => t.Find("[data-acompanhar]").Change(true));
        NaFila(t, () => t.Find("[data-form-problema]").Submit());
        Esperar(t, () => t.FindAll("[data-problemas-ativos] li").Any(l => l.TextContent.Contains("Diabetes tipo 2", StringComparison.Ordinal)));
        var dm = t.FindAll("[data-problemas-ativos] li").First(l => l.TextContent.Contains("Diabetes tipo 2", StringComparison.Ordinal));
        dm.QuerySelector("[data-cid-do-problema]")!.TextContent.Should().Be(" · E11.9", "o CID sai no formato do CID-10");
        dm.TextContent.Should().Contain("desde 06/2021");
        dm.QuerySelector("[data-acompanhar-problema]").Should().NotBeNull();
    }

    [Fact]
    public void Quem_so_le_nao_ve_os_botoes()
    {
        var t = RenderComponent<AlergiasEProblemas>(p => p.Add(x => x.PacienteId, Guid.NewGuid()).Add(x => x.PodeEditar, false));
        Esperar(t, () => t.FindAll("[data-problemas-ativos] li").Count > 0);
        t.FindAll("[data-acao=adicionar-problema], [data-acao=resolver], [data-acao=engano]").Should().BeEmpty();
    }

    [Fact]
    public async Task Na_receita_a_busca_preenche_o_item_e_a_alergia_pede_confirmacao()
    {
        var (id, paciente) = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-busca-medicamento]").Count > 0 && t.FindAll("[data-alergia]").Count > 0);
        t.Find("[data-alergia]").TextContent.Should().Contain("Dipirona", "a faixa mostra a alergia estruturada");

        Digitar(t, "[data-campo-busca-medicamento]", "dipi");
        Esperar(t, () => t.FindAll("[data-medicamento]").Count > 0);
        NaFila(t, () => t.FindAll("[data-medicamento]")[0].Click());
        t.Find("[data-campo-itens]").GetAttribute("value").Should().StartWith("Dipirona monoidratada 500 mg");
        // M1 (teste de uso de 01/12/2026): a busca deixa o travessão; a posologia vem depois dele (sem ela, a receita não sai).
        var escolhido = t.Find("[data-campo-itens]").GetAttribute("value")!;
        NaFila(t, () => t.Find("[data-campo-itens]").Input(escolhido + "1 comprimido de 6/6 h se dor"));

        NaFila(t, () => t.Find("[data-acao=gerar-receita]").Click());
        Esperar(t, () => t.FindAll("[data-alerta-alergia]").Count == 1);
        t.FindAll("[data-prescricao]").Should().BeEmpty("com alergia ativa, nada é gerado sem a confirmação");
        t.Find("[data-alerta-alergia]").TextContent.Should().Contain("Dipirona · grave");

        // C38: mudar a receita apaga o aviso do texto antigo (o "Emitir mesmo assim" não vale para um texto não conferido).
        var conferido = t.Find("[data-campo-itens]").GetAttribute("value")!;
        NaFila(t, () => t.Find("[data-campo-itens]").Input("Paracetamol 750 mg"));
        Esperar(t, () => t.FindAll("[data-alerta-alergia]").Count == 0);
        NaFila(t, () => t.Find("[data-campo-itens]").Input(conferido));
        NaFila(t, () => t.Find("[data-acao=gerar-receita]").Click());
        Esperar(t, () => t.FindAll("[data-alerta-alergia]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=emitir-mesmo-assim]").Click());
        Esperar(t, () => t.FindAll("[data-prescricao]").Count == 1);
        t.FindAll("[data-alerta-alergia]").Should().BeEmpty();
        (await Clinico.AlertasDeAlergiaAsync(paciente, ["Paracetamol 750 mg"])).Should().BeEmpty("o que não bate não pede nada");
    }

    [Fact]
    public async Task A_central_tem_numero_codigo_segunda_via_e_cancela_com_motivo_e_a_conferencia_ve_cancelado()
    {
        var (id, paciente) = await AtendimentoAbertoAsync();
        (await Consultorio.PrescreverAsync(id, ["Paracetamol 750 mg — 1 comprimido de 8/8 h"], null)).Ok.Should().BeTrue();

        var t = RenderComponent<CDML.Web.Telas.Consultorio.Clinico.CentralDeDocumentos>(p => p.Add(x => x.PacienteId, paciente).Add(x => x.Paciente, "Paciente").Add(x => x.PodeCancelar, true));
        Esperar(t, () => t.FindAll("[data-documento-central]").Count > 0);
        var linha = t.Find("[data-documento-central=Receita]");
        linha.QuerySelector("td.num")!.TextContent.Should().MatchRegex(@"^\d{4}/\d{4}$");
        var codigo = linha.QuerySelector("[data-codigo]")!.TextContent;
        codigo.Should().MatchRegex("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$", "o mesmo formato do núcleo");

        // B1: a 2ª via é a MESMA folha da 1ª (a página limpa da emissão, montada do registro original), só com a marca "2ª via".
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        NaFila(t, () => t.Find("[data-documento-central=Receita] [data-acao=segunda-via]").Click());
        Esperar(t, () => nav.Uri.Contains("/2a-via", StringComparison.Ordinal));
        nav.Uri.Should().Contain($"consultorio/imprimir/{id}/2a-via?doc=receita&id=");

        static string Texto(IRenderedFragment f) => string.Join(' ', f.Find("[data-documento]").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        // A mesma folha: a 1ª e a 2ª via, com o mesmo documento (doc e id da URL), só o "/2a-via" muda.
        var via1 = RenderComponent<CDML.Web.Telas.Consultorio.Impressao>(p => p.Add(a => a.Id, id));
        Esperar(via1, () => via1.FindAll("[data-documento]").Count > 0);
        var via2 = RenderComponent<CDML.Web.Telas.Consultorio.Impressao>(p => p.Add(a => a.Id, id).Add(a => a.Copia, "2a-via"));
        Esperar(via2, () => via2.FindAll("[data-documento] [data-segunda-via]").Count == 1);
        via1.FindAll("[data-segunda-via]").Should().BeEmpty();
        Texto(via2).Replace("2ª via", string.Empty, StringComparison.Ordinal).Should().Be(Texto(via1),
            "a 2ª via traz o mesmo texto, paciente, data, itens, assinatura e registro da 1ª");
        Texto(via1).Should().Contain("Paracetamol");
        (await Clinico.DocumentosAsync(paciente)).Single(d => d.Codigo == codigo).SegundasVias.Should().Be(1, "a 2ª via conta na trilha");

        NaFila(t, () => t.Find("[data-documento-central=Receita] [data-acao=cancelar-documento]").Click());
        NaFila(t, () => t.Find("[data-form-cancelar]").Submit());
        Esperar(t, () => t.Markup.Contains("Diga o motivo", StringComparison.Ordinal));
        Digitar(t, "[data-form-cancelar] input", "Dose errada; nova receita emitida");
        NaFila(t, () => t.Find("[data-form-cancelar]").Submit());
        IElement Linha() => t.FindAll("[data-documento-central=Receita]").First(l => l.QuerySelector("[data-codigo]")!.TextContent == codigo);
        Esperar(t, () => Linha().GetAttribute("data-situacao") == "Cancelado");
        Linha().QuerySelector("[data-acao=segunda-via]").Should().BeNull("cancelado não tem 2ª via");
        Linha().TextContent.Should().Contain("Dose errada");

        var c = RenderComponent<ConferirDocumento>();
        Digitar(c, "#cf-codigo", codigo.ToLowerInvariant());
        NaFila(c, () => c.Find("[data-form-conferir]").Submit());
        Esperar(c, () => c.FindAll("[data-conferencia]").Count == 1);
        c.Find("[data-conferencia]").GetAttribute("data-conferencia").Should().Be("Cancelado");
        c.Find("[data-conferencia]").TextContent.Should().NotContain("Paracetamol", "a conferência não leva dado clínico");

        Digitar(c, "#cf-codigo", "ZZZZ-ZZZZ");
        NaFila(c, () => c.Find("[data-form-conferir]").Submit());
        Esperar(c, () => c.Find("[data-conferencia]").GetAttribute("data-conferencia") == "nao-encontrado");
    }

    [Fact]
    public void Quem_leu_o_prontuario_agrupa_por_paciente_e_por_usuario_e_filtra_pelo_nome()
    {
        var t = RenderComponent<LeiturasDoProntuario>();
        Esperar(t, () => t.FindAll("[data-grupo-leituras]").Count > 0);
        var total = int.Parse(t.Find("[data-total-leituras]").TextContent, System.Globalization.CultureInfo.InvariantCulture);
        total.Should().BeGreaterThan(0);
        t.FindAll("[data-grupo-leituras]").Select(g => g.GetAttribute("data-grupo-leituras")).Should().Contain("Marina Costa Ribeiro");

        NaFila(t, () => t.Find("[data-ver-por=usuario]").Click());
        t.FindAll("[data-grupo-leituras]").Select(g => g.GetAttribute("data-grupo-leituras")).Should().Contain("Dr. Caio Prado");

        NaFila(t, () => t.Find("[data-grupo-leituras='Dr. Caio Prado'] [data-acao=so-este]").Click());
        Esperar(t, () => t.FindAll("[data-filtro-ativo=usuario]").Count == 1);
        t.FindAll("[data-grupo-leituras]").Should().ContainSingle();
        t.Markup.Should().NotContain("Paracetamol").And.NotContain("Evolução:", "o registro mostra o acesso, nunca o conteúdo");
    }

    [Fact]
    public void Quem_leu_o_prontuario_so_aparece_no_menu_para_quem_tem_a_permissao()
    {
        bool Ve(Func<string, bool> pode) => MenuDoSistema.VisiveisPara(pode).SelectMany(g => g.Itens).Any(i => i.Href == "gestao/leituras-do-prontuario");

        Ve(href => href == "gestao/leituras-do-prontuario").Should().BeTrue();
        Ve(href => href != "gestao/leituras-do-prontuario").Should().BeFalse();
        typeof(LeiturasDoProntuario).GetCustomAttributes(typeof(CDML.Web.Entrada.Sessao.ExigePermissaoAttribute), false)
            .Cast<CDML.Web.Entrada.Sessao.ExigePermissaoAttribute>().Single().Permissao.Should().Be(PermissoesDoConsultorio.VerLeiturasDoProntuario);
    }
}
