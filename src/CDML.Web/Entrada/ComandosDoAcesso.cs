using CDML.Aplicacao.Acesso;

namespace CDML.Web.Entrada;

/// <summary>
/// Comandos de linha para quem implanta, rodados na máquina (nunca pela internet):
/// <code>
/// dotnet CDML.Web.dll acesso criar-gestor --nome "Nome do Gestor" --email gestor@clinica.exemplo
/// dotnet CDML.Web.dll acesso senha-provisoria --email pessoa@clinica.exemplo [--zerar-aplicativo]
/// dotnet CDML.Web.dll acesso preparar
/// </code>
/// A senha provisória é sorteada e aparece UMA vez no terminal; vence em 72 h. Nenhuma senha
/// padrão existe no código, e nenhuma senha passa por argumento (não fica no histórico do shell).
/// </summary>
public static class ComandosDoAcesso
{
    /// <summary>Verdadeiro se os argumentos eram um comando do acesso (rodou e a aplicação deve sair sem subir o servidor).</summary>
    public static async Task<bool> ExecutarComandoDeAcessoAsync(this WebApplication app, string[] args)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length < 2 || args[0] != "acesso")
        {
            return false;
        }

        try
        {
            Environment.ExitCode = await ExecutarAsync(app.Services, args[1..], Console.Out, Console.Error);
        }
        catch (Exception e) when (e is System.Data.Common.DbException or InvalidOperationException)
        {
            await Console.Error.WriteLineAsync("O banco não respondeu ou ainda não foi migrado. Confira ConnectionStrings__Clinica e aplique a migração antes. Detalhe: " + e.Message);
            Environment.ExitCode = 1;
        }

        return true;
    }

    public static async Task<int> ExecutarAsync(IServiceProvider servicos, string[] args, TextWriter saida, TextWriter erro)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(saida);
        ArgumentNullException.ThrowIfNull(erro);
        await using var escopo = servicos.CreateAsyncScope();
        var preparacao = escopo.ServiceProvider.GetRequiredService<PreparacaoDoAcesso>();
        string? Opcao(string nome)
        {
            var i = Array.IndexOf(args, nome);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        switch (args.FirstOrDefault())
        {
            case "preparar":
                var novas = await preparacao.PrepararAsync();
                await saida.WriteLineAsync($"Perfis de partida conferidos; {Aplicacao.Financeiro.Plural.Contagem(novas, "permissão nova entregue", "permissões novas entregues")}.");
                return 0;

            case "criar-gestor":
                var nome = Opcao("--nome");
                var email = Opcao("--email");
                if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(email))
                {
                    await erro.WriteLineAsync("Uso: acesso criar-gestor --nome \"Nome do Gestor\" --email gestor@clinica.exemplo");
                    return 2;
                }

                return await Mostrar(await preparacao.CriarPrimeiroGestorAsync(nome, email), email, saida, erro);

            case "senha-provisoria":
                var quem = Opcao("--email");
                if (string.IsNullOrWhiteSpace(quem))
                {
                    await erro.WriteLineAsync("Uso: acesso senha-provisoria --email pessoa@clinica.exemplo [--zerar-aplicativo]");
                    return 2;
                }

                return await Mostrar(await preparacao.SenhaProvisoriaPeloServidorAsync(quem, args.Contains("--zerar-aplicativo")), quem, saida, erro);

            default:
                await erro.WriteLineAsync("Comandos: acesso criar-gestor | acesso senha-provisoria | acesso preparar");
                return 2;
        }
    }

    private static async Task<int> Mostrar(ResultadoDeAcesso resultado, string email, TextWriter saida, TextWriter erro)
    {
        if (!resultado.Ok)
        {
            await erro.WriteLineAsync(resultado.Frase);
            return 1;
        }

        await saida.WriteLineAsync($"Pronto. Entrada: {Dominio.Acesso.Usuario.NormalizarEmail(email)}");
        await saida.WriteLineAsync($"Senha provisória (aparece só agora, vence em 72 h): {resultado.SegredoParaMostrarUmaVez}");
        await saida.WriteLineAsync("Na primeira entrada a pessoa troca a senha e cadastra o aplicativo autenticador (obrigatório).");
        return 0;
    }
}
