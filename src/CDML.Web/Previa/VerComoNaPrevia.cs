using System.Collections.Concurrent;
using System.Security.Claims;
using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Entrada;

namespace CDML.Web.Previa;

/// <summary>Um perfil que a prévia sabe imitar: a chave do endereço, o nome na tela e a partida (nula = Master, que tem todas).</summary>
public sealed record PerfilDaPrevia(string Chave, string Nome, PerfilDePartida? Partida);

/// <summary>
/// "Ver como" outro perfil, SÓ NA PRÉVIA (Telas__Previa=true): quem entrou (a gestora fictícia) escolhe um perfil e o
/// sistema inteiro passa a responder como se ela tivesse só as permissões de partida dele — menu, Ctrl K, sino, Início e a
/// barreira de cada tela. A escolha fica em memória, por pessoa, e some ao reiniciar. Fora da prévia este tipo não é
/// registrado e o endereço que escolhe não existe (o teste <c>VerComoNaPreviaTests</c> prova as duas coisas).
/// As permissões de cada perfil vêm da MESMA regra da preparação do acesso (<see cref="PerfisDoSistema"/>), sobre o catálogo.
/// </summary>
public sealed class VerComoNaPrevia(CatalogoDePermissoes catalogo) : ILimiteDePermissoes
{
    /// <summary>O endereço que escolhe o perfil: <c>/previa/ver-como?perfil=recepcao</c>. Só existe na prévia.</summary>
    public const string Endereco = "/previa/ver-como";

    public static readonly PerfilDaPrevia Master = new("master", Perfil.NomeMaster, null);

    public static readonly IReadOnlyList<PerfilDaPrevia> Perfis =
    [
        Master,
        .. PerfisDoSistema.DePartida.Select(p => new PerfilDaPrevia(Chave(p.Partida), p.Nome, p.Partida)),
    ];

    private readonly ConcurrentDictionary<Guid, PerfilDaPrevia> _escolhas = new();

    /// <summary>O perfil que a pessoa está imitando (o Master, se não escolheu nenhum).</summary>
    public PerfilDaPrevia Atual(Guid? usuarioId) => usuarioId is { } id && _escolhas.TryGetValue(id, out var p) ? p : Master;

    /// <summary>Escolhe pelo código do endereço. Falso se o código não é de perfil nenhum (nada muda).</summary>
    public bool Escolher(Guid usuarioId, string? chave)
    {
        var perfil = Perfis.FirstOrDefault(p => string.Equals(p.Chave, chave, StringComparison.OrdinalIgnoreCase));
        if (perfil is null) return false;
        if (perfil == Master) _escolhas.TryRemove(usuarioId, out _);
        else _escolhas[usuarioId] = perfil;
        return true;
    }

    /// <summary>Se o perfil imitado tem a permissão. Sem escolha (ou Master): tudo passa, como antes.</summary>
    public bool Permite(Guid usuarioId, string permissao)
    {
        var perfil = Atual(usuarioId);
        return perfil.Partida is not { } partida
            || (catalogo.Achar(permissao) is { } declarada && PerfisDoSistema.Recebe(partida, declarada));
    }

    private static string Chave(PerfilDePartida partida) => partida.ToString().ToLowerInvariant();
}

/// <summary>O endereço que escolhe o perfil da prévia. Mapeado só com Telas__Previa=true.</summary>
public static class EnderecoDaPrevia
{
    public static WebApplication MapPreviaDasTelas(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var naPrevia = app.Configuration.GetValue<bool>(RegistroDasTelas.ChaveDaPrevia) || app.Configuration.GetValue<bool>(RegistroDasTelas.ChaveDaPreviaNoBanco);
        if (!naPrevia || app.Services.GetService<VerComoNaPrevia>() is null)
        {
            return app;   // fora da prévia: o endereço não existe
        }

        app.MapGet(VerComoNaPrevia.Endereco, (HttpContext http, VerComoNaPrevia verComo, string? perfil) =>
        {
            if (Guid.TryParse(http.User.FindFirstValue(NomesDaSessao.AfirmacaoId), out var id))
            {
                verComo.Escolher(id, perfil);
            }

            http.RequestServices.GetService<Moldura.CacheDaMoldura>()?.RecomecarNaPrevia();

            return Results.LocalRedirect("/");
        }).RequireAuthorization().SoDoProprioSistema();

        // A prévia como no primeiro uso (dono, 26/11/2026), e o desfazer: para ver e testar o sistema sem travas de cadastro.
        if (app.Services.GetService<RecepcaoDaPrevia>() is not null)
            app.MapGet(RecepcaoDaPrevia.EnderecoPrimeiroUso, async (HttpContext http, RecepcaoDaPrevia previa, string? desfazer) =>
            {
                if (desfazer is "1") await previa.DesfazerPrimeiroUsoAsync(http.RequestServices); else await previa.ComecarPrimeiroUsoAsync(http.RequestServices);
                http.RequestServices.GetService<Moldura.CacheDaMoldura>()?.RecomecarNaPrevia();
                return Results.LocalRedirect("/recepcao/caixa");
            }).RequireAuthorization().SoDoProprioSistema();
        // v107: a assinatura de quem assina os documentos da prévia, enviada pelo Master (a regra é a do serviço: só Gerenciar).
        if (app.Services.GetService<RecepcaoDaPrevia>() is not null && app.Services.GetService<AssinaturasDaPrevia>() is not null)
            app.MapPost(AssinaturasDaPrevia.EnderecoDeQuemAssina, async (HttpContext http, RecepcaoDaPrevia previa, string? nome) =>
            {
                if (string.IsNullOrWhiteSpace(nome) || previa.ProfissionalPeloNome(http.RequestServices, nome) is not { } id) return Results.NotFound();
                var servico = http.RequestServices.GetRequiredService<CDML.Aplicacao.Cadastros.Profissionais.IAssinaturaDoProfissional>();
                var r = await servico.EnviarAsync(id, http.Request.Body, "assinatura-da-previa.png", http.RequestAborted);
                return r.Sucesso ? Results.NoContent() : Results.BadRequest(r.Mensagem);
            }).RequireAuthorization().DisableAntiforgery();
        return app;
    }
}
