using Bunit;
using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Clinico;
using CDML.Web.Telas.Consultorio.Documentos;
using CDML.Web.Telas.Consultorio.Escrita;
using CDML.Web.Telas.Consultorio.Evolucoes;
using CDML.Web.Telas.Consultorio.Modelos;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// A escrita no consultório na tela (v111; prévia, dados fictícios): "Conferir antes de assinar" ao finalizar o atendimento e ao
/// emitir o documento (só avisa: "Seguir" está sempre à mão; "Está certo" e "Ir ao trecho"; a trilha), a aba Atalhos de Meus
/// modelos e os atalhos ligados aos campos, e "Buscar no prontuário" na linha do tempo e na ficha da recepção. As regras são
/// da Aplicação e do domínio (ConferenciaAntesDeAssinarTests, ExpansaoDeAtalhoTests, ConsultorioNoBancoTests.Escrita).
/// </summary>
public class EscritaTelaTests : ContextoDasTelas
{
    public EscritaTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Consultorio => Services.GetRequiredService<IConsultorioNaTela>();

    private EscritaDaPrevia Previa => Services.GetRequiredService<EscritaDaPrevia>();

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private async Task<(Guid AtendimentoId, Guid PacienteId, string Paciente)> AtendimentoAbertoAsync()
    {
        var fila = await Consultorio.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Consultorio.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return (r.Id!.Value, linha.PacienteId, linha.Paciente);
    }

