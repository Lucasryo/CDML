using System.Security.Cryptography;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Implantacao.Amplimed;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Persistencia;
using CDML.Integracoes;
using CDML.Integracoes.Email;
using CDML.Integracoes.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Web.Implantacao;

/// <summary>
/// A importação da base da Amplimed (dono, 23/11/2026), rodada NA MÁQUINA do servidor, com o OK do dono, nunca pela internet:
/// <code>
/// dotnet CDML.Web.dll importar-amplimed --tabelas /pasta/dos/sql --midia /pasta/dos/zips/extraidos (--ensaio | --confirmar AMPLIMED) --relatorio /caminho/relatorio.md [--forcar]
/// </code>
/// Tudo numa transação: o --ensaio desfaz no fim (o banco fica como estava e nenhum arquivo é guardado); o --confirmar grava. Rodar
/// de novo não duplica (OrigensImportadas). Recusa se o banco já tiver pacientes que não vieram da importação, salvo --forcar.
/// E-mail e WhatsApp ficam DESLIGADOS no contêiner da importação; nada de cobrança sai daqui. O relatório (permissão 0600) só leva
/// ids de lá e motivos. Como conferir e como desfazer: docs/implantacao.md, "Importar a base da Amplimed".
/// </summary>
public static class ComandosDaImportacao
{
    public const string Comando = "importar-amplimed";

