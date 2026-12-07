using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v117 (TOP 5, item 2): o relatório "Descontos e ajustes" num PostgreSQL de verdade (dados fictícios). Um desconto dado no
/// balcão aparece com quem deu, quanto, para quem e o motivo; o recurso desligado tira o relatório da lista e do pedido direto.
/// </summary>
public class DescontosEAjustesNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task O_desconto_do_balcao_aparece_com_quem_deu_quanto_e_o_motivo_e_o_recurso_desligado_tira_o_relatorio()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Desconto", "CRM", "654334", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, CDML.Dominio.Acesso.PermissoesDoAcesso.ConfigurarRecursos,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao, PermissoesDaRecepcao.DarDesconto]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        await HorarioDaClinicaDeTeste.DefinirAsync(a, HorarioDaClinicaDeTeste.SegASex, 8, 17);
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Desconto", null, new DateOnly(1979, 2, 3),
            RecepcaoNoBancoTests.Cpf("518237465"), SexoDoPaciente.Feminino, "(11) 90000-0005", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        a.Relogio.Hoje = Hoje.AddDays(-2);
        var pago = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        a.Relogio.Hoje = Hoje;
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(pago, new ConferenciaDaChegada("(11) 90000-0005", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        const string motivo = "Paciente da casa (fictício)";
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(pago, null, 50m, motivo, [new ParteInformada(FormaNoBalcao.Pix, 300m)], true, Guid.NewGuid()))).Sucesso.Should().BeTrue();

        var central = a.Servico<ICentralDeRelatorios>();
        (await central.OpcoesAsync()).Disponiveis.Should().Contain(TipoDeRelatorio.DescontosEAjustes);
        var r = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.DescontosEAjustes, new DateOnly(2026, 11, 1), Hoje));

        r.Titulo.Should().Be("Descontos e ajustes");
        r.Numeros.Single(n => n.Rotulo == "Descontos dados").Valor.Should().Be(50m);
        r.Numeros.Single(n => n.Rotulo == "Fora da tabela").Valor.Should().Be(0m, "cobrou o preço da tabela");
        var pessoa = r.Tabelas.Single(t => t.Titulo == "Por pessoa").Linhas.Should().ContainSingle().Subject;
        pessoa[0].Should().Be("Renata Gestora");
        (pessoa[1], pessoa[2]).Should().Be((1, 50m));
        var linha = r.Tabelas.Single(t => t.Titulo == "Um a um").Linhas.Should().ContainSingle().Subject;
        linha.Should().Equal(Hoje, "Desconto", "Paciente Exemplo Desconto", linha[3], 350m, 300m, -50m, "Renata Gestora", motivo);
        FormatoDoRelatorio.Csv(r).Should().Contain(motivo, "o motivo sai no CSV e no A4");

        // Desligado em Configuração › Recursos: some da lista e o pedido direto é recusado.
        (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDaQualidade.DescontosEAjustes, EscopoDoRecurso.Ambiente, "Production", false, "Teste"))).Sucesso.Should().BeTrue();
        var depois = a.Servico<ICentralDeRelatorios>();
        (await depois.OpcoesAsync()).Disponiveis.Should().NotContain(TipoDeRelatorio.DescontosEAjustes);
        var direto = () => depois.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.DescontosEAjustes, new DateOnly(2026, 11, 1), Hoje));
        await direto.Should().ThrowAsync<UnauthorizedAccessException>();
    }
}
