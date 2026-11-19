using CDML.Aplicacao.Portas;
using CDML.Integracoes.Email;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CDML.Testes.Integracoes;

/// <summary>O SMTP do "não responda" (decisão do dono, 19/11/2026): o Postfix local da VPS não pede usuário nem TLS; um externo pede.</summary>
public class EmailPorSmtpTests
{
    private static EmailPorSmtp Envio(string? servidor, string? remetente, string? usuario = null, string? senha = null, bool? tls = null) =>
        new(Options.Create(new OpcoesDeEmail
        {
            Modo = ModoDeEmail.Smtp,
            Remetente = remetente,
            Smtp = new OpcoesDoSmtp { Servidor = servidor, Usuario = usuario, Senha = senha, UsarTls = tls },
        }), NullLogger<EmailPorSmtp>.Instance);

    [Fact]
    public void Postfix_local_basta_servidor_e_remetente_e_vai_sem_tls()
    {
        Envio("localhost", "Clínica Fictícia <naoresponda@exemplo.invalid>").Configurado.Should().BeTrue();
        new OpcoesDoSmtp { Servidor = "127.0.0.1" }.TlsLigado.Should().BeFalse();
    }

    [Fact]
    public void Servidor_externo_pede_usuario_senha_e_liga_tls()
    {
        Envio("smtp.exemplo.invalid", "naoresponda@exemplo.invalid").Configurado.Should().BeFalse();
        Envio("smtp.exemplo.invalid", "naoresponda@exemplo.invalid", "usuario", "senha-ficticia").Configurado.Should().BeTrue();
        new OpcoesDoSmtp { Servidor = "smtp.exemplo.invalid" }.TlsLigado.Should().BeTrue();
        new OpcoesDoSmtp { Servidor = "smtp.exemplo.invalid", UsarTls = false }.TlsLigado.Should().BeFalse();
    }

    [Fact]
    public async Task Sem_configuracao_responde_nao_configurado_e_nao_tenta_enviar()
    {
        var r = await Envio(null, null).EnviarAsync(new MensagemDeEmail("a@exemplo.invalid", "Assunto", "<p>x</p>", "x", "chave"));
        r.Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
    }
}
