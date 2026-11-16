using System.Globalization;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.WhatsApp;

/// <summary>
/// Um modelo (template) que a clínica cadastra no Gerenciador do WhatsApp e a Meta aprova. O sistema manda só o nome, o
/// idioma e os parâmetros nomeados; o texto aprovado é o que o paciente lê. Por isso o texto mora aqui, num lugar só: a tela
/// Integrações mostra exatamente o que cadastrar, e o modo arquivo grava o texto como o paciente leria.
/// </summary>
/// <param name="Categoria">UTILITY: mensagem ligada a um serviço que o paciente pediu (o horário dele), sem propaganda.
/// Se a Meta reclassificar como MARKETING, o preço muda: a decisão docs/decisoes/whatsapp-oficial.md diz o que fazer.</param>
/// <param name="Corpo">O texto com os parâmetros nomeados ({{primeiro_nome}}…), como se digita no cadastro do modelo.</param>
/// <param name="Botoes">Os botões de resposta rápida, na ordem. O texto do botão é o que volta no webhook.</param>
/// <param name="Retencao">Nos convites de retenção: qual dos modelos (a regra escolhe); nulo nos outros.</param>
public sealed record ModeloEsperado(FinalidadeDaMensagem Finalidade, string NomePadrao, string Idioma, string Categoria, string Corpo, IReadOnlyList<string> Botoes,
    string? Rodape, ModeloDaRetencao? Retencao = null)
{
    public bool Marketing => Categoria == "MARKETING";
}

public static class ModelosDoWhatsApp
{
    public const string Idioma = "pt_BR";

    /// <summary>Os parâmetros nomeados, na ordem em que o texto os usa. Nenhum é dado de saúde.</summary>
    public static readonly IReadOnlyList<string> Parametros = ["primeiro_nome", "clinica", "profissional", "data", "hora"];

    public const string BotaoConfirmo = "Confirmo";
    public const string BotaoRemarcar = "Preciso remarcar";
    public const string BotaoCancelar = "Preciso cancelar";
    public const string BotaoQueroVaga = "Quero o horário";
    public const string BotaoNaoPosso = "Não posso";
    public const string BotaoQueroAgendar = "Quero agendar";
    public const string BotaoAgoraNao = "Agora não";
    public const string BotaoPararDeReceber = "Parar de receber";

    /// <summary>Os parâmetros do convite de retenção: só o primeiro nome e a clínica (LGPD: nada de profissional, procedimento ou data).</summary>
    public static readonly IReadOnlyList<string> ParametrosDoConvite = ["primeiro_nome", "clinica"];

    private const string RodapeDoConvite = "Para não receber mais convites, toque em \"Parar de receber\".";

    private const string Rodape = "Para outros assuntos, ligue para a clínica.";

    public static readonly ModeloEsperado Confirmacao = new(FinalidadeDaMensagem.ConfirmacaoDeHorario, "cdml_confirmacao_de_horario", Idioma, "UTILITY",
        "Olá, {{primeiro_nome}}! Seu horário na {{clinica}} com {{profissional}} está marcado para {{data}}, às {{hora}}. Você confirma a presença? Se precisar remarcar ou cancelar, toque no botão e a recepção cuida do seu pedido.",
        [BotaoConfirmo, BotaoRemarcar, BotaoCancelar], Rodape);

    public static readonly ModeloEsperado OfertaDeVaga = new(FinalidadeDaMensagem.OfertaDeVaga, "cdml_oferta_de_horario", Idioma, "UTILITY",
        "Olá, {{primeiro_nome}}! Abriu um horário na {{clinica}} com {{profissional}} em {{data}}, às {{hora}}, como você pediu na lista de espera. Quer ficar com ele?",
        [BotaoQueroVaga, BotaoNaoPosso], Rodape);

    /// <summary>
    /// Convite de retenção para quem sumiu. Categoria MARKETING (é relacionamento, não um serviço que o paciente pediu): a Meta
    /// cobra mais caro e exige o aceite do paciente. Sem profissional, procedimento ou data: ninguém lendo o celular do paciente
    /// sabe do que ele trata.
    /// </summary>
    public static readonly ModeloEsperado ConviteDeRetorno = new(FinalidadeDaMensagem.ConviteDeRetencao, "cdml_convite_de_retorno", Idioma, "MARKETING",
        "Olá, {{primeiro_nome}}! Faz um tempo que você não vem à {{clinica}}. Quer marcar um horário? Toque em \"Quero agendar\" e a recepção fala com você para combinar o melhor dia.",
        [BotaoQueroAgendar, BotaoAgoraNao, BotaoPararDeReceber], RodapeDoConvite, ModeloDaRetencao.ConviteDeRetorno);

