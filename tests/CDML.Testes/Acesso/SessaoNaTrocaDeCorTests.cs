using System.Net;
using CDML.Testes.Acesso.Apoio;
using CDML.Web.Entrada.Sessao;
using FluentAssertions;

namespace CDML.Testes.Acesso;

/// <summary>
/// v106 (defeito da produção, 02/12/2026): logo depois da troca azul/verde, a tela aberta da recepção recebeu 401 em
/// POST /_blazor/negotiate por ~3 min (90 vezes), o circuito não voltou e os cliques em "Faltou" não gravaram.
/// Causa: a tela Blazor fica aberta o dia todo e NÃO manda o cookie; a sessão (60 min de ociosidade, deslizante só em pedido
/// HTTP) vencia com a pessoa trabalhando, e a reconexão, que é HTTP, era recusada. As chaves são as mesmas nas duas cores.
/// </summary>
public partial class EntradaPeloNavegadorTests
{
    [FatoComPostgres]
    public async Task O_cookie_de_uma_cor_abre_o_circuito_na_outra_com_as_mesmas_chaves()
    {
        await using var azul = await HospedeiroDeTeste.CriarAsync();
        using var naAzul = azul.NovoNavegador();
        await PrimeiroAcessoAsync(azul, naAzul, Gestor, await azul.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);
        (await naAzul.NegociarCircuitoAsync()).Should().Be(HttpStatusCode.OK);

        // A verde sobe (mesmo banco, mesma pasta das chaves, como a implantação) e a azul sai: a mesma aba fala com a verde.
        await using var verde = await HospedeiroDeTeste.CriarAsync(mesmaClinica: azul);
        using var naVerde = verde.NovoNavegador(naAzul.Cookies);
        (await naVerde.NegociarCircuitoAsync()).Should().Be(HttpStatusCode.OK, "o cookie da azul vale na verde: o circuito novo abre sem pedir login");
        (await naVerde.SessaoVivaAsync()).Should().Be(HttpStatusCode.NoContent);
        (await naVerde.AbrirAsync("/acessos")).Situacao.Should().Be(HttpStatusCode.OK);

        // A prova de que o teste distingue: uma cor com OUTRA pasta de chaves não lê o cookie (é o 401 da produção).
        await using var semAsChaves = await HospedeiroDeTeste.CriarAsync(mesmaClinica: azul, mesmasChaves: false);
        using var naOutra = semAsChaves.NovoNavegador(naAzul.Cookies);
        (await naOutra.NegociarCircuitoAsync()).Should().Be(HttpStatusCode.Unauthorized);
        (await naOutra.SessaoVivaAsync()).Should().Be(HttpStatusCode.Unauthorized, "a tela caída sabe que precisa ir à entrada");
    }

    [FatoComPostgres]
    public async Task Com_a_tela_em_uso_a_sessao_nao_vence_e_parada_60_minutos_vence()
    {
        var relogio = new RelogioDaSessao();
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync(relogioDaSessao: relogio);
        using var navegador = hospedeiro.NovoNavegador();
        await PrimeiroAcessoAsync(hospedeiro, navegador, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);

        // Trabalhando na tela (o cdml-reconexao.js pergunta /sessao/viva com uso): 50 + 50 min sem nenhuma página carregada.
        relogio.Avancar(TimeSpan.FromMinutes(50));
        (await navegador.SessaoVivaAsync()).Should().Be(HttpStatusCode.NoContent);
        relogio.Avancar(TimeSpan.FromMinutes(50));
        (await navegador.SessaoVivaAsync()).Should().Be(HttpStatusCode.NoContent);
        (await navegador.NegociarCircuitoAsync()).Should().Be(HttpStatusCode.OK, "100 min depois de entrar, com uso, a reconexão abre");

        // Parada 61 minutos (ninguém tocou na tela): a sessão vence como sempre, e a tela caída vai para a entrada.
        relogio.Avancar(TimeSpan.FromMinutes(61));
        (await navegador.NegociarCircuitoAsync()).Should().Be(HttpStatusCode.Unauthorized);
        (await navegador.SessaoVivaAsync()).Should().Be(HttpStatusCode.Unauthorized);
    }

    [FatoComPostgres]
    public async Task Sem_uso_da_pagina_a_reconexao_depois_de_uma_hora_era_recusada()
    {
        // O defeito como aconteceu: a pessoa entrou, trabalhou só dentro da tela (nenhum pedido HTTP) e, 61 min depois, a troca
        // de cor derrubou o circuito. A reconexão é recusada: sem o /sessao/viva (antes da v106) era sempre assim.
        var relogio = new RelogioDaSessao();
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync(relogioDaSessao: relogio);
        using var navegador = hospedeiro.NovoNavegador();
        await PrimeiroAcessoAsync(hospedeiro, navegador, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);

        relogio.Avancar(TimeSpan.FromMinutes(61));
        (await navegador.NegociarCircuitoAsync()).Should().Be(HttpStatusCode.Unauthorized);
    }

    [FatoComPostgres]
    public async Task Sessao_vencida_vai_a_entrada_e_volta_para_a_mesma_tela_depois_do_codigo()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();
        var segredo = await PrimeiroAcessoAsync(hospedeiro, navegador, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);
        await navegador.AbrirAsync("/entrar/esqueci");
        await navegador.EnviarAsync("/sair");

        // A página recarregou sem sessão: o cookie manda para a entrada com a tela de origem.
        var recarga = await navegador.AbrirAsync("/acessos?aba=perfis");
        recarga.Destino.Should().Be("/entrar?voltar=%2Facessos%3Faba%3Dperfis");

        hospedeiro.Relogio.Avancar(TimeSpan.FromMinutes(1));
        await navegador.AbrirAsync(recarga.Destino!);
        (await navegador.EnviarAsync(recarga.Destino!, ("Dados.Email", Gestor), ("Dados.Senha", SenhaDoGestor))).Destino.Should().Be("/entrar/codigo");
        await navegador.AbrirAsync("/entrar/codigo");
        (await navegador.EnviarAsync("/entrar/codigo", ("Dados.Codigo", Codigo(hospedeiro, segredo)))).Destino
            .Should().Be("/acessos?aba=perfis", "volta para a tela que estava aberta");
    }

    [Theory]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("/recepcao", "/recepcao")]
    [InlineData("/recepcao?dia=2026-12-02", "/recepcao?dia=2026-12-02")]
    [InlineData("//outro.exemplo/x", "/")]
    [InlineData("/\\outro.exemplo", "/")]
    [InlineData("https://outro.exemplo", "/")]
    [InlineData("recepcao", "/")]
    [InlineData("/entrar/codigo", "/")]
    [InlineData("/sair", "/")]
    [InlineData("/sessao/viva", "/")]
    [InlineData("/entrarnoportal", "/entrarnoportal")]
    public void A_volta_depois_da_entrada_so_aceita_endereco_deste_sistema(string? voltar, string esperado) =>
        DestinoDaVolta.Seguro(voltar).Should().Be(esperado);
}

/// <summary>O relógio do cookie e das 10 horas da sessão: começa agora e só anda quando o teste manda.</summary>
public sealed class RelogioDaSessao : TimeProvider
{
    private TimeSpan _avanco;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + _avanco;

    public void Avancar(TimeSpan quanto) => _avanco += quanto;
}
