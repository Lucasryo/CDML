namespace CDML.Aplicacao.Email;

/// <summary>
/// A raiz pública do próprio sistema (configuração Acesso:EnderecoPublico, ex.: https://cdml.clinica.exemplo). Os e-mails buscam
/// ali o logo e o ícone (/email/*.png, do próprio domínio, nunca de terceiros). Nulo ou inválido: o e-mail sai com o nome da
/// clínica em texto no topo.
/// </summary>
public sealed record EnderecoPublicoDoSistema(string? Raiz);