    /// <summary>Convite de retenção para o cuidado periódico (exame anual, preventivo). Marketing; nunca cita o exame.</summary>
    public static readonly ModeloEsperado LembreteDeCuidado = new(FinalidadeDaMensagem.ConviteDeRetencao, "cdml_lembrete_de_cuidado", Idioma, "MARKETING",
        "Olá, {{primeiro_nome}}! Está na época de marcar o seu acompanhamento na {{clinica}}. Quer que a recepção agende para você? Toque em \"Quero agendar\" e nós ligamos para combinar.",
        [BotaoQueroAgendar, BotaoAgoraNao, BotaoPararDeReceber], RodapeDoConvite, ModeloDaRetencao.LembreteDeCuidado);

    public static IReadOnlyList<ModeloEsperado> Todos { get; } = [Confirmacao, OfertaDeVaga, ConviteDeRetorno, LembreteDeCuidado];

    public static ModeloEsperado De(ModeloDaRetencao modelo) => modelo == ModeloDaRetencao.LembreteDeCuidado ? LembreteDeCuidado : ConviteDeRetorno;

    /// <summary>Os valores dos parâmetros do convite, na ordem de <see cref="ParametrosDoConvite"/>.</summary>
    public static IReadOnlyList<(string Nome, string Valor)> Valores(ConviteNaMensagem c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return [("primeiro_nome", c.PrimeiroNome), ("clinica", c.Clinica)];
    }

    /// <summary>O convite como o paciente leria (modo arquivo, prévia do lote).</summary>
    public static string TextoPreenchido(ModeloEsperado modelo, ConviteNaMensagem c)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        var texto = modelo.Corpo;
        foreach (var (nome, valor) in Valores(c))
        {
            texto = texto.Replace("{{" + nome + "}}", valor, StringComparison.Ordinal);
        }

        return texto;
    }

    /// <summary>O teste da tela Integrações usa o modelo da confirmação (é o que a clínica precisa ver funcionando).</summary>
    public static ModeloEsperado De(FinalidadeDaMensagem finalidade) => finalidade == FinalidadeDaMensagem.OfertaDeVaga ? OfertaDeVaga : Confirmacao;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"terça-feira, 18/11": o dia da semana ajuda o paciente a não confundir a data.</summary>
    public static string Data(DateOnly data) => data.ToString("dddd, dd/MM", PtBr);

    public static string Hora(TimeOnly hora) => hora.ToString("HH\\:mm", CultureInfo.InvariantCulture);

    /// <summary>Os valores dos parâmetros nomeados, na ordem de <see cref="Parametros"/>.</summary>
    public static IReadOnlyList<(string Nome, string Valor)> Valores(HorarioNaMensagem h)
    {
        ArgumentNullException.ThrowIfNull(h);
        return [("primeiro_nome", h.PrimeiroNome), ("clinica", h.Clinica), ("profissional", h.Profissional), ("data", Data(h.Data)), ("hora", Hora(h.Hora))];
    }

    /// <summary>O texto como o paciente leria (modo arquivo e prévia).</summary>
    public static string TextoPreenchido(ModeloEsperado modelo, HorarioNaMensagem h)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        var texto = modelo.Corpo;
        foreach (var (nome, valor) in Valores(h))
        {
            texto = texto.Replace("{{" + nome + "}}", valor, StringComparison.Ordinal);
        }

        return texto;
    }

    /// <summary>
    /// O que o toque no botão quer dizer, pela finalidade da mensagem respondida. Compara sem caixa e sem espaços nas pontas
    /// (o webhook traz o texto do botão em "text" e em "payload").
    /// </summary>
    public static RespostaDoPaciente Interpretar(FinalidadeDaMensagem finalidade, string? textoDoBotao)
    {
        var t = (textoDoBotao ?? string.Empty).Trim();
        bool Igual(string botao) => string.Equals(t, botao, StringComparison.OrdinalIgnoreCase);
        return finalidade switch
        {
            FinalidadeDaMensagem.ConfirmacaoDeHorario when Igual(BotaoConfirmo) => RespostaDoPaciente.Confirmou,
            FinalidadeDaMensagem.ConfirmacaoDeHorario when Igual(BotaoRemarcar) => RespostaDoPaciente.PediuRemarcar,
            FinalidadeDaMensagem.ConfirmacaoDeHorario when Igual(BotaoCancelar) => RespostaDoPaciente.PediuCancelar,
            FinalidadeDaMensagem.OfertaDeVaga when Igual(BotaoQueroVaga) => RespostaDoPaciente.AceitouVaga,
            FinalidadeDaMensagem.OfertaDeVaga when Igual(BotaoNaoPosso) => RespostaDoPaciente.RecusouVaga,
            FinalidadeDaMensagem.ConviteDeRetencao when Igual(BotaoQueroAgendar) => RespostaDoPaciente.QuerAgendar,
            FinalidadeDaMensagem.ConviteDeRetencao when Igual(BotaoAgoraNao) => RespostaDoPaciente.AgoraNao,
            FinalidadeDaMensagem.ConviteDeRetencao when Igual(BotaoPararDeReceber) => RespostaDoPaciente.PararDeReceber,
            _ => RespostaDoPaciente.Nenhuma,
        };
    }
}
