using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Integracoes;

/// <summary>
/// O que liga o sistema ao mundo de fora: o e-mail de envio e o WhatsApp oficial (configurar, testar, ligar a confirmação
/// automática). Separada de <c>Financeiro.Configurar</c> em 15/11/2026, quando a configuração do financeiro passou ao
/// Gerente: mexer em envio a paciente é decisão da direção (LGPD), então esta continua só do Master, que pode dá-la a
/// alguém, uma pessoa por vez (docs/decisoes/moldura-e-perfis.md).
/// </summary>
public static class PermissoesDasIntegracoes
{
    /// <summary>
    /// Configurar e testar o e-mail e o WhatsApp. Herda de <c>Financeiro.Configurar</c>: na partida em que aparece, quem
    /// já configurava as integrações por aquela permissão continua configurando (ninguém perde o que fazia).
    /// </summary>
    [Permissao("Integrações", "configurar e-mail e WhatsApp", HerdaDe = "Financeiro.Configurar",
        Descricao = "Configurar e testar o e-mail de envio e o WhatsApp oficial, e ligar a confirmação automática por WhatsApp.")]
    public const string Configurar = "Integracoes.Configurar";
}
