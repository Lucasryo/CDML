namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// A frase de "quem pode", num lugar só (v123, R3-10): a tela mostra no lugar do botão a mesma frase que o serviço devolve ao recusar.
/// Fala no nome do perfil, como a tela de acessos o mostra.
/// </summary>
public static class QuemPode
{
    /// <summary>Quem não tem Financeiro.FecharRepasses lê isto no lugar de "Fechar"; o serviço recusa com a mesma frase.</summary>
    public const string FecharORepasse = "Só o perfil Gerente fecha o repasse";
}
