using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As especialidades e os exames sobre o motor e um PostgreSQL de verdade (dados fictícios): o catálogo carregado duas vezes
/// cria uma vez só, os cinco lugares escolhem do cadastro (e guardam o nome dele), o texto gravado antes do cadastro continua
/// valendo enquanto não muda, renomear leva o nome junto e o tipo antigo em parceria não entra em lista, grade nem espera. Configurar é da
/// gerência ("gerência configura", 16/11/2026): a recepção que configura a agenda não configura especialidades nem tipos.
/// Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class EspecialidadesNoBancoTests
{
    private static readonly DateOnly Sexta = new(2026, 11, 13);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ListaDeEspera,
    ];

    private static readonly string[] DaGerencia = [.. DaRecepcao, PermissoesDasEspecialidades.Configurar];

    private static async Task<AmbienteComBanco> AmbienteAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        return a;
    }

    [FatoComBanco]
    public async Task Catalogo_carregado_duas_vezes_cria_uma_vez_so_com_trilha_e_resumo()
    {
        await using var a = await AmbienteAsync();
        a.Usuario.Entrar("Gerente Exemplo", DaGerencia);
        var servico = a.Servico<IServicoDeEspecialidades>();

        var primeira = await servico.CarregarCatalogoInicialAsync();
        primeira.Sucesso.Should().BeTrue(primeira.Mensagem);
        (primeira.Valor!.Criados, primeira.Valor.JaExistiam).Should().Be((19, 0));
        var segunda = await servico.CarregarCatalogoInicialAsync();
        (segunda.Valor!.Criados, segunda.Valor.JaExistiam).Should().Be((0, 19));

        var banco = a.Banco();
        (await banco.Set<EspecialidadeDaClinica>().CountAsync()).Should().Be(12);
        (await banco.Set<EspecialidadeDaClinica>().AsNoTracking().Select(e => e.Nome).ToListAsync()).Should().Contain(["Psicologia", "Coleta de exames"])
            .And.NotContain("Psicologia infantil", "psicologia atende adultos (16/11/2026)");
        var tipos = await banco.Set<TipoDeAtendimentoDaAgenda>().AsNoTracking().ToListAsync();
        tipos.Should().HaveCount(7);
        tipos.Should().OnlyContain(t => t.Local == LocalDoAtendimento.NaClinica, "todo exame do catálogo é feito na clínica");
        tipos.Single(t => t.Nome == "Colposcopia").Especialidade.Should().Be("Ginecologia");
        tipos.Should().OnlyContain(t => t.CodigoDoProcedimento == null, "nenhum código TUSS inventado");
        tipos.Where(t => t.Especialidade == "Coleta de exames").Select(t => (t.Nome, t.DuracaoEmMinutos)).Should()
            .BeEquivalentTo([("Análise de biópsia", 15), ("Exame de sangue", 10), ("Urina e fezes", 10)], "a coleta ocupa a agenda de quem coleta");
        var trilha = await banco.Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao == "catalogo.carregado").ToListAsync();
        trilha.Should().HaveCount(2).And.OnlyContain(r => r.UsuarioNome == "Gerente Exemplo");

        var lista = await servico.ListarAsync();
        lista.Select(e => e.Nome).Should().StartWith(["Alergologia", "Angiologia", "Clínica geral"], "na ordem do catálogo");
        lista.Single(e => e.Nome == "Fonoaudiologia").Tipos.Should().Be(0, "os exames de fonoaudiologia do catálogo eram em parceria e saíram");
    }

    [FatoComBanco]
    public async Task Profissional_escolhe_do_cadastro_e_o_texto_de_antes_continua_enquanto_nao_muda()
    {
        await using var a = await AmbienteAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();

        var fora = await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Fora", "CRM", "200001", "SP", "225125", "Cardiologia"));
        (fora.Sucesso, fora.Campo).Should().Be((false, "especialidade"));
        var certo = await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Certa", "CRM", "200002", "SP", "225124", "  pediatria "));
        certo.Sucesso.Should().BeTrue(certo.Mensagem);
        (await a.Banco().Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == certo.Valor)).Especialidade.Should().Be("Pediatria", "guarda o nome do cadastro");

        // Um profissional gravado antes do cadastro, com texto livre que não está nele.
        var antigo = ProfissionalDaClinica.Criar("Dr. Exemplo Antigo", "CRM", "200003", "SP", "225125", "Clínica médica", null, DateTimeOffset.UtcNow);
        var banco = a.Banco();
        banco.Add(antigo);
        await banco.SaveChangesAsync();

        (await cadastros.AlterarProfissionalAsync(antigo.Id, new DadosDoProfissional("Dr. Exemplo Antigo Neto", "CRM", "200003", "SP", "225125", "Clínica médica")))
            .Sucesso.Should().BeTrue("o valor que ele já tinha continua valendo");
        (await cadastros.AlterarProfissionalAsync(antigo.Id, new DadosDoProfissional("Dr. Exemplo Antigo Neto", "CRM", "200003", "SP", "225125", "Clínica médica geral")))
            .Campo.Should().Be("especialidade", "trocar é escolher do cadastro");
        (await cadastros.AlterarProfissionalAsync(antigo.Id, new DadosDoProfissional("Dr. Exemplo Antigo Neto", "CRM", "200003", "SP", "225125", "Clínica geral")))
            .Sucesso.Should().BeTrue();
        (await a.Banco().Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == antigo.Id)).Especialidade.Should().Be("Clínica geral");
    }

    [FatoComBanco]
    public async Task Tipo_espera_retencao_e_retorno_escolhem_do_cadastro_e_desativada_sai_da_escolha()
    {
        await using var a = await AmbienteAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Escolha", "CRM", "200010", "SP", "225124", "Pediatria"));
        a.Usuario.Entrar("Gerente Exemplo", [.. DaGerencia, PermissoesDaRetencao.Configurar, PermissoesDasPendencias.RetornosDevidos]);
        var marcacao = a.Servico<IServicoDaMarcacao>();
        var paciente = await PacienteAsync(a, "Paciente Exemplo Escolha");

        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta de cardiologia", TipoDeAgendamento.Consulta, 30, "Cardiologia", null, null))).Campo.Should().Be("especialidade");
        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta pediátrica", TipoDeAgendamento.Consulta, 30, "pediatria", null, null))).Sucesso.Should().BeTrue();
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(paciente, null, "Cardiologia", null, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null)))
            .Campo.Should().Be("especialidade");
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(paciente, null, "PEDIATRIA", null, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null)))
            .Sucesso.Should().BeTrue();

        var retencao = a.Servico<IServicoDaRetencao>();
        (await retencao.OpcoesDaRegraAsync()).Especialidades.Should().HaveCount(12).And.StartWith("Alergologia");
        var regra = await retencao.SalvarRegraAsync(null, new DadosDaRegraDeRetencao("Pediatria: 6 meses", TipoDaRegraDeRetencao.SemVoltar, 180, null, "pediatria", null, null, null,
            PagamentoNaRetencao.Qualquer, null, ModeloDaRetencao.ConviteDeRetorno, 45, 21, new DateOnly(2026, 11, 1), null));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);
        (await a.Banco().Set<RegraDeRetencao>().AsNoTracking().SingleAsync()).Especialidade.Should().Be("Pediatria");

        var pendencias = a.Servico<IServicoDasPendencias>();
        (await pendencias.PedirRetornoAsync(new PedidoDeRetorno(paciente, null, "Cardiologia", 30, null, PedidoPorProfissionalId: prof.Valor))).Campo.Should().Be("especialidade");
        (await pendencias.PedirRetornoAsync(new PedidoDeRetorno(paciente, null, "pediatria", 30, null, PedidoPorProfissionalId: prof.Valor))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<RetornoDevido>().AsNoTracking().SingleAsync()).Especialidade.Should().Be("Pediatria");

        // Desativada: sai da escolha nova.
        var servico = a.Servico<IServicoDeEspecialidades>();
        var urologia = (await servico.ListarAsync()).Single(e => e.Nome == "Urologia");
        (await servico.DefinirAtivaAsync(urologia.EspecialidadeId, false)).Sucesso.Should().BeTrue();
        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta de urologia", TipoDeAgendamento.Consulta, 30, "Urologia", null, null))).Mensagem.Should().Contain("desativada");
    }

    [FatoComBanco]
    public async Task Renomear_leva_o_nome_novo_a_profissional_tipo_e_espera_no_mesmo_salvamento()
    {
        await using var a = await AmbienteAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Renome", "CRM", "200020", "SP", "225124", "Pediatria"));
        a.Usuario.Entrar("Gerente Exemplo", DaGerencia);
        var marcacao = a.Servico<IServicoDaMarcacao>();
        var paciente = await PacienteAsync(a, "Paciente Exemplo Renome");
        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta pediátrica", TipoDeAgendamento.Consulta, 30, "Pediatria", null, null))).Sucesso.Should().BeTrue();
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(paciente, null, "Pediatria", null, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null))).Sucesso.Should().BeTrue();

        var servico = a.Servico<IServicoDeEspecialidades>();
        var pediatria = (await servico.ListarAsync()).Single(e => e.Nome == "Pediatria");
        (await servico.AlterarAsync(pediatria.EspecialidadeId, new DadosDaEspecialidade("Pediatria geral", "Pediatra", pediatria.Ordem))).Sucesso.Should().BeTrue();

        var banco = a.Banco();
        (await banco.Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == prof.Valor)).Especialidade.Should().Be("Pediatria geral");
        (await banco.Set<TipoDeAtendimentoDaAgenda>().AsNoTracking().SingleAsync()).Especialidade.Should().Be("Pediatria geral");
        (await banco.Set<PedidoDeEspera>().AsNoTracking().SingleAsync()).Especialidade.Should().Be("Pediatria geral");
        (await banco.Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao == "especialidade.alterada").SingleAsync()).Resumo
            .Should().Be("Especialidade renomeada de Pediatria para Pediatria geral; 3 registro(s) passaram ao nome novo");
    }

    [FatoComBanco]
    public async Task So_a_gerencia_configura_especialidades_e_tipos_a_recepcao_le_e_continua_configurando_a_grade()
    {
        await using var a = await AmbienteAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Gerência", "CRM", "200040", "SP", "225124", "Pediatria"));
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var especialidades = a.Servico<IServicoDeEspecialidades>();
        var marcacao = a.Servico<IServicoDaMarcacao>();

        CDML.Aplicacao.Financeiro.Resultado[] recusas =
        [
            await especialidades.CriarAsync(new DadosDaEspecialidade("Nutrologia", null, null)),
            await especialidades.CarregarCatalogoInicialAsync(),
            await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta", TipoDeAgendamento.Consulta, 30, null, null, null)),
        ];
        recusas.Should().OnlyContain(r => !r.Sucesso && r.Motivo == CDML.Aplicacao.Financeiro.MotivoDaFalha.SemPermissao);
        recusas[0].Mensagem.Should().Be("Só a gerência configura as especialidades e os tipos de atendimento. Peça ao gerente.");
        (await especialidades.ListarAsync()).Should().HaveCount(12, "ler, a recepção lê (a escolha nas telas dela)");
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue("a grade continua da recepção");
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().CountAsync()).Should().Be(0, "nada foi gravado");

        a.Usuario.Entrar("Gerente Exemplo", [PermissoesDasEspecialidades.Configurar]);
        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta", TipoDeAgendamento.Consulta, 30, null, null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IConsultasDaAgenda>().TiposAsync()).Should().ContainSingle("a gerência lê os tipos na tela dela, sem precisar ver a recepção");
    }

    [FatoComBanco]
    public async Task Tipo_antigo_em_parceria_fica_fora_das_listas_da_grade_da_espera_e_do_achar_horario()
    {
        await using var a = await AmbienteAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Fga. Exemplo Parceria", "CREFONO", "200030", "SP", "223810", "Fonoaudiologia"));
        a.Usuario.Entrar("Gerente Exemplo", DaGerencia);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var paciente = await PacienteAsync(a, "Paciente Exemplo Parceria");
        var marcacao = a.Servico<IServicoDaMarcacao>();

        var orelhinha = await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Teste da orelhinha", TipoDeAgendamento.Exame, 20, "Fonoaudiologia", "40103455",
            "Traga a caderneta da criança."));
        orelhinha.Sucesso.Should().BeTrue(orelhinha.Mensagem);
        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Audiometria", TipoDeAgendamento.Exame, null, null, null, null))).Campo.Should().Be("duracao", "a duração é sempre pedida");
        // A linha antiga, de antes de os exames em parceria saírem (22/11/2026): a produção pode ter. Só o banco a grava assim.
        await a.Banco().Database.ExecuteSqlRawAsync("UPDATE cdml.\"TiposDeAtendimentoDaAgenda\" SET \"Local\" = 1");

        var marcar = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof.Valor, Sexta, new TimeOnly(9, 0), TipoDeAgendamento.Exame, null,
            TipoDeAtendimentoId: orelhinha.Valor));
        (marcar.Sucesso, marcar.Campo).Should().Be((false, "tipo"));
        marcar.Mensagem.Should().Be("Teste da orelhinha não é mais oferecido: era um exame feito fora da clínica. Escolha outro tipo de atendimento.");
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(paciente, prof.Valor, null, orelhinha.Valor, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null)))
            .Campo.Should().Be("tipo");
        (await a.Servico<IConsultasDaAgenda>().ProximosHorariosAsync(new BuscaDeHorario(null, null, orelhinha.Valor, Sexta))).Should().BeEmpty();
        (await a.Banco().Set<Agendamento>().CountAsync()).Should().Be(0, "nada pela metade");
        (await a.Servico<IConsultasDaAgenda>().TiposAsync(true)).Should().BeEmpty("o tipo antigo some de toda lista e escolha, inclusive do cadastro");
    }

    private static async Task<Guid> PacienteAsync(AmbienteComBanco a, string nome)
    {
        var r = await a.Servico<IServicoDePacientes>().CadastrarAsync(Paciente(nome));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    private static DadosDoPaciente Paciente(string nome) =>
        new(nome, null, new DateOnly(1985, 3, 14), null, SexoDoPaciente.NaoInformado, "(11) 90000-0199", null, null, null, false, false, false, null, null, null, null, null, null, false);
}
