using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v95.1 (dono, 29/11/2026: "a opção de remover e excluir preços e serviços"). Serviço nunca usado: Excluir apaga (com os preços);
/// usado: não exclui, só Remover (desativa; o histórico e o agendamento ficam). Preço nunca cobrado: excluído; cobrado: vale até ontem
/// e fica no histórico. PostgreSQL de verdade, dados fictícios. Hoje é quinta, 19/11/2026.
/// </summary>
public class RemoverServicosEPrecosNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);

    private static readonly string[] Gestora =
    [
        .. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDasEspecialidades.Configurar,
        PermissoesDoFaturamento.Configurar, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
        PermissoesDaRecepcao.ConfigurarAgenda,
    ];

    private sealed record Cenario(AmbienteComBanco A, IServicosEPrecos S, ChaveDoServico Livre, ChaveDoServico Usado, Guid Agendamento);

    /// <summary>Dois serviços com preço desde 30 dias atrás; um deles com um agendamento (o "usado").</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Renata Gestora", Gestora);
        var s = a.Servico<IServicosEPrecos>();
        async Task<ChaveDoServico> Criar(string nome, decimal valor)
        {
            var r = await s.CriarAsync(new NovoServico(TipoDeServico.Consulta, nome, 30, []));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            (await s.DefinirPrecoAsync(new DefinicaoDePreco(r.Valor!, null, valor, Hoje.AddDays(-30)))).Sucesso.Should().BeTrue();
            return r.Valor!;
        }

        var livre = await Criar("Consulta fictícia nunca usada", 141m);
        var usado = await Criar("Consulta fictícia já usada", 152m);

        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Remoção", "CRM", "654421", "SP", "225125"))).Valor;
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Remoção", null, new DateOnly(1983, 6, 7),
            RecepcaoNoBancoTests.Cpf("518237499"), SexoDoPaciente.Feminino, "(11) 90000-0031", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje.AddDays(6), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null,
            TipoDeAtendimentoId: usado.Id));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        return new Cenario(a, s, livre, usado, marcado.Valor!.AgendamentoId);
    }

    private static async Task<ServicoNaLista> LinhaAsync(Cenario c, string nome, bool soInativos = false) =>
        (await c.S.ListarAsync(new FiltroDoCatalogo(nome, SoInativos: soInativos))).Linhas.Single(l => l.Nome == nome);

    [FatoComBanco]
    public async Task Usado_nao_exclui_so_remove_e_o_nunca_usado_exclui_com_os_precos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        // A lista diz qual é qual (o menu mostra Excluir ou Remover).
        (await LinhaAsync(c, "Consulta fictícia nunca usada")).Usado.Should().BeFalse();
        (await LinhaAsync(c, "Consulta fictícia já usada")).Usado.Should().BeTrue();
        (await c.S.UsoAsync(c.Usado))!.Agendamentos.Should().Be(1);

        // Prova negativa: o usado não se exclui, e nada muda.
        var recusa = await c.S.ExcluirAsync(c.Usado);
        recusa.Sucesso.Should().BeFalse();
        recusa.Mensagem.Should().Contain("1 agendamento").And.Contain("Remover");
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().SingleAsync(t => t.Id == c.Usado.Id)).Ativo.Should().BeTrue();
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.TipoDeAtendimentoId == c.Usado.Id)).Should().Be(1);

        // Remover: desativa; sai da lista de ativos, aparece em Desativados; o agendamento continua com ele.
        (await c.S.DesativarAsync(c.Usado)).Sucesso.Should().BeTrue();
        (await c.S.ListarAsync(new FiltroDoCatalogo("Consulta fictícia já usada"))).Linhas.Should().BeEmpty();
        (await LinhaAsync(c, "Consulta fictícia já usada", soInativos: true)).Ativo.Should().BeFalse();
        (await c.S.ListarAsync(new FiltroDoCatalogo("Consulta fictícia nunca usada", SoInativos: true))).Linhas.Should().BeEmpty("Desativados mostra só os removidos");
        (await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == c.Agendamento)).TipoDeAtendimentoId.Should().Be(c.Usado.Id);
        (await c.S.ReativarAsync(c.Usado)).Sucesso.Should().BeTrue();

        // O nunca usado: Excluir apaga o tipo e o preço dele, com trilha.
        (await c.S.ExcluirAsync(c.Livre)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().AnyAsync(t => t.Id == c.Livre.Id)).Should().BeFalse();
        (await a.Banco().Set<PrecoDoParticular>().AnyAsync(p => p.TipoDeAtendimentoId == c.Livre.Id)).Should().BeFalse();
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(r => r.Acao == "agenda.tipo-excluido")).Resumo.Should().Contain("Consulta fictícia nunca usada");
        (await c.S.UsoAsync(c.Livre)).Should().BeNull("não existe mais");
    }

    [FatoComBanco]
    public async Task Preco_cobrado_para_de_valer_ontem_e_fica_o_nunca_cobrado_e_excluido()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var cobrado = await a.Banco().Set<PrecoDoParticular>().SingleAsync(p => p.TipoDeAtendimentoId == c.Usado.Id);
        var livre = await a.Banco().Set<PrecoDoParticular>().SingleAsync(p => p.TipoDeAtendimentoId == c.Livre.Id);
        (await LinhaAsync(c, "Consulta fictícia já usada")).Celula(null)!.PrecoId.Should().Be(cobrado.Id, "a célula leva o preço que vai remover");

        // O preço com agendamento na vigência: não se apaga; vale até ontem e fica no histórico.
        var r = await c.S.RemoverPrecoAsync(cobrado.Id);
        (r.Sucesso, r.Valor).Should().Be((true, false));
        var depois = await a.Banco().Set<PrecoDoParticular>().AsNoTracking().SingleAsync(p => p.Id == cobrado.Id);
        (depois.VigenteAte, depois.Valor).Should().Be(((DateOnly?)Hoje.AddDays(-1), 152m));
        (await LinhaAsync(c, "Consulta fictícia já usada")).Celula(null)!.Valor.Should().BeNull("sai da tabela");
        (await c.S.AbrirAsync(c.Usado))!.Historico.Should().ContainSingle(h => h.PrecoId == cobrado.Id);
        (await c.S.RemoverPrecoAsync(cobrado.Id)).Sucesso.Should().BeFalse("já não vale: está no histórico");

        // O nunca cobrado: excluído de verdade, com trilha.
        var r2 = await c.S.RemoverPrecoAsync(livre.Id);
        (r2.Sucesso, r2.Valor).Should().Be((true, true));
        (await a.Banco().Set<PrecoDoParticular>().AnyAsync(p => p.Id == livre.Id)).Should().BeFalse();
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "particular.preco-excluido")).Should().Be(1);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "particular.preco-encerrado" && x.EntidadeId == cobrado.Id)).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_nao_exclui_nem_remove_preco_e_o_pacote_nunca_vendido_exclui()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pacote = await c.S.CriarAsync(new NovoServico(TipoDeServico.Pacote, "Pacote fictício de 4 sessões", 30, [new PrecoInicial(null, 333m)], Sessoes: 4));
        pacote.Sucesso.Should().BeTrue(pacote.Mensagem);
        var preco = await a.Banco().Set<PrecoDoParticular>().SingleAsync(p => p.TipoDeAtendimentoId == c.Livre.Id);

        // A recepção não exclui serviço nem remove preço: nada muda.
        a.Usuario.Entrar("Lia Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.Agendar]);
        (await c.S.ExcluirAsync(c.Livre)).Sucesso.Should().BeFalse();
        (await c.S.RemoverPrecoAsync(preco.Id)).Sucesso.Should().BeFalse();
        (await c.S.ExcluirAsync(pacote.Valor!)).Sucesso.Should().BeFalse();
        (await a.Banco().Set<TipoDeAtendimentoDaAgenda>().AnyAsync(t => t.Id == c.Livre.Id)).Should().BeTrue();
        (await a.Banco().Set<PrecoDoParticular>().AnyAsync(p => p.Id == preco.Id)).Should().BeTrue();

        // A gestora exclui o pacote nunca vendido; a linha geral nunca se exclui.
        a.Usuario.Entrar("Renata Gestora", Gestora);
        (await c.S.ExcluirAsync(pacote.Valor!)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<PacoteDoCatalogo>().AnyAsync(p => p.Id == pacote.Valor!.Id)).Should().BeFalse();
        (await c.S.ExcluirAsync(ChaveDoServico.Geral(TipoDeAgendamento.Consulta))).Sucesso.Should().BeFalse();
    }
}
