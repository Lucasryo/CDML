using CDML.Aplicacao.Perguntas;
using CDML.Aplicacao.Recepcao.ComandoDaAgenda;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao.ComandoDaAgenda;

/// <summary>
/// Agenda por comando escrito: a tabela de frases do intérprete (sem banco). Hoje é quinta, 03/12/2026, 10h no relógio da clínica.
/// Cada campo sai com o pedaço da frase de onde veio; o que não veio ou não se entendeu fica nulo, com a dúvida em frase que diz o que
/// fazer. Nomes inventados.
/// </summary>
public class InterpretadorDoComandoDaAgendaTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 3);
    private static readonly TimeOnly Agora = new(10, 0);

    private static ComandoEntendido Ler(string frase)
    {
        var c = InterpretadorDoComandoDaAgenda.Interpretar(frase, Hoje, Agora);
        c.Should().NotBeNull(frase);
        return c!;
    }

    private static DateOnly? D(string? iso) => iso is null ? null : DateOnly.ParseExact(iso, "yyyy-MM-dd");

    private static TimeOnly? H(string? hhmm) => hhmm is null ? null : TimeOnly.ParseExact(hhmm, "HH:mm");

    [Theory]
    // as frases do pedido
    [InlineData("marcar Ana Souza amanhã 14h com Dra. Lia", IntencaoDoComando.Marcar, "ana souza", "lia", "2026-12-04", "14:00")]
    [InlineData("marca joão sexta às 9 retorno", IntencaoDoComando.Marcar, "joao", null, "2026-12-04", "09:00")]
    [InlineData("encaixe Maria hoje 16h dermatologia", IntencaoDoComando.Encaixar, "maria", null, "2026-12-03", "16:00")]
    // os verbos
    [InlineData("marque a Beatriz pra depois de amanhã às 11h", IntencaoDoComando.Marcar, "beatriz", null, "2026-12-05", "11:00")]
    [InlineData("agendar retorno para joão pedro com dr caio amanhã 8h", IntencaoDoComando.Marcar, "joao pedro", "caio", "2026-12-04", "08:00")]
    [InlineData("agende Rui Teles segunda 15h", IntencaoDoComando.Marcar, "rui teles", null, "2026-12-07", "15:00")]
    [InlineData("encaixar paciente maria amanhã 7:45 com doutora lia moraes", IntencaoDoComando.Encaixar, "maria", "lia moraes", "2026-12-04", "07:45")]
    [InlineData("marcar encaixe para Rui amanhã 12h30", IntencaoDoComando.Encaixar, "rui", null, "2026-12-04", "12:30")]
    // as datas
    [InlineData("marcar Ana dia 12 às 2 da tarde", IntencaoDoComando.Marcar, "ana", null, "2026-12-12", "14:00")]
    [InlineData("marcar Ana 12/12 14:30 com Dr. Caio", IntencaoDoComando.Marcar, "ana", "caio", "2026-12-12", "14:30")]
    [InlineData("marcar ana 12/12/2026 9h", IntencaoDoComando.Marcar, "ana", null, "2026-12-12", "09:00")]
    [InlineData("marcar ana 05/01 9h", IntencaoDoComando.Marcar, "ana", null, "2027-01-05", "09:00")]
    [InlineData("marcar ana dia 2 15h", IntencaoDoComando.Marcar, "ana", null, "2027-01-02", "15:00")]
    [InlineData("marcar ana próxima terça 10 e meia", IntencaoDoComando.Marcar, "ana", null, "2026-12-08", "10:30")]
    [InlineData("marcar ana próxima quinta 9h", IntencaoDoComando.Marcar, "ana", null, "2026-12-10", "09:00")]
    [InlineData("marcar ana quinta que vem 9h", IntencaoDoComando.Marcar, "ana", null, "2026-12-10", "09:00")]
    [InlineData("marcar ana segunda feira 8h", IntencaoDoComando.Marcar, "ana", null, "2026-12-07", "08:00")]
    [InlineData("marcar ana sábado 8h", IntencaoDoComando.Marcar, "ana", null, "2026-12-05", "08:00")]
    [InlineData("marcar ana 15 de dezembro 11h", IntencaoDoComando.Marcar, "ana", null, "2026-12-15", "11:00")]
    [InlineData("marcar ana no dia 20 de janeiro às 9h", IntencaoDoComando.Marcar, "ana", null, "2027-01-20", "09:00")]
    // as horas
    [InlineData("marcar ana amanhã 8h30", IntencaoDoComando.Marcar, "ana", null, "2026-12-04", "08:30")]
    [InlineData("marcar ana amanhã às 10 e meia", IntencaoDoComando.Marcar, "ana", null, "2026-12-04", "10:30")]
    [InlineData("marcar ana amanhã às 10 e 15", IntencaoDoComando.Marcar, "ana", null, "2026-12-04", "10:15")]
    [InlineData("marcar ana amanhã meio-dia", IntencaoDoComando.Marcar, "ana", null, "2026-12-04", "12:00")]
    [InlineData("marcar ana amanhã 7 da noite", IntencaoDoComando.Marcar, "ana", null, "2026-12-04", "19:00")]
    [InlineData("marcar ana amanhã 10 e meia da manhã", IntencaoDoComando.Marcar, "ana", null, "2026-12-04", "10:30")]
    [InlineData("marcar ana amanhã 16 horas", IntencaoDoComando.Marcar, "ana", null, "2026-12-04", "16:00")]
    [InlineData("marcar ana hoje 16h", IntencaoDoComando.Marcar, "ana", null, "2026-12-03", "16:00")]
    // pontuação, caixa e acento
    [InlineData("Marcar ANA, amanhã às 8h30, com a Dra. Lívia!", IntencaoDoComando.Marcar, "ana", "livia", "2026-12-04", "08:30")]
    [InlineData("marcar Maria da Silva amanhã meio-dia com dra lia por favor", IntencaoDoComando.Marcar, "maria da silva", "lia", "2026-12-04", "12:00")]
    public void Entende_a_intencao_o_paciente_o_profissional_o_dia_e_a_hora(string frase, IntencaoDoComando intencao, string paciente, string? profissional, string dia, string hora)
    {
        var c = Ler(frase);
        (c.Intencao, c.Paciente, c.Profissional, c.Dia, c.Hora).Should().Be((intencao, paciente, profissional, D(dia), H(hora)), frase);
        c.Duvidas.Where(d => d.Campo is not CampoDoComando.Profissional).Should().BeEmpty(frase);
    }

    [Fact]
    public void Cada_campo_vem_com_o_trecho_da_frase_como_foi_digitado()
    {
        var c = Ler("marcar Ana Souza amanhã 14h com Dra. Lia");
        c.Trechos.Select(t => (t.Campo, t.Trecho, t.Entendido)).Should().Equal(
            (CampoDoComando.Paciente, "Ana Souza", "ana souza"),
            (CampoDoComando.Profissional, "Dra. Lia", "lia"),
            (CampoDoComando.Dia, "amanhã", "amanhã, 04/12"),
            (CampoDoComando.Hora, "14h", "14:00"));
        c.Duvidas.Should().BeEmpty();
        c.Frase.Should().Be("marcar Ana Souza amanhã 14h com Dra. Lia");

        var retorno = Ler("marca joão sexta às 9 retorno");
        retorno.Tipo.Should().Be(TipoDeAgendamento.Retorno);
        retorno.Trecho(CampoDoComando.Tipo)!.Trecho.Should().Be("retorno");
        retorno.Trecho(CampoDoComando.Hora)!.Trecho.Should().Be("às 9");
        retorno.Trecho(CampoDoComando.Dia)!.Entendido.Should().Be("amanhã, 04/12", "sexta é amanhã: o rótulo diz do jeito mais curto");
        retorno.Trecho(CampoDoComando.Paciente)!.Trecho.Should().Be("joão", "o trecho é o da frase, com acento");

        Ler("marcar Ana dia 12 às 2 da tarde").Trecho(CampoDoComando.Hora)!.Trecho.Should().Be("às 2 da tarde");
        Ler("marcar Ana dia 12 às 2 da tarde").Trecho(CampoDoComando.Dia)!.Entendido.Should().Be("sáb, 12/12");
        Ler("marcar ana dia 2 15h").Trecho(CampoDoComando.Dia)!.Entendido.Should().Be("sáb, 02/01/2027", "outro ano aparece inteiro");
    }

    [Fact]
    public void A_especialidade_solta_vai_a_parte_do_profissional()
    {
        var c = Ler("encaixe Maria hoje 16h dermatologia");
        (c.Profissional, c.Especialidade).Should().Be((null, "dermatologia"));
        c.Trecho(CampoDoComando.Especialidade)!.Trecho.Should().Be("dermatologia");
        c.Duvidas.Should().BeEmpty("a especialidade resolve o profissional no banco");

        Ler("marcar ana com dra lia amanhã 9h cardiologia").Should().BeEquivalentTo(new { Profissional = "lia", Especialidade = "cardiologia" });
    }

    [Theory]
    [InlineData("remarcar Ana para segunda 10:30", "ana", "2026-12-07", "10:30", null, null)]
    [InlineData("remarcar Ana de amanhã 14h para segunda 10h", "ana", "2026-12-07", "10:00", "2026-12-04", "14:00")]
    [InlineData("remarcar a consulta da Ana Souza das 14h de amanhã para segunda às 10", "ana souza", "2026-12-07", "10:00", "2026-12-04", "14:00")]
    [InlineData("remarcar ana amanhã para terça", "ana", "2026-12-08", null, "2026-12-04", null)]
    [InlineData("remarcar ana das 14h para 16h", "ana", null, "16:00", null, "14:00")]
    [InlineData("remarque o João para dia 10 9h", "joao", "2026-12-10", "09:00", null, null)]
    [InlineData("reagendar Ana dia 10 9h", "ana", "2026-12-10", "09:00", null, null)]
    [InlineData("mudar o horário da Ana para sexta 15h", "ana", "2026-12-04", "15:00", null, null)]
    public void Remarcar_separa_o_horario_de_antes_do_novo(string frase, string paciente, string? dia, string? hora, string? diaAntes, string? horaAntes)
    {
        var c = Ler(frase);
        (c.Intencao, c.Paciente).Should().Be((IntencaoDoComando.Remarcar, paciente), frase);
        (c.Dia, c.Hora, c.DiaDeAntes, c.HoraDeAntes).Should().Be((D(dia), H(hora), D(diaAntes), H(horaAntes)), frase);
    }

    [Theory]
    [InlineData("desmarcar consulta da Ana de amanhã", "ana", "2026-12-04", null)]
    [InlineData("desmarcar ana amanhã 14h", "ana", "2026-12-04", "14:00")]
    [InlineData("desmarca o Rui", "rui", null, null)]
    [InlineData("desmarque o retorno do joão", "joao", null, null)]
    [InlineData("cancelar a consulta da Maria da Silva amanhã", "maria da silva", "2026-12-04", null)]
    [InlineData("cancela o horário da Ana sexta", "ana", "2026-12-04", null)]
    public void Desmarcar_acha_o_horario_que_existe(string frase, string paciente, string? dia, string? hora)
    {
        var c = Ler(frase);
        (c.Intencao, c.Paciente, c.Dia, c.Hora).Should().Be((IntencaoDoComando.Desmarcar, paciente, D(dia), H(hora)), frase);
        c.Duvidas.Should().BeEmpty("desmarcar só precisa do paciente: o resto filtra");
    }

    [Theory]
    [InlineData("marcar ana 31/02 15h", CampoDoComando.Dia, "“31/02” não é uma data: confira o dia.")]
    [InlineData("marcar ana 10/13 9h", CampoDoComando.Dia, "“10/13” não é uma data: confira o dia.")]
    [InlineData("marcar ana ontem 15h", CampoDoComando.Dia, "“ontem” já passou (qua, 02/12): escolha outro dia.")]
    [InlineData("marcar ana 01/12/2026 15h", CampoDoComando.Dia, "“01/12/2026” já passou (ter, 01/12): escolha outro dia.")]
    [InlineData("marcar ana amanhã 25h", CampoDoComando.Hora, "“25h” não é uma hora: confira.")]
    [InlineData("marcar ana amanhã 14:75", CampoDoComando.Hora, "“14:75” não é uma hora: confira.")]
    [InlineData("marcar ana hoje 9h", CampoDoComando.Hora, "09:00 de hoje já passou: escolha outra hora.")]
    [InlineData("marcar ana quinta 9h", CampoDoComando.Dia, "Hoje já é quinta: escreva “hoje” ou “quinta que vem” (10/12).")]
    [InlineData("marcar ana amanhã às 2", CampoDoComando.Hora, "“às 2” entendido como 14:00: confira.")]
    [InlineData("marcar ana amanhã 14h e 15h", CampoDoComando.Hora, "Duas horas na frase (“14h” e “15h”): escolha no pop-out.")]
    [InlineData("marcar ana amanhã e sexta que vem 14h", CampoDoComando.Dia, "Dois dias na frase (“amanhã” e “sexta que vem”): escolha no pop-out.")]
    [InlineData("marcar ana amanhã de manhã", CampoDoComando.Hora, "Só o turno (manhã): escolha a hora.")]
    [InlineData("marcar ana amanhã à tarde", CampoDoComando.Hora, "Só o turno (tarde): escolha a hora.")]
    [InlineData("marcar 123 amanhã 14h", CampoDoComando.Paciente, "“123” não parece um nome: confira o paciente.")]
    [InlineData("marcar amanhã 14h com dra lia", CampoDoComando.Paciente, "Faltou o paciente. Por exemplo: “marcar Ana amanhã 14h”.")]
    [InlineData("marcar consulta", CampoDoComando.Paciente, "Faltou o paciente. Por exemplo: “marcar Ana amanhã 14h”.")]
    [InlineData("marcar ana com dra lia", CampoDoComando.Dia, "Faltou o dia: escolha no pop-out.")]
    [InlineData("marcar ana amanhã com dra lia", CampoDoComando.Hora, "Faltou a hora: escolha no pop-out.")]
    [InlineData("marcar ana amanhã 9h", CampoDoComando.Profissional, "Faltou o profissional: escolha no pop-out.")]
    [InlineData("remarcar ana", CampoDoComando.Dia, "Faltou para quando. Por exemplo: “remarcar Ana para segunda 10h”.")]
    [InlineData("desmarcar amanhã 14h", CampoDoComando.Paciente, "Faltou o paciente. Por exemplo: “desmarcar Ana de amanhã”.")]
    [InlineData("encaixe hoje 16h", CampoDoComando.Paciente, "Faltou o paciente. Por exemplo: “encaixe Ana hoje 16h”.")]
    public void O_que_falta_ou_nao_se_entende_fica_em_branco_com_a_frase_do_que_fazer(string frase, CampoDoComando campo, string duvida)
    {
        var c = Ler(frase);
        c.Duvidas.Where(d => d.Campo == campo).Select(d => d.Frase).Should().Contain(duvida, frase);
        if (campo == CampoDoComando.Dia && !duvida.StartsWith("Faltou", StringComparison.Ordinal)) c.Dia.Should().BeNull("data que não existe ou já passou nunca vira palpite");
        if (duvida.Contains("não é uma hora", StringComparison.Ordinal) || duvida.Contains("já passou: escolha outra hora", StringComparison.Ordinal) || duvida.StartsWith("Duas", StringComparison.Ordinal))
            c.Hora.Should().BeNull(frase);
    }

    [Fact]
    public void A_hora_de_madrugada_vira_a_da_tarde_mas_fica_dito_para_conferir()
    {
        var c = Ler("marcar ana amanhã às 2");
        c.Hora.Should().Be(new TimeOnly(14, 0), "a clínica não atende às 2 da manhã");
        c.EmDuvida(CampoDoComando.Hora).Should().BeTrue("a conta fica dita, para a pessoa conferir");
        Ler("marcar ana amanhã 2 da tarde").EmDuvida(CampoDoComando.Hora).Should().BeFalse("“da tarde” já diz");
        Ler("marcar ana amanhã 7h").Hora.Should().Be(new TimeOnly(7, 0), "7h é de manhã: a clínica abre cedo");
    }

    [Fact]
    public void Desmarcar_hoje_nao_reclama_da_hora_que_ja_passou()
    {
        // O desmarcar de hoje cedo segue para o pop-out de sempre, que diz o que pode (o serviço é quem recusa).
        Ler("desmarcar ana hoje 9h").Should().BeEquivalentTo(new { Dia = (DateOnly?)Hoje, Hora = (TimeOnly?)new TimeOnly(9, 0) });
    }

    [Theory]
    [InlineData("marcar")]
    [InlineData("agendar")]
    [InlineData("desmarcar   ")]
    [InlineData("agenda da dra lia")]
    [InlineData("agenda de amanhã")]
    [InlineData("cancelar nota")]
    [InlineData("cancelar")]
    [InlineData("marcação de consultas")]
    [InlineData("marcados hoje")]
    [InlineData("quanto recebi hoje")]
    [InlineData("horários livres da dra lia amanhã")]
    [InlineData("mudar senha")]
    [InlineData("encaixes")]
    [InlineData("ana souza")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void O_que_nao_e_comando_da_agenda_fica_para_a_busca_normal(string? frase)
    {
        InterpretadorDoComandoDaAgenda.EhComando(frase).Should().BeFalse(frase);
        InterpretadorDoComandoDaAgenda.Interpretar(frase, Hoje, Agora).Should().BeNull($"“{frase}” não é comando da agenda");
    }

    [Theory]
    [InlineData("marcar ana amanhã 14h")]
    [InlineData("remarcar ana para segunda")]
    [InlineData("desmarcar consulta da ana")]
    [InlineData("encaixe maria hoje 16h")]
    public void Frase_da_agenda_nao_e_mais_do_Pergunte(string frase)
    {
        InterpretadorDoComandoDaAgenda.EhComando(frase).Should().BeTrue();
        InterpretadorDePerguntas.Interpretar(frase, Hoje).Should().BeNull("uma porta por frase: a agenda responde, o Pergunte não");
    }

    [Fact]
    public void O_texto_normalizado_tem_o_mesmo_tamanho_da_frase()
    {
        const string frase = "Marcar JOÃO, às 9h — Dra. Lívia!";
        InterpretadorDoComandoDaAgenda.Normalizar(frase).Should().HaveLength(frase.Length).And.Be("marcar joao  as 9h   dra  livia ");
    }

    [Fact]
    public void Os_rotulos_de_dia_e_hora_sao_os_da_tela()
    {
        InterpretadorDoComandoDaAgenda.Quando(Hoje, new TimeOnly(16, 0), Hoje).Should().Be("hoje, 03/12, às 16:00");
        InterpretadorDoComandoDaAgenda.Quando(Hoje.AddDays(1), null, Hoje).Should().Be("amanhã, 04/12");
        InterpretadorDoComandoDaAgenda.Quando(null, new TimeOnly(9, 30), Hoje).Should().Be("às 09:30");
        InterpretadorDoComandoDaAgenda.Quando(null, null, Hoje).Should().BeNull();
        InterpretadorDoComandoDaAgenda.RotuloDoDia(new DateOnly(2026, 12, 8), Hoje).Should().Be("ter, 08/12");
    }

    [Theory]
    [InlineData("Dermatologia", "dermatologia", true)]
    [InlineData("Dermatologia", "dermato", true)]
    [InlineData("Dermatologia", "dermatologista", true)]
    [InlineData("Cardiologia", "cardio", true)]
    [InlineData("Pediatria", "pediatra", true)]
    [InlineData("Clínica geral", "clinica", true)]
    [InlineData("Psicologia", "psiquiatria", false)]
    [InlineData("Dermatologia", "lia", false)]
    [InlineData("Ginecologia", "derma", false)]
    public void A_especialidade_casa_pelo_comeco_da_palavra(string cadastrada, string digitada, bool casa) =>
        ServicoDoComandoDaAgenda.MesmaEspecialidade(cadastrada, digitada).Should().Be(casa, $"{cadastrada} × {digitada}");
}
