using CDML.Aplicacao.Recursos;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Infraestrutura;
using CDML.Integracoes;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Web.Implantacao;

/// <summary>
/// Comandos de linha para o teste de uso com dados fictícios (pedido do dono, 19/11/2026), rodados NA MÁQUINA, nunca pela internet:
/// <code>
/// dotnet CDML.Web.dll semear-ficticio --confirmar FICTICIO [--forcar]
/// dotnet CDML.Web.dll criar-usuarios-de-teste --confirmar FICTICIO --saida /caminho/usuarios-de-teste.txt
/// </code>
/// O primeiro enche a base pelos serviços de verdade (docs/implantacao.md, "Dados fictícios para teste"); o segundo cria os 4
/// usuários dos robôs de uso (recepção, financeiro, consultório e gerente), agindo como o Master DE PROPÓSITO, com trilha, e
/// grava os e-mails e as senhas provisórias SÓ no arquivo de --saida (permissão 0600), nunca na tela nem no log. Depois do teste,
/// o banco volta pelo backup: nada disto é para ficar na clínica.
/// </summary>
public static class ComandosDoSemeador
{
    public static readonly (string Email, string Nome, PerfilDoBot Perfil)[] Bots =
    [
        ("bot.recepcao@exemplo.invalid", "Robô Recepção (teste)", PerfilDoBot.Recepcao),
        ("bot.financeiro@exemplo.invalid", "Robô Financeiro (teste)", PerfilDoBot.Financeiro),
        ("bot.consultorio@exemplo.invalid", "Robô Consultório (teste)", PerfilDoBot.Profissional),
        ("bot.gerente@exemplo.invalid", "Robô Gerente (teste)", PerfilDoBot.Gerente),
    ];

    public enum PerfilDoBot
    {
        Recepcao,
        Financeiro,
        Profissional,
        Gerente,
    }

