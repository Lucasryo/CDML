namespace CDML.Aplicacao.Portas;

/// <summary>
/// Resposta de quem fala com o mundo de fora (banco, Receita, provedor de e-mail).
/// São quatro estados de propósito: falha de rede nunca vira "recusado", e serviço sem
/// configuração nunca vira "falhou".
/// </summary>
public enum DesfechoExterno
{
    /// <summary>A outra parte respondeu e aceitou ou encontrou.</summary>
    Sucesso,

    /// <summary>A outra parte respondeu e recusou ou não encontrou. O motivo vem no texto.</summary>
    Recusado,

    /// <summary>Não houve resposta legível (rede, tempo esgotado, resposta estranha). Não se sabe o que aconteceu do outro lado.</summary>
    NaoSeSabe,

    /// <summary>O serviço não está configurado nesta instalação (falta chave ou endereço). Nada foi tentado.</summary>
    NaoConfigurado
}