    private IRenderedComponent<Atendimento> NoAtendimento(Guid id, string texto)
    {
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-ferramentas-da-evolucao]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input(texto));
        return t;
    }

    // ───── Conferir antes de assinar ─────

    [Fact]
    public async Task Finalizar_com_campo_do_modelo_em_branco_abre_a_conferencia_antes_da_pergunta_e_esta_certo_vai_para_a_trilha()
    {
        var perguntas = ResponderSimATudo();
        var (id, _, _) = await AtendimentoAbertoAsync();
        var t = NoAtendimento(id, "Paciente bem.\nPA hoje: ____ mmHg.\nNódulo medindo 4,2 no lobo direito.");
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        Esperar(t, () => t.FindAll("[data-aviso]").Count == 2);
        perguntas.Should().BeEmpty("a conferência vem antes de perguntar se finaliza");
        t.FindAll("[data-aviso]").Select(a => a.GetAttribute("data-aviso")).Should().Equal("ModeloSemPreencher", "MedidaSemUnidade");
        t.FindAll("[data-aviso] [data-trecho]")[0].TextContent.Should().Be("PA hoje: ____ mmHg.", "o aviso mostra o trecho");
        t.FindAll("[data-aviso] [data-acao=ir-ao-trecho]").Should().HaveCount(2);

        NaFila(t, () => t.FindAll("[data-aviso] [data-acao=esta-certo]")[0].Click());
        t.FindAll("[data-aviso]").Select(a => a.GetAttribute("data-aviso")).Should().Equal("MedidaSemUnidade");
        Previa.Conferencias.Should().BeEmpty("a trilha é gravada quando a pessoa segue");

        // Só avisa: com um aviso ainda em aberto, "Finalizar assim" segue para a pergunta de sempre e finaliza.
        NaFila(t, () => t.Find("[data-acao=seguir-assim]").Click());
        t.WaitForAssertion(() => Nav.Uri.Should().EndWith("/consultorio"), Prazo);
        perguntas.Should().Equal("Finalizar o atendimento?");
        var feita = Previa.Conferencias.Should().ContainSingle().Subject;
        (feita.AtendimentoId, feita.OQue).Should().Be((id, "evolução"));
        feita.Avisos.Should().Equal(RegraDaConferencia.ModeloSemPreencher, RegraDaConferencia.MedidaSemUnidade);
        feita.Dispensados.Should().Equal(RegraDaConferencia.ModeloSemPreencher);
        feita.EmAberto.Should().Equal(RegraDaConferencia.MedidaSemUnidade);
    }

    [Fact]
    public async Task Ir_ao_trecho_fecha_a_lista_leva_o_cursor_ao_campo_e_nao_finaliza()
    {
        var perguntas = ResponderSimATudo();
        var (id, _, _) = await AtendimentoAbertoAsync();
        const string Texto = "Paciente bem.\nPA hoje: ____ mmHg.";
        var t = NoAtendimento(id, Texto);
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        Esperar(t, () => t.FindAll("[data-aviso]").Count == 1);
        NaFila(t, () => t.Find("[data-aviso] [data-acao=ir-ao-trecho]").Click());
        var chamada = JSInterop.Invocations["cdmlEscrita.irAoTrecho"].Should().ContainSingle().Subject;
        chamada.Arguments.Should().Equal("at-texto", Texto.IndexOf("____", StringComparison.Ordinal), 4);
        (perguntas.Count, Previa.Conferencias.Count).Should().Be((0, 0), "voltar ao trecho não finaliza nem grava trilha");
        Nav.Uri.Should().NotEndWith("/consultorio");
    }

    [Fact]
    public async Task Em_outra_aba_finalizar_mostra_a_conferencia_e_com_esta_certo_finaliza()
    {
        // Revisão da v111: o componente morava dentro da aba Atendimento; nas outras abas o Finalizar parava calado.
        var perguntas = ResponderSimATudo();
        var (id, _, _) = await AtendimentoAbertoAsync();
        var t = NoAtendimento(id, "Paciente bem.\nPA hoje: ____ mmHg.");
        NaFila(t, () => t.Find("#aba-anteriores").Click());
        Esperar(t, () => t.FindAll("[data-evolucoes-anteriores][data-no-lugar]").Count == 1);
        t.Find(".atendimento-grade--partes").HasAttribute("hidden").Should().BeTrue("fora das partes, a evolução não está à vista");
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        Esperar(t, () => t.FindAll("[data-aviso=ModeloSemPreencher]").Count == 1);
        (perguntas.Count, Previa.Conferencias.Count).Should().Be((0, 0), "a lista aparece na aba em que a pessoa está, antes da pergunta e sem trilha");

        NaFila(t, () => t.Find("[data-aviso=ModeloSemPreencher] [data-acao=esta-certo]").Click());
        NaFila(t, () => t.Find("[data-acao=seguir-assim]").Click());
        t.WaitForAssertion(() => Nav.Uri.Should().EndWith("/consultorio"), Prazo);
        perguntas.Should().Equal("Finalizar o atendimento?");
        var feita = Previa.Conferencias.Should().ContainSingle("a trilha entra uma vez, depois de finalizar").Subject;
        (feita.Dispensados.Count, feita.EmAberto.Count).Should().Be((1, 0));
    }

    [Fact]
    public async Task Em_outra_aba_o_ir_ao_trecho_volta_a_aba_do_atendimento()
    {
        ResponderSimATudo();
        var (id, _, _) = await AtendimentoAbertoAsync();
        var t = NoAtendimento(id, "Paciente bem.\nPA hoje: ____ mmHg.");
        NaFila(t, () => t.Find("#aba-anteriores").Click());
        Esperar(t, () => t.FindAll("[data-evolucoes-anteriores][data-no-lugar]").Count == 1);
        t.Find(".atendimento-grade--partes").HasAttribute("hidden").Should().BeTrue("fora das partes, a evolução não está à vista");
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        Esperar(t, () => t.FindAll("[data-aviso=ModeloSemPreencher]").Count == 1);
        NaFila(t, () => t.Find("[data-aviso] [data-acao=ir-ao-trecho]").Click());
        Esperar(t, () => t.Find("#aba-evolucao").GetAttribute("aria-selected") == "true");
        t.Find("[data-parte=evolucao]").HasAttribute("hidden").Should().BeFalse("o ir ao trecho volta à parte Evolução");
        JSInterop.Invocations["cdmlEscrita.irAoTrecho"].Should().ContainSingle();
        Previa.Conferencias.Should().BeEmpty("voltar ao trecho não finaliza nem grava trilha");
    }

    [Fact]
    public async Task Quem_nao_atende_nao_tem_a_aba_atalhos()
    {
        var escrita = Services.GetRequiredService<IEscritaNaTela>();
        (await escrita.TemAtalhosAsync()).Should().BeTrue("a profissional da prévia tem atalhos");
        // A prévia não tem "profissional ligado": lá a regra é a permissão de atender. O Gerente e o Master sem profissional
        // estão no teste de banco (ConsultorioNoBancoTests.Escrita), que é onde a regra de verdade mora.
        Services.GetRequiredService<VerComoNaPrevia>().Escolher(UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        (await Services.GetRequiredService<IEscritaNaTela>().TemAtalhosAsync()).Should().BeFalse("quem não atende: Meus modelos não mostra a aba Atalhos");
    }

    [Fact]
    public async Task Texto_sem_nada_a_apontar_finaliza_direto_e_a_trilha_diz_que_a_conferencia_rodou()
    {
        var perguntas = ResponderSimATudo();
        var (id, _, _) = await AtendimentoAbertoAsync();
        var t = NoAtendimento(id, "Paciente bem, sem queixas. PA 120x80. Retorno em 30 dias.");
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        t.WaitForAssertion(() => Nav.Uri.Should().EndWith("/consultorio"), Prazo);
        t.FindAll("[data-aviso]").Should().BeEmpty();
        perguntas.Should().Equal("Finalizar o atendimento?");
        Previa.Conferencias.Should().ContainSingle().Which.Avisos.Should().BeEmpty();
    }

    [Fact]
    public async Task No_documento_a_conferencia_aparece_no_lugar_e_emitir_assim_emite()
    {
        var (_, paciente, nome) = await AtendimentoAbertoAsync();
        var t = RenderComponent<FluxoDoDocumento>(p => p.Add(x => x.Aberto, true).Add(x => x.PacienteId, paciente).Add(x => x.Paciente, nome));
        void Proximo() => NaFila(t, () => t.Find("[data-fluxo=novo-documento] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-grade-de-opcoes=nd-tipo] [data-valor=atestado]").Count == 1);
        NaFila(t, () => t.Find("[data-grade-de-opcoes=nd-tipo] [data-valor=atestado]").Click());
        Proximo();
        NaFila(t, () => t.Find("[data-campo-texto-novo]").Input("Repouso. Reavaliar: a descrever."));
        Proximo();
        t.Find("[data-fluxo-onde]").TextContent.Should().Contain("Prévia");
        t.FindAll("[data-conferir-antes-de-assinar]").Should().BeEmpty("a conferência só roda ao emitir");

        Proximo(); // Emitir e imprimir: a conferência avisa no lugar e nada é emitido ainda
        Esperar(t, () => t.FindAll("[data-conferir-antes-de-assinar] [data-aviso=ModeloSemPreencher]").Count == 1);
        Nav.Uri.Should().NotContain("consultorio/imprimir");
        t.FindAll("[data-conferir-antes-de-assinar] [role=dialog]").Should().BeEmpty("dentro do fluxo não abre pop-out sobre pop-out");

        NaFila(t, () => t.Find("[data-conferir-antes-de-assinar] [data-acao=ir-ao-trecho]").Click());
        t.Find("[data-fluxo-onde]").TextContent.Should().Contain("Texto", "o Ir ao trecho volta ao passo do texto");
        Proximo();
        Proximo();
        Esperar(t, () => t.FindAll("[data-conferir-antes-de-assinar] [data-aviso]").Count == 1);
        NaFila(t, () => t.Find("[data-conferir-antes-de-assinar] [data-acao=seguir-assim]").Click());
        t.WaitForAssertion(() => Nav.Uri.Should().Contain("consultorio/imprimir/documento/").And.Contain("doc=atestado"), Prazo);
        var feita = Previa.Conferencias.Should().ContainSingle().Subject;
        (feita.AtendimentoId, feita.PacienteId, feita.OQue).Should().Be((null, paciente, "atestado"));
        feita.EmAberto.Should().Equal(RegraDaConferencia.ModeloSemPreencher);
    }

    // ───── Atalhos de texto ─────

    [Fact]
    public void A_aba_atalhos_de_meus_modelos_lista_busca_cria_recusa_o_repetido_e_apaga()
    {
        var perguntas = ResponderSimATudo();
        Nav.NavigateTo("consultorio/modelos?aba=atalhos");
        var t = RenderComponent<MeusModelos>();
        Esperar(t, () => t.FindAll("[data-atalho]").Count == 2);
        t.FindAll("[role=tab]").Select(a => a.TextContent).Should().Contain(a => a.Contains("Atalhos", StringComparison.Ordinal), "os atalhos são uma aba de Meus modelos, sem item novo no menu");
        t.Find("[data-contagem-atalhos]").TextContent.Should().Be("2 atalhos");

        NaFila(t, () => t.Find("[data-acao=novo-atalho]").Click());
        NaFila(t, () => t.Find("#atalho-nome").Input("normal"));
        NaFila(t, () => t.Find("[data-atalho-texto]").Input("Outro texto."));
        NaFila(t, () => t.Find("[data-acao=salvar-atalho]").Click());
        Esperar(t, () => t.Markup.Contains("Você já tem o atalho ;normal", StringComparison.Ordinal));
        t.Find("[data-atalho-texto]").GetAttribute("maxlength").Should().Be(AtalhoDeTexto.TextoMaximo.ToString(System.Globalization.CultureInfo.InvariantCulture), "o limite de tamanho está no campo");

        NaFila(t, () => t.Find("#atalho-nome").Input("Retorno"));
        NaFila(t, () => t.Find("[data-atalho-texto]").Input("Retorno em 30 dias com os exames."));
        NaFila(t, () => t.Find("[data-acao=salvar-atalho]").Click());
        Esperar(t, () => t.FindAll("[data-atalho]").Count == 3);
        t.FindAll("[data-atalho]").Select(a => a.GetAttribute("data-atalho")).Should().Equal(";normal", ";orient", ";retorno");

        NaFila(t, () => t.Find("#atalhos-busca").Input("exames"));
        Esperar(t, () => t.FindAll("[data-atalho]").Count == 1);
        t.Find("[data-atalho]").GetAttribute("data-atalho").Should().Be(";retorno", "a busca acha pelo texto");
        NaFila(t, () => t.Find("[data-atalho] [data-acao=editar-atalho]").Click());
        t.Find("#atalho-nome").GetAttribute("value").Should().Be(";retorno");
        NaFila(t, () => t.Find("[data-atalho-texto]").Input("Retorno em 60 dias."));
        NaFila(t, () => t.Find("[data-acao=salvar-atalho]").Click());
        Esperar(t, () => t.FindAll("[data-atalho]").Count == 0); // o texto novo não tem mais a palavra buscada

        NaFila(t, () => t.Find("#atalhos-busca").Input(string.Empty));
        Esperar(t, () => t.FindAll("[data-atalho]").Count == 3);
        NaFila(t, () => t.Find("[data-atalho=';retorno'] [data-acao=apagar-atalho]").Click());
        Esperar(t, () => t.FindAll("[data-atalho]").Count == 2);
        perguntas.Should().Equal("Apagar o atalho ;retorno?");
    }

    [Fact]
    public async Task Os_atalhos_ficam_ligados_ao_campo_da_evolucao_e_expandem_pela_regra_do_dominio()
    {
        var (id, _, _) = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-atalhos-de-texto='2'][data-alvos='at-texto']").Count == 1);
        var ligacao = JSInterop.Invocations["cdmlEscrita.ligarAtalhos"].Should().ContainSingle().Subject;
        ((string[])ligacao.Arguments[2]!).Should().Equal("at-texto");

        var campo = t.FindComponent<AtalhosNoCampo>().Instance;
        campo.Expandir("Ao exame: ;normal ", false).Should().Be("Ao exame: Exame físico sem alterações: bom estado geral, corado, hidratado, eupneico, afebril. ");
        campo.Expandir("Ao exame: ;normal", true).Should().StartWith("Ao exame: Exame físico", "o ditado escreve sem tecla: o atalho no fim vale");
        campo.Expandir("exame;normal ", false).Should().BeNull("dentro de palavra não expande");
        campo.Expandir("Ao exame: ;normal", false).Should().BeNull("sem espaço nem Enter, ainda está digitando");
        campo.Expandir(";colega ", false).Should().BeNull("atalho que não é do profissional");
    }

    [Fact]
    public void Quem_nao_atende_nao_tem_atalho_e_nada_e_ligado_ao_campo()
    {
        Services.GetRequiredService<VerComoNaPrevia>().Escolher(UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        var t = RenderComponent<AtalhosNoCampo>(p => p.Add(x => x.Alvos, "at-texto"));
        Esperar(t, () => t.FindAll("[data-atalhos-de-texto='0']").Count == 1);
        JSInterop.Invocations["cdmlEscrita.ligarAtalhos"].Should().BeEmpty();
        t.Instance.Expandir(";normal ", false).Should().BeNull();
    }

    // ───── Buscar no prontuário ─────

    private static void Buscar(IRenderedFragment t, string termo)
    {
        NaFila(t, () => t.Find("[data-campo-busca-prontuario]").Input(termo));
        NaFila(t, () => t.Find("[data-busca-no-prontuario] form").Submit());
    }

    [Fact]
    public async Task Na_linha_do_tempo_a_busca_acha_sem_acento_realca_o_termo_conta_e_abre_o_registro()
    {
        var (_, paciente, _) = await AtendimentoAbertoAsync();
        var t = RenderComponent<LinhaDoTempoDoPaciente>(p => p.Add(x => x.PacienteId, paciente).Add(x => x.Id, "t"));
        Esperar(t, () => t.FindAll("[data-busca-no-prontuario]").Count == 1);
        t.FindAll("[data-achado]").Should().BeEmpty("nada é buscado antes de a pessoa pedir");

        Buscar(t, "ab");
        Esperar(t, () => t.Markup.Contains("Escreva ao menos 3 letras", StringComparison.Ordinal));

        Buscar(t, "FISICO");
        Esperar(t, () => t.FindAll("[data-achado]").Count > 0);
        var achados = t.FindAll("[data-achado]").Count;
        t.Find("[data-contagem-busca]").TextContent.Should().StartWith(achados == 1 ? "1 registro" : $"{achados} registros").And.Contain("\"FISICO\"");
        t.FindAll("[data-trecho-achado] mark").Select(m => m.TextContent).Should().OnlyContain(m => m.Equals("físico", StringComparison.OrdinalIgnoreCase), "o realce é o texto como está no registro");
        t.Find("[data-achado]").TextContent.Should().MatchRegex(@"\d{2}/\d{2}/\d{4}", "cada resultado traz a data").And.Contain("Dra.", "e o profissional");

        NaFila(t, () => t.Find("[data-achado=Evolucao] button[data-abrir-achado]").Click());
        Esperar(t, () => t.FindAll("[data-item-aberto=Atendimento]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=limpar-busca-prontuario]").Click());
        t.FindAll("[data-achado], [data-contagem-busca]").Should().BeEmpty();
    }

    [Fact]
    public async Task A_recepcao_com_ver_evolucoes_busca_so_nas_evolucoes_e_abre_a_evolucao()
    {
        var (_, paciente, _) = await AtendimentoAbertoAsync();
        Services.GetRequiredService<VerComoNaPrevia>().Escolher(UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        var t = RenderComponent<EvolucoesDaFicha>(p => p.Add(x => x.PacienteId, paciente));
        Esperar(t, () => t.FindAll("[data-busca-no-prontuario]").Count == 1);
        Buscar(t, "fisico");
        Esperar(t, () => t.FindAll("[data-achado=Evolucao]").Count > 0);
        t.FindAll("[data-achado]").Should().OnlyContain(a => a.GetAttribute("data-achado") == "Evolucao");
        t.Find("[data-contagem-busca]").TextContent.Should().Contain("nas evoluções");
        NaFila(t, () => t.Find("[data-achado] button[data-abrir-achado]").Click());
        Esperar(t, () => t.FindAll("[data-evolucao-anterior]").Count == 1);
    }

    [Fact]
    public async Task O_achado_que_a_tela_nao_abre_no_lugar_leva_a_folha_do_registro()
    {
        var (_, paciente, _) = await AtendimentoAbertoAsync();
        var t = RenderComponent<BuscaNoProntuario>(p => p.Add(x => x.PacienteId, paciente));
        Esperar(t, () => t.FindAll("[data-busca-no-prontuario]").Count == 1);
        Buscar(t, "fisico");
        Esperar(t, () => t.FindAll("[data-achado=Evolucao]").Count > 0);
        var link = t.Find("[data-achado=Evolucao] a[data-abrir-achado]");
        link.GetAttribute("href").Should().Be($"consultorio/atendimento/{link.GetAttribute("data-abrir-achado")}/folha/evolucao");
        link.GetAttribute("target").Should().Be("_blank", "a folha abre ao lado; a ficha continua");

        var at = Guid.NewGuid();
        var origem = Guid.NewGuid();
        AchadoNoProntuario Doc(TipoNaCentral tipo, Guid? atendimento) => new(TipoDoAchado.Documento, Guid.NewGuid(), atendimento, origem, tipo, DateTimeOffset.UnixEpoch, "Dra. Ana Exemplo", "Receita", "", "x", "");
        IEscritaNaTela.Endereco(Doc(TipoNaCentral.Receita, at)).Should().Be($"consultorio/imprimir/{at}?doc=receita&id={origem}");
        IEscritaNaTela.Endereco(Doc(TipoNaCentral.Atestado, null)).Should().Be($"consultorio/imprimir/documento/{origem}?doc=atestado");
        IEscritaNaTela.Endereco(Doc(TipoNaCentral.Laudo, null)).Should().Be($"consultorio/documento/{origem}");
        var importado = new AchadoNoProntuario(TipoDoAchado.DocumentoImportado, origem, null, null, null, DateTimeOffset.UnixEpoch, "Dr. Caio Antigo", "Laudo antigo", "", "x", "");
        IEscritaNaTela.Endereco(importado).Should().Be($"consultorio/importado/{origem}");
    }
}

/// <summary>
/// A prova negativa dos três recursos (v111): desligados em Configuração › Recursos, a conferência não roda (finaliza como
/// antes, sem trilha), a aba Atalhos some e nada é ligado ao campo, e o campo de busca no prontuário não aparece.
/// </summary>
public class EscritaComOsRecursosDesligadosTests : ContextoDasTelas
{
    public EscritaComOsRecursosDesligadosTests()
    {
        Services.AddScoped<IServicoDeRecursos>(_ => new Desligados());
        VerComoProfissional();
    }

    private sealed class Desligados : IServicoDeRecursos
    {
        private static readonly HashSet<string> Chaves = [RecursosDaEscrita.ConferirAntesDeAssinar, RecursosDaEscrita.AtalhosDeTexto, RecursosDaEscrita.BuscarNoProntuario];

        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(!Chaves.Contains(chave));

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(Chaves);
    }

    [Fact]
    public async Task Sem_os_recursos_o_atendimento_finaliza_como_antes_sem_conferencia_sem_atalho_e_sem_busca()
    {
        var perguntas = ResponderSimATudo();
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        var linha = (await consultorio.FilaAsync()).Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var id = (await consultorio.IniciarAsync(linha.AgendamentoId)).Id!.Value;

        var linhaDoTempo = RenderComponent<LinhaDoTempoDoPaciente>(p => p.Add(x => x.PacienteId, linha.PacienteId).Add(x => x.Id, "t"));
        Esperar(linhaDoTempo, () => linhaDoTempo.FindAll("[data-filtros-linha]").Count == 1);
        linhaDoTempo.FindAll("[data-busca-no-prontuario]").Should().BeEmpty("recurso desligado: o campo de busca não aparece");

        Services.GetRequiredService<NavigationManager>().NavigateTo("consultorio/modelos?aba=atalhos");
        var modelos = RenderComponent<MeusModelos>();
        Esperar(modelos, () => modelos.FindAll("[role=tab]").Count > 0);
        modelos.FindAll("[role=tab]").Select(a => a.TextContent).Should().NotContain(a => a.Contains("Atalhos", StringComparison.Ordinal));
        modelos.FindAll("[data-acao=novo-atalho]").Should().BeEmpty("o endereço da aba cai na primeira aba");

        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-ferramentas-da-evolucao]").Count == 1);
        t.FindAll("[data-atalhos-de-texto='0']").Should().ContainSingle();
        JSInterop.Invocations["cdmlEscrita.ligarAtalhos"].Should().BeEmpty();
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Paciente bem.\nPA hoje: ____ mmHg."));
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        t.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/consultorio"), Prazo);
        t.FindAll("[data-aviso]").Should().BeEmpty();
        perguntas.Should().Equal("Finalizar o atendimento?");
        Services.GetRequiredService<EscritaDaPrevia>().Conferencias.Should().BeEmpty("sem o recurso, a conferência não roda nem deixa trilha");
    }
}
