using System.Net;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using CDML.Testes.Acesso.Apoio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Acesso;

/// <summary>
/// A entrada pelas telas de verdade (HTTP, cookies, antiforgery), sobre PostgreSQL: o caminho
/// inteiro do primeiro gestor, as duas barreiras de permissão, sair e sair de todas, e o freio.
/// </summary>
public partial class EntradaPeloNavegadorTests
{
    private const string Gestor = "gestor@clinica.exemplo";
    private const string SenhaDoGestor = "cafe forte com pao de queijo";

    [FatoComPostgres]
    public async Task Sem_sessao_toda_tela_manda_para_a_entrada()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();

        var resposta = await navegador.AbrirAsync("/acessos");

        resposta.Situacao.Should().Be(HttpStatusCode.Redirect);
        resposta.Destino.Should().Contain("/entrar?voltar=%2Facessos");
        (await navegador.AbrirAsync("/entrar")).Html.Should().Contain("Passo 1 de 2: e-mail e senha.");
        (await navegador.AbrirAsync("/entrar/codigo")).Destino.Should().Be("/entrar?venceu=1", "sem a senha, não se chega ao código");
        (await navegador.AbrirAsync("/_framework/blazor.web.js")).Situacao.Should().Be(HttpStatusCode.OK, "a tela de entrada carrega o script do Blazor sem sessão");
    }

    /// <summary>B14 (bug bounty v13): formulário da entrada sem token válido (página velha, outra entrada no navegador).</summary>
    [FatoComPostgres]
    public async Task Formulario_da_entrada_com_token_vencido_volta_a_entrada_com_a_frase_e_sem_tela_tecnica()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();

        // Sem abrir a página antes: o envio não leva o token antiforgery, como um formulário de outra sessão.
        var envio = await navegador.EnviarAsync("/entrar", ("_handler", "entrar"), ("Dados.Email", "alguem@clinica.exemplo"), ("Dados.Senha", "qualquer coisa"));
        envio.Situacao.Should().Be(HttpStatusCode.Redirect);
        envio.Destino.Should().Be("/entrar?expirou=1");
        envio.Html.Should().NotContain("antiforgery");

        (await navegador.EnviarAsync("/entrar/codigo", ("_handler", "codigo"))).Destino.Should().Be("/entrar?expirou=1", "o código também volta à entrada");
        (await navegador.AbrirAsync("/entrar?expirou=1")).Html.Should().Contain(CDML.Web.Entrada.Paginas.Entrar.FraseDaPaginaVencida);
    }

    [FatoComPostgres]
    public async Task Primeiro_gestor_vai_do_comando_a_tela_de_acessos_e_volta_com_o_codigo()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();
        var segredo = await PrimeiroAcessoAsync(hospedeiro, navegador, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);

        var acessos = await navegador.AbrirAsync("/acessos");
        acessos.Situacao.Should().Be(HttpStatusCode.OK);
        acessos.Html.Should().Contain("Usuários e acessos").And.Contain(Gestor).And.Contain("Cadastrado");

        // Sair, e entrar de novo: agora pede o código do aplicativo.
        await navegador.AbrirAsync("/entrar/esqueci");
        (await navegador.EnviarAsync("/sair")).Destino.Should().Be("/entrar?saiu=1");
        (await navegador.AbrirAsync("/acessos")).Situacao.Should().Be(HttpStatusCode.Redirect);

        hospedeiro.Relogio.Avancar(TimeSpan.FromMinutes(1));
        await navegador.AbrirAsync("/entrar");
        (await navegador.EnviarAsync("/entrar", ("Dados.Email", Gestor), ("Dados.Senha", SenhaDoGestor))).Destino.Should().Be("/entrar/codigo");
        await navegador.AbrirAsync("/entrar/codigo");
        var incompleto = await navegador.EnviarAsync("/entrar/codigo", ("Dados.Codigo", "418 2"));
        incompleto.Html.Should().Contain("Faltam 2 números.");
        (await navegador.EnviarAsync("/entrar/codigo", ("Dados.Codigo", Codigo(hospedeiro, segredo)))).Destino.Should().Be("/");
        (await navegador.AbrirAsync("/acessos")).Situacao.Should().Be(HttpStatusCode.OK);
    }

    [FatoComPostgres]
    public async Task Sem_a_permissao_a_tela_de_acessos_nem_abre_e_o_servico_tambem_recusa()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var gestor = hospedeiro.NovoNavegador();
        await PrimeiroAcessoAsync(hospedeiro, gestor, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);
        var provisoria = await CriarPessoaAsync(hospedeiro, "fat@clinica.exemplo", Perfil.NomeFinanceiro);

        using var faturista = hospedeiro.NovoNavegador();
        await PrimeiroAcessoAsync(hospedeiro, faturista, "fat@clinica.exemplo", provisoria, "frase longa do faturamento");

        // Primeira barreira: a página.
        var resposta = await faturista.AbrirAsync("/acessos");
        resposta.Situacao.Should().Be(HttpStatusCode.Redirect);
        resposta.Destino.Should().Contain("/acesso-negado");

        // Tela que aceita uma de várias permissões (Indicadores: "Financeiro.Ver|Faturamento.Ver"): a política separa os nomes;
        // sem isso, nenhuma permissão teria esse nome composto e a tela não abriria para ninguém.
        (await faturista.AbrirAsync("/indicadores")).Situacao.Should().Be(HttpStatusCode.OK);

        // Segunda barreira: o serviço, chamado com a sessão do faturista, recusa sozinho.
        await using var escopo = hospedeiro.Servicos.CreateAsyncScope();
        var sessao = escopo.ServiceProvider.GetRequiredService<CDML.Web.Entrada.Sessao.SessaoDaConexao>();
        sessao.DefinirPeloCircuito(await PrincipalDeAsync(hospedeiro, "fat@clinica.exemplo"));
        var recusa = await escopo.ServiceProvider.GetRequiredService<ServicoDeUsuarios>().CriarAsync("Intrusa", "intrusa@clinica.exemplo", Guid.NewGuid());
        recusa.Frase.Should().Be(ServicoDeUsuarios.FraseSemPermissao);
    }

    [FatoComPostgres]
    public async Task Sair_de_todas_as_sessoes_derruba_o_outro_navegador_no_pedido_seguinte()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var noEscritorio = hospedeiro.NovoNavegador();
        var segredo = await PrimeiroAcessoAsync(hospedeiro, noEscritorio, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);

        using var emCasa = hospedeiro.NovoNavegador();
        hospedeiro.Relogio.Avancar(TimeSpan.FromMinutes(1));
        await EntrarAsync(hospedeiro, emCasa, Gestor, SenhaDoGestor, segredo);
        (await emCasa.AbrirAsync("/acessos")).Situacao.Should().Be(HttpStatusCode.OK);

        await noEscritorio.AbrirAsync("/entrar/esqueci");
        (await noEscritorio.EnviarAsync("/sair/todas")).Destino.Should().Be("/entrar?saiu=todas");

        (await emCasa.AbrirAsync("/acessos")).Situacao.Should().Be(HttpStatusCode.Redirect, "o carimbo mudou: a sessão da outra máquina caiu");
    }

    [FatoComPostgres]
    public async Task Sair_invalida_no_servidor_o_cookie_copiado_antes()
    {
        // Pentest 20/11: "Sair" só apagava o cookie deste navegador; uma cópia dele entrava até a ociosidade ou as 10 horas.
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();
        await PrimeiroAcessoAsync(hospedeiro, navegador, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);

        using var copia = hospedeiro.NovoNavegador();
        foreach (Cookie cookie in navegador.Cookies.GetAllCookies())
        {
            copia.Cookies.Add(cookie);
        }

        (await copia.AbrirAsync("/acessos")).Situacao.Should().Be(HttpStatusCode.OK, "a cópia do cookie vale enquanto a sessão está aberta");
        await navegador.AbrirAsync("/entrar/esqueci");
        (await navegador.EnviarAsync("/sair")).Destino.Should().Be("/entrar?saiu=1");
        (await copia.AbrirAsync("/acessos")).Situacao.Should().Be(HttpStatusCode.Redirect, "depois de sair, o cookie copiado não vale mais");
    }

    [FatoComPostgres]
    public async Task Sair_sem_o_token_da_pagina_nao_encerra_a_sessao()
    {
        // Pentest 20/11: o POST de sair sem token (de outro subdomínio, por exemplo) encerrava a sessão.
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();
        await PrimeiroAcessoAsync(hospedeiro, navegador, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);

        (await navegador.EnviarSemFormularioAsync("/sair")).Destino.Should().Be("/");
        (await navegador.EnviarSemFormularioAsync("/sair/todas")).Destino.Should().Be("/");
        (await navegador.AbrirAsync("/acessos")).Situacao.Should().Be(HttpStatusCode.OK, "sem o token da própria página, ninguém sai");
    }

    [FatoComPostgres]
    public async Task Computador_marcado_como_confiavel_entra_so_com_a_senha()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();
        var segredo = await PrimeiroAcessoAsync(hospedeiro, navegador, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);
        await navegador.AbrirAsync("/entrar/esqueci");
        await navegador.EnviarAsync("/sair");

        hospedeiro.Relogio.Avancar(TimeSpan.FromMinutes(1));
        await EntrarAsync(hospedeiro, navegador, Gestor, SenhaDoGestor, segredo, confiar: true);
        await navegador.AbrirAsync("/entrar/esqueci");
        await navegador.EnviarAsync("/sair");

        await navegador.AbrirAsync("/entrar");
        (await navegador.EnviarAsync("/entrar", ("Dados.Email", Gestor), ("Dados.Senha", SenhaDoGestor))).Destino.Should().Be("/", "o computador confiável dispensa o código");
    }

    [FatoComPostgres]
    public async Task Senha_errada_mostra_a_frase_e_o_freio_por_endereco_segura_a_enxurrada()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync(enviosPorMinuto: 3);
        await hospedeiro.CriarGestorPeloComandoAsync(Gestor);
        using var navegador = hospedeiro.NovoNavegador();

        await navegador.AbrirAsync("/entrar");
        (await navegador.EnviarAsync("/entrar", ("Dados.Email", Gestor), ("Dados.Senha", "errada mas comprida"))).Html.Should().Contain(ServicoDeEntrada.FraseDeRecusa);
        await navegador.EnviarAsync("/entrar", ("Dados.Email", Gestor), ("Dados.Senha", "errada mas comprida"));
        await navegador.EnviarAsync("/entrar", ("Dados.Email", Gestor), ("Dados.Senha", "errada mas comprida"));

        // A borda (LimitesDaBorda): o formulário freado volta para a entrada com a frase, não para uma página técnica.
        var freado = await navegador.EnviarAsync("/entrar", ("Dados.Email", Gestor), ("Dados.Senha", "errada mas comprida"));
        (freado.Situacao, freado.Destino).Should().Be((HttpStatusCode.SeeOther, "/entrar?muitas=1"));
        (await navegador.AbrirAsync(freado.Destino!)).Html.Should().Contain(CDML.Web.Entrada.LimitesDaBorda.FraseDeMuitasTentativas);
    }

    [FatoComPostgres]
    public async Task Tela_de_entrada_manda_cabecalhos_de_seguranca_e_nao_fica_em_cache()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var cliente = hospedeiro.NovoNavegador();
        var servidor = hospedeiro.Servicos.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>() as Microsoft.AspNetCore.TestHost.TestServer;
        using var http = servidor!.CreateClient();
        http.BaseAddress = new Uri("https://localhost");

        using var resposta = await http.GetAsync("/entrar");

        resposta.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
        resposta.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        resposta.Headers.CacheControl!.NoStore.Should().BeTrue();
    }

    [FatoComPostgres]
    public async Task Minha_conta_mostra_a_pessoa_e_leva_sair_de_todos_os_aparelhos_a_quem_nao_e_gestor()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var gestor = hospedeiro.NovoNavegador();
        await PrimeiroAcessoAsync(hospedeiro, gestor, Gestor, await hospedeiro.CriarGestorPeloComandoAsync(Gestor), SenhaDoGestor);
        var provisoria = await CriarPessoaAsync(hospedeiro, "fat@clinica.exemplo", Perfil.NomeFinanceiro);
        using var faturista = hospedeiro.NovoNavegador();
        await PrimeiroAcessoAsync(hospedeiro, faturista, "fat@clinica.exemplo", provisoria, "frase longa do faturamento");

        var conta = await faturista.AbrirAsync("/minha-conta");

        conta.Situacao.Should().Be(HttpStatusCode.OK, "toda pessoa com sessão alcança a própria conta, sem permissão especial");
        conta.Html.Should().Contain("fat@clinica.exemplo").And.Contain(">Financeiro<").And.Contain("Aplicativo cadastrado")
            .And.Contain("action=\"/sair/todas\"").And.Contain("Sair de todos os aparelhos");
        (await faturista.EnviarOFormularioAsync("/sair/todas")).Destino.Should().Be("/entrar?saiu=todas", "o botão da própria tela, com o token dele");
        (await faturista.AbrirAsync("/minha-conta")).Situacao.Should().Be(HttpStatusCode.Redirect);
    }

    [FatoComPostgres]
    public async Task Telas_de_entrada_trazem_o_logotipo_da_clinica_e_nao_o_monograma()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();

        var entrar = await navegador.AbrirAsync("/entrar");

        entrar.Html.Should().Contain("class=\"logotipo logotipo--config\"").And.NotContain("entrar__logo");
    }

    [FatoComPostgres]
    public async Task Esqueci_a_senha_na_homologacao_diz_que_o_email_ficou_em_arquivo()
    {
        var pasta = Directory.CreateTempSubdirectory("cdml-emails-").FullName;
        try
        {
            await using var hospedeiro = await HospedeiroDeTeste.CriarAsync(configuracao: new Dictionary<string, string?>
            {
                ["Email:Modo"] = "Arquivo",
                ["Email:Arquivo:Pasta"] = pasta,
                ["Email:Remetente"] = "Clínica Fictícia <sistema@clinica.exemplo>",
            });
            await hospedeiro.CriarGestorPeloComandoAsync(Gestor);
            using var navegador = hospedeiro.NovoNavegador();

            var tela = await navegador.AbrirAsync("/entrar/esqueci");
            tela.Html.Should().Contain("Ambiente de homologação").And.NotContain("Mandamos para o seu e-mail");

            var depois = await navegador.EnviarAsync("/entrar/esqueci", ("Dados.Email", Gestor));
            depois.Html.Should().Contain("gravado em arquivo no servidor, não enviado").And.NotContain("caixa de spam");
            Directory.EnumerateFiles(pasta, "*.eml", SearchOption.AllDirectories).Should().ContainSingle("o e-mail existe, só que em arquivo");
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }

    [FatoComPostgres]
    public async Task Link_de_redefinicao_usa_o_endereco_publico_configurado_e_nao_o_Host_do_pedido()
    {
        // Segurança (auditoria de 19/11): o Host do pedido é escolha de quem pede; o token não pode ir para outro domínio.
        var pasta = Directory.CreateTempSubdirectory("cdml-emails-").FullName;
        try
        {
            await using var hospedeiro = await HospedeiroDeTeste.CriarAsync(configuracao: new Dictionary<string, string?>
            {
                ["Email:Modo"] = "Arquivo",
                ["Email:Arquivo:Pasta"] = pasta,
                ["Email:Remetente"] = "Clínica Fictícia <sistema@clinica.exemplo>",
                ["Acesso:EnderecoPublico"] = "https://sistema.clinica.exemplo/",
            });
            await hospedeiro.CriarGestorPeloComandoAsync(Gestor);
            using var navegador = hospedeiro.NovoNavegador();

            await navegador.AbrirAsync("/entrar/esqueci");
            await navegador.EnviarAsync("/entrar/esqueci", ("Dados.Email", Gestor));

            var eml = await File.ReadAllTextAsync(Directory.EnumerateFiles(pasta, "*.eml", SearchOption.AllDirectories).Single());
            // O corpo vai em base64 (EmailEmArquivo): decodifica cada parte antes de procurar o link.
            var email = string.Concat(System.Text.RegularExpressions.Regex.Matches(eml, @"Content-Transfer-Encoding: base64\r\n\r\n([A-Za-z0-9+/=\r\n]+)")
                .Select(m => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups[1].Value.Replace("\r\n", string.Empty, StringComparison.Ordinal)))));
            email.Should().Contain("https://sistema.clinica.exemplo/entrar/redefinir/").And.NotContain("localhost/entrar/redefinir");
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }

    [FatoComPostgres]
    public async Task Esqueci_a_senha_sem_email_ligado_manda_falar_com_o_gestor_e_nao_mostra_formulario()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync(configuracao: new Dictionary<string, string?> { ["Email:Modo"] = "Desligado" });
        using var navegador = hospedeiro.NovoNavegador();

        var tela = await navegador.AbrirAsync("/entrar/esqueci");

        tela.Html.Should().Contain("Esta instalação não envia e-mail").And.NotContain("id=\"e-email\"");
    }

    [FatoComPostgres]
    public async Task Saude_responde_sem_sessao_e_diz_se_o_banco_aceita_escrita()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();

        var resposta = await navegador.AbrirAsync("/saude");

        resposta.Situacao.Should().Be(HttpStatusCode.OK);
        resposta.Html.Should().Be("ok");
    }

    /// <summary>Senha provisória → senha nova → aplicativo (lendo a chave da tela) → códigos de recuperação. Devolve o segredo do aplicativo.</summary>
    private static async Task<byte[]> PrimeiroAcessoAsync(HospedeiroDeTeste hospedeiro, NavegadorDeTeste navegador, string email, string provisoria, string senha)
    {
        await navegador.AbrirAsync("/entrar");
        (await navegador.EnviarAsync("/entrar", ("Dados.Email", email), ("Dados.Senha", provisoria))).Destino.Should().Be("/entrar/nova-senha");
        await navegador.AbrirAsync("/entrar/nova-senha");
        (await navegador.EnviarAsync("/entrar/nova-senha", ("Dados.Nova", senha), ("Dados.Confirmacao", senha))).Destino.Should().Be("/entrar/aplicativo");

        var tela = await navegador.AbrirAsync("/entrar/aplicativo");
        tela.Html.Should().Contain("<svg class=\"qr\"");
        var chave = Chave().Match(tela.Html).Groups[1].Value.Replace(" ", string.Empty, StringComparison.Ordinal);
        var segredo = Base32.Decodificar(chave);
        (await navegador.AbrirAsync("/entrar/aplicativo")).Html.Should().Contain(Chave().Match(tela.Html).Value, "recarregar não sorteia outro segredo");

        var codigos = await navegador.EnviarAsync("/entrar/aplicativo", ("Dados.Codigo", Codigo(hospedeiro, segredo)));
        codigos.Html.Should().Contain("Guarde os códigos de recuperação");
        CodigoDeRecuperacao().Matches(codigos.Html).Should().HaveCount(10);
        hospedeiro.Relogio.Avancar(TimeSpan.FromSeconds(Totp.SegundosPorPasso));
        return segredo;
    }

    private static async Task EntrarAsync(HospedeiroDeTeste hospedeiro, NavegadorDeTeste navegador, string email, string senha, byte[] segredo, bool confiar = false)
    {
        await navegador.AbrirAsync("/entrar");
        (await navegador.EnviarAsync("/entrar", ("Dados.Email", email), ("Dados.Senha", senha))).Destino.Should().Be("/entrar/codigo");
        await navegador.AbrirAsync("/entrar/codigo");
        var campos = new List<(string, string)> { ("Dados.Codigo", Codigo(hospedeiro, segredo)) };
        if (confiar)
        {
            campos.Add(("Dados.Confiar", "true"));
        }

        (await navegador.EnviarAsync("/entrar/codigo", [.. campos])).Destino.Should().Be("/");
        hospedeiro.Relogio.Avancar(TimeSpan.FromSeconds(Totp.SegundosPorPasso));
    }

    private static async Task<string> CriarPessoaAsync(HospedeiroDeTeste hospedeiro, string email, string perfil)
    {
        await using var escopo = hospedeiro.Servicos.CreateAsyncScope();
        var gestor = await PrincipalDeAsync(hospedeiro, Gestor);
        escopo.ServiceProvider.GetRequiredService<CDML.Web.Entrada.Sessao.SessaoDaConexao>().DefinirPeloCircuito(gestor);
        var cache = hospedeiro.Servicos.GetRequiredService<CDML.Web.Entrada.Sessao.CacheDeAcessos>();
        await cache.ObterAsync(Guid.Parse(gestor.FindFirst("cdml:id")!.Value));
        var servico = escopo.ServiceProvider.GetRequiredService<ServicoDeUsuarios>();
        var id = (await servico.PerfisAsync()).Single(p => p.Nome == perfil).Id;
        return (await servico.CriarAsync("Pessoa de Teste", email, id)).SegredoParaMostrarUmaVez!;
    }

    private static async Task<System.Security.Claims.ClaimsPrincipal> PrincipalDeAsync(HospedeiroDeTeste hospedeiro, string email)
    {
        await using var escopo = hospedeiro.Servicos.CreateAsyncScope();
        var usuario = (await escopo.ServiceProvider.GetRequiredService<IRepositorioDeAcesso>().UsuarioPorEmailAsync(email))!;
        await hospedeiro.Servicos.GetRequiredService<CDML.Web.Entrada.Sessao.CacheDeAcessos>().ObterAsync(usuario.Id);
        return new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim("cdml:id", usuario.Id.ToString())], "teste"));
    }

    private static string Codigo(HospedeiroDeTeste hospedeiro, byte[] segredo) => Totp.Codigo(segredo, Totp.Passo(hospedeiro.Relogio.Agora));

    [GeneratedRegex("<div class=\"copia-cola\"><code[^>]*>([A-Z2-7 ]+)</code>")]
    private static partial Regex Chave();

    [GeneratedRegex("<code class=\"linha-digitavel\">[a-z2-9]{5}-[a-z2-9]{5}</code>")]
    private static partial Regex CodigoDeRecuperacao();
}
