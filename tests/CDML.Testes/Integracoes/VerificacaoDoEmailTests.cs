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

/// <summary>E-mail de teste e estado do e-mail, com PostgreSQL de verdade (trilha) e o SMTP falso (nada sai pela rede).</summary>
public sealed class VerificacaoDoEmailTests : IDisposable
{
    private const string SenhaFalsa = "senha-de-teste-nao-real";
    private const string Para = "gestora.ficticia@exemplo.com.br";

    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "cdml-email-teste-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    private static OpcoesDeEmail Smtp(string? servidor = "localhost", string? remetente = "Clínica Fictícia <naoresponda@clinica-ficticia.exemplo>") => new()
    {
        Modo = ModoDeEmail.Smtp,
        Remetente = remetente,
        Smtp = new OpcoesDoSmtp { Servidor = servidor, Porta = 25 },
    };

    private static EmailPorSmtp PorSmtp(OpcoesDeEmail opcoes) => new(Options.Create(opcoes), NullLogger<EmailPorSmtp>.Instance);

    /// <summary>O SMTP de mentira: responde o que o teste manda e guarda o que recebeu. Nada sai pela rede.</summary>
    private sealed class EnvioFalso(DesfechoExterno desfecho, string? id = null, string? mensagem = null) : IEnvioDeEmail
    {
        public List<MensagemDeEmail> Recebidas { get; } = [];

        public bool Configurado => true;

