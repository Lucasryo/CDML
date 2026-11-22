using System.Globalization;
using CDML.Aplicacao.Crm;
using CDML.Aplicacao.Email;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;

namespace CDML.Aplicacao.Portal;

/// <summary>
/// Os avisos do pedido ao paciente (dono, 22/11/2026). O estado aparece SEMPRE no portal. O e-mail sai pela moldura única
/// (MolduraDoEmail) só quando o envio está ligado no servidor e o cadastro tem e-mail. O WhatsApp só com consentimento e com o
/// envio de verdade ligado; hoje o envio do CRM é simulado e não há modelo aprovado para o pedido, então nada sai (fica na
/// trilha). Sem dado clínico: só quando, com quem e o estado. Uma chave por estado: o mesmo aviso nunca sai duas vezes.
/// </summary>
public sealed class AvisoDoPedidoAoPaciente(IDadosDoFinanceiro dados, IEnvioDeEmail? email = null, IEnvioDeMensagemDoCrm? whatsapp = null,
    EnderecoPublicoDoSistema? enderecoPublico = null) : IAvisoDoPedidoAoPaciente
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<string> AvisarAsync(AvisoDoPedido aviso, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        return $"{await EmailAsync(aviso, ct).ConfigureAwait(false)} · {WhatsApp(aviso)}";
    }

    private async Task<string> EmailAsync(AvisoDoPedido a, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(a.Email)) return "e-mail: o cadastro não tem e-mail";
        if (email is not { Configurado: true }) return "e-mail: o envio não está ligado no servidor";
        var config = (await dados.ListarAsync(dados.Ler<ConfiguracaoDoFinanceiro>(), ct).ConfigureAwait(false)).FirstOrDefault();
        var mensagem = Mensagem(a, config?.NomeDaClinica, new RodapeDoEmail(config?.NomeDaClinica, config?.TelefoneDaClinica, config?.EnderecoNoRecibo, enderecoPublico?.Raiz));
        try
        {
            var r = await email.EnviarAsync(mensagem, ct).ConfigureAwait(false);
            return r.Desfecho switch
            {
                DesfechoExterno.Sucesso => "e-mail enviado",
                DesfechoExterno.Recusado => "e-mail recusado pelo servidor",
                DesfechoExterno.NaoConfigurado => "e-mail: o envio não está ligado no servidor",
                _ => "e-mail: não foi possível confirmar o envio (não reenviamos sozinhos)",
            };
        }
#pragma warning disable CA1031 // falha de rede vira "não sei", nunca "recusado"
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return "e-mail: não foi possível confirmar o envio (não reenviamos sozinhos)";
        }
    }

    private string WhatsApp(AvisoDoPedido a)
    {
        if (!a.ConsenteWhatsApp) return "WhatsApp: sem consentimento do paciente";
        if (a.Celular is null) return "WhatsApp: sem celular no cadastro";
        // Regras da Meta: só modelo aprovado. O CRM não tem modelo do pedido aprovado ainda; com o envio simulado, nada sai.
        return whatsapp is null or { Simulado: true }
            ? "WhatsApp: simulado, nada saiu"
            : "WhatsApp: o modelo do pedido ainda não foi aprovado pela Meta, nada saiu";
    }

    /// <summary>O e-mail do pedido na moldura única. Público para os testes e a prévia da moldura.</summary>
    public static MensagemDeEmail Mensagem(AvisoDoPedido a, string? clinica, RodapeDoEmail rodape)
    {
        ArgumentNullException.ThrowIfNull(a);
        var nomeDaClinica = string.IsNullOrWhiteSpace(clinica) ? "a clínica" : clinica.Trim();
        var primeiro = a.Paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? a.Paciente;
        var quando = $"{a.Data.ToString("dddd, dd/MM/yyyy", PtBr)} às {a.Inicio.ToString("HH:mm", PtBr)}";
        var (titulo, frase) = a.Situacao switch
        {
            SituacaoDoPedidoDoPortal.Pendente => ("Recebemos o seu pedido", "Recebemos o seu pedido de horário. O horário fica reservado enquanto a clínica confirma."),
            SituacaoDoPedidoDoPortal.Aceito => ("Horário confirmado", "A clínica confirmou o seu horário. No portal você paga pelo PIX ou paga na chegada."),
            SituacaoDoPedidoDoPortal.Recusado => ("Não foi possível confirmar", $"A clínica não pôde confirmar este horário.{(a.Motivo is { } m ? $" Motivo: {m}" : string.Empty)}"),
            SituacaoDoPedidoDoPortal.Proposto => ("A clínica propôs outro horário", "A clínica propôs outro horário. Entre no portal para aceitar ou recusar."),
            SituacaoDoPedidoDoPortal.Expirado => ("O pedido expirou", "O prazo para confirmar o pedido acabou e o horário voltou a ficar livre. Faça um novo pedido no portal."),
            _ => ("O seu pedido", "Veja o seu pedido no portal."),
        };
        var raiz = MolduraDoEmail.EnderecoSeguro(rodape?.EnderecoPublico);
        var corpo = MolduraDoEmail.Montar(
            new EmailNaMoldura(
                titulo,
                [$"Olá, {primeiro}. {frase}"],
                [new LinhaDeDestaque("Quando", quando), new LinhaDeDestaque("Com", a.Profissional)],
                raiz is null ? null : new BotaoDoEmail("Abrir o portal", $"{raiz.TrimEnd('/')}/portal/consultas"),
                ["Não reconhece este e-mail? Avise a recepção."],
                TipoDeEmail.Acesso,
                $"{titulo} · {quando}"),
            rodape ?? new RodapeDoEmail(clinica, null));
        return new MensagemDeEmail(a.Email!, $"{titulo} · {nomeDaClinica}", corpo.Html, corpo.Texto, $"portal-pedido:{a.PedidoId:N}:{(int)a.Situacao}");
    }
}
