using CDML.Aplicacao.Portas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CDML.Infraestrutura.Persistencia;

/// <summary>
/// A transação sobre o <see cref="BancoCdml"/> do escopo: todos os serviços do mesmo escopo usam o mesmo DbContext, então cada
/// SaveChanges deles entra nela. Fechar sem confirmar desfaz no banco e limpa o rastreamento (nada do ato vaza para o próximo).
/// </summary>
public sealed class TransacaoDoBancoEf(BancoCdml banco) : ITransacaoDoBanco
{
    public async Task<ITransacaoAberta> AbrirAsync(CancellationToken ct = default) =>
        new Aberta(banco, await banco.Database.BeginTransactionAsync(ct).ConfigureAwait(false));

    private sealed class Aberta(BancoCdml banco, IDbContextTransaction transacao) : ITransacaoAberta
    {
        private bool _confirmada;

        public async Task ConfirmarAsync(CancellationToken ct = default)
        {
            await transacao.CommitAsync(ct).ConfigureAwait(false);
            _confirmada = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_confirmada)
            {
                await transacao.RollbackAsync().ConfigureAwait(false);
                banco.ChangeTracker.Clear();
            }

            await transacao.DisposeAsync().ConfigureAwait(false);
        }
    }
}
