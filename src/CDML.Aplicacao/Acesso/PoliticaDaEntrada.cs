namespace CDML.Aplicacao.Acesso;

/// <summary>
/// O que a entrada exige, por configuração da instalação (decisão do dono, 20/11/2026: "tirar o 2FA e o limite de
/// tentativas"). Na produção, <c>Acesso__SegundoFator=false</c> e <c>Acesso__LimiteDeTentativas=false</c>; voltar atrás é
/// só trocar a variável, sem código. Sem configuração, vale o mais seguro (os dois ligados), como sempre foi.
/// </summary>
/// <param name="SegundoFator">Pede o código do aplicativo depois da senha (equipe). Desligado, a senha certa já abre a sessão.</param>
/// <param name="LimiteDeTentativas">
/// Bloqueia a conta depois de <c>Usuario.TentativasAntesDoBloqueio</c> erros seguidos (equipe e portal) e freia os envios
/// dos formulários de entrada por endereço. Desligado, nenhum dos dois.
/// </param>
public sealed record PoliticaDaEntrada(bool SegundoFator = true, bool LimiteDeTentativas = true);
