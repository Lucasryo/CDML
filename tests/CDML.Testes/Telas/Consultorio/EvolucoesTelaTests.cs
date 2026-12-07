using Bunit;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Evolucoes;
using CDML.Web.Telas.Consultorio.Modelos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// As evoluções anteriores na tela (dono, 22/11/2026; prévia, dados fictícios): no atendimento, o pop-out grande com anterior e
/// próxima e a comparação lado a lado com a de hoje, "Copiar a última evolução" (pergunta antes de substituir) e "Usar modelo";
/// a impressão em A4 (todas, escolhidas); a recepção com "Ver e imprimir evoluções" lendo e imprimindo pela ficha; e o modelo
/// da evolução em Meus modelos com "Compartilhar com a clínica". A regra é do motor (ConsultorioNoBancoTests.Evolucoes).
/// </summary>
public class EvolucoesTelaTests : ContextoDasTelas
{
    public EvolucoesTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Consultorio => Services.GetRequiredService<IConsultorioNaTela>();

    private async Task<(Guid AtendimentoId, Guid PacienteId)> AtendimentoAbertoAsync()
    {
        var fila = await Consultorio.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Consultorio.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return (r.Id!.Value, linha.PacienteId);
    }

    [Fact]
    public async Task No_atendimento_abre_as_anteriores_navega_e_compara_lado_a_lado_com_a_de_hoje()
    {
        var (id, paciente) = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-ferramentas-da-evolucao]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Hoje: dor lombar melhor."));
        NaFila(t, () => t.Find("#aba-anteriores").Click());
        Esperar(t, () => t.FindAll("[data-evolucoes-anteriores][data-no-lugar] [data-evolucao-anterior]").Count == 1);
        t.Find("[data-posicao]").TextContent.Should().StartWith("1 de 3");
        NaFila(t, () => t.Find("[data-acao=evolucao-anterior]").Click());
        t.Find("[data-posicao]").TextContent.Should().StartWith("2 de 3");
        NaFila(t, () => t.Find("[data-acao=comparar]").Click());
        t.FindAll(".evolucoes-lado-a-lado [data-evolucao-anterior]").Should().ContainSingle();
        t.Find("[data-evolucao-de-hoje]").TextContent.Should().Contain("Hoje: dor lombar melhor.");
        t.Find("[data-acao=imprimir-esta]").GetAttribute("href").Should().Be($"pacientes/{paciente}/evolucoes/imprimir?ids={t.Find("[data-evolucao-anterior]").GetAttribute("data-evolucao-anterior")}");
        t.Find("[data-acao=imprimir-todas]").GetAttribute("target").Should().Be("_blank", "a impressão abre ao lado; o atendimento continua");
    }

    [Fact]
    public async Task Copiar_a_ultima_pergunta_antes_de_substituir_e_traz_o_texto_editavel()
    {
        var perguntas = ResponderSimATudo();
        var (id, _) = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-acao=copiar-ultima]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Rascunho de hoje"));
        NaFila(t, () => t.Find("[data-acao=copiar-ultima]").Click());
        Esperar(t, () => t.FindAll("[data-aviso-da-copia]").Count == 1);
        perguntas.Should().ContainSingle(p => p == "Substituir a evolução de hoje?");
        t.Find("[data-campo-evolucao]").GetAttribute("value").Should().StartWith("Exame físico sem alterações relevantes");
        t.Find("[data-aviso-da-copia]").TextContent.Should().Contain("Confira e ajuste");
        t.FindAll("[data-usar-modelo]").Should().ContainSingle("os modelos do médico, da clínica e da especialidade");
    }

    [Fact]
    public async Task A_impressao_mostra_as_folhas_de_todas_ou_das_escolhidas_e_registra_ao_imprimir()
    {
        var (_, paciente) = await AtendimentoAbertoAsync();
        var t = RenderComponent<ImpressaoDasEvolucoes>(p => p.Add(x => x.PacienteId, paciente));
        Esperar(t, () => t.FindAll("[data-folha-evolucao]").Count == 3);
        NaFila(t, () => t.FindAll("[role=radio], [data-escolha-evolucoes] button").First(b => b.TextContent.Trim() == "Escolher").Click());
        Esperar(t, () => t.FindAll("[data-escolher]").Count == 3);
        t.FindAll("[data-folha-evolucao]").Should().BeEmpty("nada escolhido, nada na folha");
        NaFila(t, () => t.FindAll("[data-escolher]")[0].Click());
        t.FindAll("[data-folha-evolucao]").Should().ContainSingle();
        NaFila(t, () => t.Find("[data-acao=imprimir-evolucoes]").Click());
        Esperar(t, () => t.FindAll("[data-gerada-por]").Count == 1);
        t.Find("[data-gerada-por]").TextContent.Should().Contain("uma evolução");
    }

    [Fact]
    public async Task A_recepcao_com_a_permissao_le_e_imprime_pela_ficha_sem_editar()
    {
        var (_, paciente) = await AtendimentoAbertoAsync();
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pacientes/{paciente}?aba=evolucoes");
        var t = RenderComponent<FichaCompleta>(p => p.Add(x => x.Id, paciente));
        Esperar(t, () => t.FindAll("[data-evolucoes-da-ficha] [data-evolucao]").Count == 3);
        t.Find("[data-acao=imprimir-evolucoes-da-ficha]").GetAttribute("href").Should().Be($"pacientes/{paciente}/evolucoes/imprimir");
        NaFila(t, () => t.FindAll("[data-evolucoes-da-ficha] [data-evolucao]")[1].Click());
        Esperar(t, () => t.FindAll("[data-evolucao-anterior]").Count == 1);
        t.FindAll("[data-acao=comparar], [data-campo-evolucao], [data-acao=copiar-ultima]").Should().BeEmpty("a recepção só lê e imprime");
        t.Find("[data-posicao]").TextContent.Should().StartWith("2 de 3", "abre na evolução clicada");
    }

    [Fact]
    public void Meus_modelos_tem_o_modelo_da_evolucao_e_o_compartilhar()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("consultorio/modelos?aba=textos");
        var t = RenderComponent<MeusModelos>();
        Esperar(t, () => t.FindAll("[data-grupo-texto=ModeloDaEvolucao]").Count == 1);
        t.Find("[data-grupo-texto=ModeloDaEvolucao]").TextContent.Should().Contain("Consulta de rotina").And.NotContain("Retorno de hipertensão", "o do colega não é meu");
        NaFila(t, () => t.Find("[data-acao=novo-texto]").Click());
        NaFila(t, () => t.Find("#mt-tipo").Change(nameof(TipoDeModeloDeTexto.ModeloDaEvolucao)));
        t.FindAll("[data-compartilhar]").Should().ContainSingle();
    }

    [Fact]
    public async Task Salvar_como_modelo_pede_o_nome_mostra_o_repetido_junto_do_campo_e_o_novo_vai_para_o_usar_modelo()
    {
        // Dono, 06/12/2026: "crie também a opção de criar modelo de evolução, para assim os médicos conseguirem replicar as evoluções".
        var (id, _) = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-campo-evolucao]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input(""));
        t.FindAll("[data-acao=salvar-modelo-da-evolucao]").Should().BeEmpty("sem texto não há o que salvar: o botão só aparece com a evolução escrita");

        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Queixa: dor lombar\nPA: ___ mmHg"));
        t.Find("[data-lacunas-a-completar]").TextContent.Should().Be("1 lacuna a completar");
        t.Find("[data-lacunas-de=at-texto]").GetAttribute("data-lacunas").Should().Be("23:3", "a posição da lacuna para o F2 vem do motor");
        NaFila(t, () => t.Find("[data-acao=salvar-modelo-da-evolucao]").Click());
        Esperar(t, () => t.FindAll("[data-form-modelo-da-evolucao]").Count == 1);
        t.FindAll("[data-form-modelo-da-evolucao] [data-compartilhar-modelo]").Should().ContainSingle("o modelo da evolução se compartilha com a clínica");

        NaFila(t, () => t.Find("#at-texto-modelo-nome").Input("consulta de ROTINA"));
        NaFila(t, () => t.Find("[data-form-modelo-da-evolucao]").Submit());
        Esperar(t, () => t.FindAll("[data-acao=atualizar-modelo-existente]").Count == 1);
        t.Find("[data-form-modelo-da-evolucao]").TextContent.Should().Contain(CDML.Aplicacao.Consultorio.Modelos.ModelosDaEvolucao.FraseNomeRepetido);
        NaFila(t, () => t.Find("#at-texto-modelo-nome").Input("Lombalgia de retorno"));
        t.FindAll("[data-acao=atualizar-modelo-existente]").Should().BeEmpty("o erro some quando a pessoa troca o nome");

        NaFila(t, () => t.Find("[data-form-modelo-da-evolucao]").Submit());
        Esperar(t, () => t.FindAll("[data-form-modelo-da-evolucao]").Count == 0);
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto.Contains("Lombalgia de retorno", StringComparison.Ordinal));
        NaFila(t, () => t.Find("#at-modelo-evolucao").Click());
        Esperar(t, () => t.FindAll("[data-opcao^='texto:']").Any(o => o.TextContent.Contains("Lombalgia de retorno", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Atualizar_o_existente_troca_o_texto_do_modelo_do_mesmo_nome()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-campo-evolucao]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Queixa: ___\nConduta: repouso relativo."));
        NaFila(t, () => t.Find("[data-acao=salvar-modelo-da-evolucao]").Click());
        NaFila(t, () => t.Find("#at-texto-modelo-nome").Input("Consulta de rotina"));
        NaFila(t, () => t.Find("[data-form-modelo-da-evolucao]").Submit());
        Esperar(t, () => t.FindAll("[data-acao=atualizar-modelo-existente]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=atualizar-modelo-existente]").Click());
        Esperar(t, () => t.FindAll("[data-form-modelo-da-evolucao]").Count == 0);
        var modelos = await Services.GetRequiredService<IEvolucoesNaTela>().ModelosAsync();
        modelos.Where(m => m.Meu && m.Nome == "Consulta de rotina").Should().ContainSingle().Which.Texto.Should().Be("Queixa: ___\nConduta: repouso relativo.");
    }

    [Fact]
    public async Task Usar_modelo_traz_o_texto_com_as_lacunas_marcadas_e_leva_o_cursor_a_primeira()
    {
        var (id, _) = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-usar-modelo]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input(""));
        NaFila(t, () => t.Find("#at-modelo-evolucao").Click());
        Esperar(t, () => t.FindAll("[data-opcao^='texto:']").Any(o => o.TextContent.Contains("Consulta de rotina", StringComparison.Ordinal)));
        NaFila(t, () => t.FindAll("[data-opcao^='texto:']").First(o => o.TextContent.Contains("Consulta de rotina", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-lacunas-a-completar]").Count == 1);
        t.Find("[data-campo-evolucao]").GetAttribute("value").Should().StartWith("Queixa: ___");
        t.Find("[data-lacunas-a-completar]").TextContent.Should().Be("6 lacunas a completar");
        JSInterop.VerifyInvoke("cdmlEscrita.proximaLacuna").Arguments.Should().Equal("at-texto", true, false);
        NaFila(t, () => t.Find("[data-acao=proxima-lacuna]").Click());
        JSInterop.Invocations["cdmlEscrita.proximaLacuna"][^1].Arguments.Should().Equal("at-texto", false, false);
        NaFila(t, () => t.Find("[data-acao=lacuna-anterior]").Click());
        JSInterop.Invocations["cdmlEscrita.proximaLacuna"][^1].Arguments.Should().Equal("at-texto", false, true); // o mesmo JS do Shift F2, para trás
    }

    [Fact]
    public async Task O_aplicar_kit_saiu_da_evolucao_e_a_previa_do_kit_ainda_deixa_tirar_parte()
    {
        // v116 (dono): o botão "Aplicar kit" saiu da evolução. Os kits ficam no sistema (Meus modelos › Kits); a prévia do kit é
        // o componente de sempre: escolher, tirar uma parte e aplicar devolve só as partes que ficaram.
        var (id, pacienteId) = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-ferramentas-da-evolucao]").Count == 1);
        t.FindAll("[data-acao=evolucoes-anteriores]").Should().BeEmpty("v116 (dono): as anteriores viraram a aba Evoluções anteriores");
        t.FindAll("[data-acao=aplicar-kit]").Should().BeEmpty("v116 (dono): o Aplicar kit saiu da evolução");

        (CDML.Aplicacao.Consultorio.KitNaTela Kit, CDML.Aplicacao.Consultorio.PartesDoKit Partes)? aplicado = null;
        var kit = RenderComponent<CDML.Web.Telas.Consultorio.Evolucoes.AplicarKit>(p => p.Add(a => a.Aberto, true).Add(a => a.PacienteId, pacienteId)
            .Add(a => a.OnAplicar, ((CDML.Aplicacao.Consultorio.KitNaTela Kit, CDML.Aplicacao.Consultorio.PartesDoKit Partes) e) => aplicado = e));
        Esperar(kit, () => kit.FindAll("[data-lista-de-kits] [data-kit]").Count >= 2);
        NaFila(kit, () => kit.FindAll("[data-lista-de-kits] [data-kit]").First(b => b.TextContent.Contains("Hipertensão", StringComparison.Ordinal)).Click());
        Esperar(kit, () => kit.FindAll("[data-previa-do-kit] [data-parte-do-kit]").Count == 4);
        NaFila(kit, () => kit.Find("[data-marcar-parte=Exames]").Click());
        kit.Find("[data-parte-do-kit=Exames]").ClassList.Should().Contain("kit-parte--fora");
        NaFila(kit, () => kit.Find("[data-acao=aplicar-o-kit]").Click());
        kit.WaitForAssertion(() => aplicado.Should().NotBeNull(), Prazo);
        aplicado!.Value.Kit.Nome.Should().Contain("Hipertensão");
        aplicado.Value.Partes.HasFlag(CDML.Aplicacao.Consultorio.PartesDoKit.Exames).Should().BeFalse("os exames ficaram de fora");
        aplicado.Value.Partes.HasFlag(CDML.Aplicacao.Consultorio.PartesDoKit.Receita).Should().BeTrue();
    }

    [Fact]
    public void Meus_modelos_tem_a_aba_kits_com_os_erros_juntos_e_salva()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("consultorio/modelos?aba=kits");
        var t = RenderComponent<MeusModelos>();
        Esperar(t, () => t.FindAll("[data-grupo-kits=meus] [data-kit]").Count == 2);
        t.Find("[data-grupo-kits=clinica]").TextContent.Should().Contain("IVAS").And.Contain("Dr. Caio Bittencourt");
        NaFila(t, () => t.Find("[data-acao=novo-kit]").Click());
        NaFila(t, () => t.Find("#kit-retorno").Input("0"));
        NaFila(t, () => t.Find("[data-acao=salvar-kit]").Click());
        Esperar(t, () => t.Markup.Contains("Dê um nome ao kit", StringComparison.Ordinal));
        t.Markup.Should().Contain("O retorno vai de 1 a 365 dias");
        NaFila(t, () => t.Find("#kit-nome").Input("Lombalgia"));
        NaFila(t, () => t.Find("#kit-retorno").Input("15"));
        NaFila(t, () => t.Find("[data-kit-texto]").Input("Dor lombar há ___ dias."));
        NaFila(t, () => t.Find("[data-acao=salvar-kit]").Click());
        Esperar(t, () => t.FindAll("[data-grupo-kits=meus] [data-kit]").Count == 3);
    }
}

