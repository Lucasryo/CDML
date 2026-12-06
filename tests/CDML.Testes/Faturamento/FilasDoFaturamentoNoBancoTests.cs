using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Design;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Faturamento;

/// <summary>
/// As filas de Autorizações e de Glosas e recursos sobre o motor e o Postgres de verdade: as consultas, o caso de uso
/// de informar a senha (com a trilha), a glosa lançada pela tela Guias e as contagens do menu. Hoje: 12/11/2026.
/// </summary>
public class FilasDoFaturamentoNoBancoTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private sealed record Cenario(Guid ComPrazo, Guid SemPrazo, Guid Paciente);

    private static async Task<Cenario> MontarAsync(AmbienteComBanco a)
    {
        await a.PlanoInicialAsync();
        var paciente = await a.ContraparteAsync("Paciente Fictícia Fila");
        var categoria = await a.CategoriaAsync("1.03");
        var convenios = a.Servico<IServicoDeConvenios>();
        var comPrazo = (await convenios.CriarAsync(new DadosDoConvenioDeFaturamento(await a.ContraparteAsync("Convênio Fictício Com Prazo", TipoDeContraparte.Convenio), "999981", categoria,
            PrazoDeEnvioEmDias: 60, ExigeAutorizacao: ExigenciaDeAutorizacao.SoNosProcedimentos, ProcedimentosQueExigemAutorizacao: [Exame], PrazoDeRecursoEmDias: 30))).Valor;
        var semPrazo = (await convenios.CriarAsync(new DadosDoConvenioDeFaturamento(await a.ContraparteAsync("Convênio Fictício Sem Prazo", TipoDeContraparte.Convenio), "999982", categoria,
            PrazoDeEnvioEmDias: 60))).Valor;
        foreach (var convenio in new[] { comPrazo, semPrazo })
        {
            (await convenios.IncluirPrecoAsync(new NovoPreco(convenio, Consulta, "Consulta em consultório", 120m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
            (await convenios.IncluirPrecoAsync(new NovoPreco(convenio, Exame, "Hemograma", 80m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        }

        a.Usuario.EntrarComoQuemSoFatura();
        return new Cenario(comPrazo, semPrazo, paciente);
    }

    private static async Task<Guid> GuiaAsync(AmbienteComBanco a, Cenario c, Guid convenio, string codigo, DateOnly dia, string? senha = null, DateOnly? data = null, DateOnly? validade = null)
    {
        var r = await a.Servico<IServicoDeGuias>().CriarAsync(new DadosDaGuia(codigo == Consulta ? TipoDeGuia.Consulta : TipoDeGuia.SpSadt, convenio, c.Paciente, "Paciente Fictícia Fila", "0001234500",
            new DateOnly(2027, 6, 30), dia, Medica, senha, validade, [(codigo, null, 1)], null, codigo == Consulta ? TipoDeConsulta.Primeira : null, codigo == Consulta ? null : TipoDeAtendimento.Exame, data));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    [FatoComBanco]
    public async Task Guia_nao_baixada_perto_do_prazo_de_envio_do_convenio_vira_aviso_e_a_baixada_nao()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        var c = await MontarAsync(a);
        // Prazo de envio do convênio: 60 dias depois do atendimento.
        var vencida = await GuiaAsync(a, c, c.ComPrazo, Consulta, Hoje.AddDays(-62));
        var vencendo = await GuiaAsync(a, c, c.ComPrazo, Consulta, Hoje.AddDays(-57));
        await GuiaAsync(a, c, c.ComPrazo, Consulta, Hoje.AddDays(-10));                    // longe do prazo: não pede ação
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(vencendo)).Sucesso.Should().BeTrue();

        var prazos = await a.Servico<IConsultasDoFaturamento>().PrazosDeEnvioAsync();
        prazos.Guias.Select(g => (g.GuiaId, g.Situacao)).Should().Equal((vencida, SituacaoDoPrazoDeEnvio.Vencido), (vencendo, SituacaoDoPrazoDeEnvio.Vencendo));
        prazos.Guias[1].Prazo.Should().Be(Hoje.AddDays(3));
        prazos.Guias[0].Convenio.Should().Be("Convênio Fictício Com Prazo");
        (prazos.Vencidas, prazos.Vencendo, prazos.PedemAcao).Should().Be((1, 1, 2));

        a.Usuario.Entrar("Sem Acesso", []);
        var semPermissao = () => a.Servico<IConsultasDoFaturamento>().PrazosDeEnvioAsync();
        await semPermissao.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Fila_de_autorizacoes_informar_a_senha_com_trilha_e_recusas_sem_gravar()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var c = await MontarAsync(a);
        var dia = new DateOnly(2026, 11, 10);
        var semSenha = await GuiaAsync(a, c, c.ComPrazo, Exame, dia);
        var vencida = await GuiaAsync(a, c, c.ComPrazo, Exame, dia, "S-VENCIDA", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 5));
        var vencendo = await GuiaAsync(a, c, c.ComPrazo, Exame, dia, "S-VENCENDO", new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 15));
        var emDia = await GuiaAsync(a, c, c.ComPrazo, Exame, dia, "S-EM-DIA", new DateOnly(2026, 11, 9), new DateOnly(2026, 12, 20));
        await GuiaAsync(a, c, c.ComPrazo, Consulta, dia);                    // o convênio não exige autorização para a consulta
        await GuiaAsync(a, c, c.SemPrazo, Exame, dia);                       // este convênio não exige autorização
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(emDia)).Sucesso.Should().BeTrue();

        var fila = await a.Servico<IConsultasDoFaturamento>().ListarAutorizacoesAsync();
        fila.Itens.Select(l => l.GuiaId).Should().Equal(semSenha, vencida, vencendo, emDia);
        fila.Itens.Select(l => l.Situacao).Should().Equal(SituacaoDaAutorizacao.SemSenha, SituacaoDaAutorizacao.Vencida, SituacaoDaAutorizacao.Vencendo, SituacaoDaAutorizacao.EmDia);
        fila.Itens[0].Should().Match<LinhaDeAutorizacao>(l => l.Convenio == "Convênio Fictício Com Prazo" && l.Paciente == "Paciente Fictícia Fila" && l.Procedimento == "Hemograma" && l.Senha == null);
        fila.Itens[2].DiasParaVencer.Should().Be(3);
        fila.Itens[3].SituacaoDaGuia.Should().Be(SituacaoDaGuia.Pronta);
        fila.Resumo.Should().Be(new ResumoDasAutorizacoes(1, 1, 1, 1));

        var servico = a.Servico<IServicoDeGuias>();
        (await servico.InformarAutorizacaoAsync(semSenha, new DadosDaAutorizacao(null, dia, null))).Campo.Should().Be("senhaDaAutorizacao");
        (await a.Servico<IServicoDeGuias>().InformarAutorizacaoAsync(semSenha, new DadosDaAutorizacao("S-NOVA", null, null))).Campo.Should().Be("dataDaAutorizacao");
        (await a.Servico<IServicoDeGuias>().InformarAutorizacaoAsync(semSenha, new DadosDaAutorizacao("S-NOVA", Hoje.AddDays(1), null)))
            .Should().Match<Resultado>(r => !r.Sucesso && r.Campo == "dataDaAutorizacao" && r.Mensagem == "A data da autorização não pode ser futura.");
        (await a.Servico<IServicoDeGuias>().InformarAutorizacaoAsync(vencida, new DadosDaAutorizacao("S-OUTRA", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 9)))).Campo.Should().Be("validadeDaSenha");
        (await a.Servico<IConsultasDoFaturamento>().ListarAutorizacoesAsync()).Resumo.Should().Be(new ResumoDasAutorizacoes(1, 1, 1, 1), "recusa não grava nada");
        (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(vencida))!.SenhaDaAutorizacao.Should().Be("S-VENCIDA");

        a.Usuario.Entrar("Só Vê Faturamento", [PermissoesDoFaturamento.Ver]);
        (await a.Servico<IServicoDeGuias>().InformarAutorizacaoAsync(semSenha, new DadosDaAutorizacao("S-NOVA", dia, null))).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await a.Servico<IConsultasDoFaturamento>().ListarAutorizacoesAsync()).Itens.Should().HaveCount(4, "quem só vê, vê a fila");
        a.Usuario.Entrar("Sem Faturamento", []);
        var semVer = async () => await a.Servico<IConsultasDoFaturamento>().ListarAutorizacoesAsync();
        await semVer.Should().ThrowAsync<UnauthorizedAccessException>();

        a.Usuario.EntrarComoQuemSoFatura();
        (await a.Servico<IServicoDeGuias>().InformarAutorizacaoAsync(semSenha, new DadosDaAutorizacao(" S-NOVA ", new DateOnly(2026, 11, 9), null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().InformarAutorizacaoAsync(vencida, new DadosDaAutorizacao("S-OUTRA", new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 14)))).Sucesso.Should().BeTrue();
        var depois = await a.Servico<IConsultasDoFaturamento>().ListarAutorizacoesAsync();
        depois.Resumo.Should().Be(new ResumoDasAutorizacoes(0, 0, 2, 2));
        depois.Itens.Single(l => l.GuiaId == semSenha).Should().Match<LinhaDeAutorizacao>(l => l.Senha == "S-NOVA" && l.DataDaAutorizacao == new DateOnly(2026, 11, 9) && l.ValidadeDaSenha == null && l.Pendencia == null);
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(semSenha)).Sucesso.Should().BeTrue("com a senha informada a conferência não tem mais o que pedir");

        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.EntidadeId == semSenha && r.Acao == ConsultasDoFaturamento.AcaoDeAutorizacao).SingleAsync();
        trilha.Should().Match<RegistroDeAuditoria>(r => r.UsuarioNome == "Diego Faturamento" && r.Resumo.EndsWith("informada: de 09/11/2026, sem validade informada"));
        trilha.Resumo.Should().NotContain("S-NOVA", "a senha não vai para a frase da trilha");

        // Guia baixada sai da fila e não muda mais de autorização.
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(Hoje, [new BaixaDeGuia(emDia, "P-EM-DIA")]))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().InformarAutorizacaoAsync(emDia, new DadosDaAutorizacao("S-X", dia, null))).Campo.Should().Be("situacao");
        (await a.Servico<IConsultasDoFaturamento>().ListarAutorizacoesAsync()).Itens.Should().NotContain(l => l.GuiaId == emDia);
    }

    [FatoComBanco]
    public async Task Glosa_lancada_pela_tela_guias_fila_de_glosas_com_prazo_perda_e_contagens_do_menu()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 9, 29));
        var c = await MontarAsync(a);
        var atendimento = new DateOnly(2026, 9, 28);
        async Task<Guid> BaixadaAsync(Guid convenio, string portal)
        {
            var id = await GuiaAsync(a, c, convenio, Consulta, atendimento);
            (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(id)).Sucesso.Should().BeTrue();
            (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 9, 29), [new BaixaDeGuia(id, portal)]))).Sucesso.Should().BeTrue();
            return id;
        }

        var vencido = await BaixadaAsync(c.ComPrazo, "P-1");
        var vencendo = await BaixadaAsync(c.ComPrazo, "P-2");
        var longe = await BaixadaAsync(c.ComPrazo, "P-3");
        var semPrazo = await BaixadaAsync(c.SemPrazo, "P-4");
        var perdida = await BaixadaAsync(c.ComPrazo, "P-5");
        var paga = await BaixadaAsync(c.ComPrazo, "P-6");
        a.Relogio.Hoje = Hoje;

        // A tela Guias (GuiasSobreOMotor): valor menor sem motivo é recusado junto do campo; com motivo, a guia vai para recurso.
        GuiasSobreOMotor Tela() => new(a.Servico<IServicoDeGuias>(), a.Servico<IConsultasDoFaturamento>(), a.Servico<IConsultasDoFinanceiro>(),
            a.Servico<CDML.Aplicacao.Cadastros.IServicoDeContrapartes>(), a.Servico<IServicoDeCadastrosDoFaturamento>(), a.Servico<IRelogio>());
        var semMotivo = await Tela().RegistrarPagamentoAsync(vencido, 100m, new DateOnly(2026, 10, 1));
        semMotivo.Ok.Should().BeFalse();
        semMotivo.Erro("MotivoDaGlosa").Should().Be("Informe o motivo da glosa (está no demonstrativo da operadora).");
        (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(vencido))!.Situacao.Should().Be(SituacaoDaGuia.Baixada, "recusa não grava nada");
        var glosa = await Tela().RegistrarPagamentoAsync(vencido, 100m, new DateOnly(2026, 10, 1), " Cobrança em duplicidade ");
        glosa.Should().Match<CDML.Web.Contratos.ResultadoDaAcao>(r => r.Ok && r.Mensagem == $"Glosa de {Formato.Dinheiro(20m)} registrada: a guia foi para recurso.");
        (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(vencido))!.Should().Match<DetalheDaGuia>(g => g.Situacao == SituacaoDaGuia.EmRecurso && g.ValorPago == 100m && g.ValorGlosado == 20m && g.MotivoDaGlosa == "Cobrança em duplicidade");
        (await Tela().RegistrarPagamentoAsync(paga, 120m, Hoje, "motivo que não se aplica")).Mensagem.Should().Be("Pagamento da operadora registrado.");
        (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(paga))!.Should().Match<DetalheDaGuia>(g => g.Situacao == SituacaoDaGuia.Paga && g.MotivoDaGlosa == null);
        (await Tela().RegistrarPagamentoAsync(vencendo, 0m, new DateOnly(2026, 10, 15), "Falta o pedido médico")).Ok.Should().BeTrue();
        (await Tela().RegistrarPagamentoAsync(longe, 90.5m, new DateOnly(2026, 11, 10), "Valor diferente da tabela")).Ok.Should().BeTrue();
        (await Tela().RegistrarPagamentoAsync(semPrazo, 70m, new DateOnly(2026, 11, 2), "Procedimento não coberto")).Ok.Should().BeTrue();
        (await Tela().RegistrarPagamentoAsync(perdida, 60m, new DateOnly(2026, 11, 3), "Guia fora do prazo de envio")).Ok.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().DarComoPerdaAsync(perdida, "Prazo de envio perdido")).Motivo.Should().Be(MotivoDaFalha.SemPermissao, "perda pede a gestora");
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeGuias>().DarComoPerdaAsync(perdida, "Prazo de envio perdido")).Sucesso.Should().BeTrue();

        var fila = await a.Servico<IConsultasDoFaturamento>().ListarGlosasAsync();
        fila.Itens.Select(l => l.GuiaId).Should().Equal(vencido, vencendo, longe, semPrazo, perdida);
        fila.Itens[0].Should().Match<LinhaDeGlosa>(l => l.Convenio == "Convênio Fictício Com Prazo" && l.Paciente == "Paciente Fictícia Fila" && l.ValorBaixado == 120m && l.ValorPago == 100m && l.ValorGlosado == 20m
            && l.Motivo == "Cobrança em duplicidade" && l.RetornoEm == new DateOnly(2026, 10, 1) && l.PrazoDoRecurso == new DateOnly(2026, 10, 31) && l.DiasParaOPrazo == -12 && l.PedeAcao && l.PrazoVencido);
        fila.Itens[1].Should().Match<LinhaDeGlosa>(l => l.PrazoDoRecurso == new DateOnly(2026, 11, 14) && l.DiasParaOPrazo == 2 && l.PedeAcao && !l.PrazoVencido);
        fila.Itens[2].Should().Match<LinhaDeGlosa>(l => l.DiasParaOPrazo == 28 && !l.PedeAcao);
        fila.Itens[3].Should().Match<LinhaDeGlosa>(l => l.Convenio == "Convênio Fictício Sem Prazo" && l.PrazoDoRecurso == null && l.DiasParaOPrazo == null && !l.PedeAcao, "convênio sem prazo cadastrado: prazo não informado");
        fila.Itens[4].Should().Match<LinhaDeGlosa>(l => l.Situacao == SituacaoDaGuia.Perda && l.MotivoDaPerda == "Prazo de envio perdido" && l.PerdaAprovadaPor == "Renata Gestora" && l.PerdaEm == Hoje && !l.PedeAcao);
        fila.Resumo.Should().Be(new ResumoDasGlosas(
            GlosadoNoMes: 29.5m + 50m + 60m, GuiasGlosadasNoMes: 3,
            EmRecurso: 20m + 120m + 29.5m + 50m, GuiasEmRecurso: 4, ConveniosEmRecurso: 2,
            PrazoVencendo: 1, PrazoVencido: 1, SemPrazo: 1,
            PerdasNoAno: 60m, GuiasPerdidasNoAno: 1, Perdas: 1));

        // v115: "Precisa de você" do Início ganha uma linha das glosas com prazo, com o mesmo número do contador do menu.
        var daGestao = a.Servico<CDML.Aplicacao.Analise.Resumo.IPendenciasDaGestao>();
        var glosaNaFila = (await daGestao.ListarAsync()).Single(p => p.Tipo == TiposDePendencia.GlosasComPrazo);
        (glosaNaFila.Quantidade, glosaNaFila.Data, glosaNaFila.Valor).Should().Be((fila.Resumo.PedemAcao, new DateOnly(2026, 10, 31),
            fila.Itens.Where(l => l.ParaAgir && l.PedeAcao).Sum(l => l.GlosaEmAberto)));
        var painel = await new PainelSobreOMotor(a.Servico<IConsultasDoFinanceiro>(), null, daGestao).LerAsync(Hoje.Year, Hoje.Month);
        painel.Pendencias.Should().ContainSingle(p => p.Href == "faturamento/glosas").Which.Quantidade.Should().Be(2);

        // As ligações das duas telas e as contagens do menu.
        (await new GlosasSobreOMotor(a.Servico<IServicoDeGuias>(), a.Servico<IConsultasDoFaturamento>()).ListarAsync()).Resumo.PedemAcao.Should().Be(2);
        var perdaSemMotivo = await new GlosasSobreOMotor(a.Servico<IServicoDeGuias>(), a.Servico<IConsultasDoFaturamento>()).DarComoPerdaAsync(longe, " ");
        perdaSemMotivo.Erro("Motivo").Should().Be("Diga por que a glosa vai ser dada como perda.");
        (await new GlosasSobreOMotor(a.Servico<IServicoDeGuias>(), a.Servico<IConsultasDoFaturamento>()).DetalheAsync(perdida))!.Historico.Select(h => h.Frase)
            .Should().Contain(f => f.StartsWith("Glosa da guia") && f.Contains("dada como perda"));
        var semSenha = await GuiaAsync(a, c, c.ComPrazo, Exame, new DateOnly(2026, 11, 10));
        var informar = await new AutorizacoesSobreOMotor(a.Servico<IServicoDeGuias>(), a.Servico<IConsultasDoFaturamento>()).InformarAsync(semSenha, new DadosDaAutorizacao("S-1", null, null));
        informar.Erro("Data").Should().Be("Informe a data da autorização (está no portal).");

        var contagens = await new ContagensSobreOMotor(a.Servico<IConsultasDoFinanceiro>(), a.Servico<IConsultasDoFaturamento>(), a.Servico<IUsuarioAtual>()).LerAsync();
        contagens.Should().Contain("autorizacoes", 1).And.Contain("glosas", 2).And.ContainKey("receber");
        a.Usuario.Entrar("Só Vê Faturamento", [PermissoesDoFaturamento.Ver]);
        var soFaturamento = await new ContagensSobreOMotor(a.Servico<IConsultasDoFinanceiro>(), a.Servico<IConsultasDoFaturamento>(), a.Servico<IUsuarioAtual>()).LerAsync();
        soFaturamento.Should().BeEquivalentTo(new Dictionary<string, int> { ["autorizacoes"] = 1, ["glosas"] = 2, ["envio"] = 0 }, "quem não vê o financeiro fica só com os números do faturamento");
    }
}
