namespace CDML.Aplicacao.Acesso;

/// <summary>
/// O que a entrada exige, por configuração da instalação. Decisão do dono (20/11/2026): tirar o 2FA
/// (<c>Acesso__SegundoFator=false</c> na produção) e MANTER o bloqueio por erros seguidos, com espera de 5 minutos:
/// <c>Acesso__LimiteDeTentativas</c> fica sem linha na produção (vale o padrão, ligado). Não desligue o limite.
/// Voltar atrás é só trocar a variável, sem código. Sem configuração, vale o mais seguro (os dois ligados).
/// </summary>
/// <param name="SegundoFator">Pede o código do aplicativo depois da senha (equipe). Desligado, a senha certa já abre a sessão.</param>
/// <param name="LimiteDeTentativas">
/// Bloqueia a conta depois de <c>Usuario.TentativasAntesDoBloqueio</c> erros seguidos (equipe e portal) e freia os envios
/// dos formulários de entrada por endereço. Desligado, nenhum dos dois.
/// </param>
public sealed record PoliticaDaEntrada(bool SegundoFator = true, bool LimiteDeTentativas = true);