    /// <summary>Verdadeiro se os argumentos eram este comando (rodou e a aplicação deve sair sem subir o servidor).</summary>
    public static async Task<bool> ExecutarComandoDaImportacaoAsync(this WebApplication app, string[] args)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0] != Comando)
        {
            return false;
        }

        Environment.ExitCode = await ImportarAsync(app.Configuration, args[1..], Console.Out, Console.Error).ConfigureAwait(false);
        return true;
    }

    private static string? Opcao(string[] args, string nome)
    {
        var i = Array.IndexOf(args, nome);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>O contêiner da importação: os mesmos registros do Program.cs, com o usuário "Importação Amplimed", e-mail e WhatsApp desligados.</summary>
    public static ServiceProvider Conteiner(IConfiguration configuracao, bool ensaio)
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSingleton(configuracao);
        servicos.AddInfraestrutura(configuracao);
        servicos.AddIntegracoes(configuracao);
        servicos.AddFinanceiro();
        servicos.AddFaturamento();
        servicos.AddRecepcao();
        servicos.AddConsultorio();
        servicos.AddAnalise();
        servicos.AddRecursos();
        servicos.Replace(ServiceDescriptor.Singleton<IUsuarioAtual>(new UsuarioDaImportacao()));
        servicos.Replace(ServiceDescriptor.Singleton<IEnvioDeEmail, EmailDesligado>());
        servicos.Replace(ServiceDescriptor.Singleton<IEnvioDeWhatsApp, WhatsAppDesligado>());
        if (ensaio)
        {
            servicos.Replace(ServiceDescriptor.Singleton<IArmazenamentoDeArquivos>(new ArmazenamentoDoEnsaio()));
        }

        servicos.AddScoped<ImportadorDaAmplimed>();
        return servicos.BuildServiceProvider();
    }

    public static async Task<int> ImportarAsync(IConfiguration configuracao, string[] args, TextWriter saida, TextWriter erro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        var ensaio = args.Contains("--ensaio");
        var confirmado = Opcao(args, "--confirmar") == ImportadorDaAmplimed.PalavraDeConfirmacao;
        if (ensaio == confirmado)
        {
            await erro.WriteLineAsync($"Escolha um modo: --ensaio (faz tudo e desfaz no fim) OU --confirmar {ImportadorDaAmplimed.PalavraDeConfirmacao} (grava). " +
                "Antes de gravar, tenha o backup do banco.").ConfigureAwait(false);
            return 2;
        }

        var tabelas = Opcao(args, "--tabelas");
        var midia = Opcao(args, "--midia");
        var relatorio = Opcao(args, "--relatorio");
        if (string.IsNullOrWhiteSpace(tabelas) || !Directory.Exists(tabelas))
        {
            await erro.WriteLineAsync("Diga a pasta dos .sql da Amplimed: --tabelas /caminho (a pasta precisa existir).").ConfigureAwait(false);
            return 2;
        }

        if (midia is not null && !Directory.Exists(midia))
        {
            await erro.WriteLineAsync("A pasta de --midia não existe (é a pasta com amplimedfilespron/ e amplimedfotospac/ extraídos).").ConfigureAwait(false);
            return 2;
        }

        if (string.IsNullOrWhiteSpace(relatorio))
        {
            await erro.WriteLineAsync("Diga onde gravar o relatório: --relatorio /caminho/relatorio.md (fica só com permissão do dono, 0600).").ConfigureAwait(false);
            return 2;
        }

        var lidas = LeitorDoDump.LerPasta(tabelas);
        if (!lidas.TryGetValue("pacientes", out var p) || p.Linhas.Count == 0)
        {
            await erro.WriteLineAsync("Recusado: a pasta de --tabelas não tem a tabela pacientes (pacientes.sql) com linhas.").ConfigureAwait(false);
            return 2;
        }

        await using var provedor = Conteiner(configuracao, ensaio);
        await using var escopo = provedor.CreateAsyncScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        try
        {
            var fora = await ImportadorDaAmplimed.PacientesForaDaImportacaoAsync(dados, ct).ConfigureAwait(false);
            if (fora > 0 && !args.Contains("--forcar"))
            {
                await erro.WriteLineAsync($"Recusado: o banco já tem {fora} paciente(s) que não vieram da importação. Para importar mesmo assim, use --forcar " +
                    "(os CPFs iguais se ligam ao cadastro que já existe).").ConfigureAwait(false);
                return 3;
            }

            await saida.WriteLineAsync($"Importando da Amplimed{(ensaio ? " em ENSAIO (tudo será desfeito no fim)" : string.Empty)}: {lidas.Count} tabela(s) lida(s). " +
                "E-mail e WhatsApp desligados.").ConfigureAwait(false);
            RelatorioDaImportacao resultado;
            await using (var transacao = await banco.Database.BeginTransactionAsync(ct).ConfigureAwait(false))
            {
                var importador = escopo.ServiceProvider.GetRequiredService<ImportadorDaAmplimed>();
                resultado = await importador.ImportarAsync(lidas, midia, ensaio, () =>
                {
                    banco.ChangeTracker.Clear();
                    return Task.CompletedTask;
                }, ct).ConfigureAwait(false);
                if (ensaio)
                {
                    await transacao.RollbackAsync(ct).ConfigureAwait(false);
                }
                else
                {
                    await transacao.CommitAsync(ct).ConfigureAwait(false);
                }
            }

            await File.WriteAllTextAsync(relatorio, resultado.ParaTexto(), ct).ConfigureAwait(false);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(relatorio, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            await saida.WriteLineAsync($"{(ensaio ? "Ensaio pronto (nada gravado)" : "Importação gravada")}. {resultado.Resumo()}. " +
                $"Recusados {resultado.Recusas.Count}, ressalvas {resultado.Ressalvas.Count}. Relatório em {relatorio}.").ConfigureAwait(false);
            return 0;
        }
        catch (Exception e) when (e is DbUpdateException or System.Data.Common.DbException or InvalidOperationException)
        {
            // A mensagem do banco pode trazer valores da linha (dado pessoal): só o tipo e o código do erro.
            var codigo = (e as System.Data.Common.DbException ?? e.InnerException as System.Data.Common.DbException)?.SqlState;
            await erro.WriteLineAsync($"A importação parou e NADA foi gravado (a transação foi desfeita). Erro {e.GetType().Name}" +
                $"{(codigo is null ? string.Empty : $" (código {codigo})")}. Confira se o banco foi migrado e rode o --ensaio de novo.").ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>O armazenamento do ensaio: calcula o que guardaria (tamanho e impressão), mas não grava arquivo nenhum.</summary>
    public sealed class ArmazenamentoDoEnsaio : IArmazenamentoDeArquivos
    {
        public async Task<ArquivoGuardado> GuardarAsync(Stream conteudo, string nomeOriginal, string tipoDeConteudo, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(conteudo);
            // Em fluxo, um pedaço por vez: centenas de MB de imagens nunca ficam inteiros na memória.
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long tamanho = 0;
            int lidos;
            while ((lidos = await conteudo.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, lidos);
                tamanho += lidos;
            }

            var sha = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            return new ArquivoGuardado("ensaio-" + sha[..16], nomeOriginal, tipoDeConteudo, tamanho, sha);
        }

        public Task<Stream?> AbrirAsync(string chave, CancellationToken ct = default) => Task.FromResult<Stream?>(null);
    }
}
