namespace CDML.Aplicacao.Cobranca.Portas;

/// <summary>
/// Se o e-mail da instalação entrega de verdade ao paciente. No modo Arquivo (homologação), o envio "dá certo"
/// mas só grava um .eml: a régua registra "gravado em arquivo", nunca "enviado".
/// </summary>
/// <remarks>
/// Porta da régua, neutra e sem permissão: a tarefa em segundo plano roda sem usuário, e
/// IVerificacaoDoEmail.EstadoAsync exige Financeiro.Ver. A implementação padrão lê Email:Modo
/// (CDML.Infraestrutura.Cobranca.ModoDoEmailPelaConfiguracao); as Integrações podem registrar outra.
/// Sem nenhuma registrada, a régua supõe entrega de verdade (o comportamento de antes).
/// </remarks>
public interface IModoDoEmail
{
    bool EntregaDeVerdade { get; }
}
