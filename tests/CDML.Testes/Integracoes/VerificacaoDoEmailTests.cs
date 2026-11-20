using System.Net;
using System.Text.Json;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Integracoes.Email;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Apoio = CDML.Testes.Financeiro.Apoio;

namespace CDML.Testes.Integracoes;

/// <summary>E-mail de teste e estado do e-mail, com PostgreSQL de verdade (trilha) e o Resend falso.</summary>
public sealed class VerificacaoDoEmailTests : IDisposable
{
    private const string ChaveFalsa = "chave-de-teste-nao-real";
    private const string Para = "gestora.ficticia@exemplo.com.br";

    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "cdml-email-teste-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    private static OpcoesDeEmail Resend(string? chave = ChaveFalsa, string? remetente = "Clínica Fictícia <financeiro@clinica-ficticia.exemplo>") => new()
    {
        Modo = ModoDeEmail.Resend,
        Remetente = remetente,
        Resend = new OpcoesDoResend { ChaveApi = chave, Tentativas = 3, EsperaEntreTentativasEmMilissegundos = 0, TempoLimiteEmSegundos = 15 },
    };

    private static EmailPeloResend PeloResend(ManipuladorFalso manipulador, OpcoesDeEmail opcoes) =>
        new EmailPeloResend(new FabricaFalsa(manipulador, "https://resend.exemplo/"), Options.Create(opcoes), NullLogger<EmailPeloResend>.Instance);

    private static VerificacaoDoEmail Verificacao(Apoio.AmbienteComBanco ambiente, IServiceScope escopo, IEnvioDeEmail envio, OpcoesDeEmail opcoes, IUsuarioAtual? usuario = null) =>
        new(escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>(), usuario ?? ambiente.Usuario, ambiente.Relogio, envio, Options.Create(opcoes));

