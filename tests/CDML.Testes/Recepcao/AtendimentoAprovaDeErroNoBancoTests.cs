using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Estoque;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// O atendimento à prova de erro (18/11/2026), sobre o motor e um PostgreSQL de verdade (dados fictícios): a trava de consulta e
/// a cobertura do convênio em TODAS as portas de marcação (e não na chegada), a liberação da gerência, o finalizar como ato
/// único com a baixa do pacote (nada pela metade, sem finalizar duas vezes) e a conclusão automática só com chegada. Hoje é
/// quinta, 12/11/2026.
/// </summary>
public class AtendimentoAprovaDeErroNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Segunda = new(2026, 11, 16);
    private static readonly DateOnly Quinta = new(2026, 11, 19); // 20/11 é feriado no calendário de teste

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.Chamar,
    ];

    private static readonly string[] DoProfissional =
    [
        PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar, PermissoesDoConsultorio.Atender, PermissoesDoConsultorio.VerProntuario,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Usuario, Guid Paciente, Guid Convenio);

    private static void Recepcao(Cenario c) => c.A.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static void Gerencia(Cenario c) =>
        c.A.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, PermissoesDaRecepcao.LiberarTravaDeConsulta, PermissoesDoFaturamento.Configurar], Guid.NewGuid());

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var contraparte = await a.ContraparteAsync("Convênio Ômega Exemplo", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "765499", await a.CategoriaAsync("1.03")))).Valor;
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Ana Exemplo", "CRM", "112233", "SP", "225125", "Clínica geral"))).Valor;
        var perfil = new Perfil("Profissional Ana", false, PerfilDePartida.Profissional, DoProfissional);
        var usuario = new Usuario("Dra. Ana Exemplo", "dra.ana@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = a.Banco();
        banco.Add(perfil);
        banco.Add(usuario);
        await banco.SaveChangesAsync();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        // Ligar o usuário ao profissional é do Master (decisão do dono, 19/11).
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", usuario.Id))).Sucesso.Should().BeTrue(); });
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Lívia Exemplo Prado", null, new DateOnly(1990, 5, 20), null,
            SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        return new Cenario(a, prof, usuario.Id, paciente.Valor, convenio);
    }

    private static DadosDoAgendamento Consulta(Cenario c, DateOnly dia, int hora, Guid? convenio, bool encaixe = false, Guid? tipo = null) =>
        new(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, convenio, Encaixe: encaixe, TipoDeAtendimentoId: tipo);

    [FatoComBanco]
    public async Task A_trava_de_consulta_vale_em_todas_as_portas_de_marcacao_com_padrao_seguro_e_liberacao_da_gerencia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);
        var agenda = a.Servico<IServicoDaAgenda>();
        (await agenda.MarcarAsync(Consulta(c, Segunda, 9, c.Convenio))).Sucesso.Should().BeTrue("a primeira consulta pelo convênio");

        // Sem cadastro, vale o padrão seguro (30 dias), para trás e para frente.
        var marcar = await agenda.MarcarAsync(Consulta(c, Quinta, 9, c.Convenio));
        (marcar.Sucesso, marcar.Campo).Should().Be((false, "trava"));
        marcar.Mensagem.Should().Contain("a cada 30 dias").And.Contain("16/11/2026").And.Contain("particular");
        (await agenda.MarcarAsync(Consulta(c, Quinta, 10, c.Convenio, encaixe: true))).Campo.Should().Be("trava", "o encaixe é porta de marcação");
        (await agenda.MarcarAsync(Consulta(c, Hoje, 15, c.Convenio))).Campo.Should().Be("trava", "conta para trás: a de segunda já está marcada");
        (await agenda.MarcarAsync(Consulta(c, Quinta, 9, null))).Sucesso.Should().BeTrue("a saída é o particular");
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Quinta, new TimeOnly(11, 0), TipoDeAgendamento.Retorno, c.Convenio)))
            .Sucesso.Should().BeTrue("a trava é só de consulta");

        // Remarcar para dentro do intervalo de outra também trava (o próprio agendamento não conta).
        var longe = await agenda.MarcarAsync(Consulta(c, new DateOnly(2026, 12, 21), 9, c.Convenio));
        longe.Sucesso.Should().BeTrue(longe.Mensagem);
        (await agenda.RemarcarAsync(longe.Valor!.AgendamentoId, Quinta, new TimeOnly(14, 0), false)).Campo.Should().Be("trava");
        (await agenda.RemarcarAsync(longe.Valor.AgendamentoId, new DateOnly(2026, 12, 22), new TimeOnly(9, 0), false)).Sucesso.Should().BeTrue("o próprio não trava");

        // Avulso: a chegada sem horário pelo convênio também é marcação.
        (await a.Servico<IServicoDaFila>().DefinirAtendimentoAsync(c.Profissional, true, null)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaFila>().ChegadaSemHorarioAsync(new DadosDaChegadaSemHorario(c.Paciente, c.Profissional, TipoDeAgendamento.Consulta, c.Convenio)))
            .Campo.Should().Be("trava");

        // A recepção não libera; a gerência libera para o dia, com motivo.
        var seguro = a.Servico<IServicoDoAtendimentoSeguro>();
        (await seguro.LiberarTravaAsync(c.Paciente, c.Convenio, Quinta, "Piora do quadro")).Sucesso.Should().BeFalse("só a gerência libera");
        Gerencia(c);
        (await seguro.LiberarTravaAsync(c.Paciente, c.Convenio, Quinta, " ")).Campo.Should().Be("motivo");
        (await seguro.LiberarTravaAsync(c.Paciente, c.Convenio, Quinta, "Piora do quadro, pedido do médico")).Sucesso.Should().BeTrue();
        Recepcao(c);
        (await agenda.MarcarAsync(Consulta(c, Quinta, 15, c.Convenio))).Sucesso.Should().BeTrue("liberada para o dia");

        // Só o 0 desliga; em branco volta ao padrão.
        Gerencia(c);
        (await seguro.DefinirRegrasDoConvenioAsync(c.Convenio, 0, null)).Sucesso.Should().BeTrue();
        (await seguro.RegrasDoConvenioAsync(c.Convenio)).IntervaloEfetivo.Should().Be(0);
        Recepcao(c);
        (await agenda.MarcarAsync(Consulta(c, new DateOnly(2026, 11, 18), 9, c.Convenio))).Sucesso.Should().BeTrue("trava desligada");
        Gerencia(c);
        (await seguro.DefinirRegrasDoConvenioAsync(c.Convenio, null, null)).Sucesso.Should().BeTrue();
        (await seguro.RegrasDoConvenioAsync(c.Convenio)).IntervaloEfetivo.Should().Be(RegrasDoConvenioNaAgenda.IntervaloPadrao);
        (await seguro.DefinirRegrasDoConvenioAsync(c.Convenio, -1, null)).Campo.Should().Be("intervalo");
        (await a.Banco().Set<LiberacaoDaTravaDeConsulta>().SingleAsync()).LiberadaPorNome.Should().Be("Gerente Exemplo", "quem assina é quem fez login");
    }

    [FatoComBanco]
    public async Task A_trava_nao_vale_na_chegada_de_quem_ja_estava_marcado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);
        var agenda = a.Servico<IServicoDaAgenda>();
        var ontem = await agenda.MarcarAsync(Consulta(c, Hoje, 14, c.Convenio));
        ontem.Sucesso.Should().BeTrue();
        Gerencia(c);
        (await a.Servico<IServicoDoAtendimentoSeguro>().DefinirRegrasDoConvenioAsync(c.Convenio, 60, null)).Sucesso.Should().BeTrue("a regra ficou mais dura depois de marcado");
        Recepcao(c);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ontem.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0002", null, null)))
            .Sucesso.Should().BeTrue("a chegada não confere a trava: ela já valeu na marcação");
    }

    [FatoComBanco]
    public async Task A_cobertura_recusa_pelo_plano_sem_liberacao_e_a_saida_e_o_particular()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, PermissoesDoFaturamento.Configurar, CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar]);
        var tipo = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Acupuntura", TipoDeAgendamento.Consulta, 30, null, null, null));
        tipo.Sucesso.Should().BeTrue(tipo.Mensagem);
        (await a.Servico<IServicoDoAtendimentoSeguro>().DefinirRegrasDoConvenioAsync(c.Convenio, null, [tipo.Valor])).Sucesso.Should().BeTrue();

        Recepcao(c);
        var recusa = await a.Servico<IServicoDaAgenda>().MarcarAsync(Consulta(c, Segunda, 9, c.Convenio, tipo: tipo.Valor));
        (recusa.Campo, recusa.Mensagem).Should().Be(("convenio", "Convênio Ômega Exemplo não cobre Acupuntura: marque como particular."));
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(Consulta(c, Segunda, 9, null, tipo: tipo.Valor))).Sucesso.Should().BeTrue("particular passa");
        (await a.Banco().Set<LiberacaoDaTravaDeConsulta>().CountAsync()).Should().Be(0, "a cobertura não tem liberação");
    }

    private sealed class PacoteFalso(bool recusa) : IConsumoDePacote
    {
        public int Chamadas { get; private set; }

        public Task<Resultado<SessaoDebitada?>> ConsumirPorAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default) =>
            throw new InvalidOperationException("O finalizar usa a baixa sem salvar (ato único).");

        public Task<SessaoDebitada?> BaixarSessaoSemSalvarAsync(Guid agendamentoId, CancellationToken ct = default)
        {
            Chamadas++;
            return recusa
                ? throw new CDML.Dominio.Financeiro.RegraVioladaException("O pacote de fisioterapia não tem mais sessões.", "pacote")
                : Task.FromResult<SessaoDebitada?>(new SessaoDebitada(Guid.NewGuid(), Guid.NewGuid(), "Fisioterapia 10 sessões", 3, 10));
        }
    }

    private static async Task<Guid> EmAtendimentoAsync(Cenario c, int hora)
    {
        Recepcao(c);
        var m = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(Consulta(c, Hoje, hora, null));
        m.Sucesso.Should().BeTrue(m.Mensagem);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(m.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        return m.Valor.AgendamentoId;
    }

    private static ServicoDoConsultorio Consultorio(AmbienteComBanco a, IConsumoDePacote pacote) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, a.Servico<CDML.Aplicacao.Consultorio.Portas.ICobrancaDoParticular>(), pacote);

    [FatoComBanco]
    public async Task Finalizar_e_um_ato_unico_com_o_pacote_nada_pela_metade_e_sem_finalizar_duas_vezes()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await EmAtendimentoAsync(c, 14);
        a.Usuario.Entrar("Dra. Ana Exemplo", DoProfissional, c.Usuario);
        var recusa = new PacoteFalso(true);
        var id = (await Consultorio(a, recusa).IniciarAsync(ag)).Valor;
        var evolucao = new EvolucaoInformada(null, null, null, "Sem queixas. Orientado.", null);

        var falhou = await Consultorio(a, recusa).FinalizarAsync(id, evolucao);
        (falhou.Sucesso, falhou.Campo).Should().Be((false, "pacote"));
        falhou.Mensagem.Should().Contain("não tem mais sessões").And.Contain("Nada foi gravado");
        var banco = a.Banco();
        (await banco.Set<AtendimentoClinico>().SingleAsync()).Finalizado.Should().BeFalse("se uma parte falha, nada grava");
        (await banco.Set<Agendamento>().SingleAsync(x => x.Id == ag)).Situacao.Should().Be(SituacaoDoAgendamento.EmAtendimento);

        var aceita = new PacoteFalso(false);
        var fim = await Consultorio(a, aceita).FinalizarAsync(id, evolucao);
        fim.Sucesso.Should().BeTrue(fim.Mensagem);
        fim.Valor!.Sessao!.Restantes.Should().Be(7, "a sessão baixa no mesmo ato");
        (fim.Valor.Cobranca!.ValorDaTabela, fim.Valor.Cobranca.Frase).Should().Be(((decimal?)null, "Coberto pelo pacote Fisioterapia 10 sessões (sessão 3 de 10): nada a cobrar no balcão."),
            "coberto pelo pacote, o balcão não cobra a consulta de novo");
        (await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == ag)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);

        (await Consultorio(a, aceita).FinalizarAsync(id, evolucao)).Mensagem.Should().Be("Este atendimento já foi finalizado.", "o duplo clique não finaliza duas vezes");
        aceita.Chamadas.Should().Be(1, "nem baixa outra sessão");
    }

    [FatoComBanco]
    public async Task Finalizar_baixa_o_kit_do_estoque_no_mesmo_ato_e_uma_vez_so()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.EntrarComoGestor();
        var estoque = a.Servico<IServicoDeEstoque>();
        var luva = await estoque.CadastrarAsync(new NovoItemDeEstoque("Luva de procedimento", "par", 0m));
        luva.Sucesso.Should().BeTrue(luva.Mensagem);
        (await estoque.EntrarNotaAsync(new NotaDeEntrada("NF 2001", null, Hoje, [new LinhaDaNota(luva.Valor, 10m, 1.00m, "L-K", Hoje.AddYears(1))]))).Sucesso.Should().BeTrue();
        (await estoque.IncluirNoKitAsync(TipoDeAgendamento.Consulta, null, luva.Valor, 2m)).Sucesso.Should().BeTrue();

        var ag = await EmAtendimentoAsync(c, 14);
        a.Usuario.Entrar("Dra. Ana Exemplo", DoProfissional, c.Usuario);
        var consultorio = a.Servico<IServicoDoConsultorio>();
        var id = (await consultorio.IniciarAsync(ag)).Valor;
        var evolucao = new EvolucaoInformada(null, null, null, "Sem queixas. Orientado.", null);

        var fim = await consultorio.FinalizarAsync(id, evolucao);
        fim.Sucesso.Should().BeTrue(fim.Mensagem);
        fim.Valor!.Insumos.Should().ContainSingle().Which.Should().Be(new InsumoBaixado(luva.Valor, "Luva de procedimento", 2m, "par"), "o kit da consulta sai no mesmo ato");
        (await consultorio.FinalizarAsync(id, evolucao)).Mensagem.Should().Be("Este atendimento já foi finalizado.", "o duplo clique não finaliza duas vezes");

        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeEstoque>().ItensAsync()).Single().Saldo.Should().Be(8m, "o kit saiu uma vez só");
        (await a.Banco().Set<CDML.Dominio.Financeiro.RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.kit-baixado")).Should().Be(1, "a trilha diz que o kit saiu, sem conteúdo clínico");
    }

    private sealed class EstoqueQueFalha : ISaidaDeEstoque
    {
        public Task<IReadOnlyList<InsumoBaixado>> BaixarKitSemSalvarAsync(Guid agendamentoId, CancellationToken ct = default) =>
            throw new InvalidOperationException("estoque fora do ar");
    }

    [FatoComBanco]
    public async Task Falha_do_estoque_nao_trava_o_medico_o_atendimento_fecha_e_a_falha_fica_na_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await EmAtendimentoAsync(c, 15);
        a.Usuario.Entrar("Dra. Ana Exemplo", DoProfissional, c.Usuario);
        var consultorio = new ServicoDoConsultorio(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos,
            a.Servico<CDML.Aplicacao.Consultorio.Portas.ICobrancaDoParticular>(), null, new EstoqueQueFalha());
        var id = (await consultorio.IniciarAsync(ag)).Valor;

        var fim = await consultorio.FinalizarAsync(id, new EvolucaoInformada(null, null, null, "Sem queixas. Orientado.", null));
        fim.Sucesso.Should().BeTrue("a falha do estoque não é do médico: " + fim.Mensagem);
        fim.Valor!.Insumos.Should().BeEmpty();
        (await a.Banco().Set<AtendimentoClinico>().SingleAsync(x => x.Id == id)).Finalizado.Should().BeTrue();
        (await a.Banco().Set<CDML.Dominio.Financeiro.RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.kit-nao-baixado")).Should().Be(1, "o estoque acerta à mão pela trilha");
    }

    [FatoComBanco]
    public async Task Conclusao_automatica_desligada_vira_aviso_e_ligada_conclui_so_quem_teve_chegada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var comChegada = await EmAtendimentoAsync(c, 11);
        Recepcao(c);
        var semChegada = (await a.Servico<IServicoDaAgenda>().MarcarAsync(Consulta(c, Hoje, 12, null))).Valor!.AgendamentoId;
        var seguro = a.Servico<IServicoDoAtendimentoSeguro>();
        (await seguro.SemFinalizarAsync()).Should().BeEmpty("ainda não passou do prazo");

        a.Relogio.Hoje = Hoje.AddDays(1); // amanhã às 10h: passou das 10 horas do padrão
        var avisos = await seguro.SemFinalizarAsync();
        avisos.Select(x => (x.AgendamentoId, x.ComChegada, x.ConclusaoLigada)).Should().BeEquivalentTo([(comChegada, true, false), (semChegada, false, false)],
            "desligada (o padrão), os dois viram aviso");
        (await seguro.ConcluirAutomaticamenteAsync()).Valor.Should().Be(0, "desligada, não conclui nada");

        (await seguro.DefinirConclusaoAutomaticaAsync(c.Profissional, true, 2)).Sucesso.Should().BeTrue();
        (await seguro.DefinirConclusaoAutomaticaAsync(c.Profissional, true, 0)).Campo.Should().Be("horas");
        (await seguro.ConcluirAutomaticamenteAsync()).Valor.Should().Be(1, "ligada, só com chegada");
        var banco = a.Banco();
        var concluido = await banco.Set<Agendamento>().SingleAsync(x => x.Id == comChegada);
        (concluido.Situacao, concluido.AtendidoPorNome).Should().Be((SituacaoDoAgendamento.Atendido, ServicoDoAtendimentoSeguro.AutorDaConclusao));
        (await banco.Set<Agendamento>().SingleAsync(x => x.Id == semChegada)).Situacao.Should().NotBe(SituacaoDoAgendamento.Atendido, "sem chegada nunca conclui");
        (await seguro.SemFinalizarAsync()).Should().ContainSingle(x => x.AgendamentoId == semChegada && !x.ComChegada, "e continua aviso");
    }
}
