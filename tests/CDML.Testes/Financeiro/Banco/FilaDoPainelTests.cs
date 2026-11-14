using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>A fila "Precisa de você" do Painel: cada pendência diz quantos itens reúne, o título sem a contagem e o apoio.</summary>
public class FilaDoPainelTests
{
    [FatoComBanco]
    public async Task Pendencia_traz_a_quantidade_o_titulo_sem_contagem_e_o_apoio_no_singular_e_no_plural()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco Fictício · movimento");
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo", TipoDeContraparte.Fornecedor);
        var categoria = await a.CategoriaAsync("7.01");
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Primeira", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(80m, new DateOnly(2026, 11, 3))]));

        var um = (await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync()).Pendencias.Single(p => p.Tipo == TiposDePendencia.PagarVencidas);
        um.Quantidade.Should().Be(1);
        um.Titulo.Should().Be("Conta a pagar vencida");
        um.Apoio.Should().Be("Venceu em 03/11");
        um.Valor.Should().Be(80m);

        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Segunda", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(50m, new DateOnly(2026, 11, 5))]));
        var painel = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();
        var dois = painel.Pendencias.Single(p => p.Tipo == TiposDePendencia.PagarVencidas);
        dois.Quantidade.Should().Be(2);
        dois.Titulo.Should().Be("Contas a pagar vencidas");
        dois.Apoio.Should().Be("A mais antiga venceu em 03/11");
        dois.Valor.Should().Be(130m);

        painel.Pendencias.Should().OnlyContain(p => p.Quantidade >= 1 && !string.IsNullOrWhiteSpace(p.Titulo) && !string.IsNullOrWhiteSpace(p.Apoio),
            "toda linha da fila tem número, título e apoio prontos: a tela não monta texto");
        painel.Pendencias.Should().OnlyContain(p => !char.IsDigit(p.Titulo![0]), "a contagem fica no número grande, não no título");
    }
}
