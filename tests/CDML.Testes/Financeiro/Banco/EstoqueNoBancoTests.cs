using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Estoque;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Infraestrutura.Persistencia;
using Microsoft.EntityFrameworkCore;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Estoque e insumos num PostgreSQL de verdade (dados fictícios). Hoje é quinta, 12/11/2026. Luva de procedimento em dois lotes
/// (um vence em 20 dias), o kit da consulta tira 2 pares por atendimento, o lote que vence primeiro sai primeiro, e o inventário
/// acerta a diferença com motivo.
/// </summary>
public class EstoqueNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task Nota_entra_com_custo_medio_o_kit_sai_no_atendimento_uma_vez_pelo_lote_que_vence_primeiro_e_o_inventario_acerta_com_motivo()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Estoque", "CRM", "654344", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
            PermissoesDaRecepcao.RegistrarChegada, PermissoesDaRecepcao.ConfigurarAgenda]);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Estoque", null, new DateOnly(1990, 5, 5),
            RecepcaoNoBancoTests.Cpf("518237465"), SexoDoPaciente.Feminino, "(11) 90000-0005", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var estoque = a.Servico<IServicoDeEstoque>();

        var luva = await estoque.CadastrarAsync(new NovoItemDeEstoque("Luva de procedimento", "par", 10m));
        luva.Sucesso.Should().BeTrue(luva.Mensagem);
        (await estoque.CadastrarAsync(new NovoItemDeEstoque("Luva de procedimento", "par", 0m))).Sucesso.Should().BeFalse("nome repetido");

        // Duas notas: 10 pares a R$ 1,00 (vence em 20 dias) e 30 pares a R$ 1,40 (vence em um ano). Custo médio: (10 × 1,00 + 30 × 1,40) ÷ 40 = 1,30.
        (await estoque.EntrarNotaAsync(new NotaDeEntrada("NF 1001", null, Hoje, [new LinhaDaNota(luva.Valor, 10m, 1.00m, "L-A", Hoje.AddDays(20))]))).Sucesso.Should().BeTrue();
        (await estoque.EntrarNotaAsync(new NotaDeEntrada("NF 1002", null, Hoje, [new LinhaDaNota(luva.Valor, 30m, 1.40m, "L-B", Hoje.AddYears(1))]))).Sucesso.Should().BeTrue();
        (await estoque.EntrarNotaAsync(new NotaDeEntrada("NF 1003", null, Hoje, [new LinhaDaNota(luva.Valor, 5m, 1.00m, "L-V", Hoje.AddDays(-1))]))).Sucesso.Should().BeFalse("não dá entrada em lote vencido");
        var item = (await estoque.ItensAsync()).Single();
        (item.Saldo, item.CustoMedio, item.ValorEmEstoque).Should().Be((40m, 1.30m, 52.00m));
        item.Avisos.Should().Equal(AvisoDoEstoque.VenceEm30Dias);

        // Kit da consulta: 2 pares. Atendimento de hoje.
        (await estoque.IncluirNoKitAsync(TipoDeAgendamento.Consulta, null, luva.Valor, 2m)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje.AddDays(-1);
        var at = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        a.Relogio.Hoje = Hoje;

        // A porta do finalizar: só adiciona; quem finaliza salva. Chamada de novo devolve o mesmo, sem tirar outra vez.
        var escopo = a.Servico<IServiceProvider>();
        var saida = (ISaidaDeEstoque)escopo.GetService(typeof(ISaidaDeEstoque))!;
        var baixados = await saida.BaixarKitSemSalvarAsync(at);
        baixados.Should().ContainSingle().Which.Should().Be(new InsumoBaixado(luva.Valor, "Luva de procedimento", 2m, "par"));
        await ((CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro)escopo.GetService(typeof(CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro))!).SalvarAsync();
        (await a.Servico<ISaidaDeEstoque>().BaixarKitSemSalvarAsync(at)).Single().Quantidade.Should().Be(2m, "o mesmo atendimento não baixa o kit duas vezes");
        await a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>().SalvarAsync();

        item = (await estoque.ItensAsync()).Single();
        item.Saldo.Should().Be(38m);
        item.Lotes.Select(l => (l.Lote, l.Quantidade)).Should().Equal(("L-A", 8m), ("L-B", 30m));

        // Inventário: contou 35; o ajuste de −3 entra com motivo.
        (await estoque.AjustarPelaContagemAsync(luva.Valor, 35m, "")).Sucesso.Should().BeFalse("inventário pede motivo");
        (await estoque.AjustarPelaContagemAsync(luva.Valor, 35m, "Contagem de fim de mês")).Sucesso.Should().BeTrue();
        (await estoque.ItensAsync()).Single().Saldo.Should().Be(35m);

        // Estorno do ajuste, com motivo: o saldo volta; o original fica na lista, marcado.
        var movimentos = await estoque.MovimentosAsync(luva.Valor);
        var ajuste = movimentos.First(m => m.Tipo == TipoDeMovimentoDeEstoque.Ajuste);
        (await estoque.EstornarAsync(ajuste.Id, "Contei a caixa errada")).Sucesso.Should().BeTrue();
        (await estoque.EstornarAsync(ajuste.Id, "De novo")).Sucesso.Should().BeFalse("não se estorna duas vezes");
        (await estoque.ItensAsync()).Single().Saldo.Should().Be(38m);
        (await estoque.MovimentosAsync(luva.Valor)).Single(m => m.Id == ajuste.Id).Estornado.Should().BeTrue();

        // Mínimo: abaixo dele vira aviso.
        (await estoque.DefinirMinimoAsync(luva.Valor, 50m)).Sucesso.Should().BeTrue();
        (await estoque.ItensAsync()).Single().Avisos.Should().Contain(AvisoDoEstoque.AbaixoDoMinimo);

        // Sem permissão de lançar: não cadastra.
        a.Usuario.Entrar("Só Vê", [CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver]);
        (await a.Servico<IServicoDeEstoque>().CadastrarAsync(new NovoItemDeEstoque("Gaze", "pacote", 0m))).Sucesso.Should().BeFalse();
    }

    [Fact]
    public void Retirar_tira_do_lote_que_vence_primeiro_pula_o_vencido_e_o_que_falta_sai_sem_lote()
    {
        var hoje = new DateOnly(2026, 11, 12);
        var lotes = new[] { new SaldoDoLote("V", hoje.AddDays(-1), 5m), new SaldoDoLote("A", hoje.AddDays(5), 3m), new SaldoDoLote("B", hoje.AddDays(90), 4m) };
        RegrasDoEstoque.Retirar(lotes, 9m, hoje).Should().Equal(("A", hoje.AddDays(5), 3m), ("B", hoje.AddDays(90), 4m), (null, null, 2m));
    }

    [FatoComBanco]
    public async Task Nota_com_fornecedor_gera_a_conta_a_pagar_no_mesmo_ato_e_nota_recusada_nao_deixa_conta()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var fornecedor = await a.ContraparteAsync("Distribuidora Exemplo", TipoDeContraparte.Fornecedor);
        var categoria = await a.CategoriaAsync("7.01");
        var estoque = a.Servico<IServicoDeEstoque>();
        var luva = (await estoque.CadastrarAsync(new NovoItemDeEstoque("Luva de procedimento", "par", 10m))).Valor;

        var opcoes = await estoque.OpcoesDaNotaAsync();
        opcoes.Fornecedores.Should().ContainSingle(f => f.Id == fornecedor);
        opcoes.Categorias.Should().Contain(c => c.Id == categoria);

        // 40 pares a R$ 1,35 = R$ 54,00, vencendo em 20 dias: uma parcela, origem Estoque, documento = número da nota.
        var conta = new ContaDaNota(fornecedor, categoria, Hoje.AddDays(20));
        (await estoque.EntrarNotaAsync(new NotaDeEntrada("NF 3001", fornecedor, Hoje, [new LinhaDaNota(luva, 40m, 1.35m, "L-C", Hoje.AddYears(1))], conta))).Sucesso.Should().BeTrue();
        var banco = a.Servico<BancoCdml>();
        var titulo = await banco.Set<Titulo>().SingleAsync();
        (titulo.Natureza, titulo.Origem, titulo.ContraparteId, titulo.Documento, titulo.ValorTotal).Should().Be((NaturezaDoTitulo.Pagar, OrigemDoTitulo.Estoque, fornecedor, "NF 3001", 54.00m));
        titulo.Parcelas.Should().ContainSingle().Which.VencimentoOriginal.Should().Be(Hoje.AddDays(20));

        // Vencimento antes da nota: nada entra, nem o estoque nem a conta.
        var r = await estoque.EntrarNotaAsync(new NotaDeEntrada("NF 3002", fornecedor, Hoje, [new LinhaDaNota(luva, 10m, 1.00m, null, null)], conta with { Vencimento = Hoje.AddDays(-1) }));
        (r.Sucesso, r.Campo).Should().Be((false, "vencimento"));
        (await a.Servico<BancoCdml>().Set<Titulo>().CountAsync()).Should().Be(1);
        (await estoque.ItensAsync()).Single().Saldo.Should().Be(40m);
    }

    [FatoComBanco]
    public async Task Fornecedor_cadastrado_na_hora_e_o_mesmo_cnpj_nao_cria_o_segundo()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var estoque = a.Servico<IServicoDeEstoque>();
        (await estoque.CadastrarFornecedorAsync(" ", null)).Campo.Should().Be("nome");
        (await estoque.CadastrarFornecedorAsync("Distribuidora Exemplo", "123")).Campo.Should().Be("documento");
        var novo = await estoque.CadastrarFornecedorAsync("Distribuidora Exemplo", "11.222.333/0001-81");
        novo.Sucesso.Should().BeTrue(novo.Mensagem);
        (await estoque.CadastrarFornecedorAsync("Distribuidora Exemplo Filial", "11222333000181")).Valor.Should().Be(novo.Valor, "o mesmo CNPJ usa o cadastro que existe");
        (await estoque.OpcoesDaNotaAsync()).Fornecedores.Should().ContainSingle(f => f.Id == novo.Valor);
    }
}
