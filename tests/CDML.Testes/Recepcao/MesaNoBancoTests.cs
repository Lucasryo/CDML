using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A mesa da secretária sobre o motor e um PostgreSQL de verdade (dados fictícios): a presença do profissional, o imprevisto
/// com os afetados, as ações em lote que gravam tudo ou nada (UX 7), a trilha no mesmo salvamento e a passagem de turno.
/// Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class MesaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.RegistrarPresencaDoProfissional, PermissoesDaRecepcao.RegistrarImprevisto,
        PermissoesDaRecepcao.ResolverEmLote, PermissoesDaRecepcao.PassarTurno,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Livia, Guid Bruno, Guid[] Pacientes);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var livia = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Mesa", "CRM", "765401", "SP", "225120", "Cardiologia"))).Valor;
        var bruno = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dr. Exemplo Imprevisto", "CRM", "765402", "SP", "225120", "Cardiologia"))).Valor;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        foreach (var p in new[] { livia, bruno })
        {
            (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(p, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        }

        var pacientes = new List<Guid>();
        foreach (var (nome, cpf) in new[] { ("Paciente Mesa Um", "518200011"), ("Paciente Mesa Dois", "518200022"), ("Paciente Mesa Tres", "518200033") })
        {
            var r = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1980, 1, 1), RecepcaoNoBancoTests.Cpf(cpf),
                SexoDoPaciente.Feminino, "(11) 90000-0001", null, null, null, false, false, false, null, null, null, null, null, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            pacientes.Add(r.Valor);
        }

        return new Cenario(a, livia, bruno, [.. pacientes]);
    }

    private static async Task<Guid[]> MarcarAsync(Cenario c, Guid profissional)
    {
        var ids = new List<Guid>();
        foreach (var (paciente, hora) in c.Pacientes.Zip(new[] { new TimeOnly(10, 30), new TimeOnly(11, 0), new TimeOnly(11, 30) }))
        {
            var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, profissional, Hoje, hora, TipoDeAgendamento.Consulta, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            ids.Add(r.Valor!.AgendamentoId);
        }

        return [.. ids];
    }

    [FatoComBanco]
    public async Task Atraso_avisado_alcanca_em_cascata_e_a_chegada_do_profissional_encerra_o_aviso()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await MarcarAsync(c, c.Livia);
        var mesa = a.Servico<IServicoDaMesa>();

        var antes = (await mesa.MesaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == c.Livia);
        (antes.Situacao.Estado, antes.Situacao.Minutos, antes.Comeca).Should().Be((EstadoDoProfissional.Atrasado, 120, new TimeOnly(8, 0)), "às 10h, duas horas depois do turno, sem aviso");
        (antes.Ocupacao.Horarios, antes.Ocupacao.Marcados, antes.AChegar).Should().Be((18, 3, 3));

        var previsao = await mesa.PreverImprevistoAsync(new DadosDoImprevisto(c.Livia, TipoDeImprevisto.Atraso, 45, null, null, false));
        previsao.Sucesso.Should().BeTrue(previsao.Mensagem);
        previsao.Valor!.ChegadaPrevista.Should().Be(new TimeOnly(10, 45), "avisado depois da hora: conta de agora");
        previsao.Valor.Afetados.Select(x => x.AtrasoPrevisto).Should().Equal(15, 15, 15);
        (await a.Banco().Set<ImprevistoDoProfissional>().CountAsync()).Should().Be(0, "a prévia não grava nada");

        var registrado = await mesa.RegistrarImprevistoAsync(new DadosDoImprevisto(c.Livia, TipoDeImprevisto.Atraso, 45, null, "Trânsito", false));
        registrado.Sucesso.Should().BeTrue(registrado.Mensagem);
        var dia = await mesa.MesaAsync(Hoje);
        var avisou = dia.Profissionais.Single(p => p.ProfissionalId == c.Livia);
        (avisou.Situacao.Estado, avisou.Situacao.PrevistoAs, avisou.ImprevistoAbertoId).Should().Be((EstadoDoProfissional.AvisouAtraso, new TimeOnly(10, 45), registrado.Valor));
        dia.ProfissionaisAtrasados.Should().Be(0, "quem avisou não pede ação");
        dia.AfetadosPendentes.Should().Be(3);
        (await mesa.RegistrarImprevistoAsync(new DadosDoImprevisto(c.Livia, TipoDeImprevisto.Atraso, 10, null, null, false))).Campo.Should().Be("tipo", "um aberto por vez");

        var chegou = await mesa.RegistrarPresencaAsync(c.Livia, MovimentoDoProfissional.Chegou, new TimeOnly(9, 58), null);
        chegou.Sucesso.Should().BeTrue(chegou.Mensagem);
        (await mesa.RegistrarPresencaAsync(c.Livia, MovimentoDoProfissional.Chegou, null, null)).Mensagem.Should().Be("A chegada já está registrada.");
        var depois = await mesa.MesaAsync(Hoje);
        depois.Profissionais.Single(p => p.ProfissionalId == c.Livia).Situacao.Estado.Should().Be(EstadoDoProfissional.Presente);
        depois.Imprevistos.Single().Situacao.Should().Be(SituacaoDoImprevisto.Encerrado, "a chegada encerra o aviso de atraso no mesmo salvamento");
        depois.Imprevistos.Single().MotivoDoEncerramento.Should().Contain("chegou às 09:58");
        var banco = a.Banco();
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao == "recepcao.presenca").Select(r => r.Resumo).SingleAsync()).Should().Contain("(registrado às 10:00)");
        (await banco.Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "recepcao.imprevisto-encerrado")).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Nao_vem_fecha_a_agenda_e_o_lote_remarca_para_outro_da_especialidade_tudo_ou_nada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var doBruno = await MarcarAsync(c, c.Bruno);
        var mesa = a.Servico<IServicoDaMesa>();

        var r = await mesa.RegistrarImprevistoAsync(new DadosDoImprevisto(c.Bruno, TipoDeImprevisto.NaoVem, null, null, "Problema de família", true));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var id = r.Valor;
        var banco = a.Banco();
        var bloqueio = await banco.Set<BloqueioDaAgenda>().SingleAsync();
        (bloqueio.ProfissionalId, bloqueio.De, bloqueio.DiaInteiro).Should().Be((c.Bruno, Hoje, true));
        (await banco.Set<ImprevistoDoProfissional>().SingleAsync()).BloqueioId.Should().Be(bloqueio.Id);
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Pacientes[0], c.Bruno, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null)))
            .Sucesso.Should().BeFalse("a agenda dele ficou fechada no dia");

        // Avisar: o contato fica no agendamento; sem "manter", continua sem decisão.
        var aviso = await mesa.AvisarAsync(new AvisoEmLote(id, [doBruno[0]], MeioDoContato.Telefone, true, false));
        aviso.Sucesso.Should().BeTrue(aviso.Mensagem);
        (await banco.Set<ContatoDoAgendamento>().SingleAsync()).Resultado.Should().Be(ResultadoDoContato.Avisado);

        // A proposta: dois horários diferentes com a outra cardiologista, hoje mesmo.
        var proposta = await mesa.ProporRemarcacaoAsync(new PedidoDeRemarcacao(id, [doBruno[0], doBruno[1]], DestinoDaRemarcacao.MesmaEspecialidade));
        proposta.Sucesso.Should().BeTrue(proposta.Mensagem);
        proposta.Valor!.Select(p => (p.ProfissionalId, p.Data)).Should().OnlyContain(p => p.ProfissionalId == c.Livia && p.Data == Hoje);
        proposta.Valor!.Select(p => p.Inicio).Should().OnlyHaveUniqueItems().And.Equal(new TimeOnly(10, 0), new TimeOnly(10, 30));

        // Tudo ou nada: um lote com dois no mesmo horário é recusado inteiro.
        var choque = await mesa.RemarcarEmLoteAsync(id, [new RemarcacaoConfirmada(doBruno[0], c.Livia, Hoje, new TimeOnly(14, 0)), new RemarcacaoConfirmada(doBruno[1], c.Livia, Hoje, new TimeOnly(14, 0))]);
        choque.Sucesso.Should().BeFalse();
        choque.Mensagem.Should().Contain("Nada foi remarcado");
        (await banco.Set<Agendamento>().AsNoTracking().CountAsync(x => x.ProfissionalId == c.Livia)).Should().Be(0, "nada pela metade");

        var feito = await mesa.RemarcarEmLoteAsync(id, proposta.Valor!.Select(p => new RemarcacaoConfirmada(p.AgendamentoId, p.ProfissionalId!.Value, p.Data!.Value, p.Inicio!.Value)).ToList());
        feito.Sucesso.Should().BeTrue(feito.Mensagem);
        feito.Valor!.Feitos.Should().Be(2);
        var remarcados = await banco.Set<Agendamento>().AsNoTracking().Where(x => x.ProfissionalId == c.Livia).OrderBy(x => x.Inicio).ToListAsync();
        remarcados.Select(x => (x.Inicio, x.Remarcacoes)).Should().Equal((new TimeOnly(10, 0), 1), (new TimeOnly(10, 30), 1));

        // Decidido uma vez: o clique repetido não grava de novo.
        (await mesa.ManterAsync(id, [doBruno[0]])).Mensagem.Should().StartWith("Este paciente já foi remarcado");

        // Sem a permissão do lote, nem a proposta.
        a.Usuario.Entrar("Outra Recepção", DaRecepcao.Where(p => p != PermissoesDaRecepcao.ResolverEmLote));
        (await mesa.ProporRemarcacaoAsync(new PedidoDeRemarcacao(id, [doBruno[2]], DestinoDaRemarcacao.MesmoProfissional))).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);

        (await mesa.CancelarEmLoteAsync(id, [doBruno[2]], " ")).Campo.Should().Be("motivo");
        var cancelado = await mesa.CancelarEmLoteAsync(id, [doBruno[2]], "O profissional não atende hoje");
        cancelado.Sucesso.Should().BeTrue(cancelado.Mensagem);
        var final = (await mesa.MesaAsync(Hoje)).Imprevistos.Single();
        final.Afetados.Select(x => x.Decisao).Should().Equal(DecisaoSobreAfetado.Remarcado, DecisaoSobreAfetado.Remarcado, DecisaoSobreAfetado.Cancelado);
        final.Afetados[0].Falou.Should().BeTrue();
        final.Afetados[0].AgoraEm.Should().Contain("10:00 com Dra. Exemplo Mesa");
        final.Pendentes.Should().Be(0);
        (await banco.Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "agenda.remarcado")).Should().Be(2);
        (await banco.Set<RegistroDeAuditoria>().CountAsync(x => x.Acao.StartsWith("recepcao.imprevisto"))).Should().Be(4, "registro, aviso, remarcados e cancelados");
    }

    [FatoComBanco]
    public async Task Passagem_de_turno_grava_o_resumo_e_corrige_com_outra_sem_apagar()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ids = await MarcarAsync(c, c.Livia);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ids[0], new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();
        var mesa = a.Servico<IServicoDaMesa>();

        var resumo = await mesa.ResumoDaPassagemAsync();
        (resumo.Numeros.Agendados, resumo.Numeros.NaClinica, resumo.Numeros.AChegar, resumo.Numeros.Recebimentos).Should().Be((3, 1, 2, 0));
        resumo.AindaNaClinica.Single().Should().StartWith("Paciente Mesa Um · Dra. Exemplo Mesa · espera há");
        resumo.Pendencias.Should().Contain("1 paciente(s) ainda na clínica");

        var primeira = await mesa.PassarTurnoAsync("A impressora está sem papel.", null);
        primeira.Sucesso.Should().BeTrue(primeira.Mensagem);
        var corrige = await mesa.PassarTurnoAsync("A impressora está sem papel; já pedi.", primeira.Valor);
        corrige.Sucesso.Should().BeTrue(corrige.Mensagem);
        (await mesa.PassarTurnoAsync(null, Guid.NewGuid())).Campo.Should().Be("substitui");

        var passagens = await a.Banco().Set<PassagemDeTurno>().AsNoTracking().OrderBy(p => p.RegistradaEm).ThenBy(p => p.SubstituiId).ToListAsync();
        passagens.Should().HaveCount(2, "a correção não apaga a anterior");
        passagens.Single(p => p.SubstituiId is not null).SubstituiId.Should().Be(primeira.Valor);
        var ultima = (await mesa.MesaAsync(Hoje)).UltimaPassagem!;
        (ultima.Observacao, ultima.Corrige, ultima.Numeros.NaClinica, ultima.Por).Should().Be(("A impressora está sem papel; já pedi.", true, 1, "Joana Recepção"));

        a.Usuario.Entrar("Sem passagem", DaRecepcao.Where(p => p != PermissoesDaRecepcao.PassarTurno));
        (await mesa.PassarTurnoAsync("x", null)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
    }
}
