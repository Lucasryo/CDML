using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Infraestrutura.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace CDML.Web.Implantacao;

/// <summary>
/// v95, adendo 3 (dono, 29/11/2026): a limpeza do vínculo de especialidade, rodada NA MÁQUINA do servidor, depois da publicação, com
/// backup e o OK do dono:
/// <code>
/// dotnet CDML.Web.dll limpar-especialidades --previa
/// dotnet CDML.Web.dll limpar-especialidades --confirmar ESPECIALIDADES
/// </code>
/// A prévia só lê e diz o que vai desligar. O --confirmar grava tudo numa transação (ou nada), com trilha. Rodar de novo acha zero.
/// </summary>
public static class ComandosDaLimpezaDasEspecialidades
{
    public const string Confirmacao = "ESPECIALIDADES";

    /// <summary>Verdadeiro se os argumentos eram este comando (rodou e a aplicação deve sair sem subir o servidor).</summary>
    public static async Task<bool> ExecutarComandoDaLimpezaAsync(this WebApplication app, string[] args)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0] != LimpezaDasEspecialidades.Comando)
        {
            return false;
        }

        Environment.ExitCode = await LimparAsync(app.Configuration, args[1..], Console.Out, Console.Error).ConfigureAwait(false);
        return true;
    }

    public static async Task<int> LimparAsync(IConfiguration configuracao, string[] args, TextWriter saida, TextWriter erro, CancellationToken ct = default)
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
        try
        {
            if (previa)
            {
                await saida.WriteLineAsync("Prévia (nada gravado): " + (await LimpezaDasEspecialidades.PreverAsync(dados, ct).ConfigureAwait(false)).Frase(previa: true)).ConfigureAwait(false);
                return 0;
            }

            var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
            var agora = escopo.ServiceProvider.GetRequiredService<IRelogio>().Agora;
            ResultadoDaLimpeza feito;
            await using (var transacao = await banco.Database.BeginTransactionAsync(ct).ConfigureAwait(false))
            {
                feito = await LimpezaDasEspecialidades.AplicarAsync(dados, agora, ct).ConfigureAwait(false);
                await transacao.CommitAsync(ct).ConfigureAwait(false);
            }

            await saida.WriteLineAsync(feito.Frase(previa: false)).ConfigureAwait(false);
            return 0;
        }
        catch (Exception e) when (e is DbUpdateException or System.Data.Common.DbException or InvalidOperationException)
        {
            var codigo = (e as System.Data.Common.DbException ?? e.InnerException as System.Data.Common.DbException)?.SqlState;
            await erro.WriteLineAsync($"A limpeza parou e NADA foi gravado (a transação foi desfeita). Erro {e.GetType().Name}" +
                $"{(codigo is null ? string.Empty : $" (código {codigo})")}. Confira se o banco foi migrado e rode a --previa de novo.").ConfigureAwait(false);
            return 1;
        }
    }
}
