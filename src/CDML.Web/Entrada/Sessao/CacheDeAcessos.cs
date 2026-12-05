using System.Collections.Concurrent;
using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Entrada.Sessao;

/// <summary>O que a sessão precisa saber de uma pessoa, lido do banco.</summary>
public sealed record FotoDeAcesso(Guid Id, string Nome, bool Ativo, Guid Carimbo, IReadOnlySet<string> Permissoes, DateTimeOffset LidaEm, string Perfil = "");

/// <summary>
/// As permissões de cada pessoa em memória, para o <c>Pode</c> responder sem ir ao banco a cada
/// botão. Uma instalação é um processo só (a reserva fica parada), então a mudança feita pelo
/// gestor chega aqui na hora: a foto é relida em segundo plano e vale na próxima tela. Mudança
/// feita por fora (o comando do servidor) chega em até um minuto, pela releitura periódica.
/// </summary>
public sealed class CacheDeAcessos(IServiceScopeFactory escopos, CatalogoDePermissoes catalogo, TimeProvider relogio, ILogger<CacheDeAcessos> log)
    : IAvisoDeMudancaDeAcesso
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<Guid, FotoDeAcesso?> _fotos = new();

    /// <summary>
    /// Quantas mudanças cada pessoa já teve (<see cref="Mudou"/>). Uma leitura só grava a foto se nenhuma mudança chegou enquanto
    /// ela ia ao banco: senão, a leitura que começou ANTES da troca do carimbo (senha nova, aplicativo, sair de todas) terminava
    /// depois e gravava o carimbo velho com a hora de agora, e por um minuto a sessão nova era recusada (v86, só no CI lento).
    /// </summary>
    private readonly ConcurrentDictionary<Guid, long> _mudancas = new();
    private readonly object _trava = new();

    /// <summary>A foto em memória, mesmo velha (nunca vai ao banco). Nula se ainda não foi lida.</summary>
    public FotoDeAcesso? Tentar(Guid id)
    {
        if (_fotos.TryGetValue(id, out var foto))
        {
            if (foto is not null && relogio.GetUtcNow() - foto.LidaEm > Validade)
            {
                Reler(id);
            }

            return foto;
        }

        Reler(id);
        return null;
    }

    /// <summary>A foto, relida do banco se faltar ou passar de um minuto. Nula se a pessoa não existe.</summary>
    public async Task<FotoDeAcesso?> ObterAsync(Guid id, CancellationToken ct = default)
    {
        if (_fotos.TryGetValue(id, out var foto) && foto is not null && relogio.GetUtcNow() - foto.LidaEm <= Validade)
        {
            return foto;
        }

        return await LerAsync(id, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Marca a foto como vencida NA HORA (a próxima conferência de sessão vai ao banco: "sair de
    /// todas" e "desativar" valem no pedido seguinte) e relê em segundo plano para o Pode.
    /// </summary>
    public void Mudou(Guid usuarioId)
    {
        lock (_trava)
        {
            _mudancas.AddOrUpdate(usuarioId, 1, (_, n) => n + 1);
            if (_fotos.TryGetValue(usuarioId, out var foto) && foto is not null)
            {
                _fotos[usuarioId] = foto with { LidaEm = DateTimeOffset.MinValue };
            }
        }

        Reler(usuarioId);
    }

    public void MudouTudo()
    {
        foreach (var id in _fotos.Keys)
        {
            Mudou(id);
        }
    }

    private void Reler(Guid id) => _ = Task.Run(async () =>
    {
        try
        {
            await LerAsync(id, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log.ReleituraFalhou(e, id);
        }
    });

    /// <summary>
    /// Lê a foto e só a grava se nenhuma mudança chegou durante a leitura. Se chegou, lê de novo (a leitura do <see cref="Mudou"/>
    /// já está a caminho; quem pediu agora precisa do que o banco tem depois da mudança, não do que tinha antes).
    /// </summary>
    /// <remarks>
    /// Rodada v90 (Qualidade): todo await aqui com ConfigureAwait(false). O cache não volta ao contexto de quem chamou (o circuito do
    /// Blazor da pessoa, ou no teste o do xUnit): ocupado, a conferência da sessão ficava parada esperando por ele (CacheDeAcessosTests
    /// caía por tempo no CI). Nada aqui mexe na tela.
    /// </remarks>
    private async Task<FotoDeAcesso?> LerAsync(Guid id, CancellationToken ct)
    {
        const int Tentativas = 5;
        for (var tentativa = 1; ; tentativa++)
        {
            var mudancas = _mudancas.GetValueOrDefault(id);
            var foto = await LerDoBancoAsync(id, ct).ConfigureAwait(false);
            lock (_trava)
            {
                if (_mudancas.GetValueOrDefault(id) == mudancas)
                {
                    _fotos[id] = foto;
                    return foto;
                }
            }

            if (tentativa == Tentativas)
            {
                return foto; // mudanças sem parar: devolve a última leitura sem gravar; a próxima conferência vai ao banco de novo
            }
        }
    }

    private async Task<FotoDeAcesso?> LerDoBancoAsync(Guid id, CancellationToken ct)
    {
        var escopo = escopos.CreateAsyncScope();
        await using var _ = escopo.ConfigureAwait(false);
        var repositorio = escopo.ServiceProvider.GetRequiredService<IRepositorioDeAcesso>();
        var usuario = await repositorio.UsuarioAsync(id, ct).ConfigureAwait(false);
        var perfil = usuario is null ? null : await repositorio.PerfilAsync(usuario.PerfilId, ct).ConfigureAwait(false);
        FotoDeAcesso? foto = usuario is null || perfil is null
            ? null
            : new FotoDeAcesso(usuario.Id, usuario.Nome, usuario.Ativo, usuario.CarimboDeSeguranca,
                usuario.PermissoesEfetivas(perfil, catalogo.Codigos), relogio.GetUtcNow(), perfil.Nome);
        return foto;
    }
}
