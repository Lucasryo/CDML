using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As respostas do dono de 16/11/2026 sobre o motor e um PostgreSQL de verdade (dados fictícios): o exame em parceria é feito via
/// convênio e o pedido gera o rascunho da guia SP/SADT para o convênio escolhido NO MESMO salvamento (ou nada é gravado); a
/// autorização prévia é a do faturamento; a coleta ocupa a agenda de quem coleta, com a duração do tipo. Hoje é quinta, 12/11/2026.
/// </summary>
public class ExamesEmParceriaNoBancoTests
{
    private const string Mamografia = "40808041";
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Sexta = new(2026, 11, 13);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.PedirExameEmParceria, PermissoesDasPendencias.Documentos,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Aurora, Guid Vitalis, Guid Costa, Guid Exame, Guid Paciente);

    /// <summary>
    /// Três convênios (o terceiro exige autorização sempre), a mamografia em parceria ligada aos dois primeiros e à Costa, com o
    /// código TUSS e o preço no primeiro; uma paciente com a carteirinha do primeiro.
    /// </summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var convenios = a.Servico<IServicoDeConvenios>();
        var categoria = await a.CategoriaAsync("1.03");
        async Task<Guid> ConvenioAsync(string nome, string ans, ExigenciaDeAutorizacao exige = ExigenciaDeAutorizacao.Nunca)
        {
            var c = await a.ContraparteAsync(nome, TipoDeContraparte.Convenio);
            var r = await convenios.CriarAsync(new DadosDoConvenioDeFaturamento(c, ans, categoria, ExigeAutorizacao: exige));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var aurora = await ConvenioAsync("Aurora Exemplo", "300101");
        var vitalis = await ConvenioAsync("Vitalis Exemplo", "300102");
        var costa = await ConvenioAsync("Costa Exemplo", "300103", ExigenciaDeAutorizacao.Sempre);
        (await convenios.IncluirPrecoAsync(new NovoPreco(aurora, Mamografia, "Mamografia bilateral", 90m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        await a.EspecialidadesDoCatalogoAsync();

        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDasEspecialidades.Configurar]);
        var exame = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Mamografia", TipoDeAgendamento.Exame, null, null, Mamografia,
            "Não use desodorante no dia.", LocalDoAtendimento.EmParceria, [aurora, vitalis, costa]));
        exame.Sucesso.Should().BeTrue(exame.Mensagem);

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Parceria", null, new DateOnly(1970, 5, 2), null,
            SexoDoPaciente.NaoInformado, "(11) 90000-0301", null, null, null, false, false, false, null, null, null, null, null, null, false));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        (await a.Servico<IServicoDePacientes>().IncluirCarteirinhaAsync(paciente.Valor, aurora, "AUR-EX-0001", new DateOnly(2027, 6, 30))).Sucesso.Should().BeTrue();
        return new Cenario(a, aurora, vitalis, costa, exame.Valor, paciente.Valor);
    }

    [FatoComBanco]
    public async Task Pedido_gera_o_rascunho_da_guia_para_o_convenio_escolhido_no_mesmo_salvamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDosExamesEmParceria>();

        var previsao = await servico.PreverAsync(c.Paciente, c.Exame, c.Aurora);
        previsao.Should().Be(new PrevisaoDoPedidoEmParceria("AUR-EX-0001", new DateOnly(2027, 6, 30), false), "a carteirinha vem do cadastro");

        var r = await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Aurora, Sexta, "AUR-EX-0001", new DateOnly(2027, 6, 30)));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.AguardaAutorizacao.Should().BeFalse();

        var banco = a.Banco();
        var guia = await banco.Set<Guia>().AsNoTracking().Include(g => g.Itens).SingleAsync();
        (guia.Numero, guia.ConvenioId, guia.Tipo, guia.Situacao, guia.PacienteId, guia.Carteirinha, guia.DataDoAtendimento, guia.TipoDeAtendimento)
            .Should().Be((r.Valor.NumeroDaGuia, c.Aurora, TipoDeGuia.SpSadt, SituacaoDaGuia.Rascunho, c.Paciente, "AUR-EX-0001", Sexta, TipoDeAtendimento.Exame));
        guia.Itens.Should().ContainSingle().Which.Should().Match<ItemDaGuia>(i => i.CodigoTuss == Mamografia && i.ValorUnitario == 90m, "o preço vigente do convênio");
        guia.ProfissionalNome.Should().BeEmpty("o exame é do parceiro: o faturamento completa, nunca um palpite");
        var pedido = await banco.Set<PedidoDeExameEmParceria>().AsNoTracking().SingleAsync();
        (pedido.GuiaId, pedido.ConvenioId, pedido.Exame, pedido.CriadoPorNome).Should().Be((guia.Id, c.Aurora, "Mamografia", "Joana Recepção"));
        var trilha = await banco.Set<RegistroDeAuditoria>().AsNoTracking().Where(x => x.Acao == "guia.criada" || x.Acao == "recepcao.exame-em-parceria").ToListAsync();
        trilha.Should().HaveCount(2).And.OnlyContain(x => x.UsuarioNome == "Joana Recepção");
        trilha.Single(x => x.Acao == "recepcao.exame-em-parceria").Resumo.Should()
            .Be($"Pedido de Mamografia em parceria (Aurora Exemplo) para Paciente Exemplo Parceria, em 13/11/2026: rascunho da guia {guia.Numero} enviado ao faturamento (carteirinha conferida)");

        // O mesmo pedido de novo (duplo clique, outra pessoa no balcão) não gera outra guia.
        var repetido = await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Aurora, Sexta, "AUR-EX-0001", new DateOnly(2027, 6, 30)));
        (repetido.Sucesso, repetido.Campo).Should().Be((false, "exame"));
        repetido.Mensagem.Should().Contain($"guia {guia.Numero}");
        (await a.Banco().Set<Guia>().CountAsync()).Should().Be(1);

        // O faturamento vê a guia na fila dele; a recepção vê o pedido, sem valor.
        a.Usuario.Entrar("Diego Faturamento", [PermissoesDoFaturamento.Ver]);
        var fila = await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias(SituacaoDaGuia.Rascunho));
        fila.Pagina.Itens.Should().ContainSingle(l => l.GuiaId == guia.Id && l.ConvenioId == c.Aurora);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        (await servico.ListarAsync()).Should().ContainSingle().Which.Should()
            .Match<PedidoEmParceriaNaTela>(p => p.Convenio == "Aurora Exemplo" && p.NumeroDaGuia == guia.Numero && p.SituacaoDaGuia == SituacaoDaGuia.Rascunho && !p.AguardaAutorizacao);
    }

    [FatoComBanco]
    public async Task Pedido_recusado_nao_grava_nada_nem_o_pedido_nem_a_guia_nem_a_carteirinha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDosExamesEmParceria>();
        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDoFaturamento.Configurar, CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.EditarCadastros,
            CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver]);
        var outro = await a.ContraparteAsync("Convênio Fora Exemplo", TipoDeContraparte.Convenio);
        var fora = await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(outro, "300104", await a.CategoriaAsync("1.03")));
        fora.Sucesso.Should().BeTrue(fora.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);

        var naoLigado = await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, fora.Valor, Sexta, "FORA-1", null));
        (naoLigado.Sucesso, naoLigado.Campo).Should().Be((false, "convenio"));
        naoLigado.Mensagem.Should().Be("Este convênio não faz Mamografia em parceria: escolha um dos ligados ao exame.");
        (await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Aurora, Hoje.AddDays(-31), "AUR-EX-0001", null))).Campo.Should().Be("data");
        (await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Aurora, Sexta, null, null))).Campo.Should().Be("carteirinha");
        (await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Aurora, Sexta, "AUR-EX-0002", null, AcompanharResultado: true)))
            .Campo.Should().Be("prometido", "o documento pede o dia prometido; a carteirinha nova não fica pela metade");

        // O convênio pausado: o faturamento recusa o rascunho, e a recusa dele chega com a frase dele.
        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDoFaturamento.Configurar, CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.EditarCadastros]);
        var pausou = await a.Servico<IServicoDeConvenios>().PausarAsync(c.Vitalis);
        pausou.Sucesso.Should().BeTrue(pausou.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var pausado = await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Vitalis, Sexta, "VIT-EX-0001", null));
        (pausado.Sucesso, pausado.Mensagem).Should().Be((false, "Este convênio está pausado: não aceita guia nova."));

        // Sem o código TUSS no exame, a frase aponta quem resolve.
        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDasEspecialidades.Configurar]);
        (await a.Servico<IServicoDaMarcacao>().AlterarTipoAsync(c.Exame, new DadosDoTipoDeAtendimento("Mamografia", TipoDeAgendamento.Exame, null, null, null, null,
            LocalDoAtendimento.EmParceria, [c.Aurora]))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        (await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Aurora, Sexta, "AUR-EX-0001", null))).Mensagem
            .Should().Be("Mamografia está sem o código TUSS, que vai na guia: a gerência preenche em Cadastros › Especialidades e exames.");

        a.Usuario.Entrar("Ana Sem Permissão", [PermissoesDaRecepcao.Ver]);
        (await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Aurora, Sexta, "AUR-EX-0001", null))).Motivo
            .Should().Be(CDML.Aplicacao.Financeiro.MotivoDaFalha.SemPermissao);

        var banco = a.Banco();
        (await banco.Set<Guia>().CountAsync(), await banco.Set<PedidoDeExameEmParceria>().CountAsync(), await banco.Set<DocumentoParaEntregar>().CountAsync())
            .Should().Be((0, 0, 0), "nada pela metade");
        (await banco.Set<CarteirinhaDoPaciente>().AsNoTracking().Select(x => x.Numero).ToListAsync()).Should().Equal("AUR-EX-0001");
    }

    [FatoComBanco]
    public async Task Convenio_que_exige_autorizacao_a_guia_entra_na_fila_do_faturamento_e_a_carteirinha_nova_e_o_resultado_gravam_juntos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDosExamesEmParceria>();
        (await servico.PreverAsync(c.Paciente, c.Exame, c.Costa)).Should().Be(new PrevisaoDoPedidoEmParceria(null, null, true), "sem carteirinha deste convênio");

        var r = await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Costa, Sexta, " COS-EX-0009 ", new DateOnly(2027, 1, 31),
            AcompanharResultado: true, ResultadoPrometidoPara: Sexta.AddDays(10)));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (r.Valor!.AguardaAutorizacao, r.Valor.ProtocoloDoResultado).Should().Match<(bool, string?)>(x => x.Item1 && x.Item2 != null);

        var banco = a.Banco();
        (await banco.Set<CarteirinhaDoPaciente>().AsNoTracking().SingleAsync(x => x.ConvenioId == c.Costa)).Numero.Should().Be("COS-EX-0009", "a carteirinha nova entra no cadastro");
        var documento = await banco.Set<DocumentoParaEntregar>().AsNoTracking().SingleAsync();
        (documento.Situacao, documento.Tipo, documento.Descricao, documento.Protocolo).Should()
            .Be((SituacaoDoDocumento.AguardandoChegar, TipoDoDocumentoParaEntregar.ResultadoDeExame, "Mamografia", r.Valor.ProtocoloDoResultado!));
        (await banco.Set<PedidoDeExameEmParceria>().AsNoTracking().SingleAsync()).DocumentoId.Should().Be(documento.Id);

        a.Usuario.Entrar("Diego Faturamento", [PermissoesDoFaturamento.Ver]);
        var fila = await a.Servico<IConsultasDoFaturamento>().ListarAutorizacoesAsync();
        fila.Itens.Should().ContainSingle(l => l.Numero == r.Valor.NumeroDaGuia && l.Situacao == SituacaoDaAutorizacao.SemSenha);

        // Com a senha que o paciente trouxe, a guia nasce autorizada (e não entra como "sem senha").
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var outroDia = Sexta.AddDays(7);
        (await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Costa, outroDia, "COS-EX-0009", new DateOnly(2027, 1, 31), "SENHA-77", outroDia.AddDays(-1))))
            .Campo.Should().Be("validadeDaSenha");
        var comSenha = await servico.PedirAsync(new DadosDoPedidoEmParceria(c.Paciente, c.Exame, c.Costa, outroDia, "COS-EX-0009", new DateOnly(2027, 1, 31), "SENHA-77", Sexta.AddDays(20)));
        comSenha.Sucesso.Should().BeTrue(comSenha.Mensagem);
        comSenha.Valor!.AguardaAutorizacao.Should().BeFalse();
        var guia = await a.Banco().Set<Guia>().AsNoTracking().SingleAsync(g => g.Numero == comSenha.Valor.NumeroDaGuia);
        (guia.SenhaDaAutorizacao, guia.ValidadeDaSenha, guia.DataDaAutorizacao).Should().Be(("SENHA-77", Sexta.AddDays(20), Hoje));
    }

    [FatoComBanco]
    public async Task Coleta_ocupa_a_agenda_de_quem_coleta_com_a_duracao_do_tipo_e_o_achar_horario_vai_para_ela()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDasEspecialidades.Configurar, PermissoesDoFaturamento.Configurar]);
        (await a.Servico<IServicoDeEspecialidades>().CarregarCatalogoInicialAsync()).Sucesso.Should().BeTrue();
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var coleta = await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Téc. Exemplo Coleta", "COREN", "300001", "SP", "322205", "Coleta de exames"));
        coleta.Sucesso.Should().BeTrue("um profissional não médico entra pelo mesmo cadastro: {0}", coleta.Mensagem);
        var medica = await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Clínica", "CRM", "300002", "SP", "225125", "Clínica geral"));

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var agenda = a.Servico<IServicoDaAgenda>();
        var manha = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(7, 0), new TimeOnly(10, 0))).ToList();
        (await agenda.DefinirGradeAsync(new DadosDaGrade(coleta.Valor, 10, manha, null, null))).Sucesso.Should().BeTrue();
        (await agenda.DefinirGradeAsync(new DadosDaGrade(medica.Valor, 30, manha, null, null))).Sucesso.Should().BeTrue();
        var tipos = (await a.Servico<IConsultasDaAgenda>().TiposAsync()).ToDictionary(t => t.Nome);
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Coleta", null, new DateOnly(1990, 1, 2), null,
            SexoDoPaciente.NaoInformado, "(11) 90000-0302", null, null, null, false, false, false, null, null, null, null, null, null, false));

        var sangue = await agenda.MarcarAsync(new DadosDoAgendamento(paciente.Valor, coleta.Valor, Sexta, new TimeOnly(7, 0), TipoDeAgendamento.Exame, null,
            TipoDeAtendimentoId: tipos["Exame de sangue"].TipoId));
        sangue.Sucesso.Should().BeTrue(sangue.Mensagem);
        var biopsia = await agenda.MarcarAsync(new DadosDoAgendamento(paciente.Valor, coleta.Valor, Sexta, new TimeOnly(7, 10), TipoDeAgendamento.Exame, null,
            TipoDeAtendimentoId: tipos["Análise de biópsia"].TipoId));
        biopsia.Sucesso.Should().BeTrue(biopsia.Mensagem);
        var ocupado = await agenda.MarcarAsync(new DadosDoAgendamento(paciente.Valor, coleta.Valor, Sexta, new TimeOnly(7, 20), TipoDeAgendamento.Exame, null,
            TipoDeAtendimentoId: tipos["Urina e fezes"].TipoId));
        ocupado.Sucesso.Should().BeFalse("a biópsia ocupa de 7:10 a 7:25");

        var marcados = await a.Banco().Set<Agendamento>().AsNoTracking().OrderBy(x => x.Inicio).ToListAsync();
        marcados.Select(x => (x.ProfissionalId, x.Inicio, x.Fim)).Should()
            .Equal((coleta.Valor, new TimeOnly(7, 0), new TimeOnly(7, 10)), (coleta.Valor, new TimeOnly(7, 10), new TimeOnly(7, 25)));

        var achados = await a.Servico<IConsultasDaAgenda>().ProximosHorariosAsync(new BuscaDeHorario(null, null, tipos["Urina e fezes"].TipoId, Sexta));
        achados.Should().NotBeEmpty().And.OnlyContain(h => h.ProfissionalId == coleta.Valor, "a coleta vai para a agenda de quem coleta, nunca para a do médico");
        achados[0].Inicio.Should().Be(new TimeOnly(7, 30));
    }
}
