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
public sealed record ModeloEsperado(FinalidadeDaMensagem Finalidade, string NomePadrao, string Idioma, string Categoria, string Corpo, IReadOnlyList<string> Botoes,
    string? Rodape);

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

    private const string Rodape = "Para outros assuntos, ligue para a clínica.";

    public static readonly ModeloEsperado Confirmacao = new(FinalidadeDaMensagem.ConfirmacaoDeHorario, "cdml_confirmacao_de_horario", Idioma, "UTILITY",
        "Olá, {{primeiro_nome}}! Seu horário na {{clinica}} com {{profissional}} está marcado para {{data}}, às {{hora}}. Você confirma a presença? Se precisar remarcar ou cancelar, toque no botão e a recepção cuida do seu pedido.",
        [BotaoConfirmo, BotaoRemarcar, BotaoCancelar], Rodape);

    public static readonly ModeloEsperado OfertaDeVaga = new(FinalidadeDaMensagem.OfertaDeVaga, "cdml_oferta_de_horario", Idioma, "UTILITY",
        "Olá, {{primeiro_nome}}! Abriu um horário na {{clinica}} com {{profissional}} em {{data}}, às {{hora}}, como você pediu na lista de espera. Quer ficar com ele?",
        [BotaoQueroVaga, BotaoNaoPosso], Rodape);

    public static IReadOnlyList<ModeloEsperado> Todos { get; } = [Confirmacao, OfertaDeVaga];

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
            _ => RespostaDoPaciente.Nenhuma,
        };
    }
}
