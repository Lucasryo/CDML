using System.Globalization;
using CDML.Aplicacao.Cobranca;
using CDML.Dominio.Crm;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.Relacionamento;

/// <summary>As duas mensagens que a recepção manda pelo WhatsApp do balcão (wa.me), uma por horário.</summary>
public enum MensagemDoBalcao
{
    /// <summary>"Enviar confirmação": avisa o horário marcado (dia, hora, profissional, endereço).</summary>
    Aviso = 1,

    /// <summary>"Confirmar presença": pede ao paciente que responda SIM ou NÃO.</summary>
    PedidoDeConfirmacao = 2,
}

/// <summary>
/// O que as mensagens do balcão precisam, lido uma vez pela tela: o nome e o endereço da clínica (da configuração) e os textos da
/// clínica (os modelos do WhatsApp com as finalidades do balcão, editáveis em Integrações). Sem modelo, valem os padrões.
/// </summary>
public sealed record TextosDoBalcao(string Clinica, string? Endereco, string? Aviso = null, string? PedidoDeConfirmacao = null);

/// <summary>A última mensagem do balcão aberta para um horário: qual, quando e quem (o selo da linha).</summary>
public sealed record MensagemAbertaNoBalcao(MensagemDoBalcao Mensagem, DateTimeOffset Em, string Por);

/// <summary>
/// v100 (dono, 01/12/2026): "um link wa.me para enviar as confirmações de agendamento ao paciente, com o número do paciente e a
/// mensagem pronta, para a recepção só apertar Enter". A regra mora aqui, num lugar só, com teste (WhatsAppDoBalcaoTests): o texto
/// preenchido (nunca uma chave {{…}} na tela), sem dado clínico (o tipo de atendimento não entra: só "consulta" ou "retorno") e o
/// link só com celular válido. O sistema nunca envia nada: abre o WhatsApp de quem está no balcão.
/// </summary>
public static class WhatsAppDoBalcao
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Os padrões (bons sem a clínica mexer). As variáveis são as dos modelos do WhatsApp, preenchidas antes de sair.</summary>
    public const string AvisoPadrao =
        "Olá, {{primeiro_nome}}! Seu horário de {{atendimento}} na {{clinica}} está marcado para {{data}}, às {{hora}}, com {{profissional}}. Endereço: {{endereco}}. Se não puder vir, responda esta mensagem para remarcar.";

    public const string PedidoPadrao =
        "Olá, {{primeiro_nome}}! Você confirma seu horário de {{atendimento}} na {{clinica}} em {{data}}, às {{hora}}, com {{profissional}}? Responda SIM para confirmar ou NÃO para remarcar.";

    /// <summary>A observação gravada no contato do horário (a trilha da linha), uma por mensagem.</summary>
    public static string Observacao(MensagemDoBalcao m) =>
        m == MensagemDoBalcao.Aviso ? "Confirmação enviada por WhatsApp" : "Pedido de confirmação enviado por WhatsApp";

    /// <summary>A mensagem que a observação gravada representa (nula: o contato é outro).</summary>
    public static MensagemDoBalcao? DaObservacao(string? observacao) =>
        observacao == Observacao(MensagemDoBalcao.Aviso) ? MensagemDoBalcao.Aviso
        : observacao == Observacao(MensagemDoBalcao.PedidoDeConfirmacao) ? MensagemDoBalcao.PedidoDeConfirmacao : null;

    /// <summary>Há celular que o WhatsApp aceita (DDD e 9 dígitos)? Sem ele, o botão fica desligado ("Sem celular no cadastro").</summary>
    public static bool TemCelular(string? telefone) => TelefoneCelular.Normalizar(telefone) is not null;

    /// <summary>"consulta" ou "retorno": a natureza do horário, nunca o nome do tipo (pode dizer o que o paciente trata).</summary>
    public static string Atendimento(TipoDeAgendamento tipo) => tipo == TipoDeAgendamento.Retorno ? "retorno" : "consulta";

    /// <summary>O texto pronto, com tudo preenchido. Endereço não configurado: a frase dele sai inteira, nunca em branco.</summary>
    public static string Texto(MensagemDoBalcao mensagem, AgendamentoNaTela a, TextosDoBalcao textos)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(textos);
        var modelo = mensagem == MensagemDoBalcao.Aviso ? textos.Aviso ?? AvisoPadrao : textos.PedidoDeConfirmacao ?? PedidoPadrao;
        if (string.IsNullOrWhiteSpace(textos.Endereco))
        {
            modelo = modelo.Replace(" Endereço: {{endereco}}.", string.Empty, StringComparison.Ordinal);
        }

        var valores = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["primeiro_nome"] = a.Paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? a.Paciente,
            ["clinica"] = textos.Clinica,
            ["profissional"] = ProfissionalSemEspecialidade(a.Profissional),
            ["data"] = a.Data.ToString("dddd, dd/MM", PtBr),
            ["hora"] = a.Inicio.ToString("HH\\:mm", CultureInfo.InvariantCulture),
            ["endereco"] = string.IsNullOrWhiteSpace(textos.Endereco) ? textos.Clinica : textos.Endereco.Trim(),
            ["atendimento"] = Atendimento(a.Tipo),
        };
        var texto = ModeloDeWhatsAppDoCrm.VariaveisDo(modelo).Aggregate(modelo, (t, v) => valores.TryGetValue(v, out var x)
            ? System.Text.RegularExpressions.Regex.Replace(t, @"\{\{\s*" + v + @"\s*\}\}", x.Replace("$", "$$", StringComparison.Ordinal))
            : t);
        // Nenhuma chave sobra para o paciente ler: a que o sistema não conhece sai do texto.
        return System.Text.RegularExpressions.Regex.Replace(texto, @"\s*\{\{\s*[a-z0-9_]+\s*\}\}", string.Empty);
    }

    /// <summary>
    /// O nome do profissional sem o "(Ginecologia)" do fim (revisão da Qualidade do 33fa088b): a especialidade diz do que a pessoa
    /// trata, numa mensagem que fica no celular, às vezes compartilhado.
    /// </summary>
    public static string ProfissionalSemEspecialidade(string profissional) =>
        System.Text.RegularExpressions.Regex.Replace(profissional ?? string.Empty, @"\s*\([^()]*\)\s*$", string.Empty).Trim();

    /// <summary>O wa.me com o número do paciente e o texto codificado; nulo sem celular (nunca um wa.me sem número).</summary>
    public static string? Link(MensagemDoBalcao mensagem, AgendamentoNaTela a, TextosDoBalcao textos)
    {
        ArgumentNullException.ThrowIfNull(a);
        return TemCelular(a.Telefone) ? MontadorDeEnvios.LinkDoWhatsApp(a.Telefone, Texto(mensagem, a, textos)) : null;
    }
}
