using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Integracoes;
using CDML.Integracoes.Email;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CDML.Testes.Integracoes;

public sealed class EmailTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "cdml-email-" + Guid.NewGuid().ToString("N"));

    private static MensagemDeEmail Mensagem(string chave = "cobranca-2026-000123-lembrete-1") => new(
        "paciente.ficticio@exemplo.com.br",
        "Lembrete: cobrança com vencimento próximo",
        "<p>Olá, segue o PIX.</p>",
        "Olá, segue o PIX.",
        chave,
        "financeiro@clinica-ficticia.exemplo",
        [new AnexoDeEmail("recibo-ficticio.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4 ficticio"))]);

    // Servidor que não existe: os testes do SMTP param antes de abrir conexão.
    private static EmailPorSmtp Smtp() => new(Options.Create(new OpcoesDeEmail
    {
        Modo = ModoDeEmail.Smtp,
        Remetente = "Clínica Fictícia <naoresponda@clinica-ficticia.exemplo>",
        Smtp = new OpcoesDoSmtp { Servidor = "localhost", Porta = 25 },
    }), NullLogger<EmailPorSmtp>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    [Fact]
    public async Task Desligado_e_o_padrao_e_nao_tenta_nada()
    {
        using var provedor = new ServiceCollection().AddLogging().AddIntegracoes(new ConfigurationBuilder().Build()).BuildServiceProvider();
        var email = provedor.GetRequiredService<IEnvioDeEmail>();

        email.Configurado.Should().BeFalse();
        (await email.EnviarAsync(Mensagem())).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
    }

    [Fact]
    public void Modo_e_escolhido_pela_configuracao()
    {
        IEnvioDeEmail Montar(string modo) => new ServiceCollection().AddLogging().AddSingleton<IRelogio>(new RelogioFalso())
            .AddIntegracoes(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Modo"] = modo }).Build())
            .BuildServiceProvider().GetRequiredService<IEnvioDeEmail>();

        Montar("Arquivo").Should().BeOfType<EmailEmArquivo>();
        Montar("Smtp").Should().BeOfType<EmailPorSmtp>();
        Montar("Desligado").Should().BeOfType<EmailDesligado>();
    }

    [Fact]
    public void Modo_desconhecido_impede_a_partida_com_frase_clara()
    {
        var acao = () => new ServiceCollection().AddIntegracoes(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Modo"] = "Pombo" }).Build());

        acao.Should().Throw<InvalidOperationException>().WithMessage("*Desligado, Arquivo ou Smtp*");
    }

    [Fact]
    public async Task Arquivo_grava_um_eml_legivel_com_anexo_e_nao_envia()
    {
        var email = new EmailEmArquivo(Options.Create(new OpcoesDeEmail { Modo = ModoDeEmail.Arquivo, Arquivo = new OpcoesDoArquivo { Pasta = _pasta } }), new RelogioFalso());

        var resposta = await email.EnviarAsync(Mensagem());

        resposta.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        resposta.Mensagem.Should().Contain("não foi enviado");
        var arquivo = Directory.GetFiles(_pasta, "*.eml").Should().ContainSingle().Subject;
        var eml = await File.ReadAllTextAsync(arquivo);
        eml.Should().Contain("To: paciente.ficticio@exemplo.com.br")
            .And.Contain("Reply-To: financeiro@clinica-ficticia.exemplo")
            .And.Contain("Subject: =?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes("Lembrete: cobrança com vencimento próximo")) + "?=")
            .And.Contain("Date: Thu, 12 Nov 2026 10:30:00 -0300")
            .And.Contain("filename=\"recibo-ficticio.pdf\"")
            .And.Contain(Convert.ToBase64String(Encoding.UTF8.GetBytes("<p>Olá, segue o PIX.</p>")))
            .And.Contain("X-CDML-Modo: arquivo");
        eml.Should().NotContain("\n.\n");
    }

    [Fact]
    public async Task Arquivo_com_a_mesma_chave_nao_grava_duas_vezes()
    {
        var email = new EmailEmArquivo(Options.Create(new OpcoesDeEmail { Modo = ModoDeEmail.Arquivo, Arquivo = new OpcoesDoArquivo { Pasta = _pasta } }), new RelogioFalso());

        var primeira = await email.EnviarAsync(Mensagem());
        var segunda = await email.EnviarAsync(Mensagem());

        segunda.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        segunda.IdentificadorNoProvedor.Should().Be(primeira.IdentificadorNoProvedor);
        Directory.GetFiles(_pasta).Should().ContainSingle();
    }

    [Fact]
    public async Task Arquivo_sem_pasta_nao_esta_configurado()
    {
        var email = new EmailEmArquivo(Options.Create(new OpcoesDeEmail { Modo = ModoDeEmail.Arquivo }), new RelogioFalso());

        email.Configurado.Should().BeFalse();
        (await email.EnviarAsync(Mensagem())).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
    }

    [Fact]
    public async Task Smtp_sem_servidor_ou_sem_remetente_nao_esta_configurado()
    {
        var semServidor = new EmailPorSmtp(Options.Create(new OpcoesDeEmail { Modo = ModoDeEmail.Smtp, Remetente = "Clínica <naoresponda@clinica-ficticia.exemplo>" }), NullLogger<EmailPorSmtp>.Instance);
        var semRemetente = new EmailPorSmtp(Options.Create(new OpcoesDeEmail { Modo = ModoDeEmail.Smtp, Smtp = new OpcoesDoSmtp { Servidor = "localhost" } }), NullLogger<EmailPorSmtp>.Instance);

        semServidor.Configurado.Should().BeFalse();
        semRemetente.Configurado.Should().BeFalse();
        (await semServidor.EnviarAsync(Mensagem())).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
        Smtp().Configurado.Should().BeTrue("o Postfix da própria máquina não pede usuário nem senha");
    }

    [Theory]
    [InlineData("sem-arroba")]
    [InlineData("")]
    [InlineData("nome@semponto")]
    public async Task Destinatario_invalido_e_recusado_antes_de_enviar(string para)
    {
        var resposta = await Smtp().EnviarAsync(Mensagem() with { Para = para });

        resposta.Desfecho.Should().Be(DesfechoExterno.Recusado);
    }
}