        public Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail m, CancellationToken ct = default)
        {
            Recebidas.Add(m);
            return Task.FromResult(new RespostaDeEmail(desfecho, id, mensagem));
        }
    }

    private static VerificacaoDoEmail Verificacao(Apoio.AmbienteComBanco ambiente, IServiceScope escopo, IEnvioDeEmail envio, OpcoesDeEmail opcoes, IUsuarioAtual? usuario = null) =>
        new(escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>(), usuario ?? ambiente.Usuario, ambiente.Relogio, envio, Options.Create(opcoes));

    private static async Task<List<RegistroDeAuditoria>> TrilhaAsync(Apoio.AmbienteComBanco ambiente)
    {
        using var escopo = ambiente.Escopos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<CDML.Infraestrutura.Persistencia.BancoCdml>();
        return await banco.Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Entidade == "Email").OrderBy(r => r.Id).ToListAsync();
    }

    [Apoio.FatoComBanco]
    public async Task Smtp_aceitou_e_sucesso_com_o_id_frase_honesta_e_linha_na_trilha()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var envio = new EnvioFalso(DesfechoExterno.Sucesso, "id-ficticio-1");
        var opcoes = Smtp();
        var verificacao = Verificacao(ambiente, escopo, envio, opcoes);

        var r = await verificacao.EnviarTesteAsync("  " + Para + " ");

        r.Sucesso.Should().BeTrue();
        r.Valor!.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        r.Valor.IdentificadorNoProvedor.Should().Be("id-ficticio-1");
        r.Valor.Frase.Should().Contain("aceito ainda não quer dizer entregue");
        var mensagem = envio.Recebidas.Single();
        mensagem.ChaveDeIdempotencia.Should().StartWith("email-teste-");
        mensagem.Para.Should().Be(Para);
        mensagem.CorpoTexto.Should().Contain("Renata Gestora").And.Contain("12/11/2026 às 10:00");

        var trilha = await TrilhaAsync(ambiente);
        trilha.Should().ContainSingle().Which.Should().Match<RegistroDeAuditoria>(t =>
            t.Acao == "email.teste.sucesso" && t.UsuarioNome == "Renata Gestora" && t.Resumo.Contains("g***@exemplo.com.br") && !t.Resumo.Contains(Para));

        var estado = await Verificacao(ambiente, escopo, PorSmtp(opcoes), opcoes).EstadoAsync();
        estado.Modo.Should().Be(ModoDoEnvioDeEmail.Smtp);
        estado.Situacao.Should().Be(SituacaoDoEnvioDeEmail.Ligado);
        estado.Configurado.Should().BeTrue("o Postfix da própria máquina não pede usuário nem senha");
        estado.Pendencias.Should().BeEmpty();
        estado.UltimoTeste.Should().BeEquivalentTo(new UltimoTesteDeEmail(r.Valor.Em, "Renata Gestora", "g***@exemplo.com.br", DesfechoExterno.Sucesso, r.Valor.Frase));
    }

    [Apoio.FatoComBanco]
    public async Task Smtp_recusou_e_a_frase_traz_o_motivo_sem_repetir()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var envio = new EnvioFalso(DesfechoExterno.Recusado, null, "O servidor de e-mail recusou o destinatário.");
        var verificacao = Verificacao(ambiente, escopo, envio, Smtp());

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Valor!.Desfecho.Should().Be(DesfechoExterno.Recusado);
        r.Valor.Frase.Should().StartWith("O provedor recusou").And.Contain("recusou o destinatário");
        envio.Recebidas.Should().ContainSingle();
        (await TrilhaAsync(ambiente)).Single().Acao.Should().Be("email.teste.recusado");
        (await verificacao.EstadoAsync()).UltimoTeste!.Desfecho.Should().Be(DesfechoExterno.Recusado);

        var semMotivo = await Verificacao(ambiente, escopo, new EnvioFalso(DesfechoExterno.Recusado), Smtp()).EnviarTesteAsync("outra.pessoa@exemplo.com.br");
        semMotivo.Valor!.Frase.Should().Contain("Confira o remetente e o servidor SMTP");
    }

    [Apoio.FatoComBanco]
    public async Task Smtp_sem_resposta_clara_e_nao_sei_sem_repetir()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var envio = new EnvioFalso(DesfechoExterno.NaoSeSabe, null, "O servidor de e-mail demorou demais.");
        var verificacao = Verificacao(ambiente, escopo, envio, Smtp());

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Valor!.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        r.Valor.Frase.Should().Contain("pode ter saído").And.Contain("demorou demais");
        envio.Recebidas.Should().ContainSingle("a verificação não repete nada por conta própria");
        (await TrilhaAsync(ambiente)).Single().Acao.Should().Be("email.teste.naosesabe");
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
    public async Task Smtp_sem_servidor_nem_remetente_lista_o_que_falta()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var semNada = Smtp(servidor: null, remetente: null);

        var estado = await Verificacao(ambiente, escopo, PorSmtp(semNada), semNada).EstadoAsync();

        estado.Modo.Should().Be(ModoDoEnvioDeEmail.Smtp);
        estado.Configurado.Should().BeFalse();
        estado.Situacao.Should().Be(SituacaoDoEnvioDeEmail.FaltaConfigurar);
        estado.UltimoTeste.Should().BeNull();
        estado.Pendencias.Should().HaveCount(2);
        estado.Pendencias[0].Should().Contain("servidor SMTP").And.NotContain("__");
        estado.Pendencias[1].Should().Contain("remetente dos e-mails").And.NotContain("__");

        var remetenteRuim = Smtp(remetente: "naoresponda sem arroba");
        var outro = await Verificacao(ambiente, escopo, PorSmtp(remetenteRuim), remetenteRuim).EstadoAsync();
        outro.Pendencias.Should().ContainSingle().Which.Should().Contain("não é um endereço de e-mail válido");
        outro.Situacao.Should().Be(SituacaoDoEnvioDeEmail.FaltaConfigurar);
    }

    [Apoio.FatoComBanco]
    public async Task Smtp_externo_com_usuario_sem_senha_falta_configurar_e_a_senha_nunca_aparece()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var usuarioSemSenha = Smtp(servidor: "smtp.provedor-ficticio.exemplo");
        usuarioSemSenha.Smtp.Porta = 587;
        usuarioSemSenha.Smtp.Usuario = "naoresponda@clinica-ficticia.exemplo";

        var estado = await Verificacao(ambiente, escopo, PorSmtp(usuarioSemSenha), usuarioSemSenha).EstadoAsync();

        estado.Situacao.Should().Be(SituacaoDoEnvioDeEmail.FaltaConfigurar);
        estado.Pendencias.Should().ContainSingle().Which.Should().Contain("usuário sem senha");

        usuarioSemSenha.Smtp.Senha = SenhaFalsa;
        var completo = await Verificacao(ambiente, escopo, PorSmtp(usuarioSemSenha), usuarioSemSenha).EstadoAsync();
        completo.Situacao.Should().Be(SituacaoDoEnvioDeEmail.Ligado);
        completo.Pendencias.Should().BeEmpty();
        JsonSerializer.Serialize(completo).Should().NotContain(SenhaFalsa);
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
        var envio = new EnvioFalso(DesfechoExterno.Sucesso, "x");
        var verificacao = Verificacao(ambiente, escopo, envio, Smtp());

        await verificacao.EnviarTesteAsync(Para);
        await verificacao.EnviarTesteAsync(Para.ToUpperInvariant());

        envio.Recebidas.Select(m => m.ChaveDeIdempotencia).Distinct().Should().ContainSingle();
    }

    [Apoio.FatoComBanco]
    public async Task Endereco_invalido_e_recusado_junto_do_campo_sem_enviar_nem_gravar()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var envio = new EnvioFalso(DesfechoExterno.Sucesso);
        var verificacao = Verificacao(ambiente, escopo, envio, Smtp());

        foreach (var ruim in new[] { "", "sem-arroba", "a@b.com.br, c@d.com.br" })
        {
            var r = await verificacao.EnviarTesteAsync(ruim);
            r.Sucesso.Should().BeFalse();
            r.Campo.Should().Be("para");
            r.Motivo.Should().Be(MotivoDaFalha.Regra);
        }

        envio.Recebidas.Should().BeEmpty();
        (await TrilhaAsync(ambiente)).Should().BeEmpty();
    }

    [Apoio.FatoComBanco]
    public async Task Sem_a_permissao_de_configurar_nao_envia()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        using var escopo = ambiente.Escopos.CreateScope();
        var envio = new EnvioFalso(DesfechoExterno.Sucesso);
        var opcoes = Smtp();
        var semConfigurar = new Apoio.UsuarioFalso("Ana Financeiro", [PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Lancar]);
        var verificacao = Verificacao(ambiente, escopo, envio, opcoes, semConfigurar);

        var r = await verificacao.EnviarTesteAsync(Para);

        r.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        envio.Recebidas.Should().BeEmpty();
        (await verificacao.EstadoAsync()).UltimoTeste.Should().BeNull("ver o estado só pede Financeiro.Ver");
    }

    [Apoio.FatoComBanco]
    public async Task Estado_traz_o_teste_mais_recente()
    {
        await using var ambiente = await Apoio.AmbienteComBanco.CriarAsync();
        var opcoes = Smtp();
        using (var escopo = ambiente.Escopos.CreateScope())
        {
            await Verificacao(ambiente, escopo, new EnvioFalso(DesfechoExterno.NaoSeSabe), opcoes).EnviarTesteAsync(Para);
        }

        ambiente.Relogio.Hoje = ambiente.Relogio.Hoje.AddDays(1);
        using (var escopo = ambiente.Escopos.CreateScope())
        {
            await Verificacao(ambiente, escopo, new EnvioFalso(DesfechoExterno.Sucesso, "y"), opcoes).EnviarTesteAsync("outra.pessoa@exemplo.com.br");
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
