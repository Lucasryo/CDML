using System.IO.Compression;
using System.Text;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Ligacoes;
using FluentAssertions;

namespace CDML.Testes.Seguranca;

/// <summary>
/// Auditoria de segurança, ponta 2 (dados do paciente e entradas): "dado de saúde só no consultório" (LGPD) nas exportações que
/// saem fora dele, e a célula de CSV que não vira fórmula na planilha. Dados fictícios.
/// </summary>
public class DadoDeSaudeNasExportacoesTests
{
    private static readonly Autor Joana = new(Guid.Parse("00000000-0000-4000-8000-0000000000a1"), "Joana Recepção Fictícia");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static Recado Recado(Guid? paciente, string assunto, string texto, bool saude, Guid? profissional = null) =>
        CDML.Dominio.Recepcao.Recado.Anotar(new DadosDoRecado(paciente, paciente is null ? "Pessoa Fictícia" : null, paciente is null ? "(11) 90000-0001" : null, assunto, texto, saude,
            saude ? DestinoDoRecado.Profissional : DestinoDoRecado.Recepcao, saude ? profissional ?? Guid.NewGuid() : null, UrgenciaDoRecado.Normal, null), Joana, Agora);

    private static RegistroDeAuditoria Trilha(string acao, Guid? entidade, string resumo, string? motivo) =>
        RegistroDeAuditoria.Novo(acao, "Contraparte", entidade, resumo, motivo, Joana, Agora);

    // ---- 4. A célula de CSV: um lugar só, usado por todas as exportações ----

    [Theory]
    [InlineData("=HYPERLINK(\"http://exemplo.invalido\",\"ver\")", "'=HYPERLINK(\"http://exemplo.invalido\",\"ver\")")]
    [InlineData("+5511900000000", "'+5511900000000")]
    [InlineData("-1+1", "'-1+1")]
    [InlineData("@SOMA(A1)", "'@SOMA(A1)")]
    [InlineData("\t=1+1", "'\t=1+1")]
    [InlineData("\r=1+1", "'\r=1+1")]
    [InlineData("-12,50", "-12,50")]
    [InlineData("Consulta", "Consulta")]
    [InlineData("", "")]
    public void Celula_que_comecaria_uma_formula_ganha_apostrofo_e_numero_negativo_continua_numero(string texto, string esperado) =>
        CelulaDoCsv.Neutralizar(texto).Should().Be(esperado);

