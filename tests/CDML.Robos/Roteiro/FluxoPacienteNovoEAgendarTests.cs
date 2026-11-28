using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O fluxo guiado "Paciente novo + agendar" (catálogo de fluxos, onda 1, dono 26/11/2026), pelo caminho real da prévia: Recepção ›
/// Agenda › "Paciente novo + agendar"; 1 o cadastro na hora (nome, celular e nascimento); 2 a Dra. Lívia e o próximo horário livre
/// sugerido; 3 A receber no dia; no fim, a mensagem do WhatsApp pronta (nada é enviado) e o comprovante do agendamento.
/// Em 1366, 1024 e no celular (390, toque).
/// </summary>
public sealed class FluxoPacienteNovoEAgendarTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Paciente_novo_e_agendar_em_1366() => Roteiro(1366, 800, false);

    [FatoDoRoteiro]
    public Task Paciente_novo_e_agendar_em_1024() => Roteiro(1024, 768, false);

    [FatoDoRoteiro]
    public Task Paciente_novo_e_agendar_no_celular() => Roteiro(390, 844, true);

    /// <summary>
    /// Rodada v89 (robôs no relógio): o endereço com a ação, aberto com a PÁGINA INTEIRA (o "Marcar as próximas sessões" do guia
    /// chega com forceLoad; o link salvo e o F5 também), abre o guia e só depois tira a ação do endereço. A Agenda tirava a ação já na
    /// pré-renderização: o NavigateTo virava um redirecionamento para o endereço limpo e a tela interativa nascia sem a ação (nada
    /// abria, nem o aviso). Vale em qualquer dia e hora: não depende do dia da clínica.
    /// </summary>
    [FatoDoRoteiro]
    public Task Acao_pelo_endereco_com_a_pagina_inteira_abre_o_guia() => RodarAsync("Fluxo · ação pelo endereço com a página inteira", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
        await s.IrParaAsync("/recepcao/agenda?acao=fluxo-agendar");
        await Expect(p.Locator("[data-fluxo=paciente-agendar]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(p).ToHaveURLAsync(new Regex(@"/recepcao/agenda(?!.*acao=)"), new() { Timeout = 15_000 });
        await s.ConferirAsync("guia aberto pelo endereço");
        await Ajuda.FecharOGuiaAsync(p);
    }, 1366, 800);

    private Task Roteiro(int largura, int altura, bool toque) => RodarAsync($"Fluxo · paciente novo + agendar · {largura}", async s =>
    {
        var p = s.Pagina;
        var nome = $"Paciente Inventada do Fluxo {largura}";
        s.Passo("prévia: ver como Recepção");
        await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
        await Menu.IrAsync(s, "Recepção", "Agenda");
        await Ajuda.SairDoFeriadoNaAgendaAsync(p);

        s.Passo("abrir o fluxo");
        await p.Locator("[data-acoes-da-pagina] [data-acao=agendar]").ClickAsync();   // v89: o Agendar abre o guia
        var fluxo = p.Locator("[data-fluxo=paciente-agendar]");
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "1", new() { Timeout = 10_000 });

        s.Passo("1 · quem: cadastro na hora");
        await fluxo.Locator("#ep-busca").FillAsync(nome);
        await fluxo.Locator("[data-acao=pre-cadastro]").ClickAsync();
        // O nome com algarismos (o desta largura) não vira o nome do cadastro: algarismo é busca por telefone ou CPF. Preenche.
        await fluxo.Locator("#pr-nome").FillAsync(nome);
        await fluxo.Locator("#pr-nascimento").FillAsync("10/03/1990");
        await fluxo.Locator("#pr-nascimento").PressAsync("Tab");
        await fluxo.Locator("#pr-telefone").FillAsync($"(00) 90000-{largura % 10000:D4}");
        await fluxo.Locator("[data-acao=salvar-pre-cadastro]").ClickAsync();
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 10_000 });
        await s.ConferirAsync("fluxo passo 2");

        s.Passo("2 · quando: o próximo horário livre da Dra. Lívia");
        await Ajuda.EscolherAsync(fluxo, "fa-com", "Lívia");
        await Expect(fluxo.Locator("[data-proximo-livre]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await fluxo.Locator("[data-acao=fluxo-usar-horario]").ClickAsync();
        await Expect(fluxo.Locator("[data-acao=fluxo-principal]")).ToBeEnabledAsync();
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "3", new() { Timeout = 10_000 });

        s.Passo("3 · confirmar: A receber no dia");
        await fluxo.Locator("#fa-pagamento [data-valor=areceber]").ClickAsync();
        await s.ConferirAsync("fluxo passo 3");
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(fluxo).ToHaveAttributeAsync("data-concluido", "true", new() { Timeout = 15_000 });
        await Expect(fluxo).ToContainTextAsync($"Pronto: {nome} agendado");
        await Expect(fluxo).ToContainTextAsync("Cadastro novo criado");

        s.Passo("fim: a mensagem do WhatsApp pronta (sem envio) e o comprovante");
        await Expect(fluxo.Locator("[data-mensagem-whatsapp]")).ToContainTextAsync("Olá, Paciente!", new() { Timeout = 10_000 });
        await s.ConferirAsync("fluxo concluido");
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/recepcao/agendamento/[0-9a-f-]{36}/comprovante$"), new() { Timeout = 15_000 });
    }, largura, altura, toque);
}
