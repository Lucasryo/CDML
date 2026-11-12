using CDML.Aplicacao.Cobranca.Portas;
using Microsoft.Extensions.Configuration;

namespace CDML.Infraestrutura.Cobranca;

/// <summary>
/// O modo do e-mail lido da mesma chave que as Integrações usam (Email:Modo, variável Email__Modo).
/// "Arquivo" (homologação) não entrega ao paciente; Resend entrega; desligado não tenta nada (a régua já
/// trata pelo IEnvioDeEmail.Configurado). Lido a cada consulta: trocar a configuração e reiniciar basta.
/// </summary>
public sealed class ModoDoEmailPelaConfiguracao(IConfiguration configuracao) : IModoDoEmail
{
    public const string Chave = "Email:Modo";

    public bool EntregaDeVerdade => !string.Equals(configuracao[Chave]?.Trim(), "Arquivo", StringComparison.OrdinalIgnoreCase);
}
