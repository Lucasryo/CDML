using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A lista de Pacientes paginada na consulta (docs/decisoes/listas-e-paginacao.md), num PostgreSQL de verdade e com dados
/// fictícios: a página traz só as 10 linhas dela, o total e os números contam tudo o que a busca acha (não só a página),
/// a ordem é estável entre as páginas e a aba "Ficha incompleta" é filtro da consulta. Hoje é quinta, 12/11/2026.
/// </summary>
public class PacientesPaginadosNoBancoTests
{
    private static readonly string[] DaRecepcao =
        [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda];

    private static DadosDoPaciente Paciente(string nome) =>
        new(nome, null, new DateOnly(1980, 3, 14), null, SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null,
            null, null, null, null, null, false);

    [FatoComBanco]
    public async Task A_pagina_traz_10_linhas_e_os_numeros_contam_tudo_o_que_a_busca_acha()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Paginas", "CRM", "765432", "SP", "225125", "Clínica geral"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var pacientes = a.Servico<IServicoDePacientes>();

        // 23 fichas completas, 2 pré-cadastros (ficha incompleta) e uma pessoa fora da busca "Exemplo Pagina".
        var ids = new List<Guid>();
        for (var i = 1; i <= 23; i++)
        {
            var r = await pacientes.CadastrarAsync(Paciente($"Exemplo Pagina {i:00}"));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            ids.Add(r.Valor);
        }

        for (var i = 24; i <= 25; i++)
        {
            (await pacientes.PreCadastrarAsync(new DadosDoPreCadastro($"Exemplo Pagina {i:00}", new DateOnly(1990, 1, i - 20), "(11) 90000-0003"))).Sucesso.Should().BeTrue();
        }

        (await pacientes.CadastrarAsync(Paciente("Outra Pessoa Ficticia"))).Sucesso.Should().BeTrue();

        // Um horário marcado amanhã para a 05: conta em "com horário marcado".
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), new TimeOnly(12, 0), new TimeOnly(13, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(ids[4], prof.Valor, new DateOnly(2026, 11, 13), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);

        var p1 = await pacientes.ListarAsync(new PedidoDaListaDePacientes("Exemplo Pagina", Pagina: 1, TamanhoDaPagina: 10));
        p1.Pagina.Itens.Should().HaveCount(10);
        (p1.Pagina.Total, p1.Achados, p1.FichasIncompletas, p1.ComHorarioMarcado).Should().Be((25, 25, 2, 1), "os números são de tudo o que a busca acha, não da página");
        p1.Pagina.Itens.Select(p => p.Nome).Should().BeInAscendingOrder(StringComparer.Ordinal, "com busca, pelo nome");
        p1.Pagina.Itens[0].Nome.Should().Be("Exemplo Pagina 01");

        var p3 = await pacientes.ListarAsync(new PedidoDaListaDePacientes("Exemplo Pagina", Pagina: 3, TamanhoDaPagina: 10));
        p3.Pagina.Itens.Select(p => p.Nome).Should().Equal("Exemplo Pagina 21", "Exemplo Pagina 22", "Exemplo Pagina 23", "Exemplo Pagina 24", "Exemplo Pagina 25");
        p3.Pagina.NumeroDaPagina.Should().Be(3);

        var todas = new List<Guid>();
        for (var n = 1; n <= 3; n++) todas.AddRange((await pacientes.ListarAsync(new PedidoDaListaDePacientes("Exemplo Pagina", Pagina: n))).Pagina.Itens.Select(p => p.PacienteId));
        todas.Should().OnlyHaveUniqueItems("ninguém aparece em duas páginas").And.HaveCount(25, "nem some entre elas");

        var alem = await pacientes.ListarAsync(new PedidoDaListaDePacientes("Exemplo Pagina", Pagina: 9));
        alem.Pagina.NumeroDaPagina.Should().Be(3, "página além da última vira a última");

        var incompletas = await pacientes.ListarAsync(new PedidoDaListaDePacientes("Exemplo Pagina", SoFichaIncompleta: true));
        incompletas.Pagina.Itens.Select(p => p.Nome).Should().Equal("Exemplo Pagina 24", "Exemplo Pagina 25");
        incompletas.Pagina.Total.Should().Be(2);
        incompletas.Achados.Should().Be(25, "a aba Todos continua contando todos");

        var semBusca = await pacientes.ListarAsync(new PedidoDaListaDePacientes(null));
        semBusca.Pagina.Total.Should().Be(26, "sem busca, o cadastro inteiro (não só os últimos)");
        semBusca.Pagina.Itens.Should().HaveCount(10);
        (await pacientes.ListarAsync(new PedidoDaListaDePacientes("pagina 05"))).Pagina.Itens.Single().ProximoAgendamento.Should().Be(new DateOnly(2026, 11, 13));
    }
}
