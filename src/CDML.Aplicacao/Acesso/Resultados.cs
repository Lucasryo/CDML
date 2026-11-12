namespace CDML.Aplicacao.Acesso;

/// <summary>Onde a entrada está depois de cada passo. A tela só segue para onde o serviço mandar.</summary>
public enum EtapaDaEntrada
{
    /// <summary>Não entrou; a frase diz por quê.</summary>
    Recusada,

    /// <summary>Senha provisória: troque antes de seguir.</summary>
    TrocarSenha,

    /// <summary>Ainda sem aplicativo autenticador: cadastre agora (obrigatório).</summary>
    CadastrarSegundoFator,

    /// <summary>Digite o código do aplicativo.</summary>
    PedirCodigo,

    /// <summary>Entrou: abra a sessão.</summary>
    Concluida
}

/// <summary>Os dados que a sessão guarda de quem entrou.</summary>
public sealed record QuemEntrou(Guid Id, string Nome, string Email, Guid CarimboDeSeguranca);

public sealed record ResultadoDaEntrada(EtapaDaEntrada Etapa, Guid? UsuarioId = null, string? Frase = null, QuemEntrou? Quem = null)
{
    public static ResultadoDaEntrada Recusa(string frase) => new(EtapaDaEntrada.Recusada, Frase: frase);
}

public sealed record NovoSegundoFator(string SegredoBase32, string EnderecoParaAplicativo);

public sealed record SegundoFatorCadastrado(ResultadoDaEntrada Entrada, IReadOnlyList<string> CodigosDeRecuperacao);

/// <summary>Resposta de uma operação do gestor: deu certo, ou a frase do que impediu (inclusive "sem permissão").</summary>
public sealed record ResultadoDeAcesso(bool Ok, string? Frase = null, string? SegredoParaMostrarUmaVez = null)
{
    public static ResultadoDeAcesso Feito(string? segredo = null) => new(true, SegredoParaMostrarUmaVez: segredo);

    public static ResultadoDeAcesso Recusa(string frase) => new(false, frase);
}

public enum DesfechoDoPedidoDeRedefinicao
{
    /// <summary>Se o e-mail estiver cadastrado, a mensagem foi (ou será) enviada. A tela nunca diz se o e-mail existe.</summary>
    Aceito,

    /// <summary>Esta instalação não tem e-mail ligado: peça ao gestor.</summary>
    EmailNaoConfigurado,

    /// <summary>O provedor de e-mail não respondeu: tente de novo em alguns minutos.</summary>
    FalhaNoEnvio
}