/// <summary>
/// Teste de uso 01/12 (Médico): o paciente de 1ª vez. A mesma prévia, com a lista das anteriores vazia (como o motor a devolve para
/// quem nunca veio): "Copiar a última evolução" avisa direto, sem perguntar "Substituir?". A prova negativa (com anterior, pergunta)
/// é EvolucoesTelaTests.Copiar_a_ultima_pergunta_antes_de_substituir_e_traz_o_texto_editavel.
/// </summary>
public class CopiarAUltimaSemAnteriorTests : ContextoDasTelas
{
    public CopiarAUltimaSemAnteriorTests()
    {
        Services.AddScoped<IEvolucoesNaTela>(sp => new SemAnteriores(sp.GetRequiredService<CDML.Web.Previa.EvolucoesDaPrevia>().Servico(sp)));
        VerComoProfissional();
    }

    [Fact]
    public async Task Copiar_a_ultima_sem_evolucao_anterior_avisa_direto_e_nao_pergunta()
    {
        // Teste de uso 01/12 (Médico): na 1ª vez do paciente, perguntava "Substituir?" e só depois dizia que não havia o que copiar.
        var perguntas = ResponderSimATudo();
        var fila = await Services.GetRequiredService<IConsultorioNaTela>().FilaAsync();
        var aberto = await Services.GetRequiredService<IConsultorioNaTela>().IniciarAsync(fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando).AgendamentoId);
        var id = aberto.Id!.Value;
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-acao=copiar-ultima]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Rascunho de hoje"));
        NaFila(t, () => t.Find("[data-acao=copiar-ultima]").Click());
        Esperar(t, () => Services.GetRequiredService<Notificacoes>().Itens.Any(n => n.Texto == Atendimento.SemEvolucaoAnterior));
        perguntas.Should().BeEmpty("sem anterior não há o que substituir: nada de perguntar");
        t.Find("[data-campo-evolucao]").GetAttribute("value").Should().Be("Rascunho de hoje", "o texto de hoje fica como estava");
    }

    /// <summary>As evoluções da prévia, mas sem nenhuma anterior: o paciente de 1ª vez.</summary>
    private sealed class SemAnteriores(IEvolucoesNaTela real) : IEvolucoesNaTela
    {
        public async Task<EvolucoesNaTela> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
        {
            var r = await real.DoPacienteAsync(pacienteId, ct);
            return r with { Evolucoes = r.Evolucoes is { } e ? e with { Itens = [] } : null };
        }

        public Task<ImpressaoNaTela> ImprimirAsync(Guid pacienteId, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate, CancellationToken ct = default) =>
            real.ImprimirAsync(pacienteId, escolhidas, de, ate, ct);

        public Task<UltimaNaTela> CopiarUltimaAsync(Guid atendimentoId, CancellationToken ct = default) =>
            Task.FromResult(new UltimaNaTela(CDML.Web.Contratos.ResultadoDaAcao.Recusado(Atendimento.SemEvolucaoAnterior), null));

        public Task<IReadOnlyList<CDML.Aplicacao.Consultorio.ModeloDaEvolucaoNaTela>> ModelosAsync(CancellationToken ct = default) => real.ModelosAsync(ct);

        public Task<ModeloSalvoNaTela> SalvarComoModeloAsync(Guid atendimentoId, CDML.Aplicacao.Consultorio.ModeloDaEvolucaoInformado modelo, CancellationToken ct = default) =>
            real.SalvarComoModeloAsync(atendimentoId, modelo, ct);

        public Task<ModeloProntoNaTela> UsarModeloAsync(Guid atendimentoId, Guid modeloId, CancellationToken ct = default) => real.UsarModeloAsync(atendimentoId, modeloId, ct);
    }
}
