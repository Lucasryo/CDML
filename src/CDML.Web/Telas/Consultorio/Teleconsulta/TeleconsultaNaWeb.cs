using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Web.Ligacoes;
using CDML.Web.Portal;
using Microsoft.Net.Http.Headers;

namespace CDML.Web.Telas.Consultorio.Teleconsulta;

/// <summary>
/// v115: as duas portas da sala de vídeo (docs/decisoes/teleconsulta.md). Um link comum (não formulário) que abre a sala numa
/// nova aba: o médico pelo atendimento, o paciente pelo portal. O endereço confere quem é, pede a sala ao serviço (que cria a sala
/// se ninguém criou) e redireciona ao servidor de vídeo. O link com o token nunca fica na página nem no cache (no-store). Com o
/// recurso desligado, 404.
/// </summary>
public static class TeleconsultaNaWeb
{
    public const string EnderecoDoMedico = "/consultorio/teleconsulta/{agendamentoId:guid}/sala";
    public const string EnderecoDoPaciente = "/portal/teleconsulta/{agendamentoId:guid}/entrar";

    /// <summary>A volta do paciente quando a sala não abriu: o cartão relê o estado e diz o que fazer.</summary>
    public const string VoltaDoPaciente = "/portal/consultas?sala=falhou#teleconsulta";

    public static string DoMedico(Guid agendamentoId) => $"consultorio/teleconsulta/{agendamentoId}/sala";

    public static string DoPaciente(Guid agendamentoId) => $"/portal/teleconsulta/{agendamentoId}/entrar";

    public static WebApplication MapTeleconsulta(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet(EnderecoDoMedico, SalaDoMedicoAsync).RequireAuthorization().SeORecursoEstiverLigado(CDML.Dominio.Recursos.RecursosDaTeleconsulta.Teleconsulta);
        // O portal tem a sua sessão (SessaoNoPortal), não a da equipe: o endereço é aberto e confere a sessão do portal.
        app.MapGet(EnderecoDoPaciente, SalaDoPacienteAsync).AllowAnonymous();
        return app;
    }

    public const string FraseOutroSite = "Esta sala só abre pelo próprio sistema. Feche esta aba e use o botão da teleconsulta.";

    /// <summary>
    /// GET com efeito (abre a sala e grava na trilha): um site de fora não pode disparar pelo navegador de quem está logado (CSRF).
    /// Vale o pedido do próprio sistema (<c>Sec-Fetch-Site: same-origin</c>) ou digitado/favorito (<c>none</c>); sem o cabeçalho
    /// (navegador antigo), aceita, porque a sessão e a permissão continuam conferidas.
    /// </summary>
    public static bool OrigemConfiavel(HttpRequest pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var site = pedido.Headers["Sec-Fetch-Site"].ToString();
        return site.Length == 0 || site.Equals("same-origin", StringComparison.OrdinalIgnoreCase) || site.Equals("none", StringComparison.OrdinalIgnoreCase);
    }

    private static IResult OutroSite() => Results.Text(FraseOutroSite, "text/plain; charset=utf-8", statusCode: StatusCodes.Status403Forbidden);

    public static async Task<IResult> SalaDoMedicoAsync(Guid agendamentoId, IServicoDaTeleconsulta servico, HttpContext http, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(servico);
        ArgumentNullException.ThrowIfNull(http);
        SemCache(http);
        if (!OrigemConfiavel(http.Request)) return OutroSite();
        var r = await servico.AbrirComoMedicoAsync(agendamentoId, ct);
        return r is { Sucesso: true, Valor: { } link }
            ? Results.Redirect(link.AbsoluteUri)
            : Results.Text($"A sala não abriu: {r.Mensagem ?? "tente de novo."} Feche esta aba e volte ao atendimento.", "text/plain; charset=utf-8",
                statusCode: StatusCodes.Status409Conflict);
    }

    public static async Task<IResult> SalaDoPacienteAsync(Guid agendamentoId, IServicoDaTeleconsulta servico, LimiteDeEnviosDoPortal limite, HttpContext http,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(servico);
        ArgumentNullException.ThrowIfNull(limite);
        ArgumentNullException.ThrowIfNull(http);
        SemCache(http);
        if (!OrigemConfiavel(http.Request)) return OutroSite();
        if (await SessaoNoPortal.AtualAsync(http) is not { } sessao) return Results.Redirect("/portal/entrar");
        if (sessao.TrocarSenha) return Results.Redirect("/portal");
        if (!limite.Permite(sessao.PacienteId, http.Connection.RemoteIpAddress?.ToString())) return Results.Redirect(VoltaDoPaciente);
        var r = await servico.EntrarComoPacienteAsync(sessao.PacienteId, agendamentoId, ct);
        return r is { Sucesso: true, Valor: { } link } ? Results.Redirect(link.AbsoluteUri) : Results.Redirect(VoltaDoPaciente);
    }

    private static void SemCache(HttpContext http) => http.Response.Headers[HeaderNames.CacheControl] = "no-store";
}
