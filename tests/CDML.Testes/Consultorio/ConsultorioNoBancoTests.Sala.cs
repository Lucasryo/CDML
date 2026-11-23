using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// A sala de procedimentos no PostgreSQL (dados fictícios): o que o profissional marcou hoje vai para a fila da sala, com as
/// alergias ativas; a enfermagem registra feito (com o COREN), não realizado (com o motivo) ou feito no consultório; um registro
/// por procedimento; a cobrança do balcão não muda.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static readonly string[] DaSala = [PermissoesDaSala.Registrar];

    private static ServicoDaSala Sala(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    /// <summary>A enfermeira fictícia: profissional com COREN, usuário ligado e grade (quem registra na sala assina com o conselho).</summary>
    private static async Task<Guid> EnfermeiraAsync(Cenario c, string? numeroDoCoren = "654321")
    {
        var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes]);
        var enf = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Enf. Carla Exemplo", "COREN", numeroDoCoren ?? "1", "SP", "223505", null))).Valor;
        var usuario = await UsuarioAsync(a, "Enf. Carla Exemplo", "enf.carla@clinica.exemplo");
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(enf, 30, turnos, null, usuario))).Sucesso.Should().BeTrue(); }); // ligar é do Master (dono, 19/11)
        return usuario;
    }

    private static ServicoDoAtendimentoV8 V8(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    [FatoComBanco]
    public async Task O_que_o_medico_marca_vai_para_a_sala_com_as_alergias_e_a_enfermagem_registra_com_o_coren()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var enfermeira = await EnfermeiraAsync(c);

        // A tabela do particular tem dois procedimentos com código.
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, "30101012", null, "Curativo simples", 45.5m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, "30101020", null, "Medicação intramuscular", 30m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();

        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Clinico(a).AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Alergia, "Dipirona", GravidadeDaAlergia.Grave))).Sucesso.Should().BeTrue();
        var opcoes = await V8(a).ProcedimentosDaTabelaAsync();
        var curativo = (await V8(a).MarcarProcedimentoAsync(id, opcoes.Single(o => o.Codigo == "30101012").PrecoId, 1)).Valor;
        var medicacao = (await V8(a).MarcarProcedimentoAsync(id, opcoes.Single(o => o.Codigo == "30101020").PrecoId, 1)).Valor;

        a.Usuario.Entrar("Enf. Carla Exemplo", DaSala, enfermeira);
        var fila = await Sala(a).FilaAsync();
        (fila.PorFazer, fila.Feitos).Should().Be((2, 0));
        (fila.Assinante, fila.SemConselho).Should().Be(("Enf. Carla Exemplo · COREN-SP 654321", false), "o pop-out diz quem assina");
        fila.Itens.Should().OnlyContain(i => i.Alergias.Count == 1 && i.Alergias[0] == "Dipirona", "quem aplica a medicação vê a alergia antes");

        (await Sala(a).RegistrarAsync(medicacao, DesfechoNaSala.NaoRealizado, " ")).Campo.Should().Be("observacao", "não realizado pede o motivo");
        (await Sala(a).RegistrarAsync(medicacao, DesfechoNaSala.NaoRealizado, "Paciente recusou a injeção")).Sucesso.Should().BeTrue();
        var feito = await Sala(a).RegistrarAsync(curativo, DesfechoNaSala.Feito, "Curativo em joelho direito, limpeza com soro");
        feito.Sucesso.Should().BeTrue(feito.Mensagem);
        (await Sala(a).RegistrarAsync(curativo, DesfechoNaSala.Feito, "de novo")).Mensagem.Should().Be("Este procedimento já foi registrado na sala.");

        fila = await Sala(a).FilaAsync();
        (fila.PorFazer, fila.Feitos, fila.NaoRealizados).Should().Be((0, 1, 1));
        fila.Itens.Single(i => i.ProcedimentoId == curativo).Should().Match<ProcedimentoNaSala>(i =>
            i.RegistroNoConselho == "COREN-SP 654321" && i.RegistradaPor == "Enf. Carla Exemplo" && i.RegistradaEm == a.Relogio.Agora);
        (await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "sala.registrado").Select(r => r.Resumo).ToListAsync())
            .Should().HaveCount(2).And.NotContain(r => r.Contains("joelho") || r.Contains("recusou"), "a trilha diz o que aconteceu, não o detalhe clínico");

        // A linha do tempo (22/11/2026): o que a sala registrou entra no histórico do paciente, feito e não realizado.
        Dra(c);
        (await Leituras(a).HistoricoAsync(c.Paciente))!.Itens.Where(i => i.Tipo == TipoNoHistorico.ProcedimentoNaSala).Select(i => i.Titulo)
            .Should().BeEquivalentTo(["Procedimento: Curativo simples", "Procedimento não realizado: Medicação intramuscular"]);

        // A recepção não vê a sala.
        Recepcao(c);
        var semSala = () => Sala(a).FilaAsync();
        await semSala.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Procedimento_tirado_pelo_medico_sai_da_sala_e_o_medico_tira_o_que_fez_no_consultorio()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, "30101012", null, "Curativo simples", 45.5m,
            new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        var preco = (await V8(a).ProcedimentosDaTabelaAsync()).Single().PrecoId;
        var errado = (await V8(a).MarcarProcedimentoAsync(id, preco, 1)).Valor;
        (await V8(a).RemoverProcedimentoAsync(id, errado)).Sucesso.Should().BeTrue();
        var certo = (await V8(a).MarcarProcedimentoAsync(id, preco, 1)).Valor;

        var enfermeira = await EnfermeiraAsync(c);
        a.Usuario.Entrar("Enf. Carla Exemplo", DaSala, enfermeira);
        var fila = await Sala(a).FilaAsync();
        fila.Itens.Should().ContainSingle().Which.ProcedimentoId.Should().Be(certo, "o tirado pelo médico não vai para a sala");
        (await Sala(a).RegistrarAsync(errado, DesfechoNaSala.Feito, null)).Campo.Should().Be("procedimento");

        // O médico tira da fila o que ele mesmo fez no consultório (sem COREN, é o registro dele).
        Dra(c);
        a.Usuario.Entrar("Dra. Ana Exemplo", [.. DaSala, PermissoesDoConsultorio.Atender], c.Usuario);
        (await Sala(a).RegistrarAsync(certo, DesfechoNaSala.FeitoNoConsultorio, null)).Sucesso.Should().BeTrue();
        (await Sala(a).FilaAsync()).PorFazer.Should().Be(0);
    }
}
