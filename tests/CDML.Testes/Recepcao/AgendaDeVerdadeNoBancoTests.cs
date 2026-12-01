using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portas;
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
/// A agenda de verdade sobre o motor e um PostgreSQL de verdade (dados fictícios): tipos de atendimento com duração própria,
/// a procura do próximo horário, a série (o que cabe e o que fica de fora), o contato que confirma, a grade do dia com raias e a
/// lista de espera (quem combina, aceitou, recusou, aviso desligado). Hoje é quinta, 12/11/2026, 10h; 20/11 é feriado.
/// </summary>
public class AgendaDeVerdadeNoBancoTests
{
    private static readonly DateOnly Sexta = new(2026, 11, 13);
    private static readonly DateOnly Segunda = new(2026, 11, 16);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
        PermissoesDaRecepcao.RegistrarChegada, PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ListaDeEspera,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Psicologo, Guid Paciente, Guid Outro);

    /// <summary>Um psicólogo com grade de segunda a sexta, 08:00–12:00, sessões de 30 minutos na grade; dois pacientes.</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Psic. Exemplo Série", "CRP", "123456", "SP", "251510", "Psicologia"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        await HorarioDaClinicaDeTeste.DefinirAsync(a, HorarioDaClinicaDeTeste.SegASex, 8, 12); // v91: o horário da clínica decide os livres
        var pacientes = a.Servico<IServicoDePacientes>();
        var p1 = await pacientes.CadastrarAsync(Paciente("Paciente Exemplo Série", "(11) 90000-0101"));
        var p2 = await pacientes.CadastrarAsync(Paciente("Paciente Exemplo Espera", "(11) 90000-0102"));
        p1.Sucesso.Should().BeTrue(p1.Mensagem);
        p2.Sucesso.Should().BeTrue(p2.Mensagem);
        return new Cenario(a, prof.Valor, p1.Valor, p2.Valor);
    }

    private static DadosDoPaciente Paciente(string nome, string telefone) =>
        new(nome, null, new DateOnly(1980, 3, 14), null, SexoDoPaciente.NaoInformado, telefone, null, null, null, false, false, false, null, null, null, null, null, null, false);

    [FatoComBanco]
    public async Task Tipo_da_a_duracao_e_a_procura_acha_as_cinco_primeiras_opcoes_que_cabem()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        // Configurar os tipos é da gerência ("gerência configura", 16/11/2026); quem marca é a recepção, com as mesmas regras.
        a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar]);
        var marcacao = a.Servico<IServicoDaMarcacao>();
        var tipo = await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Sessão longa", TipoDeAgendamento.Consulta, 60, "Psicologia", null, "Chegue 10 minutos antes."));
        tipo.Sucesso.Should().BeTrue(tipo.Mensagem);
        (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("sessão longa", TipoDeAgendamento.Consulta, 30, null, null, null))).Campo.Should().Be("nome");

        var agenda = a.Servico<IServicoDaAgenda>();
        var marcado = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Psicologo, Sexta, new TimeOnly(9, 0), TipoDeAgendamento.Exame, null, TipoDeAtendimentoId: tipo.Valor));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var ag = await a.Banco().Set<Agendamento>().SingleAsync();
        (ag.DuracaoEmMinutos, ag.Tipo, ag.TipoDeAtendimentoId).Should().Be((60, TipoDeAgendamento.Consulta, tipo.Valor), "a duração e a natureza vêm do tipo");
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Outro, c.Psicologo, Sexta, new TimeOnly(9, 30), TipoDeAgendamento.Consulta, null))).Mensagem
            .Should().StartWith("Já há um paciente às 09:00", "a sessão de 60 minutos ocupa até 10:00");

        var consultas = a.Servico<IConsultasDaAgenda>();
        var opcoes = await consultas.ProximosHorariosAsync(new BuscaDeHorario(null, null, tipo.Valor, Sexta));
        opcoes.Should().HaveCount(5);
        opcoes.Select(o => o.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))
            .Should().Equal(["08:00", "10:00", "11:00", "08:00", "09:00"], "de hora em hora (o passo da duração, v98-2): na sexta, 08:00 e as que cabem depois das 10:00; depois, segunda");
        opcoes[4].Data.Should().Be(Segunda);
        opcoes.Should().OnlyContain(o => o.Fim == o.Inicio.AddMinutes(60) && o.Profissional == "Psic. Exemplo Série");
        // v95 (dono, adendo 3): a especialidade da busca antiga não filtra mais quem atende.
        (await consultas.ProximosHorariosAsync(new BuscaDeHorario(null, "Dermatologia", null, Sexta))).Should().NotBeEmpty("a especialidade não filtra");

        (await marcacao.AtivarTipoAsync(tipo.Valor, false)).Sucesso.Should().BeTrue();
        (await consultas.TiposAsync()).Should().BeEmpty();
        (await consultas.TiposAsync(incluirInativos: true)).Single().Ativo.Should().BeFalse();
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Outro, c.Psicologo, Segunda, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: tipo.Valor)))
            .Campo.Should().Be("tipo", "tipo desativado não marca");
    }

    [FatoComBanco]
    public async Task Serie_mostra_os_conflitos_antes_marca_so_o_que_cabe_e_cancela_a_serie_ou_uma_so()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var agenda = a.Servico<IServicoDaAgenda>();
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Outro, c.Psicologo, new DateOnly(2026, 11, 30), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        (await agenda.BloquearAsync(new DadosDoBloqueio(c.Psicologo, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 7), null, null, "Congresso"))).Sucesso.Should().BeTrue();

        var pedido = new DadosDaSerie(new DadosDoAgendamento(c.Paciente, c.Psicologo, Segunda, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null), [DayOfWeek.Monday], 1, 5);
        var marcacao = a.Servico<IServicoDaMarcacao>();
        var previa = await marcacao.PreverSerieAsync(pedido);
        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        previa.Valor!.Select(s => s.Cabe).Should().Equal(true, true, false, false, true);
        previa.Valor![2].Motivo!.Should().StartWith("Já há um paciente às 09:00");
        previa.Valor[3].Motivo!.Should().Contain("Congresso");
        (await a.Banco().Set<Agendamento>().CountAsync()).Should().Be(1, "a prévia não grava nada");

        var serie = await marcacao.MarcarSerieAsync(pedido);
        serie.Sucesso.Should().BeTrue(serie.Mensagem);
        serie.Valor!.Marcadas.Should().Be(3);
        var banco = a.Banco();
        var sessoes = await banco.Set<Agendamento>().Where(x => x.SerieId == serie.Valor.SerieId).OrderBy(x => x.Data).ToListAsync();
        sessoes.Select(s => s.Data).Should().Equal(Segunda, new DateOnly(2026, 11, 23), new DateOnly(2026, 12, 14));
        var registro = await banco.Set<SerieDeAgendamentos>().SingleAsync();
        (registro.QuantidadePedida, registro.QuantidadeMarcada, registro.CriadaPorNome).Should().Be((5, 3, "Joana Recepção"));
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao == "agenda.serie").Select(r => r.Resumo).SingleAsync()).Should().Contain("de fora: 30/11, 07/12");

        // A grade da semana mostra a sessão com o número dela.
        var grade = (await a.Servico<IConsultasDaAgenda>().GradeDaSemanaAsync(c.Psicologo, Segunda))!;
        grade.Colunas.Should().HaveCount(5, "de segunda a sexta (sem grade no fim de semana)");
        grade.Colunas[0].Blocos.Single().Sessao.Should().Be("Sessão 1 de 3");

        // Cancelar uma só: as outras continuam. Cancelar a série: as que faltam, cada uma com o motivo.
        (await agenda.CancelarAsync(sessoes[0].Id, "A paciente viajou")).Sucesso.Should().BeTrue();
        (await marcacao.CancelarSerieAsync(serie.Valor.SerieId, "")).Campo.Should().Be("motivo");
        var canceladas = await marcacao.CancelarSerieAsync(serie.Valor.SerieId, "Alta do tratamento");
        canceladas.Valor.Should().Be(2);
        (await a.Banco().Set<Agendamento>().Where(x => x.SerieId == serie.Valor.SerieId).Select(x => x.MotivoDoCancelamento).ToListAsync())
            .Should().BeEquivalentTo(["A paciente viajou", "Alta do tratamento", "Alta do tratamento"]);
        (await marcacao.CancelarSerieAsync(serie.Valor.SerieId, "De novo")).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Semana_de_quem_nunca_teve_grade_mostra_os_dias_da_clinica_mesmo_com_um_horario_marcado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.EntrarComoGestor();
        var semGrade = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Psic. Exemplo Sem Grade", "CRP", "654321", "SP", "251510", "Psicologia"));
        semGrade.Sucesso.Should().BeTrue(semGrade.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var quarta = Segunda.AddDays(2);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, semGrade.Valor, quarta, new TimeOnly(9, 15), TipoDeAgendamento.Consulta, null, Encaixe: true, DuracaoEmMinutos: 15));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);

        var grade = (await a.Servico<IConsultasDaAgenda>().GradeDaSemanaAsync(semGrade.Valor, Segunda))!;
        grade.Colunas.Select(col => col.Data).Should().Equal(Enumerable.Range(0, 5).Select(Segunda.AddDays), "v91: os dias em que a clínica abre; o horário da quarta não esconde os outros");
        grade.Colunas.Single(col => col.Data == quarta).Blocos.Should().ContainSingle();
    }

    [FatoComBanco]
    public async Task Contato_fica_registrado_com_quem_e_quando_e_confirmou_confirma_o_horario()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var marcado = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Psicologo, Sexta, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!;
        var marcacao = a.Servico<IServicoDaMarcacao>();
        (await marcacao.RegistrarContatoAsync(marcado.AgendamentoId, MeioDoContato.Telefone, ResultadoDoContato.NaoAtendeu, null)).Sucesso.Should().BeTrue();
        (await marcacao.RegistrarContatoAsync(marcado.AgendamentoId, MeioDoContato.WhatsApp, ResultadoDoContato.Confirmou, "Falou com a filha")).Sucesso.Should().BeTrue();

        var consultas = a.Servico<IConsultasDaAgenda>();
        var contatos = await consultas.ContatosAsync(marcado.AgendamentoId);
        contatos.Select(x => x.Resultado).Should().BeEquivalentTo([ResultadoDoContato.Confirmou, ResultadoDoContato.NaoAtendeu]);
        var confirmou = contatos.Single(x => x.Resultado == ResultadoDoContato.Confirmou);
        (confirmou.Por, confirmou.Observacao, confirmou.Meio).Should().Be(("Joana Recepção", "Falou com a filha", MeioDoContato.WhatsApp));
        (await a.Banco().Set<Agendamento>().SingleAsync()).Situacao.Should().Be(SituacaoDoAgendamento.Confirmado, "confirmou confirma no mesmo salvamento");

        var grade = await consultas.GradeDoDiaAsync(Sexta);
        var bloco = grade.Colunas.Single().Blocos.Single();
        (bloco.Contatos, bloco.Raias).Should().Be((2, 1));
        grade.Colunas.Single().Livres.Should().NotContain(l => l.Inicio == new TimeOnly(9, 0));

        a.Usuario.Entrar("Profissional Exemplo", [PermissoesDaRecepcao.VerPropriaAgenda]);
        (await marcacao.RegistrarContatoAsync(marcado.AgendamentoId, MeioDoContato.Telefone, ResultadoDoContato.NaoAtendeu, null)).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Lista_de_espera_mostra_quem_combina_com_a_vaga_aceitou_sai_recusou_fica_e_o_aviso_desligado_recusa_sem_enviar()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var marcacao = a.Servico<IServicoDaMarcacao>();
        var manha = await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(c.Outro, c.Psicologo, null, null, PeriodoDoDia.Manha, [DayOfWeek.Friday], null, PrioridadeDaEspera.Normal, null));
        manha.Sucesso.Should().BeTrue(manha.Mensagem);
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(c.Outro, c.Psicologo, null, null, 0, null, null, PrioridadeDaEspera.Alta, null))).Campo
            .Should().Be("paciente", "já está na lista para o mesmo profissional");
        var urgente = await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(c.Paciente, null, "psicologia", null, 0, null, null, PrioridadeDaEspera.Urgente, "Prefere ligação"));
        urgente.Sucesso.Should().BeTrue(urgente.Mensagem);

        var consultas = a.Servico<IConsultasDaAgenda>();
        var vaga = new VagaPedida(c.Psicologo, Sexta, new TimeOnly(9, 0));
        var quem = await consultas.QuemCombinaAsync(vaga);
        quem.Pessoas.Select(p => p.Paciente).Should().Equal("Paciente Exemplo Série", "Paciente Exemplo Espera");
        quem.AvisoLigado.Should().BeFalse();
        (await consultas.QuemCombinaAsync(new VagaPedida(c.Psicologo, Segunda, new TimeOnly(9, 0)))).Pessoas.Should().ContainSingle("o da sexta não quer segunda");
        (await consultas.GradeDoDiaAsync(Sexta)).Colunas.Single().Livres.Should().OnlyContain(l => l.NaEspera == 2);
        (await consultas.VagasComEsperaAsync()).Should().Match<VagasComEspera>(v => v.Vagas > 0 && v.Pessoas == 2);

        (await marcacao.AvisarVagaAsync(urgente.Valor, vaga)).Campo.Should().Be("aviso", "o aviso de vaga nasce desligado: não envia nada");
        (await marcacao.RegistrarRecusaAsync(urgente.Valor, vaga, "Não pode na sexta")).Sucesso.Should().BeTrue();
        var lista = await consultas.ListaDeEsperaAsync();
        lista.Should().HaveCount(2);
        var recusou = lista.Single(e => e.EsperaId == urgente.Valor);
        (recusou.Recusas, recusou.Ofertas.Single().Resultado, recusou.Ofertas.Single().Observacao).Should().Be((1, ResultadoDaOferta.Recusou, "Não pode na sexta"));

        var aceito = await marcacao.AgendarDaEsperaAsync(manha.Valor, vaga);
        aceito.Sucesso.Should().BeTrue(aceito.Mensagem);
        var banco = a.Banco();
        var pedido = await banco.Set<PedidoDeEspera>().SingleAsync(e => e.Id == manha.Valor);
        (pedido.Situacao, pedido.AgendamentoId).Should().Be((SituacaoDaEspera.Agendado, aceito.Valor!.AgendamentoId));
        (await banco.Set<Agendamento>().SingleAsync()).PacienteId.Should().Be(c.Outro);
        (await consultas.ListaDeEsperaAsync()).Should().ContainSingle().Which.EsperaId.Should().Be(urgente.Valor);
        (await marcacao.AgendarDaEsperaAsync(manha.Valor, vaga)).Mensagem.Should().StartWith("Este paciente já saiu da lista");
        (await marcacao.AgendarDaEsperaAsync(urgente.Valor, vaga)).Mensagem.Should().StartWith("Já há um paciente às 09:00", "as regras da agenda valem");

        (await marcacao.RetirarDaEsperaAsync(urgente.Valor, "")).Campo.Should().Be("motivo");
        (await marcacao.RetirarDaEsperaAsync(urgente.Valor, "Marcou em outro lugar")).Sucesso.Should().BeTrue();
        (await consultas.ListaDeEsperaAsync()).Should().BeEmpty();
        (await banco.Set<PedidoDeEspera>().CountAsync()).Should().Be(2, "nada se apaga");

        a.Usuario.Entrar("Só vê", [PermissoesDaRecepcao.Ver]);
        (await consultas.VagasComEsperaAsync()).Vagas.Should().Be(0, "o aviso só chega a quem cuida da lista");
        (await marcacao.IncluirNaEsperaAsync(new DadosDaEspera(c.Outro, c.Psicologo, null, null, 0, null, null, PrioridadeDaEspera.Normal, null))).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Aviso_ligado_registra_a_resposta_e_falha_de_rede_vira_nao_sei()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var espera = (await a.Servico<IServicoDaMarcacao>().IncluirNaEsperaAsync(new DadosDaEspera(c.Outro, c.Psicologo, null, null, 0, null, null, PrioridadeDaEspera.Normal, null))).Valor;
        var vaga = new VagaPedida(c.Psicologo, Sexta, new TimeOnly(9, 0));
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        var servico = new ServicoDaAgenda(dados, a.Usuario, a.Relogio, a.Calendario, new AvisoQueFalha());
        var r = await servico.AvisarVagaAsync(espera, vaga);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor.Should().Be(RespostaDoAvisoDeVaga.NaoSei, "falha de rede nunca vira recusado");
        (await a.Banco().Set<OfertaDeVaga>().SingleAsync()).Resultado.Should().Be(ResultadoDaOferta.AvisoIncerto);
        (await a.Banco().Set<PedidoDeEspera>().SingleAsync()).Situacao.Should().Be(SituacaoDaEspera.Aguardando, "avisar não tira da lista");
    }

    private sealed class AvisoQueFalha : IAvisoDeVagaAoPaciente
    {
        public Task<bool> LigadoAsync(CancellationToken ct = default) => Task.FromResult(true);

        public Task<RespostaDoAvisoDeVaga> AvisarAsync(AvisoDeVaga aviso, CancellationToken ct = default) => throw new HttpRequestException("rede fora");
    }

    /// <summary>
    /// v89 (Chefe, 28/11/2026): o "Repetir" do guia do Agendar usa a regra de sempre; "até a data" vira a quantidade de datas da regra até
    /// aquele dia. Uma série até 14/12 nas segundas desde 16/11 tem 5 sessões; o bloqueio do dia 07/12 fica de fora, com o motivo.
    /// </summary>
    [FatoComBanco]
    public async Task Repetir_ate_a_data_marca_as_datas_da_regra_e_o_dia_bloqueado_fica_de_fora()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDaAgenda>().BloquearAsync(new DadosDoBloqueio(c.Psicologo, new DateOnly(2026, 12, 7), null, null, null, "Congresso"))).Sucesso.Should().BeTrue();
        var quantidade = RegrasDaSerie.QuantidadeAte(Segunda, [DayOfWeek.Monday], 1, new DateOnly(2026, 12, 14));
        quantidade.Should().Be(5);
        var pedido = new DadosDaSerie(new DadosDoAgendamento(c.Paciente, c.Psicologo, Segunda, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null), [DayOfWeek.Monday], 1, quantidade);
        var serie = await a.Servico<IServicoDaMarcacao>().MarcarSerieAsync(pedido);
        serie.Sucesso.Should().BeTrue(serie.Mensagem);
        serie.Valor!.Sessoes[^1].Data.Should().Be(new DateOnly(2026, 12, 14), "a última é a data pedida");
        serie.Valor.Marcadas.Should().Be(4);
        serie.Valor.Sessoes.Single(s => !s.Cabe).Motivo.Should().Contain("Congresso");

        // Prova negativa: "até" na mesma semana dá uma sessão só, e a regra de sempre recusa (série é de 2 a 52).
        var uma = RegrasDaSerie.QuantidadeAte(Segunda, [DayOfWeek.Monday], 1, Segunda.AddDays(3));
        uma.Should().Be(1);
        var recusada = await a.Servico<IServicoDaMarcacao>().PreverSerieAsync(pedido with { Quantidade = uma });
        recusada.Sucesso.Should().BeFalse();
        recusada.Campo.Should().Be("quantidade");
    }
}
