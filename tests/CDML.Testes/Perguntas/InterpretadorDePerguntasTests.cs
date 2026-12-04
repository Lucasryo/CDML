using CDML.Aplicacao.Perguntas;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using FluentAssertions;

namespace CDML.Testes.Perguntas;

/// <summary>
/// v111 "Pergunte ao CDML": a tabela de frases do interpretador. Hoje é quinta, 03/12/2026 (a semana vai de segunda 30/11 a domingo
/// 06/12). As frases que ele NÃO deve entender devolvem nulo: o Ctrl K segue na busca normal, sem inventar. Nomes inventados.
/// </summary>
public class InterpretadorDePerguntasTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 3);

    [Theory]
    // quanto recebi
    [InlineData("quanto recebi ontem", IntencaoDaPergunta.QuantoRecebi, "2026-12-02", "2026-12-02")]
    [InlineData("Quanto entrou em PIX essa semana?", IntencaoDaPergunta.QuantoRecebi, "2026-11-30", "2026-12-06")]
    [InlineData("QUANTO RECEBEMOS HOJE", IntencaoDaPergunta.QuantoRecebi, "2026-12-03", "2026-12-03")]
    [InlineData("quanto recebi", IntencaoDaPergunta.QuantoRecebi, "2026-12-03", "2026-12-03")]
    [InlineData("quanto entrou em dinheiro ontem", IntencaoDaPergunta.QuantoRecebi, "2026-12-02", "2026-12-02")]
    [InlineData("quanto recebi no cartão mês passado", IntencaoDaPergunta.QuantoRecebi, "2026-11-01", "2026-11-30")]
    [InlineData("quanto entrou no crédito semana passada", IntencaoDaPergunta.QuantoRecebi, "2026-11-23", "2026-11-29")]
    [InlineData("quanto recebi anteontem", IntencaoDaPergunta.QuantoRecebi, "2026-12-01", "2026-12-01")]
    [InlineData("quanto recebi dia 1", IntencaoDaPergunta.QuantoRecebi, "2026-12-01", "2026-12-01")]
    [InlineData("quanto recebi em 28/11", IntencaoDaPergunta.QuantoRecebi, "2026-11-28", "2026-11-28")]
    [InlineData("quanto recebi 28/11/2026", IntencaoDaPergunta.QuantoRecebi, "2026-11-28", "2026-11-28")]
    [InlineData("quanto recebi sexta passada", IntencaoDaPergunta.QuantoRecebi, "2026-11-27", "2026-11-27")]
    [InlineData("quanto entrou em pix e dinheiro hoje", IntencaoDaPergunta.QuantoRecebi, "2026-12-03", "2026-12-03")]
    [InlineData("quanto foi recebido este mês", IntencaoDaPergunta.QuantoRecebi, "2026-12-01", "2026-12-31")]
    // quanto falta receber
    [InlineData("quanto falta receber este mês", IntencaoDaPergunta.QuantoFaltaReceber, "2026-12-01", "2026-12-31")]
    [InlineData("quanto falta receber", IntencaoDaPergunta.QuantoFaltaReceber, "2026-12-01", "2026-12-31")]
    [InlineData("quanto tem a receber mês que vem", IntencaoDaPergunta.QuantoFaltaReceber, "2027-01-01", "2027-01-31")]
    [InlineData("quanto está em aberto esta semana", IntencaoDaPergunta.QuantoFaltaReceber, "2026-11-30", "2026-12-06")]
    // quem faltou
    [InlineData("quem faltou hoje", IntencaoDaPergunta.QuemFaltou, "2026-12-03", "2026-12-03")]
    [InlineData("quem faltou ontem?", IntencaoDaPergunta.QuemFaltou, "2026-12-02", "2026-12-02")]
    [InlineData("quem faltou", IntencaoDaPergunta.QuemFaltou, "2026-12-03", "2026-12-03")]
    [InlineData("quantos faltaram semana passada", IntencaoDaPergunta.QuemFaltou, "2026-11-23", "2026-11-29")]
    [InlineData("quem faltou no sábado passado", IntencaoDaPergunta.QuemFaltou, "2026-11-28", "2026-11-28")]
    [InlineData("quem faltou essa semana com a dra lívia", IntencaoDaPergunta.QuemFaltou, "2026-11-30", "2026-12-06")]
    // horários livres e pacientes do profissional (sempre um dia)
    [InlineData("horários livres da dra ana amanhã", IntencaoDaPergunta.HorariosLivres, "2026-12-04", "2026-12-04")]
    [InlineData("vagas com dr caio segunda", IntencaoDaPergunta.HorariosLivres, "2026-12-07", "2026-12-07")]
    [InlineData("horário livre do caio depois de amanhã", IntencaoDaPergunta.HorariosLivres, "2026-12-05", "2026-12-05")]
    [InlineData("horários livres da lívia", IntencaoDaPergunta.HorariosLivres, "2026-12-03", "2026-12-03")]
    [InlineData("horários livres da lívia essa semana", IntencaoDaPergunta.HorariosLivres, "2026-12-03", "2026-12-03")]
    [InlineData("pacientes do dr joão hoje", IntencaoDaPergunta.PacientesDoProfissional, "2026-12-03", "2026-12-03")]
    [InlineData("agenda da dra lívia amanhã", IntencaoDaPergunta.PacientesDoProfissional, "2026-12-04", "2026-12-04")]
    [InlineData("pacientes da doutora lívia na sexta", IntencaoDaPergunta.PacientesDoProfissional, "2026-12-04", "2026-12-04")]
    public void Entende_a_intencao_e_o_periodo(string frase, IntencaoDaPergunta intencao, string de, string ate)
    {
        var p = InterpretadorDePerguntas.Interpretar(frase, Hoje);
        p.Should().NotBeNull(frase);
        p!.Intencao.Should().Be(intencao, frase);
        (p.Periodo!.De, p.Periodo.Ate).Should().Be((DateOnly.ParseExact(de, "yyyy-MM-dd"), DateOnly.ParseExact(ate, "yyyy-MM-dd")), frase);
    }

    [Theory]
    [InlineData("próximo horário de maria souza", IntencaoDaPergunta.ProximoHorarioDoPaciente, "maria souza", null)]
    [InlineData("próxima consulta da ana lima", IntencaoDaPergunta.ProximoHorarioDoPaciente, "ana lima", null)]
    [InlineData("qual o próximo horário do paciente joão pedro?", IntencaoDaPergunta.ProximoHorarioDoPaciente, "joao pedro", null)]
    [InlineData("marcar maria souza com lívia sexta", IntencaoDaPergunta.Marcar, "maria souza", "livia")]
    [InlineData("agendar retorno para joão pedro com dr caio amanhã", IntencaoDaPergunta.Marcar, "joao pedro", "caio")]
    [InlineData("marcar ana lima", IntencaoDaPergunta.Marcar, "ana lima", null)]
    [InlineData("abrir ficha de joão pedro", IntencaoDaPergunta.AbrirFicha, "joao pedro", null)]
    [InlineData("ficha do joão pedro", IntencaoDaPergunta.AbrirFicha, "joao pedro", null)]
    [InlineData("atestado para ana lima", IntencaoDaPergunta.Documento, "ana lima", null)]
    [InlineData("receita pra ana lima", IntencaoDaPergunta.Documento, "ana lima", null)]
    [InlineData("pedido de exame para joão pedro", IntencaoDaPergunta.Documento, "joao pedro", null)]
    public void Entende_o_paciente_e_o_profissional_sem_acento_e_sem_o_tratamento(string frase, IntencaoDaPergunta intencao, string paciente, string? profissional)
    {
        var p = InterpretadorDePerguntas.Interpretar(frase, Hoje);
        p.Should().NotBeNull(frase);
        (p!.Intencao, p.Paciente, p.Profissional).Should().Be((intencao, paciente, profissional), frase);
    }

    [Theory]
    [InlineData("receita")]
    [InlineData("agendar")]
    [InlineData("atestado")]
    [InlineData("maria souza")]
    [InlineData("contas a pagar")]
    [InlineData("quanto custa a consulta")]
    [InlineData("quanto falta para o natal")]
    [InlineData("quanto devo pagar este mês")]
    [InlineData("ligar para o paciente")]
    [InlineData("desligar o computador")]
    [InlineData("ligar portal")]
    [InlineData("horários livres amanhã")]
    [InlineData("marcar consulta")]
    [InlineData("abrir ficha")]
    [InlineData("pacientes de hoje")]
    [InlineData("quem é o dr caio")]
    [InlineData("relatório de faltas")]
    [InlineData("12/12")]
    [InlineData("hoje")]
    [InlineData("   ")]
    [InlineData("")]
    [InlineData(null)]
    public void O_que_nao_e_pergunta_fica_para_a_busca_normal(string? frase) =>
        InterpretadorDePerguntas.Interpretar(frase, Hoje).Should().BeNull($"“{frase}” não é uma pergunta que o sistema responde: nada de inventar");

    [Fact]
    public void A_forma_de_pagamento_o_documento_e_o_dia_do_marcar_vem_da_frase()
    {
        InterpretadorDePerguntas.Interpretar("quanto entrou em pix essa semana", Hoje)!.Formas.Should().Equal(FormaNoBalcao.Pix);
        InterpretadorDePerguntas.Interpretar("quanto recebi no cartão ontem", Hoje)!.Formas.Should().Equal(FormaNoBalcao.CartaoDeDebito, FormaNoBalcao.CartaoDeCredito);
        InterpretadorDePerguntas.Interpretar("quanto entrou no crédito hoje", Hoje)!.Formas.Should().Equal(FormaNoBalcao.CartaoDeCredito);
        InterpretadorDePerguntas.Interpretar("quanto entrou em pix e dinheiro hoje", Hoje)!.Formas.Should().Equal(FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro);
        InterpretadorDePerguntas.Interpretar("quanto recebi ontem", Hoje)!.Formas.Should().BeNull("sem forma na frase, todas");

        InterpretadorDePerguntas.Interpretar("pedido de exame para joão pedro", Hoje)!.Documento.Should().Be("pedido de exame");
        InterpretadorDePerguntas.Interpretar("marcar maria souza com lívia sexta", Hoje)!.Periodo!.De.Should().Be(new DateOnly(2026, 12, 4));
        InterpretadorDePerguntas.Interpretar("marcar ana lima", Hoje)!.Periodo.Should().BeNull("sem dia na frase, o Agendar abre sem dia escolhido: nada de palpite");
        InterpretadorDePerguntas.Interpretar("quem faltou essa semana com a dra lívia", Hoje)!.Profissional.Should().Be("livia");
    }

    [Fact]
    public void Ligar_e_desligar_so_valem_para_um_recurso_do_catalogo()
    {
        InterpretadorDePerguntas.Interpretar("desligar ditado por voz", Hoje).Should().BeEquivalentTo(new { Intencao = IntencaoDaPergunta.Recurso, Recurso = CatalogoDeRecursos.DitadoPorVoz, Ligar = false });
        InterpretadorDePerguntas.Interpretar("Ligar o mapa do corpo", Hoje).Should().BeEquivalentTo(new { Intencao = IntencaoDaPergunta.Recurso, Recurso = CatalogoDeRecursos.MapaDoCorpo, Ligar = true });
        InterpretadorDePerguntas.Interpretar("desativar busca de pacientes no ctrl k", Hoje)!.Recurso.Should().Be(CatalogoDeRecursos.BuscaDePacientesNoComando);
        InterpretadorDePerguntas.Interpretar("desligar ditado", Hoje)!.Recurso.Should().Be(CatalogoDeRecursos.DitadoPorVoz, "um pedaço do nome que só casa com um recurso");
    }

    [Fact]
    public void O_rotulo_do_periodo_diz_como_foi_entendido_e_a_chave_o_pede_de_novo()
    {
        InterpretadorDePerguntas.Interpretar("quanto recebi ontem", Hoje)!.Periodo.Should().Be(new PeriodoDaPergunta(new(2026, 12, 2), new(2026, 12, 2), "ontem", "ontem, 02/12"));
        InterpretadorDePerguntas.Interpretar("quanto recebi essa semana", Hoje)!.Periodo!.Rotulo.Should().Be("essa semana, 30/11 a 06/12");
        InterpretadorDePerguntas.Interpretar("quanto recebi mês passado", Hoje)!.Periodo!.Rotulo.Should().Be("mês passado, novembro");
        var sexta = InterpretadorDePerguntas.Interpretar("vagas com dr caio sexta", Hoje)!.Periodo!;
        (sexta.Rotulo, sexta.Chave).Should().Be(("sexta, 04/12", "dia:2026-12-04"));
        InterpretadorDePerguntas.PeriodoPelaChave(sexta.Chave, Hoje).Should().Be(sexta);
        InterpretadorDePerguntas.PeriodoPelaChave("semana", new DateOnly(2026, 12, 6))!.De.Should().Be(new DateOnly(2026, 11, 30), "domingo ainda é da semana que começou na segunda");
        InterpretadorDePerguntas.PeriodoPelaChave("nada", Hoje).Should().BeNull();
        InterpretadorDePerguntas.Interpretar("quanto recebi dia 40", Hoje)!.Periodo!.Chave.Should().Be("hoje", "dia que não existe não vira data");
    }

    [Fact]
    public void Nome_parecido_acha_sem_acento_pelo_comeco_ou_com_uma_letra_errada_e_o_exato_vence()
    {
        string[] nomes = ["Dra. Lívia Moraes", "Dr. Caio Bittencourt", "Fga. Marina Albuquerque Sampaio", "Dra. Marina Lopes", "Dr. Caio Lima"];
        NomesParecidos.Achar(nomes, n => n, "livia").Should().Equal("Dra. Lívia Moraes");
        NomesParecidos.Achar(nomes, n => n, "liv").Should().Equal("Dra. Lívia Moraes");
        NomesParecidos.Achar(nomes, n => n, "lvia").Should().Equal(["Dra. Lívia Moraes"], "uma letra a menos");
        NomesParecidos.Achar(nomes, n => n, "livya").Should().Equal(["Dra. Lívia Moraes"], "uma letra trocada");
        NomesParecidos.Achar(nomes, n => n, "caio").Should().Equal("Dr. Caio Bittencourt", "Dr. Caio Lima");
        NomesParecidos.Achar(nomes, n => n, "caio lima").Should().Equal("Dr. Caio Lima");
        NomesParecidos.Achar(nomes, n => n, "marina").Should().HaveCount(2);
        NomesParecidos.Achar(nomes, n => n, "pedro").Should().BeEmpty();
        NomesParecidos.Achar(nomes, n => n, "dr").Should().BeEmpty("só o tratamento não é nome");
    }
}
