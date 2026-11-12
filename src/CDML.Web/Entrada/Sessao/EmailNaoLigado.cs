using CDML.Aplicacao.Portas;

namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// Enquanto a frente de integrações não registra o envio de e-mail, a entrada funciona sem ele:
/// "esqueci a senha" manda falar com o gestor. Registrado com TryAdd: o adaptador de verdade vence.
/// </summary>
internal sealed class EmailNaoLigado : IEnvioDeEmail
{
    public bool Configurado => false;

    public Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default) =>
        Task.FromResult(new RespostaDeEmail(DesfechoExterno.NaoConfigurado, null, "E-mail não configurado nesta instalação."));
}