    /// <summary>Verdadeiro se os argumentos eram um comando do semeador (rodou e a aplicação deve sair sem subir o servidor).</summary>
    public static async Task<bool> ExecutarComandoDoSemeadorAsync(this WebApplication app, string[] args)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0] is not ("semear-ficticio" or "criar-usuarios-de-teste" or "semear-clinico"))
        {
            return false;
        }

        try
        {
            Environment.ExitCode = args[0] switch
            {
                "semear-ficticio" => await SemearAsync(app.Configuration, args[1..], Console.Out, Console.Error),
                "semear-clinico" => await SemearClinicoAsync(app.Configuration, args[1..], Console.Out, Console.Error),
                _ => await CriarUsuariosAsync(app.Configuration, app.Services, args[1..], Console.Out, Console.Error),
            };
        }
        catch (Exception e) when (e is System.Data.Common.DbException or InvalidOperationException)
        {
            await Console.Error.WriteLineAsync("O banco não respondeu ou ainda não foi migrado. Confira ConnectionStrings__Clinica e aplique a migração antes. Detalhe: " + e.Message);
            Environment.ExitCode = 1;
        }

        return true;
    }

    private static string? Opcao(string[] args, string nome)
    {
        var i = Array.IndexOf(args, nome);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>
    /// O contêiner do semeador: os mesmos registros do Program.cs (infraestrutura, integrações e módulos), com três trocas — o relógio
    /// que anda pelos dias, o usuário "Semeador fictício" (pode tudo, como o Master) e o e-mail SEMPRE desligado (nada sai daqui).
    /// </summary>
    public static ServiceProvider Conteiner(IConfiguration configuracao, RelogioDoSemeador relogio, IUsuarioAtual? usuario = null)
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
        servicos.Replace(ServiceDescriptor.Singleton<IRelogio>(relogio));
        servicos.Replace(ServiceDescriptor.Singleton(usuario ?? new UsuarioDoSemeador()));
        servicos.Replace(ServiceDescriptor.Singleton<IEnvioDeEmail>(new EmailDoSemeador()));
        servicos.TryAddSingleton<IHashDeSenha>(new CDML.Infraestrutura.Identidade.HashDeSenhaPbkdf2());
        return servicos.BuildServiceProvider();
    }

    public static Task<int> SemearAsync(IConfiguration configuracao, string[] args, TextWriter saida, TextWriter erro) => SemearAsync(configuracao, args, saida, erro, null);

    /// <param name="agora">v117 (lição 95): o "agora" da semente; nulo = o relógio de verdade. Os testes de contagem fixam o dia, para o número não mudar com o mês.</param>
    public static async Task<int> SemearAsync(IConfiguration configuracao, string[] args, TextWriter saida, TextWriter erro, DateTimeOffset? agora)
    {
        if (Opcao(args, "--confirmar") != SemeadorFicticio.PalavraDeConfirmacao)
        {
            await erro.WriteLineAsync($"Recusado: este comando enche a base com dados FICTÍCIOS. Para rodar, confirme com --confirmar {SemeadorFicticio.PalavraDeConfirmacao} (e tenha o backup do banco antes).");
            return 2;
        }

        var relogio = new RelogioDoSemeador(agora ?? DateTimeOffset.UtcNow);
        await using var provedor = Conteiner(configuracao, relogio);
        await using var escopo = provedor.CreateAsyncScope();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        var forcar = args.Contains("--forcar");
        if (!forcar && await SemeadorFicticio.JaSemeadoAsync(dados))
        {
            await erro.WriteLineAsync("Recusado: esta base já recebeu os dados fictícios. Para rodar de novo, use --forcar.");
            return 3;
        }

        var pacientes = await SemeadorFicticio.PacientesAtivosAsync(dados);
        if (!forcar && pacientes > 10)
        {
            await erro.WriteLineAsync($"Recusado: a base já tem {pacientes} pacientes. Se é mesmo para encher esta base com dados fictícios, use --forcar (e restaure o backup depois).");
            return 3;
        }

        await saida.WriteLineAsync("Semeando dados fictícios pelos serviços de verdade (nada é enviado para fora)…");
        var resumo = await new SemeadorFicticio(escopo.ServiceProvider, relogio, saida).SemearAsync();
        await saida.WriteLineAsync("Pronto. " + resumo);
        return 0;
    }

    /// <summary>
    /// O histórico clínico fictício numa base já semeada (teste de uso de 24/11/2026): consultas passadas atendidas pelo serviço do
    /// consultório, como o profissional do horário. Uma vez por base, salvo --forcar.
    /// </summary>
    public static async Task<int> SemearClinicoAsync(IConfiguration configuracao, string[] args, TextWriter saida, TextWriter erro)
    {
        if (Opcao(args, "--confirmar") != SemeadorFicticio.PalavraDeConfirmacao)
        {
            await erro.WriteLineAsync($"Recusado: este comando cria histórico clínico FICTÍCIO. Para rodar, confirme com --confirmar {SemeadorFicticio.PalavraDeConfirmacao} (e tenha o backup do banco antes).");
            return 2;
        }

        var relogio = new RelogioDoSemeador(DateTimeOffset.UtcNow);
        var usuario = new UsuarioTrocavel();
        await using var provedor = Conteiner(configuracao, relogio, usuario);
        await using var escopo = provedor.CreateAsyncScope();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        if (!args.Contains("--forcar") && await SemeadorClinico.JaSemeadoAsync(dados))
        {
            await erro.WriteLineAsync("Recusado: esta base já recebeu o histórico clínico fictício. Para rodar de novo, use --forcar.");
            return 3;
        }

        await saida.WriteLineAsync("Criando o histórico clínico fictício pelo serviço do consultório (nada é enviado para fora)…");
        var resumo = await new SemeadorClinico(escopo.ServiceProvider, relogio, usuario, saida).SemearAsync();
        await saida.WriteLineAsync("Pronto. " + resumo);
        return 0;
    }

    public static async Task<int> CriarUsuariosAsync(IConfiguration configuracao, IServiceProvider servicosDoApp, string[] args, TextWriter saida, TextWriter erro)
    {
        if (Opcao(args, "--confirmar") != SemeadorFicticio.PalavraDeConfirmacao)
        {
            await erro.WriteLineAsync($"Recusado: este comando cria os 4 usuários de TESTE. Para rodar, confirme com --confirmar {SemeadorFicticio.PalavraDeConfirmacao}.");
            return 2;
        }

        var arquivo = Opcao(args, "--saida");
        if (string.IsNullOrWhiteSpace(arquivo))
        {
            await erro.WriteLineAsync("Diga onde gravar os acessos: --saida /caminho/usuarios-de-teste.txt (o arquivo fica só com permissão do dono, 0600). As senhas nunca saem na tela.");
            return 2;
        }

        if (File.Exists(arquivo))
        {
            await erro.WriteLineAsync("Recusado: o arquivo de --saida já existe. Escolha outro caminho (as senhas antigas não são sobrescritas).");
            return 2;
        }

        var relogio = new RelogioDoSemeador(DateTimeOffset.UtcNow);
        await using var provedor = Conteiner(configuracao, relogio);
        await using var escopo = provedor.CreateAsyncScope();
        await using var escopoDoApp = servicosDoApp.CreateAsyncScope();
        // De propósito: os usuários de teste são criados "como o Master" (o semeador pode tudo), e a trilha do acesso registra cada um.
        var usuarios = ActivatorUtilities.CreateInstance<ServicoDeUsuarios>(escopoDoApp.ServiceProvider, new UsuarioDoSemeador(), (IRelogio)relogio);
        var perfis = await usuarios.PerfisAsync();
        var existentes = (await usuarios.ListarAsync()).Select(u => u.Email.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        if (Bots.FirstOrDefault(b => existentes.Contains(b.Email)) is { Email: not null } repetido)
        {
            await erro.WriteLineAsync($"Recusado: o usuário {repetido.Email} já existe. Nada foi criado.");
            return 3;
        }

        Guid PerfilDe(PerfilDoBot p) => p switch
        {
            PerfilDoBot.Recepcao => perfis.First(x => x.Partida == CDML.Dominio.Acesso.PerfilDePartida.Recepcao && !x.TodasAsPermissoes).Id,
            PerfilDoBot.Financeiro => perfis.First(x => x.Partida == CDML.Dominio.Acesso.PerfilDePartida.Financeiro && !x.TodasAsPermissoes).Id,
            PerfilDoBot.Profissional => perfis.First(x => x.Partida == CDML.Dominio.Acesso.PerfilDePartida.Profissional && !x.TodasAsPermissoes).Id,
            _ => perfis.First(x => x.Partida == CDML.Dominio.Acesso.PerfilDePartida.Gerente && !x.TodasAsPermissoes).Id,
        };

        var linhas = new List<string> { "# Usuários de TESTE do CDML (dados fictícios). Apague este arquivo e restaure o backup do banco depois do teste." };
        foreach (var (email, nome, perfil) in Bots)
        {
            var r = await usuarios.CriarAsync(nome, email, PerfilDe(perfil));
            if (!r.Ok)
            {
                await erro.WriteLineAsync($"Recusado ao criar {email}: {r.Frase}");
                return 1;
            }

            linhas.Add($"{email}\t{r.SegredoParaMostrarUmaVez}");
        }

        // O robô do consultório fica ligado ao primeiro profissional fictício do semeador (a ligação é do Master: o semeador age como ele).
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        var profissional = (await dados.ListarAsync(dados.Ler<CDML.Dominio.Faturamento.ProfissionalDaClinica>()
            .Where(p => p.Nome == SemeadorFicticio.NomeDoPrimeiroProfissional).Select(p => p.Id))).FirstOrDefault();
        var robo = (await usuarios.ListarAsync()).First(u => u.Email == Bots[2].Email).Id;
        var ligacao = profissional == Guid.Empty
            ? "o profissional fictício não existe: rode antes o semear-ficticio"
            : (await escopo.ServiceProvider.GetRequiredService<IServicoDaAgenda>().DefinirGradeAsync(
                new DadosDaGrade(profissional, 30, SemeadorFicticio.Turnos, SemeadorFicticio.ProcedimentoDaConsulta, robo))) is { Sucesso: true }
                ? $"ligado a {SemeadorFicticio.NomeDoPrimeiroProfissional}"
                : "a ligação ao profissional foi recusada pela regra";

        File.WriteAllLines(arquivo, linhas);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(arquivo, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        await saida.WriteLineAsync($"Criados os {Bots.Length} usuários de teste; os acessos estão em {arquivo} (0600). Robô do consultório: {ligacao}. " +
            "No primeiro acesso cada robô troca a senha e cadastra o aplicativo de código.");
        return 0;
    }

    /// <summary>O e-mail do semeador: nunca envia nada (a senha do portal, se for gerada, não sai daqui).</summary>
    private sealed class EmailDoSemeador : IEnvioDeEmail
    {
        public bool Configurado => false;

        public Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default) =>
            Task.FromResult(new RespostaDeEmail(DesfechoExterno.NaoConfigurado, null, "O semeador não envia e-mail."));
    }
}
