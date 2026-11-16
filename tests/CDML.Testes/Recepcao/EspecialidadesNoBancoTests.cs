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
/// valendo enquanto não muda, renomear leva o nome junto e o exame em parceria não entra na grade nem na espera.
/// Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class EspecialidadesNoBancoTests
{
    private static readonly DateOnly Sexta = new(2026, 11, 13);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ListaDeEspera,
    ];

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
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var servico = a.Servico<IServicoDeEspecialidades>();

        var primeira = await servico.CarregarCatalogoInicialAsync();
        primeira.Sucesso.Should().BeTrue(primeira.Mensagem);
        (primeira.Valor!.Criados, primeira.Valor.JaExistiam).Should().Be((27, 0));
        var segunda = await servico.CarregarCatalogoInicialAsync();
        (segunda.Valor!.Criados, segunda.Valor.JaExistiam).Should().Be((0, 27));

        var banco = a.Banco();
        (await banco.Set<EspecialidadeDaClinica>().CountAsync()).Should().Be(11);
        var tipos = await banco.Set<TipoDeAtendimentoDaAgenda>().AsNoTracking().ToListAsync();
        tipos.Should().HaveCount(16);
        tipos.Count(t => t.Local == LocalDoAtendimento.EmParceria).Should().Be(9);
        tipos.Single(t => t.Nome == "Colposcopia").Especialidade.Should().Be("Ginecologia");
        tipos.Should().OnlyContain(t => t.CodigoDoProcedimento == null, "nenhum código TUSS inventado");
        var trilha = await banco.Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao == "catalogo.carregado").ToListAsync();
        trilha.Should().HaveCount(2).And.OnlyContain(r => r.UsuarioNome == "Joana Recepção");

        var lista = await servico.ListarAsync();
        lista.Select(e => e.Nome).Should().StartWith(["Alergologia", "Angiologia", "Clínica geral"], "na ordem do catálogo");
        lista.Single(e => e.Nome == "Fonoaudiologia").Tipos.Should().Be(6);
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
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDaRetencao.Configurar, PermissoesDasPendencias.RetornosDevidos]);
        var marcacao = a.Servico<IServicoDaMarcacao>();
        var paciente = await PacienteAsync(a, "Paciente Exemplo Escolha");

        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta de cardiologia", TipoDeAgendamento.Consulta, 30, "Cardiologia", null, null))).Campo.Should().Be("especialidade");
        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta pediátrica", TipoDeAgendamento.Consulta, 30, "pediatria", null, null))).Sucesso.Should().BeTrue();
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(paciente, null, "Cardiologia", null, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null)))
            .Campo.Should().Be("especialidade");
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(paciente, null, "PEDIATRIA", null, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null)))
            .Sucesso.Should().BeTrue();

        var retencao = a.Servico<IServicoDaRetencao>();
        (await retencao.OpcoesDaRegraAsync()).Especialidades.Should().HaveCount(11).And.StartWith("Alergologia");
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
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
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
    public async Task Exame_em_parceria_nao_entra_na_grade_nem_na_espera_nem_no_achar_horario()
    {
        await using var a = await AmbienteAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Fga. Exemplo Parceria", "CREFONO", "200030", "SP", "223810", "Fonoaudiologia"));
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var paciente = await PacienteAsync(a, "Paciente Exemplo Parceria");
        var marcacao = a.Servico<IServicoDaMarcacao>();

        var orelhinha = await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Teste da orelhinha", TipoDeAgendamento.Exame, null, "Fonoaudiologia", null,
            "Traga a caderneta da criança.", LocalDoAtendimento.EmParceria, "Centro Auditivo Exemplo"));
        orelhinha.Sucesso.Should().BeTrue("em parceria, a duração não é pedida: {0}", orelhinha.Mensagem);
        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Audiometria", TipoDeAgendamento.Exame, null, null, null, null))).Campo.Should().Be("duracao", "na clínica, é");

        var marcar = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof.Valor, Sexta, new TimeOnly(9, 0), TipoDeAgendamento.Exame, null,
            TipoDeAtendimentoId: orelhinha.Valor));
        (marcar.Sucesso, marcar.Campo).Should().Be((false, "tipo"));
        marcar.Mensagem.Should().Be("Teste da orelhinha é feito em parceria (Centro Auditivo Exemplo): não ocupa a agenda da clínica. Oriente o paciente com o preparo e o contato do parceiro.");
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(paciente, prof.Valor, null, orelhinha.Valor, PeriodoDoDia.Qualquer, null, null, PrioridadeDaEspera.Normal, null)))
            .Campo.Should().Be("tipo");
        (await a.Servico<IConsultasDaAgenda>().ProximosHorariosAsync(new BuscaDeHorario(null, null, orelhinha.Valor, Sexta))).Should().BeEmpty();
        (await a.Banco().Set<Agendamento>().CountAsync()).Should().Be(0, "nada pela metade");

        var naTela = (await a.Servico<IConsultasDaAgenda>().TiposAsync()).Single();
        (naTela.EmParceria, naTela.Parceiro, naTela.InstrucoesDePreparo).Should().Be((true, "Centro Auditivo Exemplo", "Traga a caderneta da criança."));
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
