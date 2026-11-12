using CDML.Aplicacao.Portas;
using CDML.Integracoes.Email;
using Microsoft.Extensions.Options;

namespace CDML.Web.Entrada;

/// <summary>
/// A situação do e-mail para "Esqueci a senha", que é uma tela SEM sessão. IVerificacaoDoEmail.EstadoAsync
/// exige Financeiro.Ver e lê a trilha do financeiro; aqui basta o modo do servidor e se o adaptador
/// tem o que precisa, as mesmas duas fontes que a regra dela usa: Desligado é desligado; adaptador
/// sem o que precisa é "falta configurar"; Arquivo é "só em arquivo" (nada chega a ninguém); o resto é ligado.
/// </summary>
public sealed class SituacaoDoEmailNaEntrada(IOptions<OpcoesDeEmail> opcoes, IEnvioDeEmail envio)
{
    public SituacaoDoEnvioDeEmail Situacao => Calcular(opcoes.Value.Modo, envio.Configurado);

    public static SituacaoDoEnvioDeEmail Calcular(ModoDeEmail modo, bool adaptadorConfigurado) => modo switch
    {
        ModoDeEmail.Desligado => SituacaoDoEnvioDeEmail.Desligado,
        _ when !adaptadorConfigurado => SituacaoDoEnvioDeEmail.FaltaConfigurar,
        ModoDeEmail.Arquivo => SituacaoDoEnvioDeEmail.SoEmArquivo,
        _ => SituacaoDoEnvioDeEmail.Ligado,
    };

    /// <summary>A linha de baixo do título, antes de pedir.</summary>
    public static string Explicacao(SituacaoDoEnvioDeEmail situacao) => situacao switch
    {
        SituacaoDoEnvioDeEmail.Ligado => "Mandamos para o seu e-mail um endereço para criar uma senha nova.",
        SituacaoDoEnvioDeEmail.SoEmArquivo => "Ambiente de homologação: o e-mail não sai, fica gravado em arquivo no servidor.",
        _ => "Quem cria uma senha nova para você é o gestor da clínica.",
    };

    /// <summary>O aviso quando não há formulário (o e-mail não sai de jeito nenhum).</summary>
    public static string SemEnvio(SituacaoDoEnvioDeEmail situacao) => situacao switch
    {
        SituacaoDoEnvioDeEmail.FaltaConfigurar => "O envio de e-mail ainda não foi configurado neste servidor. Peça ao gestor da clínica uma senha provisória: na próxima entrada você troca por uma sua.",
        _ => "Esta instalação não envia e-mail. Peça ao gestor da clínica uma senha provisória: na próxima entrada você troca por uma sua.",
    };

    /// <summary>O aviso depois do pedido aceito: só o modo ligado promete caixa de entrada.</summary>
    public static string Aceito(SituacaoDoEnvioDeEmail situacao) => situacao switch
    {
        SituacaoDoEnvioDeEmail.SoEmArquivo => "Ambiente de homologação: o e-mail foi gravado em arquivo no servidor, não enviado. Peça o link a quem cuida do servidor, ou uma senha provisória ao gestor.",
        _ => "Se o e-mail estiver cadastrado, a mensagem chega em alguns minutos. O endereço vale 30 minutos e uma vez. Confira também a caixa de spam.",
    };

    public static bool TemFormulario(SituacaoDoEnvioDeEmail situacao) =>
        situacao is SituacaoDoEnvioDeEmail.Ligado or SituacaoDoEnvioDeEmail.SoEmArquivo;
}
