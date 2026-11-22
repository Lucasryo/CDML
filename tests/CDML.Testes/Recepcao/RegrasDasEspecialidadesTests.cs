using System.Text;
using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Previa;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As especialidades da clínica e o catálogo inicial, sem banco: as regras do domínio, o arquivo versionado (válido e completo:
/// 12 especialidades com a coleta, 7 exames, todos na clínica), a conta do que falta criar e o serviço sobre dados em memória (nome
/// único, escolha obrigatória do cadastro, compatibilidade com o texto antigo, renomear levando o nome, catálogo idempotente,
/// trilha). Nomes de pessoas inventados.
/// </summary>
public class RegrasDasEspecialidadesTests
{
    private static readonly Autor Joana = new(Guid.NewGuid(), "Joana Exemplo");
    private static readonly DateTimeOffset Agora = new(2026, 11, 16, 10, 0, 0, TimeSpan.FromHours(-3));

    private static readonly string[] Especialidades =
    [
        "Alergologia", "Angiologia", "Clínica geral", "Dermatologia", "Endocrinologia", "Fonoaudiologia", "Ginecologia", "Pediatria", "Psicologia",
        "Psiquiatria", "Urologia", "Coleta de exames",
    ];

    private static readonly string[] NaClinica = ["Análise de biópsia", "Eletrocardiograma", "Exame de sangue", "Colposcopia", "Preventivo", "Ultrassonografia", "Urina e fezes"];

    // ───── Domínio ─────

    [Fact]
    public void Especialidade_limpa_o_nome_e_recusa_o_que_nao_cabe_junto_do_campo()
    {
        var e = EspecialidadeDaClinica.Criar("  Coleta   de exames ", " Responsável pela coleta ", 90, Joana, Agora);
        (e.Nome, e.TituloDoProfissional, e.Ordem, e.Ativa, e.CriadoPorNome).Should().Be(("Coleta de exames", "Responsável pela coleta", 90, true, "Joana Exemplo"));

        FluentActions.Invoking(() => EspecialidadeDaClinica.Criar(" ", null, 0, Joana, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("nome");
        FluentActions.Invoking(() => EspecialidadeDaClinica.Criar(new string('a', 101), null, 0, Joana, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("nome");
        FluentActions.Invoking(() => EspecialidadeDaClinica.Criar("Pediatria", new string('b', 61), 0, Joana, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("titulo");
        FluentActions.Invoking(() => EspecialidadeDaClinica.Criar("Pediatria", null, -1, Joana, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("ordem");

        e.Desativar(Joana, Agora);
        e.Ativa.Should().BeFalse();
        FluentActions.Invoking(() => e.Desativar(Joana, Agora)).Should().Throw<RegraVioladaException>("já está desativada");
        e.Reativar(Joana, Agora);
        e.Ativa.Should().BeTrue();
    }

    [Fact]
    public void A_mesma_especialidade_nao_depende_de_maiuscula_nem_de_espaco()
    {
        EspecialidadeDaClinica.MesmoNome("clínica  GERAL ", "Clínica geral").Should().BeTrue();
        EspecialidadeDaClinica.MesmoNome("Pediatria", "Psiquiatria").Should().BeFalse();
        EspecialidadeDaClinica.MesmoNome(null, "Pediatria").Should().BeFalse();
        EspecialidadeDaClinica.MesmoNome("", "").Should().BeFalse("vazio não é especialidade");
    }

    [Fact]
    public void O_tipo_novo_nasce_na_clinica_e_o_antigo_fora_dela_tem_a_frase_de_fora_do_sistema()
    {
        // Os exames em parceria saíram do sistema (dono, 22/11/2026): o tipo novo nasce na clínica, sem convênio parceiro.
        var t = TipoDeAtendimentoDaAgenda.Criar("Ultrassonografia", TipoDeAgendamento.Exame, 30, null, null, null, Joana, Agora);
        (t.Local, t.ForaDoSistema, t.ConveniosParceiros.Length).Should().Be((LocalDoAtendimento.NaClinica, false, 0));
        t.Alterar(t.Nome, t.Natureza, 40, null, null, "Traga o pedido médico.", Joana, Agora);
        (t.Local, t.DuracaoEmMinutos).Should().Be((LocalDoAtendimento.NaClinica, 40));
        TipoDeAtendimentoDaAgenda.FraseForaDoSistema("Mamografia").Should()
            .Be("Mamografia não é mais oferecido: era um exame feito fora da clínica. Escolha outro tipo de atendimento.")
            .And.NotContainEquivalentOf("parceria", "a frase não leva a uma tela que saiu");
    }

    // ───── O catálogo versionado ─────

    [Fact]
    public void O_catalogo_embutido_e_valido_e_completo_12_especialidades_e_7_exames_na_clinica()
    {
        var c = CatalogoInicialDaClinica.Padrao;

        c.Especialidades.Select(e => e.Nome).Should().Equal(Especialidades);
        c.Versao.Should().Be(3, "a versão 3 tirou os exames em parceria (22/11/2026)");
        c.Especialidades.Single(e => e.Nome == "Pediatria").Profissional.Should().Be("Pediatra");
        c.Especialidades.Single(e => e.Nome == "Psicologia").Profissional.Should().Be("Psicólogo(a)", "psicologia atende adultos também (16/11/2026)");
        c.Especialidades.Should().NotContain(e => e.Nome.Contains("infantil", StringComparison.OrdinalIgnoreCase) || (e.Profissional ?? "").Contains("infantil", StringComparison.OrdinalIgnoreCase),
            "nenhuma especialidade restringe idade");
        c.Exames.Select(x => x.Nome).Should().Equal(NaClinica);
        c.Exames.Should().OnlyContain(x => x.Natureza == TipoDeAgendamento.Exame);
        c.Exames.Should().OnlyContain(x => x.Duracao > 0, "o exame da clínica ocupa a grade");

        Sugerida("Colposcopia").Should().Be("Ginecologia");
        Sugerida("Preventivo").Should().Be("Ginecologia");
        Sugerida("Ultrassonografia").Should().BeNull("sem especialidade fixa");
        Sugerida("Eletrocardiograma").Should().BeNull("sem especialidade fixa");

        // A coleta ocupa alguém: vai para a agenda de quem coleta, com duração curta (decisão do dono, 16/11/2026).
        foreach (var (coleta, minutos) in new[] { ("Exame de sangue", 10), ("Urina e fezes", 10), ("Análise de biópsia", 15) })
        {
            var x = c.Exames.Single(e => e.Nome == coleta);
            (x.Especialidade, x.Duracao).Should().Be(("Coleta de exames", minutos), coleta);
        }

        var tipos = c.Exames.Select(x => CatalogoInicialDaClinica.TipoDe(x, Joana, Agora)).ToList();
        tipos.Should().OnlyContain(t => t.CodigoDoProcedimento == null && t.InstrucoesDePreparo == null, "código TUSS e preparo a clínica preenche: nada inventado");
        tipos.Should().OnlyContain(t => !t.ForaDoSistema && t.DuracaoEmMinutos > 0, "todo exame do catálogo é feito na clínica");

        static string? Sugerida(string exame) => CatalogoInicialDaClinica.Padrao.Exames.Single(x => x.Nome == exame).Especialidade;
    }

    [Fact]
    public void O_arquivo_do_repositorio_e_o_que_vai_embutido()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        raiz.Should().NotBeNull("os testes rodam de dentro do repositório");
        var caminho = Path.Combine(raiz!.FullName, "src", "CDML.Aplicacao", "Cadastros", "Especialidades", "CatalogoInicialDaClinica.json");
        using var arquivo = File.OpenRead(caminho);
        var lido = CatalogoInicialDaClinica.Ler(arquivo);
        lido.Especialidades.Should().Equal(CatalogoInicialDaClinica.Padrao.Especialidades);
        lido.Exames.Should().Equal(CatalogoInicialDaClinica.Padrao.Exames);
        File.ReadAllText(caminho).Should().NotContainAny(["(0", "+55", "@", "http", "CNPJ", "CRM "], "o catálogo traz só nomes: nenhum contato nem dado da clínica");
    }

    [Theory]
    [InlineData("""{"especialidades":[{"nome":"Pediatria"},{"nome":"pediatria"}],"exames":[{"nome":"X","natureza":"Exame","duracao":10}]}""", "repetida")]
    [InlineData("""{"especialidades":[{"nome":"Pediatria"}],"exames":[{"nome":"X","natureza":"Exame","duracao":10,"especialidade":"Cardiologia"}]}""", "não está no catálogo")]
    [InlineData("""{"especialidades":[{"nome":"Pediatria"}],"exames":[{"nome":"X","natureza":"Exame"}]}""", "duração")]
    [InlineData("""{"especialidades":[{"nome":"Pediatria"}],"exames":[{"nome":"X","natureza":"Exame","duracao":7}]}""", "de 5 em 5")]
    [InlineData("""{"especialidades":[{"nome":"Pediatria"}],"exames":[{"nome":"X","natureza":"Cirurgia","duracao":10}]}""", "natureza")]
    public void Catalogo_que_a_clinica_nao_conseguiria_cadastrar_e_recusado_ao_ler(string json, string trecho)
    {
        using var s = new MemoryStream(Encoding.UTF8.GetBytes(json));
        FluentActions.Invoking(() => CatalogoInicialDaClinica.Ler(s)).Should().Throw<InvalidDataException>().Which.Message.Should().Contain(trecho);
    }

    [Fact]
    public void Planejar_cria_so_o_que_falta_e_usa_o_nome_como_esta_no_cadastro()
    {
        var c = CatalogoInicialDaClinica.Padrao;

        var vazio = c.Planejar([], []);
        (vazio.EspecialidadesNovas.Count, vazio.ExamesNovos.Count, vazio.EspecialidadesQueJaExistiam.Count, vazio.ExamesQueJaExistiam.Count).Should().Be((12, 7, 0, 0));

        var tudo = c.Planejar(Especialidades.Select(e => e.ToUpperInvariant()), NaClinica);
        (tudo.EspecialidadesNovas.Count, tudo.ExamesNovos.Count, tudo.EspecialidadesQueJaExistiam.Count, tudo.ExamesQueJaExistiam.Count).Should().Be((0, 0, 12, 7));

        var parte = c.Planejar(["ginecologia "], ["preventivo"]);
        parte.EspecialidadesNovas.Select(e => e.Nome).Should().NotContain("Ginecologia").And.HaveCount(11);
        parte.ExamesQueJaExistiam.Should().Equal("Preventivo");
        parte.ExamesNovos.Single(x => x.Nome == "Colposcopia").Especialidade.Should().Be("ginecologia ", "o tipo leva o nome como a clínica já o tem");
    }

    // ───── O serviço sobre dados em memória (a mesma porta de dados da prévia) ─────

    private static (ServicoDeEspecialidades Servico, DadosEmMemoria Dados, UsuarioFalso Usuario) Servico()
    {
        var dados = new DadosEmMemoria();
        var usuario = new UsuarioFalso("Joana Exemplo", [PermissoesDaRecepcao.Ver, PermissoesDasEspecialidades.Configurar]);
        return (new ServicoDeEspecialidades(dados, usuario, new RelogioFalso(new DateOnly(2026, 11, 16))), dados, usuario);
    }

    [Fact]
    public async Task Cadastro_recusa_nome_repetido_sem_diferenca_de_maiuscula_e_desativar_nao_apaga()
    {
        var (s, dados, _) = Servico();
        var pediatria = await s.CriarAsync(new DadosDaEspecialidade("Pediatria", "Pediatra", null));
        pediatria.Sucesso.Should().BeTrue(pediatria.Mensagem);
        var repetida = await s.CriarAsync(new DadosDaEspecialidade(" pediatria ", null, null));
        (repetida.Sucesso, repetida.Campo, repetida.Mensagem).Should().Be((false, "nome", "Pediatria já está no cadastro."));
        (await s.CriarAsync(new DadosDaEspecialidade("", null, null))).Campo.Should().Be("nome");

        (await s.DefinirAtivaAsync(pediatria.Valor, false)).Sucesso.Should().BeTrue();
        (await s.CriarAsync(new DadosDaEspecialidade("PEDIATRIA", null, null))).Mensagem.Should().Contain("desativada: reative-a");
        (await s.ListarAsync()).Should().BeEmpty();
        (await s.ListarAsync(incluirInativas: true)).Should().ContainSingle().Which.Ativa.Should().BeFalse();
        dados.Ler<RegistroDeAuditoria>().Select(r => r.Acao).Should().Equal("especialidade.criada", "especialidade.desativada");
    }

    [Fact]
    public async Task So_quem_configura_especialidades_grava_a_recepcao_que_configura_a_agenda_nao()
    {
        var (s, _, usuario) = Servico();
        usuario.Entrar("Ana Exemplo", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ConfigurarAgenda]);
        (await s.CriarAsync(new DadosDaEspecialidade("Pediatria", null, null))).Motivo.Should().Be(CDML.Aplicacao.Financeiro.MotivoDaFalha.SemPermissao);
        (await s.CarregarCatalogoInicialAsync()).Motivo.Should().Be(CDML.Aplicacao.Financeiro.MotivoDaFalha.SemPermissao);
        (await s.ListarAsync()).Should().BeEmpty("ler, ela pode");
    }

    [Fact]
    public async Task Escolha_exige_a_ativa_do_cadastro_guarda_o_nome_dele_e_aceita_o_valor_antigo_que_nao_mudou()
    {
        var (s, dados, _) = Servico();
        var derm = (await s.CriarAsync(new DadosDaEspecialidade("Dermatologia", null, null))).Valor;
        await s.CriarAsync(new DadosDaEspecialidade("Urologia", null, null));
        await s.DefinirAtivaAsync(derm, false);

        (await EscolhaDeEspecialidade.ConferirAsync(dados, "  urologia ", null, default)).Should().Be("Urologia");
        (await EscolhaDeEspecialidade.ConferirAsync(dados, " ", null, default)).Should().BeNull();
        await FluentActions.Awaiting(() => EscolhaDeEspecialidade.ConferirAsync(dados, "Cardiologia", null, default)).Should().ThrowAsync<RegraVioladaException>()
            .Where(e => e.Campo == "especialidade" && e.Message.Contains("não está no cadastro", StringComparison.Ordinal));
        await FluentActions.Awaiting(() => EscolhaDeEspecialidade.ConferirAsync(dados, "Dermatologia", null, default)).Should().ThrowAsync<RegraVioladaException>()
            .WithMessage("*desativada*");

        (await EscolhaDeEspecialidade.ConferirAsync(dados, "clínica médica", "Clínica médica", default)).Should().Be("Clínica médica", "o texto de antes do cadastro continua enquanto não for trocado");
        (await EscolhaDeEspecialidade.ConferirAsync(dados, "Dermatologia", "Dermatologia", default)).Should().Be("Dermatologia", "a desativada continua em quem já a tinha");
    }

    [Fact]
    public async Task Renomear_leva_o_nome_novo_aos_cinco_lugares_no_mesmo_salvamento_e_conta_na_trilha()
    {
        var (s, dados, _) = Servico();
        var id = (await s.CriarAsync(new DadosDaEspecialidade("Pediatria", "Pediatra", null))).Valor;
        var paciente = Guid.NewGuid();
        var prof = dados.Por(ProfissionalDaClinica.Criar("Dra. Exemplo Renome", "CRM", "100900", "SP", "225124", "pediatria", null, Agora));
        var tipo = dados.Por(TipoDeAtendimentoDaAgenda.Criar("Consulta pediátrica", TipoDeAgendamento.Consulta, 30, "Pediatria", null, null, Joana, Agora));
        var espera = dados.Por(PedidoDeEspera.Incluir(paciente, null, "Pediatria", null, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null, Joana, Agora));
        var retorno = dados.Por(RetornoDevido.Pedir(paciente, prof.Id, null, "Pediatria", 30, null, null, new DateOnly(2026, 11, 16), Joana, Agora));
        var outro = dados.Por(TipoDeAtendimentoDaAgenda.Criar("Consulta de urologia", TipoDeAgendamento.Consulta, 30, "Urologia", null, null, Joana, Agora));

        var r = await s.AlterarAsync(id, new DadosDaEspecialidade("Pediatria geral", "Pediatra", 5));
        r.Sucesso.Should().BeTrue(r.Mensagem);

        (prof.Especialidade, tipo.Especialidade, espera.Especialidade, retorno.Especialidade, outro.Especialidade)
            .Should().Be(("Pediatria geral", "Pediatria geral", "Pediatria geral", "Pediatria geral", "Urologia"));
        var lista = await s.ListarAsync();
        lista.Single().Should().Match<EspecialidadeNaTela>(e => e.Nome == "Pediatria geral" && e.Ordem == 5 && e.Profissionais == 1 && e.Tipos == 1);
        dados.Ler<RegistroDeAuditoria>().Last().Resumo.Should().Be("Especialidade renomeada de Pediatria para Pediatria geral; 4 registro(s) passaram ao nome novo");
    }

    [Fact]
    public async Task Carregar_o_catalogo_duas_vezes_cria_uma_vez_so_e_resume_o_que_fez()
    {
        var (s, dados, _) = Servico();
        await s.CriarAsync(new DadosDaEspecialidade("pediatria", null, null));
        dados.Por(TipoDeAtendimentoDaAgenda.Criar("Preventivo", TipoDeAgendamento.Exame, 20, null, null, null, Joana, Agora));

        var primeira = await s.CarregarCatalogoInicialAsync();
        primeira.Sucesso.Should().BeTrue(primeira.Mensagem);
        (primeira.Valor!.Criados, primeira.Valor.JaExistiam).Should().Be((17, 2));
        primeira.Valor.EspecialidadesQueJaExistiam.Should().Equal("Pediatria");
        primeira.Valor.TiposQueJaExistiam.Should().Equal("Preventivo");

        var segunda = await s.CarregarCatalogoInicialAsync();
        (segunda.Valor!.Criados, segunda.Valor.JaExistiam).Should().Be((0, 19));

        dados.Ler<EspecialidadeDaClinica>().Should().HaveCount(12).And.ContainSingle(e => e.Nome == "pediatria", "o que já existia fica como está");
        var tipos = dados.Ler<TipoDeAtendimentoDaAgenda>();
        tipos.Should().HaveCount(7);
        tipos.Should().OnlyContain(t => !t.ForaDoSistema);
        dados.Ler<RegistroDeAuditoria>().Count(a => a.Acao == "catalogo.carregado").Should().Be(2);
        dados.Ler<RegistroDeAuditoria>().Last().Resumo.Should().Be("Catálogo inicial (versão 3) carregado: criados 0, já existiam 19");
    }
}
