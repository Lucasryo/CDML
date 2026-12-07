using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.RecepcaoNoBancoTests;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Desempenho (docs/decisoes/banco-desempenho-e-indices.md): a lista das contas passou a filtrar, contar as abas e paginar no banco. Aqui,
/// num PostgreSQL de verdade e com dados fictícios, as regras que antes eram feitas na memória: a ordem (data, quem na ordem do banco, e a
/// parcela para desempatar), páginas que juntas dão a lista inteira sem repetir, o "parcela x de N", a busca sem diferença de maiúscula
/// (com acento) e pelos dígitos do CPF, e o período das pagas pela data do pagamento.
/// </summary>
public class ContasPaginadasNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 16);

    /// <summary>
    /// D10 (v117, Chefe): conta vencida ONTEM, pelo relógio da clínica, vai para "Vencidas" e nunca para "A vencer": a de fornecedor
    /// (Contas a pagar) e a de convênio (Contas a receber). A que vence hoje segue em "A vencer". (A de paciente segue a regra do dono da v115.)
    /// </summary>
    [FatoComBanco]
    public async Task Conta_vencida_ontem_vai_para_Vencidas_e_nunca_para_A_vencer()
    {
        // Quarta-feira: ontem é dia útil (o vencimento no fim de semana ou feriado passa ao próximo dia útil).
        var hoje = new DateOnly(2026, 11, 18);
        await using var a = await AmbienteComBanco.CriarAsync(hoje);
        a.Usuario.EntrarComoGestor();
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco fictício · conta movimento");
        var contas = a.Servico<IServicoDasContasSimples>();
        async Task<Guid> QuemAsync(string nome, TipoDeContraparte tipo)
        {
            var r = await a.Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(tipo, nome, null, null, null, null, null, null, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var fornecedor = await QuemAsync("Fornecedor Fictício Ontem", TipoDeContraparte.Fornecedor);
        var convenio = await QuemAsync("Convênio Fictício Ontem", TipoDeContraparte.Convenio);
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, fornecedor, 120m, hoje.AddDays(-1), await a.CategoriaAsync("5.01"), 1, "Conta fictícia de ontem"))).Sucesso.Should().BeTrue();
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, fornecedor, 70m, hoje, await a.CategoriaAsync("5.01"), 1, "Conta fictícia de hoje"))).Sucesso.Should().BeTrue();
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Receber, convenio, 90m, hoje.AddDays(-1), await a.CategoriaAsync("1.01"), 1, "Lote fictício de ontem"))).Sucesso.Should().BeTrue();

        foreach (var (natureza, vencida, aVencer) in new[] { (NaturezaDoTitulo.Pagar, 120m, 70m), (NaturezaDoTitulo.Receber, 90m, 0m) })
        {
            var lista = await contas.ListarAsync(new FiltroDasContas(natureza, AbaDasContas.AVencer));
            lista.Abas.Single(x => x.Aba == AbaDasContas.Vencidas).Soma.Should().Be(vencida, "{0}: a de ontem é vencida", natureza);
            lista.Abas.Single(x => x.Aba == AbaDasContas.AVencer).Soma.Should().Be(aVencer, "{0}: a de ontem nunca fica em A vencer", natureza);
            lista.Linhas.Should().NotContain(l => l.Vencimento < hoje, "{0}: nenhuma linha de A vencer venceu antes de hoje", natureza);
            (await contas.ListarAsync(new FiltroDasContas(natureza, AbaDasContas.Vencidas))).Linhas.Should().ContainSingle().Which.Vencimento.Should().Be(hoje.AddDays(-1));
        }
    }

    [FatoComBanco]
    public async Task Abas_ordem_paginas_busca_e_periodo_saem_do_banco_com_as_regras_da_lista()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        a.Usuario.EntrarComoGestor();
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco fictício · conta movimento");
        var categoria = await a.CategoriaAsync("1.01");
        var contas = a.Servico<IServicoDasContasSimples>();

        async Task<Guid> QuemAsync(string nome, string? documento = null, TipoDeContraparte tipo = TipoDeContraparte.Paciente)
        {
            var r = await a.Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(tipo, nome, null, documento, null, null, null, null, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        async Task<Guid> ContaAsync(Guid quem, decimal valor, int dias, int parcelas = 1, string descricao = "Consulta fictícia")
        {
            var r = await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Receber, quem, valor, Hoje.AddDays(dias), categoria, parcelas, descricao));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var ana = await QuemAsync("Ana Exemplo", Cpf("123456780"));
        var zeta = await QuemAsync("Bruno Exemplo");
        var beta = await QuemAsync("Carla Exemplo");
        var alvaro = await QuemAsync("Élio Exemplo");

        // Todas vencem no mesmo dia: o desempate é o nome, na ordem do banco. Os nomes têm a mesma ordem em qualquer collation (C ou de idioma),
        // para o teste valer no local e no CI; na produção a ordem é a humana.
        foreach (var quem in new[] { alvaro, beta, zeta, ana }) await ContaAsync(quem, 100m, 5);
        await ContaAsync(zeta, 300m, 2, parcelas: 3, descricao: "Pacote fictício");    // 3 parcelas: a 1ª a vencer em 2 dias, as outras nos meses seguintes
        // v115 (dono, 06/12/2026): o paciente paga no ato; conta de paciente vencida não existe. Só o convênio aparece como vencida.
        await ContaAsync(await QuemAsync("Convênio Exemplo", tipo: TipoDeContraparte.Convenio), 50m, -3);   // convênio vencida
        var paga = await ContaAsync(ana, 80m, 10, descricao: "Exame fictício pago");     // vence em 10 dias, paga hoje
        var parcelaPaga = (await a.Banco().Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == paga)).Parcelas.Single().Id;
        (await contas.PagarAsync(parcelaPaga, Guid.NewGuid(), formaId: await a.FormaAsync())).Sucesso.Should().BeTrue();

        var todas = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, TamanhoDaPagina: 200));
        todas.Abas.Should().Equal(new TotalDaAba(AbaDasContas.AVencer, 7, 700m), new TotalDaAba(AbaDasContas.Vencidas, 1, 50m), new TotalDaAba(AbaDasContas.Pagas, 1, 80m));
        todas.TotalDeLinhas.Should().Be(7);
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Vencidas))).Linhas.Select(l => l.Quem).Should().Equal(["Convênio Exemplo"], "a de paciente vencida não aparece");
        // Daqui a 5 dias é sábado: o vencimento vai para a segunda (dia útil), o mesmo para as quatro.
        var segunda = Hoje.AddDays(7);
        todas.Linhas.Select(l => (l.Vencimento, l.Quem)).Take(5).Should().Equal(
            (Hoje.AddDays(2), "Bruno Exemplo"), (segunda, "Ana Exemplo"), (segunda, "Bruno Exemplo"), (segunda, "Carla Exemplo"), (segunda, "Élio Exemplo"));
        todas.Linhas.Where(l => l.Descricao == "Pacote fictício").Should().HaveCount(3).And.OnlyContain(l => l.Parcelas == 3 && l.Valor == 100m);
        todas.Linhas.Where(l => l.Descricao == "Pacote fictício").Select(l => l.Parcela).Should().Equal(1, 2, 3);

        // Páginas de 3: juntas, a mesma lista, na mesma ordem, sem repetir nem perder; o total é o da aba, em toda página.
        var paginas = new List<ContaNaLista>();
        for (var p = 1; p <= 3; p++)
        {
            var pagina = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, Pagina: p, TamanhoDaPagina: 3));
            pagina.TotalDeLinhas.Should().Be(7);
            pagina.Abas.Should().Equal(todas.Abas);
            paginas.AddRange(pagina.Linhas);
        }

        paginas.Select(l => l.ParcelaId).Should().Equal(todas.Linhas.Select(l => l.ParcelaId));
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, Pagina: 4, TamanhoDaPagina: 3))).Linhas.Should().BeEmpty();

        // Busca: sem diferença de maiúscula, com acento; pelos dígitos do CPF (4 ou mais); e as abas contam só o que a busca acha.
        var porNome = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, "élio"));
        porNome.Linhas.Select(l => l.Quem).Should().Equal("Élio Exemplo");
        var porCpf = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas, "456.780"));
        porCpf.Linhas.Select(l => l.Descricao).Should().Equal("Exame fictício pago");
        porCpf.Abas.Should().Equal(new TotalDaAba(AbaDasContas.AVencer, 1, 100m), new TotalDaAba(AbaDasContas.Vencidas, 0, 0m), new TotalDaAba(AbaDasContas.Pagas, 1, 80m));
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, "pacote"))).TotalDeLinhas.Should().Be(3);

        // Período: nas pagas vale a data do pagamento (hoje), não o vencimento (daqui a 10 dias); nas outras, o vencimento.
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas, De: Hoje, Ate: Hoje))).Linhas.Single().PagaEm.Should().Be(Hoje);
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas, De: Hoje.AddDays(10), Ate: Hoje.AddDays(10)))).Linhas.Should().BeEmpty();
        var naSemana = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, De: Hoje, Ate: Hoje.AddDays(7)));
        naSemana.Abas.Should().Equal(new TotalDaAba(AbaDasContas.AVencer, 5, 500m), new TotalDaAba(AbaDasContas.Vencidas, 0, 0m), new TotalDaAba(AbaDasContas.Pagas, 1, 80m));
    }
}