    [Fact]
    public void Todas_as_exportacoes_neutralizam_a_formula()
    {
        const string Formula = "=HYPERLINK(\"http://exemplo.invalido\",\"ver\")";
        var r = Recado(Guid.NewGuid(), Formula, "texto", saude: false);

        var completa = ServicoDaExportacaoCompleta.Csv(typeof(Recado), [r]).Split("\r\n")[1];
        completa.Should().Contain("\"'=HYPERLINK(").And.NotContain(";\"=HYPERLINK(", "a planilha tira as aspas e leria a fórmula");

        var relatorio = new RelatorioPronto(TipoDeRelatorio.Producao, "Relatório fictício", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), [], [],
            [new TabelaDoRelatorio("Tabela", [new("Texto")], [["\t=1+1"]])], [], null, Agora, "Renata Gestora Fictícia");
        FormatoDoRelatorio.Csv(relatorio).Should().Contain("'\t=1+1", "tabulação na frente também vira fórmula");
        ImportacaoSobreOMotor.CsvDasLinhas([new LinhaLida(2, Formula, SituacaoDaLinha.Pronta, "@motivo")])
            .Should().Contain("\"'=HYPERLINK(").And.Contain("\"'@motivo\"");
        CelulaDoCsv.Escrever(null).Should().BeEmpty();
    }

    // ---- 1 e 3. Exportação completa: recado de saúde e trilha clínica mascarados ----

    [Fact]
    public void Exportacao_completa_troca_o_assunto_e_tira_o_texto_do_recado_de_saude_e_dos_andamentos_dele()
    {
        var saude = Recado(Guid.NewGuid(), "Resultado do exame de sangue", "Glicose alterada, pediu retorno", saude: true);
        var comum = Recado(Guid.NewGuid(), "Remarcar consulta", "Prefere à tarde", saude: false);
        var respostaDeSaude = saude.Responder("Pode vir amanhã, em jejum", Joana, Agora);
        var respostaComum = comum.Responder("Remarcado para quinta", Joana, Agora);
        var tabelas = new Dictionary<Type, IReadOnlyList<object>>
        {
            [typeof(Recado)] = [saude, comum],
            [typeof(AndamentoDoRecado)] = [respostaDeSaude, respostaComum],
        };
        var deSaude = DadoDeSaudeNaExportacao.RecadosDeSaude(tabelas);

        var recados = ServicoDaExportacaoCompleta.Csv(typeof(Recado), [saude, comum], (l, c, v) => DadoDeSaudeNaExportacao.Mascarar(l, c, v, deSaude));
        var andamentos = ServicoDaExportacaoCompleta.Csv(typeof(AndamentoDoRecado), [respostaDeSaude, respostaComum], (l, c, v) => DadoDeSaudeNaExportacao.Mascarar(l, c, v, deSaude));

        recados.Should().Contain(RegrasDosRecados.AssuntoReservado).And.NotContain("exame de sangue").And.NotContain("Glicose");
        recados.Should().Contain("Remarcar consulta").And.Contain("Prefere à tarde", "o recado comum sai inteiro");
        andamentos.Should().NotContain("jejum").And.Contain("Remarcado para quinta");
    }

    [Fact]
    public void Exportacao_completa_mascara_o_resumo_e_o_motivo_das_acoes_clinicas_e_deixa_o_resto()
    {
        var paciente = Guid.NewGuid();
        var engano = Trilha("consultorio.problema-engano", paciente, "Item da lista de alergias registrado por engano", "Não é alergia a dipirona, era a outro remédio");
        var sala = Trilha("sala.registrado", paciente, "Sala de procedimentos: retirada de sinal · feito", null);
        var triagem = Trilha("triagem.registrada", paciente, "Triagem registrada: pressão 14 por 9", "refeita");
        var financeiro = Trilha("titulo.estornado", paciente, "Estorno da parcela 1", "Lançado em duplicidade");
        var vazio = new HashSet<Guid>();

        var csv = ServicoDaExportacaoCompleta.Csv(typeof(RegistroDeAuditoria), [engano, sala, triagem, financeiro], (l, c, v) => DadoDeSaudeNaExportacao.Mascarar(l, c, v, vazio));

        csv.Should().NotContain("dipirona").And.NotContain("retirada de sinal").And.NotContain("pressão").And.NotContain("refeita");
        csv.Should().Contain("consultorio.problema-engano").And.Contain("sala.registrado").And.Contain(DadoDeSaudeNaExportacao.Reservado, "fica a ação, a data e o registro");
        csv.Should().Contain("Estorno da parcela 1").And.Contain("Lançado em duplicidade", "a trilha financeira sai inteira");
        DadoDeSaudeNaExportacao.Mascarar(sala, nameof(RegistroDeAuditoria.Motivo), null, vazio).Should().BeNull("motivo vazio continua vazio");
    }

    // ---- 2. Dados do paciente (Recepção): sem o recado de saúde e sem a trilha clínica ----

    [Fact]
    public void Dados_do_paciente_saem_sem_o_recado_de_saude_sem_os_andamentos_dele_e_sem_a_trilha_clinica()
    {
        var ana = Guid.NewGuid();
        var saude = Recado(ana, "Dor no peito depois do remédio", "Pediu para falar com a doutora", saude: true);
        var comum = Recado(ana, "Segunda via do recibo", "Pode mandar por e-mail", saude: false);
        var resposta = saude.Responder("Suspender o remédio", Joana, Agora);
        var tabelas = new Dictionary<Type, IReadOnlyList<object>>
        {
            [typeof(Recado)] = [saude, comum],
            [typeof(AndamentoDoRecado)] = [resposta],
            [typeof(RegistroDeAuditoria)] = [Trilha("consultorio.problema-engano", ana, "Item por engano", "Não é alergia a dipirona"), Trilha("recepcao.paciente-alterado", ana, "Telefone alterado", null)],
        };

        var dela = DadoDeSaudeNaExportacao.SemDadoDeSaude(ServicoDosDadosDoPaciente.Selecionar(ana, tabelas));

        dela[typeof(Recado)].Should().Equal(comum);
        dela.Should().NotContainKey(typeof(AndamentoDoRecado), "o único andamento era do recado de saúde");
        dela[typeof(RegistroDeAuditoria)].Cast<RegistroDeAuditoria>().Select(t => t.Acao).Should().Equal("recepcao.paciente-alterado");
    }

    // ---- No banco: os dois serviços de verdade ----

    private static async Task<(AmbienteComBanco A, Guid Ana)> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 12));
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Exportação", "CRM", "765400", "SP", "225125", "Clínica geral"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        var ana = await a.ContraparteAsync("Ana Exemplo da Saúde", TipoDeContraparte.Paciente);
        var banco = a.Banco();
        var saude = Recado(ana, "Resultado do exame fictício", "Texto de saúde fictício", saude: true, profissional: prof.Valor);
        banco.Add(saude);
        banco.Add(saude.Responder("Resposta de saúde fictícia", Joana, Agora));
        banco.Add(Recado(ana, "Recado comum fictício", "Texto comum fictício", saude: false));
        banco.Add(Trilha("consultorio.problema-engano", ana, "Item da lista registrado por engano", "Motivo clínico fictício"));
        banco.Add(Trilha("recepcao.paciente-alterado", ana, "Telefone alterado fictício", null));
        await banco.SaveChangesAsync();
        return (a, ana);
    }

    private static async Task<string> TudoAsync(byte[] zip)
    {
        using var arquivo = new ZipArchive(new MemoryStream(zip));
        var tudo = new StringBuilder();
        foreach (var e in arquivo.Entries)
        {
            using var leitor = new StreamReader(e.Open(), Encoding.UTF8);
            tudo.Append(await leitor.ReadToEndAsync());
        }

        return tudo.ToString();
    }

    [FatoComBanco]
    public async Task No_banco_a_exportacao_completa_mascara_o_recado_de_saude_e_a_trilha_clinica()
    {
        var (a, _) = await CenarioAsync();
        await using var _a = a;

        var r = await new ServicoDaExportacaoCompleta(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio).GerarAsync();

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var tudo = await TudoAsync(r.Valor!.Conteudo);
        tudo.Should().Contain(RegrasDosRecados.AssuntoReservado).And.Contain("Recado comum fictício").And.Contain("Texto comum fictício")
            .And.Contain("Telefone alterado fictício").And.Contain("consultorio.problema-engano");
        tudo.Should().NotContain("exame fictício").And.NotContain("Texto de saúde fictício").And.NotContain("Resposta de saúde fictícia")
            .And.NotContain("Motivo clínico fictício");
    }

    [FatoComBanco]
    public async Task No_banco_os_dados_do_paciente_saem_sem_o_recado_de_saude_e_sem_a_trilha_clinica()
    {
        var (a, ana) = await CenarioAsync();
        await using var _a = a;

        await a.Usuario.ComAsync(PermissoesDoTermoEDosDocumentos.TermoDeDados, async () =>
        {
            var r = await new ServicoDosDadosDoPaciente(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio).GerarAsync(ana);

            r.Sucesso.Should().BeTrue(r.Mensagem);
            var tudo = await TudoAsync(r.Valor!.Conteudo);
            tudo.Should().Contain("Recado comum fictício").And.Contain("Telefone alterado fictício");
            tudo.Should().NotContain("exame fictício").And.NotContain(RegrasDosRecados.AssuntoReservado).And.NotContain("Texto de saúde fictício")
                .And.NotContain("Resposta de saúde fictícia").And.NotContain("consultorio.problema-engano").And.NotContain("Motivo clínico fictício");
        });
    }
}
