using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v107 (defeito da produção, 03/12/2026): em Contas a receber, aba A vencer, o filtro "Categoria: Convênios" dava "Falha ao carregar as
/// contas". O filtro de categoria era aplicado sobre a linha já montada (um record com construtor), que o EF não traduz para SQL; a prévia
/// em memória não pegava. Aqui, num PostgreSQL de verdade e com dados fictícios: contas da categoria Convênios com e sem operadora como
/// contraparte, a conta prevista do particular (aberta ao marcar) e uma de outra categoria; cada filtro em cada aba das duas naturezas.
/// </summary>
public class ContasFiltradasNoBancoTests
{
    [FatoComBanco]
    public async Task Filtro_de_categoria_periodo_e_busca_carregam_nas_tres_abas_e_so_trazem_o_que_pedem()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.EntrarComoGestor();
        var contas = a.Servico<IServicoDasContasSimples>();
        var hoje = a.Relogio.Hoje;
        var convenios = await a.CategoriaAsync("1.03");
        var particular = await a.CategoriaAsync("1.01");
        var sublocacao = await a.CategoriaAsync("2.01");
        var operadora = await a.ContraparteAsync("Operadora Exemplo Saúde", TipoDeContraparte.Convenio);
        var pessoa = await a.ContraparteAsync("Paciente Exemplo Convênio");
        var inquilino = await a.ContraparteAsync("Inquilino Exemplo Sala", TipoDeContraparte.Outro);

        async Task<Guid> ContaAsync(Guid quem, decimal valor, int dias, Guid categoria, string descricao)
        {
            var r = await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Receber, quem, valor, hoje.AddDays(dias), categoria, Descricao: descricao));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        await ContaAsync(operadora, 1200m, 10, convenios, "Lote fictício 001");          // Convênios, com operadora, a vencer
        await ContaAsync(pessoa, 90m, 5, convenios, "Coparticipação fictícia");          // Convênios, sem operadora, a vencer
        await ContaAsync(operadora, 800m, -7, convenios, "Lote fictício 000");           // Convênios, com operadora, vencida
        var recebida = await ContaAsync(operadora, 300m, 1, convenios, "Lote fictício 002");
        await ContaAsync(inquilino, 500m, 3, sublocacao, "Aluguel fictício da sala");    // outra categoria: nunca aparece no filtro
        var parcelaRecebida = (await a.Banco().Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == recebida)).Parcelas.Single().Id;
        (await contas.PagarAsync(parcelaRecebida, Guid.NewGuid(), formaId: await a.FormaAsync())).Sucesso.Should().BeTrue();

        // A conta prevista do particular (aberta ao marcar a consulta do cenário) fica na categoria do particular.
        var previstas = await a.Banco().Set<Titulo>().CountAsync(t => t.Natureza == NaturezaDoTitulo.Receber && t.CategoriaId == particular && t.CanceladoEm == null);

        // O caso da produção: A vencer + Categoria Convênios carrega, com as duas (com e sem operadora), e as abas contam só a categoria.
        var aVencer = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, CategoriaId: convenios));
        aVencer.Linhas.Select(l => l.Quem).Should().Equal("Paciente Exemplo Convênio", "Operadora Exemplo Saúde");
        aVencer.Linhas.Should().OnlyContain(l => l.Categoria == "1.03 Convênios");
        aVencer.Abas.Should().Equal(new TotalDaAba(AbaDasContas.AVencer, 2, 1290m), new TotalDaAba(AbaDasContas.Vencidas, 1, 800m), new TotalDaAba(AbaDasContas.Pagas, 1, 300m));
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Vencidas, CategoriaId: convenios))).Linhas.Single().Valor.Should().Be(800m);
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas, CategoriaId: convenios))).Linhas.Single().PagaEm.Should().Be(hoje);

        // Prova negativa: sem filtro aparecem a sublocação e a prevista; com o filtro de outra categoria, nenhuma de Convênios.
        var semFiltro = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer));
        semFiltro.Linhas.Should().Contain(l => l.Quem == "Inquilino Exemplo Sala");
        semFiltro.Abas.Sum(x => x.Quantidade).Should().Be(5 + previstas);
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, CategoriaId: sublocacao))).Linhas.Select(l => l.Quem)
            .Should().Equal("Inquilino Exemplo Sala");
        var doParticular = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, CategoriaId: particular));
        doParticular.Abas.Sum(x => x.Quantidade).Should().Be(previstas);
        doParticular.Linhas.Should().NotContain(l => l.Categoria == "1.03 Convênios");

        // Os filtros juntos (categoria + período + busca) e uma categoria sem conta nenhuma: carregam, sem falha.
        var combinados = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, "operadora", hoje, hoje.AddDays(30), convenios));
        combinados.Linhas.Select(l => l.Valor).Should().Equal(1200m);
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Vencidas, null, hoje.AddDays(1), hoje.AddDays(30), convenios))).Linhas.Should().BeEmpty();
        var vazia = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas, CategoriaId: await a.CategoriaAsync("2.04")));
        (vazia.Linhas.Count, vazia.Abas.Sum(x => x.Quantidade)).Should().Be((0, 0));

        // Contas a pagar usa a mesma lista: o filtro de categoria também carrega lá, em cada aba.
        foreach (var aba in Enum.GetValues<AbaDasContas>())
        {
            (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, aba, CategoriaId: await a.CategoriaAsync("8.99")))).Linhas.Should().BeEmpty();
        }
    }
}
