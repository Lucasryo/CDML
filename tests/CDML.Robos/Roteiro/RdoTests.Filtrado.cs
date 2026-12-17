using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v120: o RDO filtrado por profissional, pelo menu. O dinheiro é o dos atendimentos do profissional escolhido; somado o de cada um
/// com o que não tem atendimento (tabela "Fora do filtro"), dá o Recebido da clínica.
/// </summary>
public sealed partial class RdoTests
{
    [FatoDoRoteiro]
    public Task Rdo_filtrado_por_profissional_soma_o_total_da_clinica_no_computador() =>
        RodarAsync("Roteiro · RDO por profissional", FiltrarPorProfissionalAsync);

    [FatoDoRoteiro]
    public Task Rdo_filtrado_por_profissional_soma_o_total_da_clinica_em_1024() =>
        RodarAsync("Roteiro · RDO por profissional (1024)", FiltrarPorProfissionalAsync, 1024, 768);

    private static async Task FiltrarPorProfissionalAsync(Sessao s)
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await AbrirRdoAsync(s, "mes");

        var resumoDoRecebido = p.Locator("[data-relatorio-numero=\"Recebido\"]").First;
        var daClinica = Ajuda.Dinheiro(await resumoDoRecebido.InnerTextAsync());
        daClinica.Should().BeGreaterThan(0m, "a prévia tem recebimentos no mês");
        var fora = Tabela(p, "Fora do filtro (sem profissional)");
        await Expect(fora).ToHaveCountAsync(0);

        var campo = p.Locator("#rel-prof");
        var nomes = (await campo.Locator("option").AllInnerTextsAsync()).Where(n => n.Trim() != "Todos").Select(n => n.Trim()).ToList();
        nomes.Should().HaveCountGreaterThan(1, "a prévia tem mais de um profissional");

        var soma = 0m;
        var semAtendimento = 0m;
        foreach (var nome in nomes)
        {
            s.Passo($"filtro Profissional: {nome}");
            await campo.SelectOptionAsync(new SelectOptionValue { Label = nome });
            await Expect(p.Locator("[data-relatorio] .relatorio__cab-impresso")).ToContainTextAsync(nome, new() { Timeout = 20_000 });
            await Expect(fora).ToHaveCountAsync(1);

            soma += Ajuda.Dinheiro(await resumoDoRecebido.InnerTextAsync());
            semAtendimento = 0m;
            foreach (var item in new[] { "Venda de pacote", "Outras entradas (sem atendimento)" })
                semAtendimento += Ajuda.Dinheiro(await fora.Locator("tbody tr").Filter(new() { HasText = item }).Locator("td").Last.InnerTextAsync());

            var texto = await p.Locator("[data-relatorio]").First.InnerTextAsync();
            texto.Should().NotContain("o da clínica inteira").And.Contain("só os dos atendimentos do filtro");
            texto.Should().Contain("não tem grade por profissional", "a ocupação filtrada diz de onde vêm os horários ofertados");
            texto.Should().NotContainAny(["NaN", "undefined", "R$ -0,00"]);
            await Expect(Tabela(p, "Recebimentos por forma")).ToContainTextAsync("Total recebido");
            await s.ConferirAsync($"RDO de {nome}");
        }

        s.Passo("a soma dos profissionais mais o que não tem atendimento é o Recebido da clínica");
        (soma + semAtendimento).Should().Be(daClinica);
        soma.Should().BeGreaterThan(0m, "sem dinheiro de atendimento, a soma não provaria nada");

        s.Passo("voltando para Todos, o total volta e a tabela à parte some");
        await campo.SelectOptionAsync(new SelectOptionValue { Label = "Todos" });
        await Expect(fora).ToHaveCountAsync(0, new() { Timeout = 20_000 });
        Ajuda.Dinheiro(await resumoDoRecebido.InnerTextAsync()).Should().Be(daClinica);
    }
}
