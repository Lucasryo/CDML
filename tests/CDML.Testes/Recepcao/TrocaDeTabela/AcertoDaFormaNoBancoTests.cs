using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114 (dono, 05/12/2026: "a troca de atendimento/correção passa a valer a qualquer instante… correção de valor sem trava de contas
/// e afins"): o dinheiro da troca de forma, no cenário da cliente. A assistência sem ANS é o convênio principal; quem faz é a
/// Recepção, com as permissões com que o perfil nasce na produção; o atendimento já chegou, começou ou foi pago, e a conta teve
/// ajuste manual. O teste faz o papel do serviço da Recepção: troca a forma no agendamento, chama o acerto e salva, num ato só.
/// PostgreSQL de verdade, dados fictícios. Consulta: R$ 280 no particular, R$ 173 na assistência, R$ 320 no cartão caro.
/// </summary>
public class AcertoDaFormaNoBancoTests
{
    internal static readonly DateOnly Hoje = new(2026, 11, 18);
    internal const string Motivo = "Marcado na forma errada no balcão";

    internal sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Assistencia, Guid Caro, Guid SemPreco, Guid Operadora, Guid Categoria);

    internal static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        ComoGestora(a);
        var categoria = await a.CategoriaAsync("1.01");
        var convenios = a.Servico<IServicoDeConvenios>();
        async Task<Guid> ConvenioAsync(string nome, string registro)
        {
            var r = await convenios.CriarComCadastroAsync(nome, null, new DadosDoConvenioDeFaturamento(Guid.Empty, registro, categoria, EhOperadoraAns: registro.Length > 0));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var assistencia = await ConvenioAsync("Assistência Fictícia Delta", "");
        var caro = await ConvenioAsync("Cartão Fictício Caro", "");
        var semPreco = await ConvenioAsync("Cartão Fictício Sem Preço", "");
        var operadora = await ConvenioAsync("Operadora Fictícia Delta", "654391");
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        var de = new DateOnly(2026, 1, 1);
        foreach (var p in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, de),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (assistência)", 173m, de, null, null, assistencia),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (cartão caro)", 320m, de, null, null, caro),
                 })
        {
            (await tabela.IncluirPrecoAsync(p)).Sucesso.Should().BeTrue();
        }

        (await tabela.DefinirContasAsync(banco, banco, categoria)).Sucesso.Should().BeTrue();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Delta", "CRM", "654412", "SP", "225125"))).Valor;
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Delta", null, new DateOnly(1981, 4, 7),
            RecepcaoNoBancoTests.Cpf("518237482"), SexoDoPaciente.Feminino, "(11) 90000-0082", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        ComoRecepcao(a);
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        return new Cenario(a, prof, paciente, assistencia, caro, semPreco, operadora, categoria);
    }

    internal static void ComoGestora(AmbienteComBanco a) => a.Usuario.Entrar("Renata Gestora",
        [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar, PermissoesDaRecepcao.Ver,
            PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.RegistrarChegada]);

    /// <summary>O perfil Recepção como nasce na produção: as permissões saem do catálogo, não de uma lista do teste.</summary>
    internal static void ComoRecepcao(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção",
        [.. PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, a.Servico<CatalogoDePermissoes>())], Guid.NewGuid());

    /// <summary>v117 (dono, 07/12/2026): quem muda valor é o Gerente; as permissões saem do catálogo.</summary>
    internal static void ComoGerente(AmbienteComBanco a) => a.Usuario.Entrar("Renata Gerente",
        [.. PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, a.Servico<CatalogoDePermissoes>())], Guid.NewGuid());

    internal static async Task<Guid> MarcarAsync(Cenario c, Guid? convenio, int hora = 10, DateOnly? dia = null)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia ?? Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    internal static async Task ChegarAsync(Cenario c, Guid id) =>
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0082", null, null))).Sucesso.Should().BeTrue();

    internal static async Task ReceberAsync(Cenario c, Guid id, params ParteInformada[] partes)
    {
        var r = await c.A.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, partes, true, Guid.NewGuid()));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    /// <summary>O ato da Recepção: com <paramref name="gravar"/>, troca a forma no agendamento, acerta o dinheiro e salva; sem ele, só a prévia.</summary>
    internal static async Task<PreviaDaTroca> TabelaAsync(Cenario c, Guid id, Guid? tabela, string nome, bool gravar, decimal? valor = null)
    {
        using var escopo = c.A.Escopos.CreateScope();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        var troca = (ServicoDaTrocaDeAtendimento)escopo.ServiceProvider.GetRequiredService<IServicoDaTrocaDeAtendimento>();
        var ag = (await dados.PrimeiroAsync(dados.Consultar<Agendamento>().Where(x => x.Id == id)))!;
        if (gravar) ag.TrocarForma(null, tabela);

        var previa = await troca.AcertarATabelaAsync(ag, tabela, nome, Motivo, valor, gravar, CancellationToken.None);
        if (gravar) await dados.SalvarAsync();
        return previa;
    }

    internal static async Task<PreviaDaTroca> ParaConvenioAsync(Cenario c, Guid id, bool gravar)
    {
        using var escopo = c.A.Escopos.CreateScope();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        var troca = (ServicoDaTrocaDeAtendimento)escopo.ServiceProvider.GetRequiredService<IServicoDaTrocaDeAtendimento>();
        var ag = (await dados.PrimeiroAsync(dados.Consultar<Agendamento>().Where(x => x.Id == id)))!;
        if (gravar) ag.TrocarForma(c.Operadora, null);
        var previa = await troca.AcertarParaConvenioAsync(ag, Motivo, gravar, CancellationToken.None);
        if (gravar) await dados.SalvarAsync();
        return previa;
    }

    internal static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid id) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == id);

    internal static Task<List<Titulo>> ContasAsync(AmbienteComBanco a, Guid id)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        return a.Banco().Set<Titulo>().AsNoTracking().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    internal static async Task<(decimal Total, decimal Baixado)> ContaUnicaAsync(AmbienteComBanco a, Guid id)
    {
        var conta = (await ContasAsync(a, id)).Should().ContainSingle("uma conta só por atendimento").Subject;
        return (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado));
    }

    internal static async Task<(int Movimentos, int Recibos)> DinheiroAsync(AmbienteComBanco a, Guid id) =>
        (await a.Banco().Set<Movimento>().CountAsync(), await a.Banco().Set<RecebimentoNoBalcao>().CountAsync(r => r.AgendamentoId == id && r.EstornadoEm == null));

    [FatoComBanco]
    public async Task O_perfil_Recepcao_nasce_sem_mudar_valor_e_a_instalacao_antiga_nao_perde_nem_ganha_nada()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        var daRecepcao = PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, a.Servico<CatalogoDePermissoes>());
        var doGerente = PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, a.Servico<CatalogoDePermissoes>());
        string[] deValor = [PermissoesDaRecepcao.AjustarValorDoAtendimento, PermissoesDaRecepcao.DarDesconto, PermissoesDaRecepcao.CobrarForaDaTabela];
        daRecepcao.Should().NotContain(deValor, "v117 (dono, 07/12/2026): a recepcionista não muda valor");
        doGerente.Should().Contain(deValor);
        PerfisDoSistema.Ajustes.Select(x => x.Permissao).Should().NotContain(deValor, "instalação existente: o dono ajusta na tela de Acessos");
    }

    [FatoComBanco]
    public async Task Paga_em_duas_formas_e_com_ajuste_manual_a_troca_para_a_assistencia_mais_barata_avisa_antes_e_nao_mexe_no_recibo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        ComoGerente(a);
        var ajuste = await a.Servico<IServicoDaTrocaDeAtendimento>().AjustarValorAsync(id, 250m, MotivoDoAjusteDeValor.Desconto, "Combinado com a paciente");
        ajuste.Sucesso.Should().BeTrue(ajuste.Mensagem);
        // Antes de receber, a conta iria de R$ 250 para R$ 173: a prévia avisa que o desconto de R$ 30 será desfeito.
        (await TabelaAsync(c, id, c.Assistencia, "Assistência Fictícia Delta", gravar: false)).AjusteDesfeito.Should().Be(30m);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 150m), new ParteInformada(FormaNoBalcao.Pix, 100m));
        var antes = await DinheiroAsync(a, id);

        // A prévia: diz tudo e não grava nada.
        var previa = await TabelaAsync(c, id, c.Assistencia, "Assistência Fictícia Delta", gravar: false);
        (previa.ValorDe, previa.ValorPara, previa.Pago, previa.AReceber, previa.ADevolver, previa.AjusteDesfeito, previa.PedeValor)
            .Should().Be((250m, 173m, 250m, 0m, 77m, (decimal?)null, false), "já paga, a conta fica no recebido: não há ajuste a desfazer, só o 'devolver'");
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().BeNull("a prévia não troca nada");
        (await ContaUnicaAsync(a, id)).Should().Be((250m, 250m));

        var feito = await TabelaAsync(c, id, c.Assistencia, "Assistência Fictícia Delta", gravar: true);

        (feito.ADevolver, feito.AjusteDesfeito).Should().Be((77m, (decimal?)null));
        var depois = await LerAsync(a, id);
        (depois.ConvenioId, depois.TabelaDoConvenioId, depois.Situacao).Should().Be(((Guid?)null, (Guid?)c.Assistencia, SituacaoDoAgendamento.Chegou));
        (await ContaUnicaAsync(a, id)).Should().Be((250m, 250m), "a conta não desce abaixo do que foi recebido; o que sobra é o 'devolver'");
        (await DinheiroAsync(a, id)).Should().Be(antes, "nada se devolve sozinho e o recibo fica");
    }

    [FatoComBanco]
    public async Task Paga_na_assistencia_e_em_atendimento_a_troca_para_a_tabela_mais_cara_deixa_a_diferenca_e_a_recepcao_recebe_no_balcao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, c.Assistencia);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 173m));
        ComoGestora(a);
        var iniciado = await a.Servico<IServicoDoAtendimento>().IniciarAtendimentoAsync(id);
        iniciado.Sucesso.Should().BeTrue(iniciado.Mensagem);
        ComoRecepcao(a);

        var feito = await TabelaAsync(c, id, c.Caro, "Cartão Fictício Caro", gravar: true);

        (feito.ValorDe, feito.ValorPara, feito.Pago, feito.AReceber, feito.ADevolver).Should().Be((173m, 320m, 173m, 147m, 0m));
        (await LerAsync(a, id)).Situacao.Should().Be(SituacaoDoAgendamento.EmAtendimento);
        (await ContaUnicaAsync(a, id)).Should().Be((320m, 173m));
        var balcao = a.Servico<IServicoDoBalcao>();
        var cobranca = await balcao.CobrancaAsync(id);
        (cobranca!.Impedimento, cobranca.ValorSugerido).Should().Be(((string?)null, (decimal?)147m), "o balcão cobra só a diferença, na mesma conta");
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 147m));
        (await ContaUnicaAsync(a, id)).Should().Be((320m, 320m));
    }

    [FatoComBanco]
    public async Task Ja_pago_e_sem_preco_na_tabela_nova_a_previa_pede_o_valor_e_com_ele_a_troca_grava()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 280m));

        var previa = await TabelaAsync(c, id, c.SemPreco, "Cartão Fictício Sem Preço", gravar: false);
        (previa.PedeValor, previa.ValorPara, previa.Pago).Should().Be((true, (decimal?)null, 280m));
        previa.Cobertura.Should().Be("Cartão Fictício Sem Preço não tem preço em Serviços e preços: informe o valor combinado, com o motivo.");

        var semValor = async () => await TabelaAsync(c, id, c.SemPreco, "Cartão Fictício Sem Preço", gravar: true);
        (await semValor.Should().ThrowAsync<RegraVioladaException>()).Which.Campo.Should().Be("valor");
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().BeNull("sem o valor, nada foi gravado");

        var feito = await TabelaAsync(c, id, c.SemPreco, "Cartão Fictício Sem Preço", gravar: true, valor: 300m);
        (feito.ValorPara, feito.AReceber, feito.PedeValor).Should().Be((300m, 20m, false));
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.SemPreco);
        (await ContaUnicaAsync(a, id)).Should().Be((300m, 280m));
    }

    [FatoComBanco]
    public async Task A_conta_cancelada_a_mao_nao_impede_a_troca_entra_a_conta_nova_pela_tabela_nova_uma_so()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, null, 9, Hoje.AddDays(1));
        var prevista = (await ContasAsync(a, id)).Should().ContainSingle().Subject;
        ComoGestora(a);
        var cancelou = await a.Servico<IServicoDeTitulos>().CancelarAsync(prevista.Id, "Cancelada por engano (fictício)");
        cancelou.Sucesso.Should().BeTrue(cancelou.Mensagem);
        (await ContasAsync(a, id)).Should().BeEmpty();
        ComoRecepcao(a);

        var feito = await TabelaAsync(c, id, c.Assistencia, "Assistência Fictícia Delta", gravar: true);

        (feito.ValorPara, feito.AReceber).Should().Be((173m, 173m));
        (await ContaUnicaAsync(a, id)).Should().Be((173m, 0m));
        var antiga = await a.Banco().Set<Titulo>().AsNoTracking().SingleAsync(t => t.Id == prevista.Id);
        antiga.CanceladoEm.Should().NotBeNull();
        antiga.ChaveDeOrigem.Should().Contain(":cancelado:", "a cancelada solta a chave para a conta nova");
    }

    [FatoComBanco]
    public async Task A_conta_parcelada_pelo_financeiro_tambem_se_acerta_desce_pelas_parcelas_em_aberto_e_sobe_na_ultima()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, c.SemPreco);
        (await ContasAsync(a, id)).Should().BeEmpty("sem preço na tabela, não há conta prevista");
        var banco = a.Banco();
        banco.Add(Titulo.Criar(NaturezaDoTitulo.Receber, c.Paciente, "Consulta parcelada (fictícia)", null, c.Categoria, Hoje,
            [new ParcelaPlanejada(100m, Hoje, Hoje), new ParcelaPlanejada(100m, Hoje.AddDays(30), Hoje.AddDays(30))], null, null, OrigemDoTitulo.Atendimento,
            new Autor(Guid.NewGuid(), "Financeiro Exemplo"), a.Relogio.Agora, ServicoDoBalcao.ChaveDoAtendimento(id)));
        await banco.SaveChangesAsync();
        await ChegarAsync(c, id);

        var desce = await TabelaAsync(c, id, c.Assistencia, "Assistência Fictícia Delta", gravar: true);
        (desce.ValorDe, desce.ValorPara).Should().Be((200m, 173m));
        var conta = (await ContasAsync(a, id)).Should().ContainSingle().Subject;
        conta.Parcelas.OrderBy(p => p.Numero).Select(p => p.Valor).Should().Equal(100m, 73m);

        var sobe = await TabelaAsync(c, id, c.Caro, "Cartão Fictício Caro", gravar: true);
        (sobe.ValorDe, sobe.ValorPara).Should().Be((173m, 320m));
        conta = (await ContasAsync(a, id)).Should().ContainSingle().Subject;
        conta.Parcelas.OrderBy(p => p.Numero).Select(p => p.Valor).Should().Equal(100m, 220m);
    }

    [FatoComBanco]
    public async Task Particular_pago_que_passa_a_operadora_fica_com_o_recibo_e_a_previa_manda_devolver_tudo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pago = await MarcarAsync(c, null);
        await ChegarAsync(c, pago);
        await ReceberAsync(c, pago, new ParteInformada(FormaNoBalcao.Dinheiro, 180m), new ParteInformada(FormaNoBalcao.Pix, 100m));
        var antes = await DinheiroAsync(a, pago);

        var previa = await ParaConvenioAsync(c, pago, gravar: false);
        (previa.Convenio, previa.Pago, previa.ADevolver, previa.AReceber).Should().Be((true, 280m, 280m, 0m));
        (await LerAsync(a, pago)).ConvenioId.Should().BeNull("a prévia não troca nada");

        var feito = await ParaConvenioAsync(c, pago, gravar: true);
        feito.ADevolver.Should().Be(280m);
        feito.Cobertura.Should().Contain("Nada foi devolvido sozinho e o recibo fica");
        (await LerAsync(a, pago)).ConvenioId.Should().Be(c.Operadora);
        (await ContaUnicaAsync(a, pago)).Should().Be((280m, 280m));
        (await DinheiroAsync(a, pago)).Should().Be(antes);
    }

    [FatoComBanco]
    public async Task Particular_sem_pagamento_que_passa_a_operadora_perde_a_conta_prevista()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        (await ContaUnicaAsync(a, id)).Should().Be((280m, 0m));

        var feito = await ParaConvenioAsync(c, id, gravar: true);

        (feito.Convenio, feito.ValorDe, feito.ADevolver).Should().Be((true, 280m, 0m));
        (await ContasAsync(a, id)).Should().BeEmpty("o convênio paga pela guia");
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(0);
    }
}
