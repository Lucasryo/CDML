using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>A guia antes da baixa: a guia nova, que vem preenchida do cadastro, e a senha da autorização.</summary>
public sealed class RoteiroDaGuiaNovaEDasAutorizacoesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Nova_guia_vem_preenchida_do_cadastro_e_salva_um_rascunho() => RodarAsync("Roteiro · nova guia", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/faturamento/guias");
        var rascunhos = await Ajuda.ContagemDaAbaAsync(p, "aba-rascunho");

        s.Passo("Nova guia: escolher o primeiro paciente");
        await p.GetByRole(AriaRole.Button, new() { Name = "Nova guia" }).ClickAsync();
        var guia = Ajuda.Janela(p, "Nova guia");
        await Ajuda.EscolherNoChipAsync(p, "ng-paciente");
        await s.EsperarAsync();

        s.Passo("o convênio e a carteirinha vêm do cadastro do paciente (o sistema preenche o que sabe)");
        await Expect(guia.Locator("#ng-convenio")).Not.ToContainTextAsync("O sistema não sabe");
        await Expect(guia).ToContainTextAsync("do cadastro");

        s.Passo("o primeiro profissional; o procedimento, se ainda vazio, o primeiro da tabela");
        if ((await guia.Locator("#ng-profissional").InnerTextAsync()).Contains("Escolha", StringComparison.Ordinal))
        {
            await Ajuda.EscolherNoChipAsync(p, "ng-profissional");
        }

        if ((await guia.Locator("#ng-item-0").InnerTextAsync()).Contains("Escolha", StringComparison.Ordinal))
        {
            await Ajuda.EscolherNoChipAsync(p, "ng-item-0");
        }

        s.Passo("clique DUPLO em Salvar rascunho");
        await guia.GetByRole(AriaRole.Button, new() { Name = "Salvar rascunho" }).DblClickAsync();
        await Expect(guia).ToBeHiddenAsync();
        await s.ConferirAsync("depois de salvar o rascunho");

        s.Passo("Rascunhos ganha exatamente uma guia");
        await Expect(p.Locator("#aba-rascunho")).ToContainTextAsync((rascunhos + 1).ToString(Ajuda.PtBr));
    });

    [FatoDoRoteiro]
    public Task Senha_de_autorizacao_tira_a_guia_de_sem_senha() => RodarAsync("Roteiro · senha de autorização", async s =>
    {
        var p = s.Pagina;
        var hoje = DateTime.Today;
        await s.IrParaAsync("/faturamento/autorizacoes");
        var semSenha = await Ajuda.ContagemDaAbaAsync(p, "aba-sem-senha");
        semSenha.Should().BePositive("a prévia tem guia sem senha");

        s.Passo("aba Sem senha: abrir a primeira guia");
        await p.Locator("#aba-sem-senha").ClickAsync();
        await p.Locator("tbody tr").First.ClickAsync();

        s.Passo("Informar senha com o campo vazio: a frase de erro aparece junto do campo");
        await p.GetByRole(AriaRole.Button, new() { Name = "Informar senha" }).ClickAsync();
        await s.EsperarAsync();
        await Expect(p.Locator(".erro-msg, [aria-invalid=true]").First).ToBeVisibleAsync();
        (await Ajuda.ContagemDaAbaAsync(p, "aba-sem-senha")).Should().Be(semSenha, "sem a senha, nada muda");

        s.Passo("senha, data de hoje e validade em 60 dias; clique DUPLO em Informar senha");
        await p.Locator("#au-senha").FillAsync("A" + Ajuda.Sufixo());
        await p.Locator("#au-data").FillAsync(hoje.ToString("dd/MM/yyyy", Ajuda.PtBr));
        await p.Locator("#au-validade").FillAsync(hoje.AddDays(60).ToString("dd/MM/yyyy", Ajuda.PtBr));
        await p.Locator("#au-validade").PressAsync("Tab");
        await p.GetByRole(AriaRole.Button, new() { Name = "Informar senha" }).DblClickAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois de informar a senha");

        s.Passo("a guia sai de Sem senha");
        await Expect(p.Locator("#aba-sem-senha")).ToContainTextAsync((semSenha - 1).ToString(Ajuda.PtBr));
    });
}
