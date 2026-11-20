using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Recepcao;

namespace CDML.Integracoes.WhatsApp;

/// <summary>
/// Configuração "WhatsApp" do servidor. Credenciais SÓ por variável de ambiente, nunca no repositório:
/// <c>WhatsApp__Token</c> (token de acesso de usuário do sistema), <c>WhatsApp__NumeroId</c> (id do número na Meta, não o
/// telefone), <c>WhatsApp__SegredoDoApp</c> (segredo do app, para conferir a assinatura X-Hub-Signature-256 do webhook) e
/// <c>WhatsApp__TokenDeVerificacao</c> (o texto que a clínica escolhe e põe no painel da Meta para verificar o webhook).
/// </summary>
public sealed class OpcoesDoWhatsApp
{
    public const string Secao = "WhatsApp";

    public ModoDoEnvioDeWhatsApp Modo { get; set; } = ModoDoEnvioDeWhatsApp.Desligado;

    /// <summary>Nunca vai para log, tela nem mensagem de erro.</summary>
    public string? Token { get; set; }

    public string? NumeroId { get; set; }

    /// <summary>Nunca vai para log, tela nem mensagem de erro.</summary>
    public string? SegredoDoApp { get; set; }

    /// <summary>Nunca vai para log, tela nem mensagem de erro.</summary>
    public string? TokenDeVerificacao { get; set; }

    /// <summary>A versão da Graph API. A documentação lida em 15/11/2026 mostra v27.0 nos exemplos de envio.</summary>
    public string VersaoDaApi { get; set; } = "v27.0";

    public string Endereco { get; set; } = "https://graph.facebook.com/";

    public int TempoLimiteEmSegundos { get; set; } = 15;

    /// <summary>O número da clínica como ela quer exibir na tela ("(11) 4000-0000"). Não é segredo; é só para a tela.</summary>
    public string? NumeroExibido { get; set; }

    public OpcoesDoArquivoDoWhatsApp Arquivo { get; set; } = new();

    /// <summary>Os nomes dos modelos na Meta, se a clínica precisou usar outros (a Meta não aceita nome repetido de modelo apagado).</summary>
    public NomesDosModelos Modelos { get; set; } = new();

    public string NomeDoModelo(FinalidadeDaMensagem finalidade) => finalidade == FinalidadeDaMensagem.OfertaDeVaga
        ? Limpo(Modelos.OfertaDeVaga) ?? ModelosDoWhatsApp.OfertaDeVaga.NomePadrao
        : Limpo(Modelos.Confirmacao) ?? ModelosDoWhatsApp.Confirmacao.NomePadrao;

    /// <summary>O nome do modelo de convite de retenção (WhatsApp__Modelos__ConviteDeRetorno, WhatsApp__Modelos__LembreteDeCuidado).</summary>
    public string NomeDoModeloDeRetencao(ModeloDaRetencao modelo) => modelo == ModeloDaRetencao.LembreteDeCuidado
        ? Limpo(Modelos.LembreteDeCuidado) ?? ModelosDoWhatsApp.LembreteDeCuidado.NomePadrao
        : Limpo(Modelos.ConviteDeRetorno) ?? ModelosDoWhatsApp.ConviteDeRetorno.NomePadrao;

    /// <summary>O que falta para o modo atual, uma frase por item, dizendo o que fazer. Nunca mostra valor de credencial.</summary>
    public IReadOnlyList<string> Pendencias()
    {
        var falta = new List<string>();
        switch (Modo)
        {
            case ModoDoEnvioDeWhatsApp.Desligado:
                falta.Add("O WhatsApp está desligado neste servidor. Peça a quem cuida do servidor para ligar o envio pela API oficial da Meta.");
                break;
            case ModoDoEnvioDeWhatsApp.Arquivo:
                if (Limpo(Arquivo.Pasta) is null)
                {
                    falta.Add("Falta a pasta onde o servidor grava as mensagens de teste (homologação). Peça a quem cuida do servidor.");
                }

                break;
            case ModoDoEnvioDeWhatsApp.CloudApi:
                if (Limpo(Token) is null)
                {
                    falta.Add("Falta o token de acesso da Meta, o de um usuário do sistema do Gerenciador de Negócios, guardado só no cofre do servidor. Peça a quem cuida do servidor.");
                }

                if (Limpo(NumeroId) is null)
                {
                    falta.Add("Falta o id do número na Meta, que aparece no painel do app, em WhatsApp › Configuração da API. Peça a quem cuida do servidor.");
                }

                if (Limpo(SegredoDoApp) is null)
                {
                    falta.Add("Falta o segredo do app da Meta: sem ele o sistema não confere as respostas que chegam e não lê nenhuma. Peça a quem cuida do servidor.");
                }

                if (Limpo(TokenDeVerificacao) is null)
                {
                    falta.Add("Falta o texto de verificação do webhook, escolhido pela clínica e posto também no painel da Meta. Peça a quem cuida do servidor.");
                }

                break;
        }

        return falta;
    }

    internal static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}

public sealed class OpcoesDoArquivoDoWhatsApp
{
    /// <summary>Pasta onde os pedidos de homologação são gravados (um .json por mensagem). Sem pasta, o modo Arquivo não está configurado.</summary>
    public string? Pasta { get; set; }
}

public sealed class NomesDosModelos
{
    public string? Confirmacao { get; set; }

    public string? OfertaDeVaga { get; set; }

    public string? ConviteDeRetorno { get; set; }

    public string? LembreteDeCuidado { get; set; }
}
