using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Os fluxos da onda 1 do catálogo (dono, 26/11/2026), como a recepção e o Master os usam, pelo menu:
/// "Chegada + receber + recibo" (o Chegou da linha abre o fluxo guiado) e "Termine a configuração" (o cartão do Início e o anel
/// do trilho). O da configuração é ISOLADO: a prévia vira "primeiro uso" e volta como estava no finally.
/// </summary>
public sealed class FluxosDaOnda1Tests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Chegada_guiada_confere_recebe_e_termina_com_o_recibo() => RodarAsync("Roteiro · fluxo da chegada", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Recepção");
        await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
        await Menu.IrAsync(s, "Recepção", "Recepção do dia");

        s.Passo("o primeiro particular a chegar e a receber, cujo profissional vem hoje");
        // Consulta (tem preço na tabela da semente): o exame sem preço só registra a chegada para a Recepção (sem a permissão de cobrar
        // fora da tabela), e a ordem das linhas muda com a hora do dia (CI das 11h49Z pegou o exame das 09:10).
        var linha = p.Locator("tbody tr").Filter(new() { HasText = "Particular" }).Filter(new() { HasTextRegex = new Regex("Consulta") }).Filter(new() { HasNotText = "não vem" }).Filter(new() { HasNotText = "Pacote" })
            .Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") }).Filter(new() { Has = p.Locator("[data-acao-rapida=receber]") }).Filter(new() { HasNotText = Reservados.Marca }).First;
        var nome = (await linha.Locator("[data-paciente]").InnerTextAsync()).Trim();

        s.Passo($"Chegou ({nome}): o fluxo abre no passo 1 de 3, com a conferência e o resumo");
        await linha.Locator("[data-acao-rapida=chegada]").ClickAsync();
        var fluxo = p.Locator("[data-fluxo=fluxo-chegada]");
        await Expect(fluxo).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Ajuda.ParticularSePerguntarAsync(p);   // v109: com carteirinha no cadastro, a chegada pergunta como vai pagar
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "1");
        await Expect(fluxo).ToHaveAttributeAsync("data-total", "3");
        await Expect(fluxo.Locator("[data-chegada]")).ToBeVisibleAsync();
        await Expect(fluxo.Locator("[data-fluxo-lado] [data-resumo-acao]")).ToContainTextAsync(nome);
        await s.ConferirAsync("fluxo da chegada · passo 1");

        s.Passo("Próximo: receber → passo 2, o recebimento do balcão no lugar");
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 15_000 });
        var receber = fluxo.Locator("[data-receber-no-fluxo]");
        await Ajuda.AbaAsync(receber.Locator("#aba-dinheiro"));
        var valor = await receber.Locator("#rb-valor").CountAsync() > 0 ? await receber.Locator("#rb-valor").InputValueAsync() : "da tabela";
        if (string.IsNullOrWhiteSpace(valor) || valor == "0,00")
        {
            s.Passo("sem preço na tabela: valor 150,00 e o motivo");
            await receber.Locator("#rb-valor").FillAsync("150,00");
            await receber.Locator("#rb-valor").PressAsync("Tab");
            await receber.Locator("#rb-motivo").FillAsync("Valor combinado com a gerência");
            await receber.Locator("#rb-motivo").PressAsync("Tab");
        }
        await s.ConferirAsync("fluxo da chegada · passo 2");

        s.Passo("Receber R$ X e registrar chegada → pronto: o que foi feito, o recibo e o próximo a chegar");
        await receber.GetByRole(AriaRole.Button, new() { NameRegex = new("^Receber R\\$.* e registrar chegada$") }).ClickAsync();
        await Expect(fluxo).ToHaveAttributeAsync("data-concluido", "true", new() { Timeout = 20_000 });
        await Expect(fluxo.Locator("[data-fluxo-conferidos]")).ToContainTextAsync("recebido");
        await Expect(fluxo.Locator("[data-fluxo-conferidos]")).ToContainTextAsync(new Regex("Recibo \\S+"));
        await Expect(fluxo.Locator("[data-acao=imprimir-recibo]")).ToHaveAttributeAsync("href", new Regex("^recepcao/comprovante/"));
        await Expect(fluxo.Locator("[data-fluxo-lado]")).ToContainTextAsync("Próximo a chegar");
        await s.ConferirAsync("fluxo da chegada · pronto");

        s.Passo("Fechar (Esc): a linha já diz a chegada e o pagamento");
        await p.Keyboard.PressAsync("Escape");
        await Expect(fluxo).ToBeHiddenAsync(new() { Timeout = 10_000 });
        var dele = p.Locator("tbody tr").Filter(new() { HasText = nome }).First;
        await Expect(dele.Locator("[data-acao-rapida=chegada]")).ToHaveCountAsync(0);
        await Expect(dele).ToContainTextAsync(new Regex("Chegou \\d{2}:\\d{2}"));
    });

    [FatoDoRoteiro]
    public Task Termine_a_configuracao_no_inicio_e_no_trilho_leva_ao_proximo_passo() => RodarAsync("Roteiro · termine a configuração", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        try
        {
            s.Passo("a prévia vira primeiro uso: falta a configuração do balcão");
            await s.IrParaAsync(RecepcaoDaPrevia.EnderecoPrimeiroUso);
            s.Passo("menu Início");
            await Menu.ClicarAsync(p, "Início");
            await s.EsperarAsync();

            s.Passo("o cartão: anel, \"N de M\", o próximo passo, Próximo; o anel do trilho conta igual");
            var cartao = p.Locator("[data-termine-a-configuracao]");
            await Expect(cartao).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var conta = Regex.Match(await cartao.Locator("#guia-config-t").InnerTextAsync(), "(\\d+) de (\\d+)");
            conta.Success.Should().BeTrue("o título traz \"N de M\"");
            await Expect(p.Locator("[data-anel-da-configuracao]")).ToHaveAttributeAsync("aria-label", $"Termine a configuração: {conta.Groups[1].Value} de {conta.Groups[2].Value} prontos");
            await s.ConferirAsync("Início com Termine a configuração");

            var primeiro = await cartao.Locator("[data-proximo-passo]").GetAttributeAsync("data-proximo-passo");
            if (await cartao.Locator("[data-acao=pular-passo]").CountAsync() > 0)
            {
                s.Passo("Pular: o cartão mostra o passo seguinte (pular só adia)");
                await cartao.Locator("[data-acao=pular-passo]").ClickAsync();
                await Expect(cartao.Locator("[data-proximo-passo]")).Not.ToHaveAttributeAsync("data-proximo-passo", primeiro ?? string.Empty);
            }

            s.Passo("Próximo: abre a tela do passo, num clique");
            var destino = await cartao.Locator("[data-acao=proximo-passo]").GetAttributeAsync("href");
            await cartao.Locator("[data-acao=proximo-passo]").ClickAsync();
            await p.WaitForURLAsync(u => new Uri(u).PathAndQuery.TrimStart('/').StartsWith(destino!.Split('?')[0], StringComparison.Ordinal), new() { Timeout = 15_000 });

            // A tela do passo tira o "?acao=" do endereço quando termina de abrir (a ação vale uma vez): espera assentar antes do
            // próximo clique, como uma pessoa que olha a tela (v80: o anel clicado antes voltava para a tela do passo).
            await s.EsperarAsync();
            try { await p.WaitForURLAsync(u => !u.Contains("acao=", StringComparison.Ordinal), new() { Timeout = 10_000 }); }
            catch (TimeoutException) { }
            // O passo pode abrir uma janela (a grade dos profissionais): fecha com Esc, como uma pessoa, antes de ir ao trilho.
            var janela = p.Locator("[role=dialog]:visible, [role=alertdialog]:visible");
            if (await janela.CountAsync() > 0)
            {
                await p.Keyboard.PressAsync("Escape");
                await Expect(janela).ToHaveCountAsync(0);
            }

            s.Passo("o anel do trilho leva à lista inteira");
            await p.Locator("[data-anel-da-configuracao]").ClickAsync();
            await p.WaitForURLAsync(new Regex("/configuracao/inicial"), new() { Timeout = 15_000 });
            await Expect(p.Locator("[data-roteiro]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        }
        finally
        {
            s.Passo("a prévia volta como estava");
            await s.IrParaAsync(RecepcaoDaPrevia.EnderecoPrimeiroUso + "?desfazer=1");
        }
    });
}
