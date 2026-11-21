using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using Microsoft.EntityFrameworkCore;

namespace CDML.Infraestrutura.Persistencia.Acesso;

/// <summary>A única implementação do repositório de acesso. Um SaveChanges por ato: o evento vai junto.</summary>
public sealed class RepositorioDeAcesso(BancoCdml banco) : IRepositorioDeAcesso
{
    public Task<Usuario?> UsuarioPorEmailAsync(string emailNormalizado, CancellationToken ct = default) =>
        banco.Set<Usuario>().FirstOrDefaultAsync(u => u.Email == emailNormalizado, ct);

    public async Task<Usuario?> UsuarioAsync(Guid id, CancellationToken ct = default) =>
        await banco.Set<Usuario>().FindAsync([id], ct);

    public async Task<IReadOnlyList<Usuario>> UsuariosAsync(CancellationToken ct = default) =>
        await banco.Set<Usuario>().OrderBy(u => u.Nome).ToListAsync(ct);

    public Task<bool> ExisteUsuarioAsync(CancellationToken ct = default) => banco.Set<Usuario>().AnyAsync(ct);

    public async Task<bool> RegistrarFalhaAsync(Usuario usuario, DateTimeOffset agora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        var bloqueou = await FalhasNoBanco.SomarAsync<Usuario>(banco, usuario.Id,
            FalhasNoBanco.FimDoBloqueio(agora, Usuario.DuracaoDoBloqueio), Usuario.TentativasAntesDoBloqueio, ct);
        await banco.Entry(usuario).ReloadAsync(ct);
        return bloqueou;
    }

    public async Task<Perfil?> PerfilAsync(Guid id, CancellationToken ct = default) =>
        await banco.Set<Perfil>().FindAsync([id], ct);

    public async Task<IReadOnlyList<Perfil>> PerfisAsync(CancellationToken ct = default) =>
        await banco.Set<Perfil>().OrderBy(p => p.Nome).ToListAsync(ct);

    public async Task<IReadOnlyList<CodigoDeRecuperacao>> CodigosDeRecuperacaoAsync(Guid usuarioId, CancellationToken ct = default) =>
        await banco.Set<CodigoDeRecuperacao>().Where(c => c.UsuarioId == usuarioId && c.UsadoEm == null).ToListAsync(ct);

    public Task<PedidoDeRedefinicao?> PedidoDeRedefinicaoAsync(string hashDoToken, CancellationToken ct = default) =>
        banco.Set<PedidoDeRedefinicao>().FirstOrDefaultAsync(p => p.HashDoToken == hashDoToken, ct);

    public Task<PedidoDeRedefinicao?> UltimoPedidoDeRedefinicaoAsync(Guid usuarioId, CancellationToken ct = default) =>
        banco.Set<PedidoDeRedefinicao>().Where(p => p.UsuarioId == usuarioId).OrderByDescending(p => p.CriadoEm).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<PedidoDeRedefinicao>> PedidosDeRedefinicaoAbertosAsync(Guid usuarioId, CancellationToken ct = default) =>
        await banco.Set<PedidoDeRedefinicao>().Where(p => p.UsuarioId == usuarioId && p.UsadoEm == null).ToListAsync(ct);

    public async Task<IReadOnlySet<string>> PermissoesConhecidasAsync(CancellationToken ct = default) =>
        (await banco.Set<PermissaoConhecida>().Select(p => p.Codigo).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

    public async Task<IReadOnlyList<EventoDeAcesso>> EventosAsync(int maximo, Guid? usuarioId, CancellationToken ct = default)
    {
        var consulta = banco.Set<EventoDeAcesso>().AsNoTracking();
        if (usuarioId is { } id)
        {
            consulta = consulta.Where(e => e.UsuarioId == id);
        }

        return await consulta.OrderByDescending(e => e.Id).Take(Math.Clamp(maximo, 1, 1000)).ToListAsync(ct);
    }

    public void Acrescentar(Usuario usuario) => banco.Add(usuario);

    public void Acrescentar(Perfil perfil) => banco.Add(perfil);

    public void Acrescentar(CodigoDeRecuperacao codigo) => banco.Add(codigo);

    public void Acrescentar(PedidoDeRedefinicao pedido) => banco.Add(pedido);

    public void Acrescentar(PermissaoConhecida permissao) => banco.Add(permissao);

    public void Remover(Perfil perfil) => banco.Remove(perfil);

    public void Registrar(EventoDeAcesso evento) => banco.Add(evento);

    public Task SalvarAsync(CancellationToken ct = default) => banco.SaveChangesAsync(ct);
}
