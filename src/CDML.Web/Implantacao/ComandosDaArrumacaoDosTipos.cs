using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Infraestrutura.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace CDML.Web.Implantacao;

/// <summary>
/// v95.1 (Chefe, 29/11/2026): arruma os tipos que a conversão da partida da v95 criou (repetidos, sem preço, nome em caixa errada),
/// NA MÁQUINA do servidor, com backup e o OK do dono:
/// <code>
/// dotnet CDML.Web.dll arrumar-tipos-da-partida --previa
/// dotnet CDML.Web.dll arrumar-tipos-da-partida --confirmar TIPOS
/// </code>
/// A prévia só lê e lista, linha a linha, o que acontece com cada tipo e preço. O --confirmar grava tudo numa transação (ou nada), com
/// trilha. Rodar de novo acha zero.
/// </summary>
public static class ComandosDaArrumacaoDosTipos
{
    public const string Confirmacao = "TIPOS";

    /// <summary>Verdadeiro se os argumentos eram este comando (rodou e a aplicação deve sair sem subir o servidor).</summary>
    public static async Task<bool> ExecutarComandoDaArrumacaoAsync(this WebApplication app, string[] args)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0] != ArrumacaoDosTiposDaPartida.Comando)
        {
            return false;
        }

        Environment.ExitCode = await ArrumarAsync(app.Configuration, args[1..], Console.Out, Console.Error).ConfigureAwait(false);
        return true;
    }

    public static async Task<int> ArrumarAsync(IConfiguration configuracao, string[] args, TextWriter saida, TextWriter erro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(saida);
        ArgumentNullException.ThrowIfNull(erro);
        var previa = args.Contains("--previa");
        var i = Array.IndexOf(args, "--confirmar");
        var confirmado = i >= 0 && i + 1 < args.Length && args[i + 1] == Confirmacao;
        if (previa == confirmado)
        {
            await erro.WriteLineAsync($"Use --previa (só lê) ou --confirmar {Confirmacao} (grava, com trilha). Rode com backup e o OK do dono.").ConfigureAwait(false);
            return 2;
        }

        await using var provedor = ComandosDaImportacao.Conteiner(configuracao, ensaio: false);
        await using var escopo = provedor.CreateAsyncScope();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        var agora = escopo.ServiceProvider.GetRequiredService<IRelogio>().Agora;
        try
        {
            ResultadoDaArrumacao r;
            if (previa)
            {
                r = await ArrumacaoDosTiposDaPartida.PreverAsync(dados, DateOnly.FromDateTime(agora.Date), ct).ConfigureAwait(false);
            }
            else
            {
                var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
                await using var transacao = await banco.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                r = await ArrumacaoDosTiposDaPartida.AplicarAsync(dados, agora, ct).ConfigureAwait(false);
                await transacao.CommitAsync(ct).ConfigureAwait(false);
            }

            foreach (var linha in r.Linhas) await saida.WriteLineAsync(linha).ConfigureAwait(false);
            await saida.WriteLineAsync((previa ? "Prévia (nada gravado): " : string.Empty) + r.Frase(previa)).ConfigureAwait(false);
            return 0;
        }
        catch (Exception e) when (e is DbUpdateException or System.Data.Common.DbException or InvalidOperationException)
        {
            var codigo = (e as System.Data.Common.DbException ?? e.InnerException as System.Data.Common.DbException)?.SqlState;
            await erro.WriteLineAsync($"A arrumação parou e NADA foi gravado (a transação foi desfeita). Erro {e.GetType().Name}" +
                $"{(codigo is null ? string.Empty : $" (código {codigo})")}. Confira se o banco foi migrado e rode a --previa de novo.").ConfigureAwait(false);
            return 1;
        }
    }
}