    private static async Task<List<RegistroDeAuditoria>> TrilhaAsync(Apoio.AmbienteComBanco ambiente)
    {
        using var escopo = ambiente.Escopos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<CDML.Infraestrutura.Persistencia.BancoCdml>();
        return await banco.Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Entidade == "Email").OrderBy(r => r.Id).ToListAsync();
    }

    [Apoio.FatoComBanco]
    public async Task Resend_aceitou_e_sucesso_com_o_id_frase_honesta_e_linha_na_trilha()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, """{"id":"id-ficticio-1"}""");
        var opcoes = Resend();
        var verificacao = Verificacao(ambiente, escopo, PeloResend(manipulador, opcoes), opcoes);

        var r = await verificacao.EnviarTesteAsync("  " + Para + " ");

        r.Sucesso.Should().BeTrue();
        r.Valor!.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        r.Valor.IdentificadorNoProvedor.Should().Be("id-ficticio-1");
        r.Valor.Frase.Should().Contain("aceito ainda não quer dizer entregue");
        var (pedido, corpo) = manipulador.Pedidos.Single();
        pedido.Headers.GetValues("Idempotency-Key").Single().Should().StartWith("email-teste-");
        using (var json = JsonDocument.Parse(corpo!))
        {
            json.RootElement.GetProperty("to")[0].GetString().Should().Be(Para);
            json.RootElement.GetProperty("text").GetString().Should().Contain("Renata Gestora").And.Contain("12/11/2026 às 10:00");
        }

        var trilha = await TrilhaAsync(ambiente);
        trilha.Should().ContainSingle().Which.Should().Match<RegistroDeAuditoria>(t =>
            t.Acao == "email.teste.sucesso" && t.UsuarioNome == "Renata Gestora" && t.Resumo.Contains("g***@exemplo.com.br") && !t.Resumo.Contains(Para));

        var estado = await verificacao.EstadoAsync();
        estado.Modo.Should().Be(ModoDoEnvioDeEmail.Resend);
        estado.Situacao.Should().Be(SituacaoDoEnvioDeEmail.Ligado);
        estado.Configurado.Should().BeTrue();
        estado.Pendencias.Should().BeEmpty();
        estado.UltimoTeste.Should().BeEquivalentTo(new UltimoTesteDeEmail(r.Valor.Em, "Renata Gestora", "g***@exemplo.com.br", DesfechoExterno.Sucesso, r.Valor.Frase));
    }

    [Apoio.FatoComBanco]
    public async Task Resend_4xx_e_recusado_com_a_mensagem_do_provedor_sem_repetir()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.Forbidden, """{"statusCode":403,"name":"validation_error","message":"The domain is not verified."}""");
        var opcoes = Resend();
        var verificacao = Verificacao(ambiente, escopo, PeloResend(manipulador, opcoes), opcoes);

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Valor!.Desfecho.Should().Be(DesfechoExterno.Recusado);
        r.Valor.Frase.Should().StartWith("O provedor recusou").And.Contain("domain is not verified");
        manipulador.Pedidos.Should().ContainSingle();
        (await TrilhaAsync(ambiente)).Single().Acao.Should().Be("email.teste.recusado");
        (await verificacao.EstadoAsync()).UltimoTeste!.Desfecho.Should().Be(DesfechoExterno.Recusado);
    }

    [Apoio.FatoComBanco]
    public async Task Resend_5xx_e_nao_sei_depois_das_tentativas_do_adaptador_com_a_mesma_chave()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.InternalServerError, """{"name":"application_error"}""");
        var opcoes = Resend();
        var verificacao = Verificacao(ambiente, escopo, PeloResend(manipulador, opcoes), opcoes);

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Valor!.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        r.Valor.Frase.Should().Contain("pode ter saído");
        manipulador.Pedidos.Should().HaveCount(3, "as 3 tentativas são as do adaptador; a verificação não repete nada por conta própria");
        manipulador.Pedidos.Select(p => p.Pedido.Headers.GetValues("Idempotency-Key").Single()).Distinct().Should().ContainSingle();
        (await TrilhaAsync(ambiente)).Single().Acao.Should().Be("email.teste.naosesabe");
    }

    [Apoio.FatoComBanco]
    public async Task Resend_tempo_esgotado_e_nao_sei()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var opcoes = Resend();
        opcoes.Resend.TempoLimiteEmSegundos = 0;
        opcoes.Resend.Tentativas = 1;
        var lento = new ManipuladorFalso(async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var verificacao = Verificacao(ambiente, escopo, PeloResend(lento, opcoes), opcoes);

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Valor!.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        r.Valor.Frase.Should().Contain("demorou demais");
        (await verificacao.EstadoAsync()).UltimoTeste!.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Apoio.FatoComBanco]
    public async Task Desligado_e_nao_configurado_sem_tentar_nada_e_diz_o_que_falta()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var opcoes = new OpcoesDeEmail();
        var verificacao = Verificacao(ambiente, escopo, new EmailDesligado(), opcoes);

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Valor!.Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
        r.Valor.Frase.Should().Contain("nada foi tentado").And.Contain("envio de e-mail está desligado").And.NotContain("__");
        (await TrilhaAsync(ambiente)).Single().Acao.Should().Be("email.teste.naoconfigurado");
        var estado = await verificacao.EstadoAsync();
        estado.Modo.Should().Be(ModoDoEnvioDeEmail.Desligado);
        estado.Situacao.Should().Be(SituacaoDoEnvioDeEmail.Desligado);
        estado.Configurado.Should().BeFalse();
        estado.Pendencias.Should().ContainSingle().Which.Should().Contain("desligado");
    }

    [Apoio.FatoComBanco]
    public async Task Resend_sem_chave_nem_remetente_lista_o_que_falta_e_nunca_mostra_chave()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, "{}");
        var semNada = Resend(chave: null, remetente: null);

        var estado = await Verificacao(ambiente, escopo, PeloResend(manipulador, semNada), semNada).EstadoAsync();

        estado.Configurado.Should().BeFalse();
        estado.Situacao.Should().Be(SituacaoDoEnvioDeEmail.FaltaConfigurar);
        estado.UltimoTeste.Should().BeNull();
        estado.Pendencias.Should().HaveCount(2);
        estado.Pendencias[0].Should().Contain("chave do Resend").And.NotContain("__");
        estado.Pendencias[1].Should().Contain("remetente dos e-mails").And.NotContain("__");

        var remetenteRuim = Resend(remetente: "financeiro sem arroba");
        var outro = await Verificacao(ambiente, escopo, PeloResend(manipulador, remetenteRuim), remetenteRuim).EstadoAsync();
        outro.Pendencias.Should().ContainSingle().Which.Should().Contain("não é um endereço de e-mail válido");
        outro.Situacao.Should().Be(SituacaoDoEnvioDeEmail.FaltaConfigurar, "com chave mas remetente inválido não está ligado");
        JsonSerializer.Serialize(outro).Should().NotContain(ChaveFalsa);
        manipulador.Pedidos.Should().BeEmpty();
    }

    [Apoio.FatoComBanco]
    public async Task Arquivo_grava_o_eml_e_a_frase_diz_que_nada_foi_enviado()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var opcoes = new OpcoesDeEmail { Modo = ModoDeEmail.Arquivo, Arquivo = new OpcoesDoArquivo { Pasta = _pasta } };
        var verificacao = Verificacao(ambiente, escopo, new EmailEmArquivo(Options.Create(opcoes), new RelogioFalso()), opcoes);

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Valor!.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        r.Valor.Frase.Should().Contain("Nada foi enviado");
        Directory.GetFiles(_pasta, "email-teste-*.eml").Should().ContainSingle();
        var estado = await verificacao.EstadoAsync();
        estado.Modo.Should().Be(ModoDoEnvioDeEmail.Arquivo);
        estado.Situacao.Should().Be(SituacaoDoEnvioDeEmail.SoEmArquivo, "no modo Arquivo nada sai: nunca \"ligado\"");
    }

    [Apoio.FatoComBanco]
    public async Task Duplo_clique_no_mesmo_minuto_usa_a_mesma_chave_de_idempotencia()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, """{"id":"x"}""");
        var opcoes = Resend();
        var verificacao = Verificacao(ambiente, escopo, PeloResend(manipulador, opcoes), opcoes);

        await verificacao.EnviarTesteAsync(Para);
        await verificacao.EnviarTesteAsync(Para.ToUpperInvariant());

        manipulador.Pedidos.Select(p => p.Pedido.Headers.GetValues("Idempotency-Key").Single()).Distinct().Should().ContainSingle();
    }

    [Apoio.FatoComBanco]
    public async Task Endereco_invalido_e_recusado_junto_do_campo_sem_enviar_nem_gravar()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, "{}");
        var opcoes = Resend();
        var verificacao = Verificacao(ambiente, escopo, PeloResend(manipulador, opcoes), opcoes);

        foreach (var ruim in new[] { "", "sem-arroba", "a@b.com.br, c@d.com.br" })
        {
            var r = await verificacao.EnviarTesteAsync(ruim);
            r.Sucesso.Should().BeFalse();
            r.Campo.Should().Be("para");
            r.Motivo.Should().Be(MotivoDaFalha.Regra);
        }

        manipulador.Pedidos.Should().BeEmpty();
        (await TrilhaAsync(ambiente)).Should().BeEmpty();
    }

    [Apoio.FatoComBanco]
    public async Task Sem_a_permissao_de_configurar_nao_envia()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, "{}");
        var opcoes = Resend();
        var semConfigurar = new Apoio.UsuarioFalso("Ana Financeiro", [PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Lancar]);
        var verificacao = Verificacao(ambiente, escopo, PeloResend(manipulador, opcoes), opcoes, semConfigurar);

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        manipulador.Pedidos.Should().BeEmpty();
        (await verificacao.EstadoAsync()).UltimoTeste.Should().BeNull("ver o estado só pede Financeiro.Ver");
    }

    [Apoio.FatoComBanco]
    public async Task Estado_traz_o_teste_mais_recente()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        var opcoes = Resend();
        using (var escopo = ambiente.Escopos.CreateScope())
        {
            await Verificacao(ambiente, escopo, PeloResend(ManipuladorFalso.Responde(HttpStatusCode.InternalServerError), opcoes), opcoes).EnviarTesteAsync(Para);
        }

        ambiente.Relogio.Hoje = ambiente.Relogio.Hoje.AddDays(1);
        using (var escopo = ambiente.Escopos.CreateScope())
        {
            await Verificacao(ambiente, escopo, PeloResend(ManipuladorFalso.Responde(HttpStatusCode.OK, """{"id":"y"}"""), opcoes), opcoes).EnviarTesteAsync("outra.pessoa@exemplo.com.br");
        }

        using var leitura = ambiente.Escopos.CreateScope();
        var estado = await Verificacao(ambiente, leitura, new EmailDesligado(), opcoes).EstadoAsync();
        estado.UltimoTeste!.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        estado.UltimoTeste.Para.Should().Be("o***@exemplo.com.br");
        estado.UltimoTeste.Em.Should().Be(ambiente.Relogio.Agora);
    }

    [Apoio.FatoComBanco]
    public async Task Arquivo_sem_pasta_e_falta_configurar()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var opcoes = new OpcoesDeEmail { Modo = ModoDeEmail.Arquivo };

        var estado = await Verificacao(ambiente, escopo, new EmailEmArquivo(Options.Create(opcoes), new RelogioFalso()), opcoes).EstadoAsync();

        estado.Situacao.Should().Be(SituacaoDoEnvioDeEmail.FaltaConfigurar);
        estado.Pendencias.Should().ContainSingle().Which.Should().Contain("pasta onde o servidor grava os e-mails").And.NotContain("__");
    }

    [Theory]
    [InlineData("fulano@exemplo.com.br", "f***@exemplo.com.br")]
    [InlineData("a@b.co", "a***@b.co")]
    [InlineData("sem-arroba", "***")]
    public void Endereco_na_trilha_e_mascarado(string endereco, string esperado)
    {
        VerificacaoDoEmail.Mascarar(endereco).Should().Be(esperado);
    }
}
