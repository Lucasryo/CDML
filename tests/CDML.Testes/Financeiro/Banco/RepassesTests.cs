using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Repasses sobre PostgreSQL de verdade, com os serviços reais do faturamento e do financeiro: regras, prévia,
/// fechamento com a conta a pagar no mesmo salvamento, guia que não entra duas vezes e permissões. Dados inventados.
/// </summary>
public class RepassesTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Repasse", "CRM", "654321", "SP", "225125");
    private static readonly ProfissionalDaGuia Outro = new("Dr. Exemplo Sem Regra", "CRM", "654322", "SP", "225125");
    private static readonly DateOnly Vencimento = new(2026, 11, 25);

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Paciente, Guid Profissional, Guid OutroProfissional, Guid QuemRecebe);

    /// <summary>Hoje é 12/11/2026. Um convênio com consulta (R$ 150,00) e exame (R$ 80,00), dois profissionais; só a médica está ligada a um cadastro para pagamento.</summary>
    private static async Task<Cenario> CenarioAsync(bool ligarQuemRecebe = true)
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Alfa Saúde", TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Teste Repasse");
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Repasse", TipoDeContraparte.Profissional);
        var convenio = await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "123456", await a.CategoriaAsync("1.03")));
        convenio.Sucesso.Should().BeTrue(convenio.Mensagem);
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio.Valor, Consulta, "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio.Valor, Exame, "Exame fictício", 80m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        await a.EspecialidadesDoCatalogoAsync();
        var medica = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional(Medica.Nome, Medica.Conselho, Medica.NumeroNoConselho, Medica.UfDoConselho, Medica.Cbo, "Clínica geral", ligarQuemRecebe ? quemRecebe : null));
        medica.Sucesso.Should().BeTrue(medica.Mensagem);
        var outro = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional(Outro.Nome, Outro.Conselho, Outro.NumeroNoConselho, Outro.UfDoConselho, Outro.Cbo));
        outro.Sucesso.Should().BeTrue(outro.Mensagem);
        return new Cenario(a, convenio.Valor, paciente, medica.Valor, outro.Valor, quemRecebe);
    }

    /// <summary>Cria a guia, confere e baixa no portal em 20/10/2026 (atendimento em 05/10).</summary>
    private static async Task<Guid> GuiaBaixadaAsync(Cenario c, ProfissionalDaGuia profissional, string portal, params (string Codigo, int Qtd)[] itens)
    {
        var tipo = itens.Any(i => i.Codigo == Exame) ? TipoDeGuia.SpSadt : TipoDeGuia.Consulta;
        var dados = new DadosDaGuia(tipo, c.Convenio, c.Paciente, "Paciente Teste Repasse", "0001234500", new DateOnly(2027, 6, 30), new DateOnly(2026, 10, 5), profissional, null, null,
            itens.Select(i => (i.Codigo, (string?)null, i.Qtd)).ToList(), null, tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipo == TipoDeGuia.SpSadt ? TipoDeAtendimento.Exame : null);
        var criada = await c.A.Servico<IServicoDeGuias>().CriarAsync(dados);
        criada.Sucesso.Should().BeTrue(criada.Mensagem);
        var pronta = await c.A.Servico<IServicoDeGuias>().MarcarProntaAsync(criada.Valor);
        pronta.Sucesso.Should().BeTrue(pronta.Mensagem);
        var baixa = await c.A.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 10, 20), [new BaixaDeGuia(criada.Valor, portal)]));
        baixa.Sucesso.Should().BeTrue(baixa.Mensagem);
        return criada.Valor;
    }

    private static async Task<Guid> RegraAsync(Cenario c, decimal valor, BaseDoRepasse sobre, string? procedimento = null, Guid? convenio = null, DateOnly? de = null, TipoDeRepasse tipo = TipoDeRepasse.Percentual)
    {
        var r = await c.A.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, convenio, procedimento, tipo, valor, sobre, de ?? new DateOnly(2026, 1, 1)));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    /// <summary>60% do faturado em geral, 40% do recebido nos exames; uma consulta baixada, um exame pago, um exame à espera e uma consulta de quem não tem regra.</summary>
    private static async Task<(Guid ConsultaBaixada, Guid ExamePago, Guid ExameEsperando, Guid DoOutro)> OutubroAsync(Cenario c)
    {
        await RegraAsync(c, 60m, BaseDoRepasse.Faturado);
        await RegraAsync(c, 40m, BaseDoRepasse.Recebido, Exame);
        var consulta = await GuiaBaixadaAsync(c, Medica, "P-1", (Consulta, 1));
        var pago = await GuiaBaixadaAsync(c, Medica, "P-2", (Exame, 2));
        var esperando = await GuiaBaixadaAsync(c, Medica, "P-3", (Exame, 1));
        var doOutro = await GuiaBaixadaAsync(c, Outro, "P-4", (Consulta, 1));
        (await c.A.Servico<IServicoDeGuias>().RegistrarRetornoAsync(pago, 160m, null, new DateOnly(2026, 10, 28))).Sucesso.Should().BeTrue();
        return (consulta, pago, esperando, doOutro);
    }

    [FatoComBanco]
    public async Task Regras_se_incluem_listam_em_frase_e_se_encerram_sem_apagar_e_o_mesmo_alcance_nao_se_sobrepoe()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var geral = await RegraAsync(c, 60m, BaseDoRepasse.Recebido, de: new DateOnly(2026, 8, 1));
        await RegraAsync(c, 25m, BaseDoRepasse.Faturado, Exame, c.Convenio, tipo: TipoDeRepasse.ValorFixo);

        var lista = await a.Servico<IServicoDeRepasses>().ListarRegrasAsync();
        lista.Select(r => (r.Profissional, r.Alcance, r.Regra, r.Vigente)).Should().BeEquivalentTo(
        [
            ("Dra. Exemplo Repasse", "Todos os atendimentos", "60% do recebido nos convênios e do líquido no particular", true),
            ("Dra. Exemplo Repasse", "Exame fictício · Convênio Alfa Saúde", "R$ 25,00 por procedimento faturado nos convênios", true),
        ]);
        lista.Should().OnlyContain(r => r.CriadaPor == "Renata Gestora");

        var repetida = await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, null, TipoDeRepasse.Percentual, 70m, BaseDoRepasse.Recebido, new DateOnly(2026, 12, 1)));
        repetida.Sucesso.Should().BeFalse();
        repetida.Campo.Should().Be("vigenteDe");
        repetida.Mensagem.Should().Contain("já tem regra para este alcance desde 01/08/2026 (60% do recebido nos convênios e do líquido no particular)").And.Contain("encerre-a");
        (await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, "99999999", TipoDeRepasse.Percentual, 10m, BaseDoRepasse.Faturado, new DateOnly(2026, 1, 1))))
            .Campo.Should().Be("procedimento");
        (await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(Guid.NewGuid(), null, null, TipoDeRepasse.Percentual, 10m, BaseDoRepasse.Faturado, new DateOnly(2026, 1, 1))))
            .Motivo.Should().Be(MotivoDaFalha.NaoEncontrado);
        (await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, null, TipoDeRepasse.Percentual, 120m, BaseDoRepasse.Faturado, new DateOnly(2027, 1, 1))))
            .Campo.Should().Be("valor");

        (await a.Servico<IServicoDeRepasses>().EncerrarRegraAsync(geral, new DateOnly(2026, 11, 30))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeRepasses>().EncerrarRegraAsync(geral, new DateOnly(2026, 12, 15))).Mensagem.Should().Contain("já foi encerrada em 30/11/2026");
        (await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, null, TipoDeRepasse.Percentual, 70m, BaseDoRepasse.Recebido, new DateOnly(2026, 12, 1)))).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        (await a.Servico<IServicoDeRepasses>().ListarRegrasAsync()).Select(r => r.Regra).Should().BeEquivalentTo(["70% do recebido nos convênios e do líquido no particular", "R$ 25,00 por procedimento faturado nos convênios"]);
        var todas = await a.Servico<IServicoDeRepasses>().ListarRegrasAsync(incluirEncerradas: true);
        todas.Should().HaveCount(3, "a regra encerrada continua no banco");
        todas.Single(r => r.RegraId == geral).Should().BeEquivalentTo(new { Vigente = false, VigenteAte = (DateOnly?)new DateOnly(2026, 11, 30) });

        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Entidade == nameof(RegraDeRepasse)).OrderBy(r => r.Id).Select(r => new { r.Acao, r.UsuarioNome, r.Resumo }).ToListAsync();
        trilha.Select(t => t.Acao).Should().Equal("repasse.regra.incluida", "repasse.regra.incluida", "repasse.regra.encerrada", "repasse.regra.incluida");
        trilha[0].Resumo.Should().Be("Regra de repasse de Dra. Exemplo Repasse: 60% do recebido nos convênios e do líquido no particular, todos os atendimentos, a partir de 01/08/2026");
        trilha.Should().OnlyContain(t => t.UsuarioNome == "Renata Gestora");

        var opcoes = await a.Servico<IServicoDeRepasses>().OpcoesParaRegraAsync();
        opcoes.Profissionais.Select(p => p.Rotulo).Should().BeEquivalentTo(["Dr. Exemplo Sem Regra", "Dra. Exemplo Repasse"]);
        opcoes.Convenios.Should().ContainSingle().Which.Should().Be(new OpcaoDeLista(c.Convenio, "Convênio Alfa Saúde"));
        opcoes.Procedimentos.Where(p => p.Grupo == GrupoDoProcedimento.Convenio).Should().Equal(
            new OpcaoDeProcedimento(Consulta, "Consulta em consultório", GrupoDoProcedimento.Convenio, $"TUSS {Consulta}", NoParticular: false, NoConvenio: true),
            new OpcaoDeProcedimento(Exame, "Exame fictício", GrupoDoProcedimento.Convenio, $"TUSS {Exame}", NoParticular: false, NoConvenio: true));
        opcoes.Procedimentos.Where(p => p.Grupo == GrupoDoProcedimento.TipoDeAtendimento).Select(p => p.Descricao).Should().Contain(["Consulta", "Retorno", "Exame"],
            "rodada v86: os tipos de atendimento entram na lista (a clínica é particular)");
    }

    [FatoComBanco]
    public async Task Previa_mostra_de_onde_veio_cada_valor_e_o_que_ficou_de_fora_e_por_que()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await OutubroAsync(c);
        var avulsa = new ProfissionalDaGuia("Dr. Fora Do Cadastro", "CRM", "999001", "SP", "225125");
        await GuiaBaixadaAsync(c, avulsa, "P-5", (Consulta, 1));

        var resumo = await a.Servico<IServicoDeRepasses>().ResumirAsync(2026, 10);
        resumo.Should().BeEquivalentTo(new
        {
            Total = 154m,
            AFechar = 154m,
            ProfissionaisAFechar = 1,
            FechadoAPagar = 0m,
            ProximoVencimento = (DateOnly?)null,
            FicaParaOProximo = 80m,
            GuiasQueFicam = 1,
            GuiasSemRegra = 1,
            GuiasSemProfissionalCadastrado = 1,
        });
        resumo.Profissionais.Should().Equal(
            new ProfissionalNoRepasse(c.Profissional, "Dra. Exemplo Repasse", null, 154m, SituacaoDoRepasse.AFechar, 0) { DoConvenio = 154m, Atendimentos = 2 },
            new ProfissionalNoRepasse(c.OutroProfissional, "Dr. Exemplo Sem Regra", null, 0m, SituacaoDoRepasse.SemValor, 1));

        var previa = await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 10);
        previa!.Situacao.Should().Be(SituacaoDoRepasse.AFechar);
        previa.RegraEmFrase.Should().Be("Regras vigentes: 60% do faturado nos convênios e do líquido no particular; Exame fictício: 40% do recebido nos convênios e do líquido no particular.");
        previa.Origens.Should().Equal(
            new OrigemDoRepasse("Consulta em consultório", "Convênio Alfa Saúde · 1 guia", BaseDoRepasse.Faturado, 150m, "60%", 90m, 1),
            new OrigemDoRepasse("Exame fictício", "Convênio Alfa Saúde · 1 guia", BaseDoRepasse.Recebido, 160m, "40%", 64m, 1));
        previa.Total.Should().Be(154m);
        previa.DeFora.Should().ContainSingle().Which.Should().Be(new ForaDoRepasse(MotivoDeFicarDeFora.AguardandoPagamento, 1, 80m,
            "R$ 80,00 em 1 guia ainda não foi pago pelo convênio. Entra no repasse do mês em que o convênio pagar."));
        previa.Impedimento.Should().BeNull();
        previa.QuemRecebe.Should().BeEmpty("a médica já está ligada a um cadastro para pagamento");
        previa.Categorias.Should().BeEmpty("o plano inicial já traz a categoria de repasses");
        previa.Fechamento.Should().BeNull();

        var semRegra = await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.OutroProfissional, 2026, 10);
        semRegra!.Situacao.Should().Be(SituacaoDoRepasse.SemValor);
        semRegra.Total.Should().Be(0m);
        semRegra.RegraEmFrase.Should().Be("Sem regra de repasse vigente no fim de outubro de 2026.");
        semRegra.DeFora.Should().ContainSingle().Which.Frase.Should().Be("1 guia (R$ 150,00) sem regra de repasse para Consulta em consultório. Cadastre a regra no profissional (Equipe › Valores e repasse) para ela entrar.");
        semRegra.Impedimento.Should().Be("Não há valor de repasse a fechar neste mês.");
        semRegra.QuemRecebe.Select(q => q.Rotulo).Should().Equal("Dra. Exemplo Repasse");

        var novembro = await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 11);
        novembro!.Impedimento.Should().Be("Novembro de 2026 ainda não terminou: o repasse fecha a partir de 01/12/2026.");
        (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(Guid.NewGuid(), 2026, 10)).Should().BeNull();
        (await a.Servico<IServicoDeRepasses>().ResumirAsync(2026, 9)).Profissionais.Should().BeEmpty("em setembro nenhuma guia tinha sido baixada");
    }

    [FatoComBanco]
    public async Task Repasse_do_mes_que_acabou_a_fechar_entra_em_Precisa_de_voce_e_sai_depois_de_fechado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await OutubroAsync(c);
        var daGestao = a.Servico<CDML.Aplicacao.Analise.Resumo.IPendenciasDaGestao>();

        var linha = (await daGestao.ListarAsync()).Should().ContainSingle(p => p.Tipo == TiposDePendencia.RepassesAFechar).Subject;
        var resumo = await a.Servico<IServicoDeRepasses>().ResumirAsync(2026, 10);
        (linha.Valor, linha.Quantidade, linha.Titulo, linha.Acao).Should().Be((resumo.AFechar, resumo.ProfissionaisAFechar, "Repasses de outubro a fechar", "Fechar"));
        linha.Valor.Should().Be(154m);

        (await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, new DateOnly(2026, 11, 20)))).Sucesso.Should().BeTrue();
        (await daGestao.ListarAsync()).Should().NotContain(p => p.Tipo == TiposDePendencia.RepassesAFechar, "fechado, nada pede ação");
    }

    [FatoComBanco]
    public async Task Fechar_grava_as_linhas_e_cria_a_conta_a_pagar_no_mesmo_salvamento_com_a_trilha_de_quem_fez_login()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (consulta, pago, _, _) = await OutubroAsync(c);
        var titulosAntes = await a.Banco().Set<Titulo>().CountAsync();

        var fechado = await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, new DateOnly(2026, 11, 20)));

        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        var fechamento = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync();
        fechamento.Id.Should().Be(fechado.Valor);
        (fechamento.ProfissionalId, fechamento.Ano, fechamento.Mes, fechamento.Total, fechamento.ContraparteId, fechamento.FechadoPorNome)
            .Should().Be((c.Profissional, 2026, 10, 154m, c.QuemRecebe, "Renata Gestora"));
        fechamento.FechadoPorId.Should().Be(a.Usuario.Id);
        fechamento.Itens.Select(i => (i.GuiaId, i.CodigoDoProcedimento, i.Base, i.ValorBase, i.TipoDaRegra, i.ValorDaRegra, i.Valor)).Should().BeEquivalentTo(
        [
            (consulta, Consulta, BaseDoRepasse.Faturado, 150m, TipoDeRepasse.Percentual, 60m, 90m),
            (pago, Exame, BaseDoRepasse.Recebido, 160m, TipoDeRepasse.Percentual, 40m, 64m),
        ]);
        fechamento.Itens.Should().OnlyContain(i => i.ItemDaGuiaId > 0);

        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(titulosAntes + 1);
        var titulo = await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == fechamento.TituloId);
        (titulo.Natureza, titulo.ContraparteId, titulo.Origem, titulo.ValorTotal, titulo.Competencia, titulo.Descricao, titulo.CriadoPorNome)
            .Should().Be((NaturezaDoTitulo.Pagar, c.QuemRecebe, OrigemDoTitulo.Repasse, 154m, new DateOnly(2026, 10, 1), "Repasse de outubro de 2026 · Dra. Exemplo Repasse", "Renata Gestora"));
        titulo.CategoriaId.Should().Be(await a.CategoriaAsync("5.01"));
        titulo.Parcelas.Should().ContainSingle().Which.Vencimento.Should().Be(new DateOnly(2026, 11, 23), "20/11 é feriado no calendário de teste, e 21 e 22 são fim de semana");
        var naLista = await a.Servico<IConsultasDoFinanceiro>().ObterTituloAsync(titulo.Id);
        naLista!.Parcelas.Should().ContainSingle();

        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.EntidadeId == fechamento.Id || r.EntidadeId == titulo.Id).OrderBy(r => r.Id).ToListAsync();
        trilha.Select(t => (t.Acao, t.UsuarioNome, t.Resumo)).Should().Equal(
            ("repasse.fechado", "Renata Gestora", "Repasse de outubro de 2026 de Dra. Exemplo Repasse fechado: R$ 154,00 sobre 2 guias"),
            ("titulo.lancado", "Renata Gestora", "Conta a pagar lançada pelo fechamento do repasse: Repasse de outubro de 2026 · Dra. Exemplo Repasse, R$ 154,00, vencimento em 23/11/2026"));
        trilha.Should().OnlyContain(t => t.UsuarioId == a.Usuario.Id);

        var previa = await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 10);
        previa!.Situacao.Should().Be(SituacaoDoRepasse.Fechado);
        previa.Total.Should().Be(154m);
        previa.Origens.Select(o => (o.Origem, o.Valor)).Should().Equal(("Consulta em consultório", 90m), ("Exame fictício", 64m));
        previa.DeFora.Should().BeEmpty();
        previa.Fechamento.Should().BeEquivalentTo(new { FechamentoId = fechamento.Id, FechadoPor = "Renata Gestora", TituloId = titulo.Id, Vencimento = (DateOnly?)new DateOnly(2026, 11, 23) });
        var resumo = await a.Servico<IServicoDeRepasses>().ResumirAsync(2026, 10);
        resumo.Should().BeEquivalentTo(new { Total = 154m, AFechar = 0m, ProfissionaisAFechar = 0, FechadoAPagar = 154m, ProximoVencimento = (DateOnly?)new DateOnly(2026, 11, 23) });
        resumo.Profissionais.Single(p => p.ProfissionalId == c.Profissional).Situacao.Should().Be(SituacaoDoRepasse.Fechado);

        // Mudar a regra depois não muda o que foi fechado.
        var regra = (await a.Servico<IServicoDeRepasses>().ListarRegrasAsync()).Single(r => r.Alcance == "Todos os atendimentos");
        (await a.Servico<IServicoDeRepasses>().EncerrarRegraAsync(regra.RegraId, new DateOnly(2026, 1, 31))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 10))!.Total.Should().Be(154m);
    }

    [FatoComBanco]
    public async Task Recusa_grava_nada_falta_de_vencimento_de_quem_recebe_ou_de_categoria_e_mes_que_nao_terminou()
    {
        var c = await CenarioAsync(ligarQuemRecebe: false);
        await using var a = c.A;
        await OutubroAsync(c);
        var titulosAntes = await a.Banco().Set<Titulo>().CountAsync();
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();
        var repasses = () => a.Servico<IServicoDeRepasses>();

        (await repasses().CalcularPreviaAsync(c.Profissional, 2026, 10))!.QuemRecebe.Select(q => q.Id).Should().Equal(c.QuemRecebe);
        (await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, null))).Campo.Should().Be("vencimento");
        (await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, new DateOnly(2026, 11, 11)))).Mensagem.Should().Be("O vencimento da conta a pagar não pode ser antes de hoje.");
        var semQuem = await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento));
        semQuem.Campo.Should().Be("contraparte");
        semQuem.Mensagem.Should().Be("Escolha quem recebe: Dra. Exemplo Repasse ainda não está ligado a um cadastro para pagamento.");
        var paciente = await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento, c.Paciente));
        paciente.Campo.Should().Be("contraparte");
        paciente.Mensagem.Should().Contain("não está cadastrado como profissional");
        (await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento, c.QuemRecebe, Guid.NewGuid()))).Campo.Should().Be("categoria");
        (await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 11, Vencimento, c.QuemRecebe))).Mensagem.Should().StartWith("Novembro de 2026 ainda não terminou");
        (await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.OutroProfissional, 2026, 10, Vencimento, c.QuemRecebe))).Mensagem.Should().Be("Não há valor de repasse a fechar neste mês.");
        (await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(Guid.NewGuid(), 2026, 10, Vencimento))).Motivo.Should().Be(MotivoDaFalha.NaoEncontrado);

        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(0);
        (await a.Banco().Set<ItemDoFechamentoDeRepasse>().CountAsync()).Should().Be(0);
        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(titulosAntes);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes, "recusa não deixa trilha de ato que não houve");
        (await a.Banco().Set<ProfissionalDaClinica>().SingleAsync(p => p.Id == c.Profissional)).ContraparteId.Should().BeNull("a ligação com quem recebe só entra junto com o fechamento");

        // Com quem recebe escolhido, fecha e o profissional fica ligado para as próximas vezes.
        var fechado = await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento, c.QuemRecebe));
        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        (await a.Banco().Set<ProfissionalDaClinica>().SingleAsync(p => p.Id == c.Profissional)).ContraparteId.Should().Be(c.QuemRecebe);
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Origem == OrigemDoTitulo.Repasse)).ContraparteId.Should().Be(c.QuemRecebe);
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(r => r.Acao == "profissional.ligado")).Resumo.Should().Be("Dra. Exemplo Repasse ligado ao cadastro Dra. Exemplo Repasse para receber repasses");
    }

    [FatoComBanco]
    public async Task Guia_nao_entra_em_dois_fechamentos_a_que_ficou_de_fora_entra_no_mes_em_que_o_convenio_paga()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (consulta, pago, esperando, _) = await OutubroAsync(c);
        var repasses = () => a.Servico<IServicoDeRepasses>();
        (await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento))).Sucesso.Should().BeTrue();

        var deNovo = await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento));
        deNovo.Sucesso.Should().BeFalse();
        deNovo.Mensagem.Should().Be("O repasse de outubro de 2026 de Dra. Exemplo Repasse já foi fechado por Renata Gestora em 12/11/2026. A conta a pagar está em Contas a pagar.");

        (await a.Servico<IServicoDeGuias>().RegistrarRetornoAsync(esperando, 80m, null, new DateOnly(2026, 11, 10))).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var novembro = await repasses().CalcularPreviaAsync(c.Profissional, 2026, 11);
        novembro!.Origens.Should().Equal(new OrigemDoRepasse("Exame fictício", "Convênio Alfa Saúde · 1 guia", BaseDoRepasse.Recebido, 80m, "40%", 32m, 1));
        novembro.Total.Should().Be(32m, "as guias de outubro já fechadas não voltam");
        (await repasses().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 11, new DateOnly(2026, 12, 10)))).Sucesso.Should().BeTrue();

        var itens = await a.Banco().Set<ItemDoFechamentoDeRepasse>().ToListAsync();
        itens.Select(i => i.GuiaId).Should().BeEquivalentTo([consulta, pago, esperando]);
        itens.GroupBy(i => i.GuiaId).Should().OnlyContain(g => g.Select(i => i.FechamentoId).Distinct().Count() == 1, "cada guia está num fechamento só");
        (await a.Banco().Set<Titulo>().Where(t => t.Origem == OrigemDoTitulo.Repasse).Select(t => t.Parcelas.Sum(p => p.Valor)).ToListAsync()).Should().BeEquivalentTo([154m, 32m]);
        (await repasses().CalcularPreviaAsync(c.Profissional, 2026, 12))!.Origens.Should().BeEmpty();

        // A garantia também está no banco: gravar de novo o mesmo procedimento da mesma guia é recusado pelo índice único.
        var outubro = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync(f => f.Mes == 10);
        var repetido = FechamentoDeRepasse.Fechar(c.Profissional, 2026, 9, new CalculoDeRepasse(outubro.Itens.Select(i => i.ComoLinha()).ToList(), []), c.QuemRecebe,
            a.Relogio.Hoje, new Autor(a.Usuario.Id, a.Usuario.Nome), a.Relogio.Agora);
        repetido.LigarAoTitulo(outubro.TituloId);
        var dados = a.Servico<IDadosDoFinanceiro>();
        dados.Adicionar(repetido);
        var gravar = () => dados.SalvarAsync();
        (await gravar.Should().ThrowAsync<RegistroRepetidoException>()).Which.Indice.Should().Be("IX_ItensDoFechamentoDeRepasse_GuiaUmaVez");
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(2);
    }

    [FatoComBanco]
    public async Task Duplo_envio_ao_mesmo_tempo_fecha_uma_vez_so_e_gera_uma_conta_so()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await OutubroAsync(c);
        var pedido = new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento);

        var servicos = Enumerable.Range(0, 4).Select(_ => a.Servico<IServicoDeRepasses>()).ToList(); // um escopo (uma "tela") por envio
        var respostas = await Task.WhenAll(servicos.Select(s => Task.Run(() => s.FecharAsync(pedido))));

        respostas.Count(r => r.Sucesso).Should().Be(1, "só um dos envios fecha");
        respostas.Where(r => !r.Sucesso).Select(r => r.Mensagem).Should().OnlyContain(m => m!.Contains("já foi fechado", StringComparison.Ordinal));
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(1);
        (await a.Banco().Set<Titulo>().CountAsync(t => t.Origem == OrigemDoTitulo.Repasse)).Should().Be(1);
        (await a.Banco().Set<ItemDoFechamentoDeRepasse>().CountAsync()).Should().Be(2);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "repasse.fechado")).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Com_a_competencia_fechada_no_financeiro_a_conta_entra_no_mes_aberto()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await OutubroAsync(c);
        var mes = await a.Servico<IServicoDeFechamentoDeMes>().FecharAsync(2026, 10);
        mes.Sucesso.Should().BeTrue(mes.Mensagem);

        (await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento))).Sucesso.Should().BeTrue();

        var fechamento = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync();
        (fechamento.Ano, fechamento.Mes).Should().Be((2026, 10), "a competência do repasse continua sendo outubro");
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == fechamento.TituloId)).Competencia.Should().Be(new DateOnly(2026, 11, 1), "outubro está fechado no financeiro: a conta entra em novembro");
    }

    [FatoComBanco]
    public async Task Quem_so_ve_o_financeiro_le_mas_nao_configura_regra_nem_fecha_e_sem_ver_nem_le()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await OutubroAsync(c);
        a.Usuario.EntrarComoFinanceiro();

        (await a.Servico<IServicoDeRepasses>().ResumirAsync(2026, 10)).AFechar.Should().Be(154m);
        (await a.Servico<IServicoDeRepasses>().ListarRegrasAsync()).Should().HaveCount(2);
        var regra = await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.OutroProfissional, null, null, TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Faturado, new DateOnly(2026, 1, 1)));
        (regra.Motivo, regra.Mensagem).Should().Be((MotivoDaFalha.SemPermissao, "Só a gestora cadastra e encerra regras de repasse."));
        var umaRegra = (await a.Servico<IServicoDeRepasses>().ListarRegrasAsync())[0].RegraId;
        (await a.Servico<IServicoDeRepasses>().EncerrarRegraAsync(umaRegra, new DateOnly(2026, 11, 30))).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        var fechar = await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento));
        (fechar.Motivo, fechar.Mensagem).Should().Be((MotivoDaFalha.SemPermissao, "Só a gestora fecha o repasse e gera a conta a pagar."));
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(0);
        PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"].Should().NotContain([PermissoesDoFinanceiro.ConfigurarRepasses, PermissoesDoFinanceiro.FecharRepasses]);
        PermissoesDoFinanceiro.SugestaoPorPerfil["Gestor"].Should().Contain([PermissoesDoFinanceiro.ConfigurarRepasses, PermissoesDoFinanceiro.FecharRepasses]);

        a.Usuario.Entrar("Pessoa Sem Financeiro", []);
        var ler = () => a.Servico<IServicoDeRepasses>().ResumirAsync(2026, 10);
        await ler.Should().ThrowAsync<UnauthorizedAccessException>();
        var previa = () => a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 10);
        await previa.Should().ThrowAsync<UnauthorizedAccessException>();
        var regras = () => a.Servico<IServicoDeRepasses>().ListarRegrasAsync();
        await regras.Should().ThrowAsync<UnauthorizedAccessException>();
        var opcoes = () => a.Servico<IServicoDeRepasses>().OpcoesParaRegraAsync();
        await opcoes.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    private static async Task<(Guid Fechamento, Guid Titulo)> OutubroFechadoAsync(Cenario c)
    {
        await OutubroAsync(c);
        var fechado = await c.A.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento));
        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        return (fechado.Valor, await c.A.Banco().Set<FechamentoDeRepasse>().Where(f => f.Id == fechado.Valor).Select(f => f.TituloId).SingleAsync());
    }

    [FatoComBanco]
    public async Task Estornar_marca_o_fechamento_cancela_a_conta_no_mesmo_salvamento_e_libera_as_guias_para_fechar_de_novo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (fechamentoId, tituloId) = await OutubroFechadoAsync(c);
        a.Usuario.Entrar("Helena Diretora", UsuarioFalso.TodasAsPermissoes);

        var estorno = await a.Servico<IServicoDeRepasses>().EstornarFechamentoAsync(fechamentoId, " Percentual da regra estava errado ");

        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        var estornado = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync();
        (estornado.Vigente, estornado.EstornadoPorNome, estornado.EstornadoPorId, estornado.MotivoDoEstorno, estornado.Total, estornado.FechadoPorNome)
            .Should().Be((false, "Helena Diretora", a.Usuario.Id, "Percentual da regra estava errado", 154m, "Renata Gestora"));
        estornado.EstornadoEm.Should().NotBeNull();
        estornado.Itens.Should().HaveCount(2, "as linhas do fechamento estornado não se apagam").And.OnlyContain(i => i.EstornadoEm != null);
        var conta = await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == tituloId);
        (conta.Cancelado, conta.CanceladoPorNome, conta.MotivoDoCancelamento).Should().Be((true, "Helena Diretora", "Estorno do fechamento do repasse: Percentual da regra estava errado"));
        conta.ChaveDeOrigem.Should().Contain(":cancelado:", "a chave volta a ficar livre para a conta do fechamento novo");
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "repasse.estornado" || r.Acao == "titulo.cancelado").OrderBy(r => r.Id).ToListAsync();
        trilha.Select(t => (t.Acao, t.UsuarioNome, t.Motivo, t.Resumo)).Should().Equal(
            ("titulo.cancelado", "Helena Diretora", "Percentual da regra estava errado", "Conta cancelada pelo estorno do fechamento do repasse: Repasse de outubro de 2026 · Dra. Exemplo Repasse, R$ 154,00"),
            ("repasse.estornado", "Helena Diretora", "Percentual da regra estava errado", "Fechamento do repasse de outubro de 2026 de Dra. Exemplo Repasse estornado: R$ 154,00, 2 guias voltam a poder entrar em outro fechamento"));

        // A tela volta a dizer a verdade: a fechar, com o estornado à vista.
        var previa = await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 10);
        (previa!.Situacao, previa.Total, previa.Fechamento).Should().Be((SituacaoDoRepasse.AFechar, 154m, null));
        previa.Estornados.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            FechamentoId = fechamentoId, Total = 154m, FechadoPor = "Renata Gestora", EstornadoPor = "Helena Diretora", Motivo = "Percentual da regra estava errado",
        });
        (await a.Servico<IServicoDeRepasses>().ResumirAsync(2026, 10)).Should().BeEquivalentTo(new { Total = 154m, AFechar = 154m, ProfissionaisAFechar = 1, FechadoAPagar = 0m });

        // As guias entram num fechamento novo, com conta nova; o estornado continua guardado.
        var deNovo = await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 10, Vencimento));
        deNovo.Sucesso.Should().BeTrue(deNovo.Mensagem);
        var fechamentos = await a.Banco().Set<FechamentoDeRepasse>().ToListAsync();
        fechamentos.Should().HaveCount(2);
        fechamentos.Single(f => f.Vigente).Id.Should().Be(deNovo.Valor);
        var itens = await a.Banco().Set<ItemDoFechamentoDeRepasse>().ToListAsync();
        itens.Should().HaveCount(4);
        itens.Where(i => i.EstornadoEm == null).Should().HaveCount(2).And.OnlyContain(i => i.FechamentoId == deNovo.Valor);
        var contas = await a.Banco().Set<Titulo>().Where(t => t.Origem == OrigemDoTitulo.Repasse).ToListAsync();
        contas.Should().HaveCount(2);
        contas.Single(t => !t.Cancelado).ValorTotal.Should().Be(154m);
        var depois = await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 10);
        (depois!.Situacao, depois.Fechamento!.FechamentoId).Should().Be((SituacaoDoRepasse.Fechado, deNovo.Valor));
        depois.Estornados.Should().ContainSingle("o histórico continua no fechado");
    }

    [FatoComBanco]
    public async Task Estorno_e_recusado_com_a_saida_quando_a_conta_ja_tem_pagamento_e_passa_depois_de_estornar_o_pagamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (fechamentoId, tituloId) = await OutubroFechadoAsync(c);
        var banco = await a.ContaAsync("Banco Fictício");
        var parcela = await a.Banco().Set<Parcela>().Where(p => p.TituloId == tituloId).Select(p => p.Id).SingleAsync();
        var pagamento = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 12), 54m, NovoVencimentoDoSaldo: new DateOnly(2026, 11, 30)));
        pagamento.Sucesso.Should().BeTrue(pagamento.Mensagem);
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();

        var recusa = await a.Servico<IServicoDeRepasses>().EstornarFechamentoAsync(fechamentoId, "Fechado no profissional errado");

        recusa.Sucesso.Should().BeFalse();
        recusa.Campo.Should().Be("titulo");
        recusa.Mensagem.Should().Be("A conta a pagar deste repasse já tem pagamento registrado (R$ 54,00): estorne o pagamento em Contas a pagar e depois estorne o fechamento.");
        (await a.Banco().Set<FechamentoDeRepasse>().SingleAsync()).Vigente.Should().BeTrue("recusa não estorna nada");
        (await a.Banco().Set<ItemDoFechamentoDeRepasse>().CountAsync(i => i.EstornadoEm != null)).Should().Be(0);
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == tituloId)).Cancelado.Should().BeFalse();
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes);
        (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 10))!.Situacao.Should().Be(SituacaoDoRepasse.Fechado);

        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(pagamento.Valor, "Pagamento lançado na conta errada")).Sucesso.Should().BeTrue();
        var agoraVai = await a.Servico<IServicoDeRepasses>().EstornarFechamentoAsync(fechamentoId, "Fechado no profissional errado");
        agoraVai.Sucesso.Should().BeTrue(agoraVai.Mensagem);
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == tituloId)).Cancelado.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Nao_estorna_duas_vezes_nem_em_sequencia_nem_ao_mesmo_tempo_e_pede_motivo_e_permissao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (fechamentoId, _) = await OutubroFechadoAsync(c);

        var semMotivo = await a.Servico<IServicoDeRepasses>().EstornarFechamentoAsync(fechamentoId, " ");
        (semMotivo.Campo, semMotivo.Mensagem).Should().Be(("motivo", "Diga o motivo de reabrir o mês: fica na trilha, junto do fechamento."));
        (await a.Servico<IServicoDeRepasses>().EstornarFechamentoAsync(Guid.NewGuid(), "não existe")).Motivo.Should().Be(MotivoDaFalha.NaoEncontrado);
        a.Usuario.EntrarComoFinanceiro();
        var semPermissao = await a.Servico<IServicoDeRepasses>().EstornarFechamentoAsync(fechamentoId, "Tentativa de quem não é a gestora");
        (semPermissao.Motivo, semPermissao.Mensagem).Should().Be((MotivoDaFalha.SemPermissao, "Só a gestora fecha o repasse e gera a conta a pagar."));
        (await a.Banco().Set<FechamentoDeRepasse>().SingleAsync()).Vigente.Should().BeTrue();
        a.Usuario.EntrarComoGestor();

        var servicos = Enumerable.Range(0, 4).Select(_ => a.Servico<IServicoDeRepasses>()).ToList(); // um escopo por envio
        var respostas = await Task.WhenAll(servicos.Select(s => Task.Run(() => s.EstornarFechamentoAsync(fechamentoId, "Clique repetido"))));

        respostas.Count(r => r.Sucesso).Should().Be(1, "só um dos envios estorna");
        respostas.Where(r => !r.Sucesso).Select(r => r.Mensagem).Should().OnlyContain(m => m!.Contains("já foi reaberto por Renata Gestora", StringComparison.Ordinal));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "repasse.estornado")).Should().Be(1);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "titulo.cancelado")).Should().Be(1);
        var depois = await a.Servico<IServicoDeRepasses>().EstornarFechamentoAsync(fechamentoId, "Mais uma vez");
        (depois.Sucesso, depois.Campo).Should().Be((false, "fechamento"));
        depois.Mensagem.Should().Be("Este mês já foi reaberto por Renata Gestora em 12/11/2026.");
    }

    [FatoComBanco]
    public async Task A_conta_do_repasse_nao_se_cancela_por_Contas_a_pagar_so_pelo_estorno_do_fechamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (fechamentoId, tituloId) = await OutubroFechadoAsync(c);

        var porFora = await a.Servico<IServicoDeTitulos>().CancelarAsync(tituloId, "Cancelando direto na conta");

        (porFora.Sucesso, porFora.Campo).Should().Be((false, "titulo"));
        porFora.Mensagem.Should().Be("Esta conta nasceu do fechamento de um repasse: reabra o mês em Repasses, e a conta é cancelada junto.");
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == tituloId)).Cancelado.Should().BeFalse();
        (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 10))!.Situacao.Should().Be(SituacaoDoRepasse.Fechado, "a tela de Repasses continua dizendo a verdade");

        // Conta a pagar comum continua cancelando como antes.
        var (comum, _) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, c.QuemRecebe, "Reembolso fictício", null, await a.CategoriaAsync("5.01"), new DateOnly(2026, 11, 1), [new ParcelaInformada(100m, new DateOnly(2026, 11, 20))]));
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(comum, "Lançada em dobro")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeRepasses>().EstornarFechamentoAsync(fechamentoId, "Fechado antes da hora")).Sucesso.Should().BeTrue();
    }
}
