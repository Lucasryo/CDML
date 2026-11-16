using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// As regras da fila do dia sem banco: a prioridade legal (Lei 10.048/2000; 80+ pela Lei 13.466/2017), a ordem sugerida, a
/// espera e o atraso, o nome do painel (LGPD) e o ciclo novo do agendamento (chamar, sem horário, saída, convênio na chegada).
/// </summary>
public class RegrasDaFilaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Autor Joana = new(null, "Joana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static Agendamento Marcado(int hora = 9, Guid? convenio = null) =>
        Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Hoje, new TimeOnly(hora, 0), 30, TipoDeAgendamento.Consulta, convenio, false, null, null, Joana, Agora.AddDays(-1));

    [Theory]
    [InlineData(1940, CondicaoDePrioridade.Nenhuma, NivelDePrioridade.Idosa80)]
    [InlineData(1946, CondicaoDePrioridade.Nenhuma, NivelDePrioridade.Idosa80)]
    [InlineData(1947, CondicaoDePrioridade.Nenhuma, NivelDePrioridade.Legal)]
    [InlineData(1966, CondicaoDePrioridade.Nenhuma, NivelDePrioridade.Legal)]
    [InlineData(1967, CondicaoDePrioridade.Nenhuma, NivelDePrioridade.Comum)]
    [InlineData(1995, CondicaoDePrioridade.Gestante, NivelDePrioridade.Legal)]
    [InlineData(1995, CondicaoDePrioridade.CriancaDeColo, NivelDePrioridade.Legal)]
    public void O_nivel_vem_da_idade_e_das_condicoes_marcadas(int ano, CondicaoDePrioridade condicoes, NivelDePrioridade esperado)
    {
        // Nascido em 12/11: no dia, a idade completa vira.
        RegrasDaFila.Nivel(new DateOnly(ano, 11, 12), condicoes, Hoje).Should().Be(esperado);
    }

    [Fact]
    public void Sem_nascimento_a_idade_nao_conta_e_os_motivos_dizem_a_idade_primeiro()
    {
        RegrasDaFila.Nivel(null, CondicaoDePrioridade.Nenhuma, Hoje).Should().Be(NivelDePrioridade.Comum);
        RegrasDaFila.Nivel(null, CondicaoDePrioridade.Obesidade, Hoje).Should().Be(NivelDePrioridade.Legal);
        RegrasDaFila.Motivos(new DateOnly(1950, 1, 1), CondicaoDePrioridade.PessoaComDeficiencia | CondicaoDePrioridade.Gestante, Hoje)
            .Should().Equal("60+", "Gestante", "Pessoa com deficiência");
        RegrasDaFila.Motivos(new DateOnly(1930, 1, 1), CondicaoDePrioridade.Nenhuma, Hoje).Should().Equal("80+");
    }

    [Fact]
    public void A_ordem_sugerida_e_por_profissional_80_mais_antes_prioridade_antes_dos_demais_e_ninguem_passa_quem_ja_esta_na_vez_por_ter_chegado_cedo()
    {
        var livia = Guid.NewGuid();
        var caio = Guid.NewGuid();
        DateTimeOffset Chegou(int h, int m) => new(2026, 11, 12, h, m, 0, TimeSpan.FromHours(-3));
        var comum = new EsperaNaFila(Guid.NewGuid(), livia, Chegou(8, 40), new TimeOnly(9, 0), false, NivelDePrioridade.Comum);
        var gestante = new EsperaNaFila(Guid.NewGuid(), livia, Chegou(9, 10), new TimeOnly(9, 30), false, NivelDePrioridade.Legal);
        var oitenta = new EsperaNaFila(Guid.NewGuid(), livia, Chegou(9, 20), new TimeOnly(9, 30), false, NivelDePrioridade.Idosa80);
        var adiantado = new EsperaNaFila(Guid.NewGuid(), livia, Chegou(8, 0), new TimeOnly(11, 0), false, NivelDePrioridade.Idosa80);
        var semHorario = new EsperaNaFila(Guid.NewGuid(), caio, Chegou(9, 50), new TimeOnly(9, 50), true, NivelDePrioridade.Comum);
        var semHorarioAntes = new EsperaNaFila(Guid.NewGuid(), caio, Chegou(9, 30), new TimeOnly(9, 30), true, NivelDePrioridade.Comum);

        var ordem = RegrasDaFila.OrdemSugerida([comum, gestante, oitenta, adiantado, semHorario, semHorarioAntes], new TimeOnly(9, 40)).ToDictionary(x => x.AgendamentoId, x => x.Posicao);

        ordem[oitenta.AgendamentoId].Should().Be(1, "80 anos ou mais vem antes de todos (Lei 13.466/2017)");
        ordem[gestante.AgendamentoId].Should().Be(2, "prioridade legal antes de quem não tem");
        ordem[comum.AgendamentoId].Should().Be(3);
        ordem[adiantado.AgendamentoId].Should().Be(4, "quem chegou adiantado espera o próprio horário, mesmo com prioridade");
        (ordem[semHorarioAntes.AgendamentoId], ordem[semHorario.AgendamentoId]).Should().Be((1, 2), "cada profissional tem a sua fila; sem horário, vale a ordem de chegada");
    }

    [Fact]
    public void Espera_alerta_no_limite_e_atraso_so_depois_da_tolerancia()
    {
        var chegou = Agora.AddMinutes(-31);
        RegrasDaFila.Espera(chegou, Agora).Should().Be(TimeSpan.FromMinutes(31));
        RegrasDaFila.Espera(Agora.AddMinutes(5), Agora).Should().Be(TimeSpan.Zero, "relógio adiantado não vira espera negativa");
        RegrasDaFila.PassouDoLimite(chegou, Agora, 30).Should().BeTrue();
        RegrasDaFila.PassouDoLimite(chegou, Agora, 45).Should().BeFalse();

        var agora = new DateTime(2026, 11, 12, 10, 0, 0);
        RegrasDaFila.MinutosDeAtraso(Hoje, new TimeOnly(9, 50), true, false, agora, 15).Should().BeNull("dentro da tolerância");
        RegrasDaFila.MinutosDeAtraso(Hoje, new TimeOnly(9, 30), true, false, agora, 15).Should().Be(30);
        RegrasDaFila.MinutosDeAtraso(Hoje, new TimeOnly(9, 30), false, false, agora, 15).Should().BeNull("quem já chegou não está atrasado");
        RegrasDaFila.MinutosDeAtraso(Hoje, new TimeOnly(9, 30), true, true, agora, 15).Should().BeNull("sem horário nunca atrasa");
        RegrasDaFila.MinutosDeAtraso(Hoje.AddDays(-1), new TimeOnly(9, 30), true, false, agora, 15).Should().BeNull("só o dia de hoje");
    }

    [Theory]
    [InlineData("Helena Prado Nunes", "Helena N.")]
    [InlineData("maria da silva", "Maria S.")]
    [InlineData("José dos Santos e Souza", "José S.")]
    [InlineData("  Lia  ", "Lia")]
    [InlineData("", "Paciente")]
    public void O_painel_mostra_so_o_primeiro_nome_e_a_inicial_do_sobrenome(string nome, string noPainel) =>
        RegrasDaFila.NomeNoPainel(nome).Should().Be(noPainel);

    [Fact]
    public void Chamar_so_quem_chegou_e_conta_cada_chamada_e_o_painel_guarda_so_o_nome_curto()
    {
        var sala = SalaDeAtendimento.Criar("Consultório 2", Joana, Agora);
        var a = Marcado();
        var antes = () => ChamadaDoPaciente.Registrar(a, "Helena Prado Nunes", sala, Joana, Agora);
        antes.Should().Throw<RegraVioladaException>().WithMessage("Só se chama quem já chegou*");

        a.RegistrarChegada(Hoje, Joana, Agora.AddMinutes(-10));
        var chamada = ChamadaDoPaciente.Registrar(a, "Helena Prado Nunes", sala, Joana, Agora);
        (chamada.NomeNoPainel, chamada.Sala, a.Chamadas, a.SalaId).Should().Be(("Helena N.", "Consultório 2", 1, sala.Id));
        ChamadaDoPaciente.Registrar(a, "Helena Prado Nunes", sala, Joana, Agora.AddMinutes(2));
        a.Chamadas.Should().Be(2);

        sala.Desativar();
        var desativada = () => ChamadaDoPaciente.Registrar(a, "Helena", sala, Joana, Agora);
        desativada.Should().Throw<RegraVioladaException>().WithMessage("*desativada*");
        var semNome = () => SalaDeAtendimento.Criar(" ", Joana, Agora);
        semNome.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("nome");
    }

    [Fact]
    public void Chegada_sem_horario_nasce_chegou_nao_ocupa_a_grade_e_nao_se_remarca()
    {
        var a = Agendamento.ChegadaSemHorario(Guid.NewGuid(), Guid.NewGuid(), Hoje, 20, TipoDeAgendamento.Exame, null, CondicaoDePrioridade.Gestante, null, Joana, Agora);
        (a.Situacao, a.SemHorario, a.Ocupa, a.Inicio, a.ChegouEm, a.Prioridade).Should().Be((SituacaoDoAgendamento.Chegou, true, false, new TimeOnly(10, 0), Agora, CondicaoDePrioridade.Gestante));
        var remarcar = () => a.Remarcar(Hoje, new TimeOnly(11, 0), 20, false);
        remarcar.Should().Throw<RegraVioladaException>().WithMessage("Atendimento sem horário não se remarca*");
    }

    [Fact]
    public void Convenio_so_se_troca_antes_da_chegada_prioridade_ate_o_atendido_e_saida_so_depois_de_atendido()
    {
        var a = Marcado(convenio: Guid.NewGuid());
        a.TrocarConvenio(null);
        a.ConvenioId.Should().BeNull("passou a particular no balcão");
        a.MarcarPrioridade(CondicaoDePrioridade.Lactante);
        a.RegistrarChegada(Hoje, Joana, Agora);
        var trocar = () => a.TrocarConvenio(Guid.NewGuid());
        trocar.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("convenio");
        var cedo = () => a.RegistrarSaida(Joana, Agora);
        cedo.Should().Throw<RegraVioladaException>().WithMessage("A saída se registra depois de marcar atendido.");

        a.MarcarAtendido(Joana, Agora.AddMinutes(30));
        a.RegistrarSaida(Joana, Agora.AddMinutes(35));
        (a.SaiuEm, a.SaidaPorNome).Should().Be((Agora.AddMinutes(35), "Joana Recepção"));
        var depois = () => a.MarcarPrioridade(CondicaoDePrioridade.Gestante);
        depois.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("prioridade");
    }

    [Fact]
    public void Limites_da_fila_tem_faixa_e_o_contato_nao_aceita_resumo_vazio()
    {
        var p = PreferenciasDaRecepcao.Padrao();
        (p.LimiteDeEsperaEmMinutos, p.ToleranciaDeAtrasoEmMinutos).Should().Be((30, 15));
        var curto = () => p.Definir(2, 10, Joana, Agora);
        curto.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("limite");
        var longo = () => p.Definir(30, 200, Joana, Agora);
        longo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("tolerancia");

        var vazio = () => ContatoComPaciente.Registrar(Guid.NewGuid(), MeioDeContato.Telefone, "  ", Joana, Agora);
        vazio.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("resumo");
    }

    [Fact]
    public void Ficha_mesclada_guarda_para_onde_foi_e_nao_se_mescla_duas_vezes_e_o_pre_cadastro_acaba_ao_completar()
    {
        var contraparte = Contraparte.Criar(TipoDeContraparte.Paciente, "Helena Exemplo", null, Agora);
        var ficha = Paciente.PreCadastrar(contraparte, new FichaInformada(null, new DateOnly(1980, 1, 1), SexoDoPaciente.NaoInformado, null, null, null, null, null, null), Hoje, Joana, Agora);
        ficha.PreCadastro.Should().BeTrue();
        var paraSi = () => ficha.MarcarMesclado(ficha.Id, Joana, Agora);
        paraSi.Should().Throw<RegraVioladaException>();
        var destino = Guid.NewGuid();
        ficha.MarcarMesclado(destino, Joana, Agora);
        (ficha.MescladoNoId, ficha.MescladoPorNome).Should().Be((destino, "Joana Recepção"));
        var deNovo = () => ficha.MarcarMesclado(Guid.NewGuid(), Joana, Agora);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("*já foi mesclado*");

        ficha.Alterar(new FichaInformada(null, new DateOnly(1980, 1, 1), SexoDoPaciente.Feminino, null, null, null, null, null, null), Hoje, Joana, Agora);
        ficha.PreCadastro.Should().BeFalse();
    }
}
