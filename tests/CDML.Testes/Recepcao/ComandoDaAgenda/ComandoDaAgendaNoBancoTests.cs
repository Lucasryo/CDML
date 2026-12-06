using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.ComandoDaAgenda;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao.ComandoDaAgenda;

/// <summary>
/// Agenda por comando escrito sobre o motor e um PostgreSQL de verdade (dados fictícios; o cenário do balcão: quinta, 12/11/2026, 10h).
/// O paciente sai da busca de sempre, o profissional pelo nome ou pela especialidade, o livre pelos livres do Agendar e, no remarcar
/// e no desmarcar, o horário que o paciente tem marcado. Nada é gravado: o resultado só preenche o pop-out de sempre.
/// </summary>
public class ComandoDaAgendaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Amanha = Hoje.AddDays(1);
    private static readonly DateOnly Segunda = new(2026, 11, 16);

    internal sealed record Mais(Guid Bruna, Guid BrunaLopes, Guid Caio, Guid MarcadoAmanha);

    internal static async Task<(BalcaoNoBancoTests.Cenario C, Mais M)> CenarioAsync()
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        var a = c.A;
        var pacientes = a.Servico<IServicoDePacientes>();
        async Task<Guid> PacienteAsync(string nome, DateOnly nascimento, string cpf, string telefone) =>
            (await pacientes.CadastrarAsync(new DadosDoPaciente(nome, null, nascimento, RecepcaoNoBancoTests.Cpf(cpf), SexoDoPaciente.Feminino, telefone,
                null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var bruna = await PacienteAsync("Bruna Teles Fictícia", new DateOnly(1975, 6, 2), "302918475", "(11) 90000-0002");
        var brunaLopes = await PacienteAsync("Bruna Lopes Fictícia", new DateOnly(1990, 1, 9), "302918476", "(11) 90000-0003");
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(bruna, c.Profissional, Amanha, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);

        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes);
        var caio = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dr. Caio Pele Fictício", "CRM", "654324", "SP", "225135", "Dermatologia"))).Valor;
        a.Usuario.Entrar("Joana Recepção", BalcaoNoBancoTests.DaRecepcao);
        return (c, new Mais(bruna, brunaLopes, caio, marcado.Valor!.AgendamentoId));
    }

    private static Task<ComandoResolvido?> ResolverAsync(AmbienteComBanco a, string frase) => a.Servico<IServicoDoComandoDaAgenda>().ResolverAsync(frase);

    private static Task<int> AgendamentosAsync(AmbienteComBanco a) => a.Banco().Set<Agendamento>().AsNoTracking().CountAsync();

    [FatoComBanco]
    public async Task Marcar_resolve_paciente_profissional_e_o_livre_e_nada_e_gravado()
    {
        var (c, m) = await CenarioAsync();
        await using var a = c.A;
        var antes = await AgendamentosAsync(a);

        var r = (await ResolverAsync(a, "marcar Bruna Teles amanhã 14h com Dra. Exemplo"))!;
        r.Intencao.Should().Be(IntencaoDoComando.Marcar);
        r.Entendido.Should().Equal("Marcar", "Bruna Teles Fictícia", "amanhã, 13/11, às 14:00", "Dra. Exemplo Balcão");
        var o = r.Opcoes.Should().ContainSingle().Subject;
        o.Rotulo.Should().Be("Marcar Bruna Teles Fictícia · amanhã, 13/11, às 14:00 · Dra. Exemplo Balcão");
        o.Apoio.Should().Be("nasc. 02/06/1975");
        o.Preenchimento.Should().BeEquivalentTo(new { PacienteId = (Guid?)m.Bruna, ProfissionalId = (Guid?)c.Profissional, Dia = (DateOnly?)Amanha, Hora = (TimeOnly?)new TimeOnly(14, 0), Retorno = false });
        o.Preenchimento.Conferir.Select(x => (x.Texto, x.Apoio, x.Ok)).Should().Equal(
            ("Paciente: Bruna Teles Fictícia", "de “Bruna Teles”", true),
            ("Profissional: Dra. Exemplo Balcão", "de “Dra. Exemplo”", true),
            ("Quando: amanhã, 13/11, às 14:00", "de “amanhã 14h”", true));
        r.Problemas.Should().BeEmpty();

        // A hora ocupada (amanhã às 9h já é da Bruna) vai dita, com os livres de depois: os mesmos do Agendar.
        var livres = (await a.Servico<IConsultasDaAgenda>().LivresDoDiaAsync(c.Profissional, Amanha)).Horarios;
        var ocupado = (await ResolverAsync(a, "marcar paciente exemplo amanhã 9h com dra exemplo"))!.Opcoes.Single();
        var depoisDas9 = string.Join(" · ", livres.Where(h => h > new TimeOnly(9, 0)).Take(3).Select(h => h.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
        ocupado.Ocupado.Should().Be($"09:00 ocupado · livres depois: {depoisDas9}", "a hora ocupada é aviso em texto, com a saída ao lado");
        ocupado.Apoio.Should().NotContain("ocupado", "o apoio cinza fica com o nascimento");
        ocupado.Preenchimento.Hora.Should().Be(new TimeOnly(9, 0), "a hora fica: o pop-out diz que não cabe e oferece os livres");
        ocupado.Preenchimento.Conferir.Should().ContainEquivalentOf(new ConferenciaDoComando("09:00 não está livre com Dra. Exemplo Balcão",
            $"livres depois: {string.Join(" · ", livres.Where(h => h > new TimeOnly(9, 0)).Take(3).Select(h => h.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)))}", false));

        // Encaixe não confere o livre; o retorno vai como retorno; a especialidade acha o profissional.
        var encaixe = (await ResolverAsync(a, "encaixe paciente exemplo amanhã 9h dermatologia"))!;
        encaixe.Opcoes.Single().Should().BeEquivalentTo(new { Apoio = "nasc. 14/03/1980", Preenchimento = new { Intencao = IntencaoDoComando.Encaixar, ProfissionalId = (Guid?)m.Caio } });
        encaixe.Opcoes.Single().Preenchimento.Conferir.Should().Contain(new ConferenciaDoComando("Profissional: Dr. Caio Pele Fictício", "pela especialidade “dermatologia”"));
        (await ResolverAsync(a, "marcar retorno da bruna teles segunda 10h com dra exemplo"))!.Opcoes.Single().Preenchimento.Retorno.Should().BeTrue();

        (await AgendamentosAsync(a)).Should().Be(antes, "o comando só lê: quem marca é o pop-out, com a pessoa conferindo");
    }

    [FatoComBanco]
    public async Task Paciente_com_varios_iguais_a_pessoa_escolhe_e_sem_cadastro_vai_o_nome_para_o_pre_cadastro()
    {
        var (c, m) = await CenarioAsync();
        await using var a = c.A;

        var varios = (await ResolverAsync(a, "marcar bruna amanhã 15h com dra exemplo"))!;
        varios.Entendido[1].Should().Be("“bruna”");
        varios.Opcoes.Select(o => (o.Rotulo, o.Apoio, o.Preenchimento.PacienteId)).Should().BeEquivalentTo(new[]
        {
            // Entre homônimos, o que separa um do outro: o nascimento e o telefone (como na busca do Ctrl K).
            ("Marcar Bruna Teles Fictícia · amanhã, 13/11, às 15:00 · Dra. Exemplo Balcão", "nasc. 02/06/1975 · (11) 90000-0002", (Guid?)m.Bruna),
            ("Marcar Bruna Lopes Fictícia · amanhã, 13/11, às 15:00 · Dra. Exemplo Balcão", "nasc. 09/01/1990 · (11) 90000-0003", (Guid?)m.BrunaLopes),
        });

        var nenhum = (await ResolverAsync(a, "marcar Fulana Inexistente amanhã 15h"))!;
        var o = nenhum.Opcoes.Should().ContainSingle().Subject;
        (o.Rotulo, o.Apoio).Should().Be(("Marcar “Fulana Inexistente” · amanhã, 13/11, às 15:00", "sem cadastro: pré-cadastro rápido"));
        (o.Preenchimento.PacienteId, o.Preenchimento.BuscaDoPaciente).Should().Be((null, "Fulana Inexistente"));
        o.Preenchimento.Conferir.Should().Contain(new ConferenciaDoComando("Sem cadastro com “Fulana Inexistente”", "confira a grafia ou faça o pré-cadastro rápido", false))
            .And.Contain(new ConferenciaDoComando("Profissional em branco", "escolha no pop-out", false), "o que o sistema não sabe fica em branco e marcado");
        nenhum.Problemas.Should().Equal("Em branco, para escolher no pop-out: profissional.");

        var semProfissional = (await ResolverAsync(a, "marcar bruna teles amanhã com dr ninguém"))!;
        semProfissional.Opcoes.Single().Preenchimento.ProfissionalId.Should().BeNull();
        semProfissional.Opcoes.Single().Preenchimento.Conferir.Should().Contain(new ConferenciaDoComando("Profissional em branco: ninguém com “dr ninguém”", "escolha no pop-out", false));
        semProfissional.Problemas.Should().Equal("Em branco, para escolher no pop-out: hora, profissional.");
    }

    [FatoComBanco]
    public async Task Remarcar_e_desmarcar_acham_o_horario_marcado_do_paciente()
    {
        var (c, m) = await CenarioAsync();
        await using var a = c.A;

        var remarcar = (await ResolverAsync(a, "remarcar Bruna Teles para segunda 10h"))!;
        var o = remarcar.Opcoes.Should().ContainSingle().Subject;
        o.Rotulo.Should().Be("Remarcar Bruna Teles Fictícia · amanhã, 13/11, às 09:00 → seg, 16/11, às 10:00");
        o.Preenchimento.Should().BeEquivalentTo(new { AgendamentoId = (Guid?)m.MarcadoAmanha, DiaDoAgendamento = (DateOnly?)Amanha, Dia = (DateOnly?)Segunda, Hora = (TimeOnly?)new TimeOnly(10, 0) });
        o.Preenchimento.Conferir[0].Should().Be(new ConferenciaDoComando("Bruna Teles Fictícia · amanhã, 13/11, às 09:00 · Dra. Exemplo Balcão", "o horário marcado de “Bruna Teles”"));

        var desmarcar = (await ResolverAsync(a, "desmarcar consulta da bruna de amanhã"))!;
        desmarcar.Opcoes.Single().Should().BeEquivalentTo(new
        {
            Rotulo = "Desmarcar Bruna Teles Fictícia · amanhã, 13/11, às 09:00 · Dra. Exemplo Balcão",
            Preenchimento = new { Intencao = IntencaoDoComando.Desmarcar, AgendamentoId = (Guid?)m.MarcadoAmanha, DiaDoAgendamento = (DateOnly?)Amanha },
        });
        desmarcar.Entendido.Should().Equal("Desmarcar", "Bruna Teles Fictícia", "amanhã, 13/11");

        // Sem horário no dia pedido, nem no cadastro: nada para escolher e a frase diz por quê.
        var outroDia = (await ResolverAsync(a, "desmarcar bruna teles segunda"))!;
        outroDia.Opcoes.Should().BeEmpty();
        outroDia.Problemas[0].Should().Be("Nenhum horário marcado de “bruna teles” seg, 16/11 de hoje em diante.");
        (await ResolverAsync(a, "desmarcar fulana inexistente"))!.Problemas[0].Should().Be("Ninguém com “fulana inexistente” no cadastro: confira a grafia.");

        // O de hoje que já chegou (às 11h, chegada registrada) não é mais "marcado".
        (await ResolverAsync(a, "desmarcar paciente exemplo hoje"))!.Opcoes.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_de_marcar_o_comando_nao_responde()
    {
        var (c, _) = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Dra. Exemplo", [PermissoesDoConsultorio.Atender, PermissoesDaRecepcao.Ver]);
        (await ResolverAsync(a, "marcar bruna teles amanhã 14h")).Should().BeNull("a permissão é a do próprio ato: marcar");
        (await ResolverAsync(a, "desmarcar bruna teles")).Should().BeNull();
        a.Usuario.Entrar("Joana Recepção", BalcaoNoBancoTests.DaRecepcao);
        (await ResolverAsync(a, "quanto recebi hoje")).Should().BeNull("não é comando da agenda");
    }
}
