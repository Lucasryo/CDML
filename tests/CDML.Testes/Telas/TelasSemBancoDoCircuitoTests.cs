using System.Reflection;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Aplicacao.Treinamento;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Cobranca;
using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Recepcao;
using CDML.Infraestrutura.Treinamento;
using CDML.Integracoes;
using CDML.Web;
using CDML.Web.Entrada;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v98-2 (decisão de arquitetura do Chefe, 30/11/2026, depois do robô do sistema de verdade): NENHUMA tela injeta um serviço que chegue
/// ao banco sem passar pelo <see cref="PorOperacao"/>. O serviço registrado no escopo do CIRCUITO usa o DbContext do circuito: duas
/// leituras juntas disputam o mesmo DbContext ("The reader is closed", "second operation") e ele morre com o circuito no meio da leitura
/// (ObjectDisposedException). Este guarda lê os @inject de todas as telas, resolve cada tipo no registro de verdade (o do Program.cs) e
/// segue as dependências: chegar ao BancoCdml (ou ao IDadosDoFinanceiro) sem um PorOperacao no caminho reprova.
/// </summary>
public class TelasSemBancoDoCircuitoTests
{
    private static readonly Type[] TiposDoBanco = [typeof(BancoCdml), typeof(IDadosDoFinanceiro), typeof(DbContext)];

    private static IServiceCollection? _colecao;

    private static IServiceProvider Registro()
    {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ApplicationName = typeof(RegistroDasTelas).Assembly.GetName().Name });
        b.Configuration["ConnectionStrings:Clinica"] = "Host=localhost;Database=cdml_guarda_sem_conexao";
        b.Configuration["Acesso:PastaDasChaves"] = Path.GetTempPath();
        b.Configuration["Cobranca:TarefaLigada"] = "false";
        b.Configuration["Financeiro:TarefasLigadas"] = "false";
        b.Services.AddInfraestrutura(b.Configuration);
        b.Services.AddIntegracoes(b.Configuration);
        b.Services.AddSingleton(new CDML.Aplicacao.Email.EnderecoPublicoDoSistema(null));
        b.Services.AddAcesso(b.Configuration, b.Environment);
        b.Services.AddFinanceiro();
        b.Services.AddFaturamento();
        b.Services.AddRecepcao();
        b.Services.AddConsultorio();
        b.Services.AddDicom();
        b.Services.AddAnalise();
        b.Services.AddRecursos(b.Environment.EnvironmentName);
        b.Services.AddCobranca();
        b.Services.AddCobrancaNaInfraestrutura(b.Configuration);
        b.Services.AddWhatsAppNaInfraestrutura(b.Configuration);
        b.Services.AddPedidosDoPortalNaInfraestrutura(b.Configuration);
        b.Services.AddTreinamento();
        b.Services.AddTreinamentoNaInfraestrutura(b.Configuration);
        b.Services.AddTelas();
        _colecao = b.Services;
        return b.Build().Services.CreateScope().ServiceProvider;
    }

    /// <summary>
    /// Os tipos que as telas injetam (o nome, como está no código), por arquivo: o @inject dos .razor e o [Inject] dos .razor e dos .cs
    /// (as bases de página e o @code). As peças da prévia ficam de fora (os falsos dela não têm banco).
    /// </summary>
    private static IEnumerable<(string Arquivo, string Tipo)> InjetadosNasTelas()
    {
        var raiz = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/CDML.Web"));
        var razor = Directory.EnumerateFiles(raiz, "*.razor", SearchOption.AllDirectories).ToDictionary(a => a, File.ReadAllText);
        foreach (var arquivo in razor.Keys.Concat(Directory.EnumerateFiles(raiz, "*.cs", SearchOption.AllDirectories)))
        {
            if (arquivo.Contains($"{Path.DirectorySeparatorChar}Previa{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || arquivo.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            var texto = razor.TryGetValue(arquivo, out var t) ? t : File.ReadAllText(arquivo);
            var relativo = Path.GetRelativePath(raiz, arquivo);
            if (SemCircuito(relativo, texto)) continue;
            // A base de página (.cs) que só as páginas sem circuito herdam fica de fora com elas.
            if (arquivo.EndsWith(".cs", StringComparison.Ordinal) && Regex.Match(texto, @"\bclass\s+(\w+)") is { Success: true } classe)
            {
                var herdeiras = razor.Where(r => Regex.IsMatch(r.Value, $@"^@inherits\s+([\w.]+\.)?{classe.Groups[1].Value}\s*$", RegexOptions.Multiline)).ToList();
                if (herdeiras.Count > 0 && herdeiras.TrueForAll(r => SemCircuito(Path.GetRelativePath(raiz, r.Key), r.Value))) continue;
            }

            foreach (var tipo in Injetados(texto)) yield return (relativo, tipo);
        }
    }

    /// <summary>Os nomes dos tipos injetados num arquivo: @inject e [Inject] (propriedade).</summary>
    internal static IEnumerable<string> Injetados(string texto) =>
        Regex.Matches(texto, @"^@inject\s+([\w.<>,\s]+?)\s+\w+\s*$", RegexOptions.Multiline).Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(texto, @"\[Inject\]\s*(?:(?:public|protected|private|internal|required)\s+)*([\w.<>,\s]+?)\??\s+\w+\s*\{", RegexOptions.Multiline)
                .Select(m => m.Groups[1].Value))
            .Select(n => Regex.Replace(n, @"\s+", string.Empty));

    /// <summary>
    /// A página de servidor, sem circuito (<see cref="ModoDasTelasDeEntrada"/>): as de /entrar e as do portal do paciente, e as peças
    /// do portal sem rota. Cada uma vive uma requisição HTTP só: o banco dela fecha com a resposta, sem leitura em paralelo.
    /// </summary>
    internal static bool SemCircuito(string relativo, string texto)
    {
        var rotas = Regex.Matches(texto, @"^@page\s+""([^""]+)""", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();
        if (rotas.Count == 0) return relativo.StartsWith($"Portal{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
        return rotas.TrueForAll(r => ModoDasTelasDeEntrada.EhTelaDeEntrada(new Microsoft.AspNetCore.Http.PathString(r)));
    }

    /// <summary>Todos os tipos carregados (do sistema e do .NET), pelo nome simples e pelo completo. Lido depois do registro.</summary>
    private static readonly Lazy<ILookup<string, Type>> Tipos = new(() =>
    {
        Registro();
        return AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic)
            .SelectMany(a =>
            {
                try { return a.GetExportedTypes(); }
                catch (Exception e) when (e is ReflectionTypeLoadException or NotSupportedException or FileNotFoundException) { return []; }
            })
            .Where(t => !t.IsNested || t.IsNestedPublic)
            .SelectMany(t => new[] { (t.Name, t), (t.FullName ?? t.Name, t) })
            .ToLookup(x => x.Item1, x => x.t);
    });

    /// <summary>O tipo pelo nome do código ("IContasAPagar", "CDML.Web.Dialogos", "ILogger&lt;Agenda&gt;", "Func&lt;IX&gt;"); nulo se não achou.</summary>
    internal static Type? Achar(string nome)
    {
        var generico = Regex.Match(nome, @"^([\w.]+)<(.+)>$");
        if (generico.Success)
        {
            var argumentos = DividirArgumentos(generico.Groups[2].Value).Select(Achar).ToList();
            var aberto = Achar($"{generico.Groups[1].Value}`{argumentos.Count}");
            if (aberto is null || argumentos.Any(x => x is null)) return null;
            // Um argumento que é tela (ILogger<Agenda>) não importa ao guarda: vale o genérico aberto.
            try { return aberto.MakeGenericType([.. argumentos!]); }
            catch (ArgumentException) { return aberto; }
        }

        var candidatos = Tipos.Value[nome].Distinct().ToList();
        // Nome simples repetido em dois lugares: o do sistema (CDML) vem antes.
        return candidatos.Find(t => t.Namespace?.StartsWith("CDML", StringComparison.Ordinal) == true) ?? candidatos.FirstOrDefault();
    }

    private static List<string> DividirArgumentos(string lista)
    {
        var partes = new List<string>();
        var nivel = 0;
        var inicio = 0;
        for (var i = 0; i < lista.Length; i++)
        {
            if (lista[i] == '<') nivel++;
            else if (lista[i] == '>') nivel--;
            else if (lista[i] == ',' && nivel == 0)
            {
                partes.Add(lista[inicio..i]);
                inicio = i + 1;
            }
        }

        partes.Add(lista[inicio..]);
        return partes;
    }

    /// <summary>Até onde o guarda segue as dependências. Mais fundo que isso, reprova (nunca passa calado).</summary>
    private const int ProfundidadeMaxima = 12;

    /// <summary>
    /// Quem recebe a fábrica de escopos ou o provedor e resolve sozinho, conferido à mão (o guarda não vê o que ele resolve).
    /// </summary>
    private static readonly Dictionary<Type, string> ConferidosAMao = new()
    {
        [typeof(EscopoDeOperacao)] = "é o próprio mecanismo: abre o escopo de UMA operação, com quem está na tela",
        [typeof(CDML.Web.Moldura.LeituraDaMoldura)] = "abre o escopo pelo EscopoDeOperacao, numa vaga, e lê uma coisa depois da outra",
        [typeof(CacheDeAcessos)] = "único no processo: cada leitura das permissões abre e fecha o próprio escopo",
        [typeof(CDML.Web.Design.ClinicaDaFolha)] = "só resolve o IDocumentosNaTela, contrato de tela pelo PorOperacao",
        [typeof(CDML.Web.Design.AssinaturasDaFolha)] = "só resolve o IAssinaturaDoProfissional, registrado pelo PorOperacao (v107)",
    };

    /// <summary>
    /// O caminho até o banco que não passa por um PorOperacao, ou nulo. Uma instância que é DispatchProxy (o PorOperacao) para a busca:
    /// dali em diante cada chamada tem o próprio escopo. Func&lt;T&gt;, Lazy&lt;T&gt; e IEnumerable&lt;T&gt; seguem para o T; quem pede a
    /// fábrica de escopos ou o provedor, fora dos <see cref="ConferidosAMao"/>, reprova.
    /// </summary>
    internal static string? CaminhoAteOBanco(IServiceProvider s, Type tipo, HashSet<Type> vistos, int profundidade = 0, int limite = ProfundidadeMaxima)
    {
        if (TiposDoBanco.Any(b => b.IsAssignableFrom(tipo))) return tipo.Name;
        if (tipo.IsGenericType && tipo.GetGenericTypeDefinition() is var aberto
            && (aberto == typeof(Func<>) || aberto == typeof(Lazy<>) || aberto == typeof(IEnumerable<>)))
        {
            return CaminhoAteOBanco(s, tipo.GetGenericArguments()[0], vistos, profundidade, limite) is { } dentro ? $"{aberto.Name.Split('`')[0]}<{dentro}>" : null;
        }

        if (!vistos.Add(tipo) || tipo.Namespace?.StartsWith("CDML", StringComparison.Ordinal) != true) return null;
        if (profundidade > limite) return $"{tipo.Name} (mais fundo que {limite} níveis: o guarda não seguiu; aumente a ProfundidadeMaxima)";
        object? instancia;
        try { instancia = s.GetService(tipo); }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException) { instancia = null; }
        if (instancia is DispatchProxy) return null;
        // Sem instância (o construtor precisa do que o teste não tem), vale o tipo registrado.
        var registrado = _colecao?.LastOrDefault(d => d.ServiceType == tipo)?.ImplementationType;
        var concreto = instancia?.GetType() ?? registrado ?? (tipo.IsClass && !tipo.IsAbstract ? tipo : null);
        if (concreto is null) return null;
        var construtor = concreto.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        foreach (var p in construtor?.GetParameters() ?? [])
        {
            if ((p.ParameterType == typeof(IServiceScopeFactory) || p.ParameterType == typeof(IServiceProvider)) && !ConferidosAMao.ContainsKey(concreto))
                return $"{concreto.Name} → {p.ParameterType.Name} (resolve sozinho: o guarda não vê o quê; confira e ponha em ConferidosAMao)";
            if (CaminhoAteOBanco(s, p.ParameterType, vistos, profundidade + 1, limite) is { } resto) return $"{concreto.Name} → {resto}";
        }

        return null;
    }

    /// <summary>O que o guarda acusa numa lista de injeções: o tipo que ele não achou e o que chega ao banco sem PorOperacao.</summary>
    internal static List<string> Conferir(IServiceProvider s, IEnumerable<(string Arquivo, string Tipo)> injetados)
    {
        var soltos = new List<string>();
        foreach (var grupo in injetados.GroupBy(x => x.Tipo))
        {
            var onde = string.Join(", ", grupo.Select(g => Path.GetFileNameWithoutExtension(g.Arquivo)).Distinct().Take(4));
            if (Achar(grupo.Key) is not { } tipo) soltos.Add($"{grupo.Key} ({onde}): tipo injetado que o guarda não achou");
            else if (CaminhoAteOBanco(s, tipo, []) is { } caminho) soltos.Add($"{grupo.Key} ({onde}): {caminho}");
        }

        return soltos;
    }

    [Fact]
    public void Nenhuma_tela_injeta_servico_que_chega_ao_banco_do_circuito()
    {
        var injetados = InjetadosNasTelas().ToList();
        injetados.Should().Contain(i => i.Tipo == "IKitsNaTela", "o guarda lê também o [Inject] (o Atendimento recebe os kits assim)");
        string.Join("\n", Conferir(Registro(), injetados)).Should().BeEmpty(
            "a tela fala com o banco só pelo PorOperacao (um escopo e um DbContext por chamada, na vaga do circuito)");
    }

    /// <summary>Ajustes da Qualidade sobre o 35a49923: o tipo que o guarda não acha reprova; [Inject], Func, Lazy, a fábrica de escopos e o fundo demais também.</summary>
    [Fact]
    public void O_guarda_reprova_o_que_nao_acha_e_segue_Inject_Func_Lazy_e_a_fabrica_de_escopos()
    {
        var s = Registro();
        Conferir(s, [("Telas/Exemplo.razor", "ITipoQueNaoExiste")]).Should().ContainSingle()
            .Which.Should().Contain("tipo injetado que o guarda não achou");
        Conferir(s, [("Telas/Exemplo.razor", "NavigationManager"), ("Telas/Exemplo.razor", "ILogger<Agenda>")]).Should().BeEmpty("tipos do .NET são achados");

        Injetados("@inject IContasAPagar Contas\n[Inject] private ServicoDaAgenda Agenda { get; set; } = default!;\n[Inject] protected ILogger<X> Log { get; set; }")
            .Should().Equal("IContasAPagar", "ServicoDaAgenda", "ILogger<X>");

        CaminhoAteOBanco(s, typeof(Func<CDML.Aplicacao.Recepcao.ServicoDaAgenda>), []).Should().StartWith("Func<");
        CaminhoAteOBanco(s, typeof(Lazy<CDML.Aplicacao.Recepcao.ServicoDaAgenda>), []).Should().StartWith("Lazy<");
        CaminhoAteOBanco(s, typeof(ServicoQueAbreEscopo), []).Should().Contain("IServiceScopeFactory");
        CaminhoAteOBanco(s, typeof(EscopoDeOperacao), []).Should().BeNull("o mecanismo foi conferido à mão");
        CaminhoAteOBanco(s, typeof(ServicoPorFora), [], limite: 0).Should().Contain("mais fundo que 0 níveis");
    }

    /// <summary>Só para a prova: um serviço que abre o próprio escopo e resolve sozinho.</summary>
    public sealed class ServicoQueAbreEscopo(IServiceScopeFactory fabrica)
    {
        public IServiceScopeFactory Fabrica { get; } = fabrica;
    }

    /// <summary>Só para a prova: o banco a dois níveis.</summary>
    public sealed class ServicoPorFora(CDML.Aplicacao.Recepcao.ServicoDaAgenda agenda)
    {
        public CDML.Aplicacao.Recepcao.ServicoDaAgenda Agenda { get; } = agenda;
    }

    /// <summary>A prova do contrário: um serviço de aplicação registrado direto no escopo é acusado; pelo PorOperacao, não.</summary>
    [Fact]
    public void O_guarda_acusa_o_servico_direto_e_aceita_o_que_passa_pelo_PorOperacao()
    {
        var s = Registro();
        CaminhoAteOBanco(s, typeof(CDML.Aplicacao.Recepcao.ServicoDaAgenda), []).Should().NotBeNull("o serviço de aplicação direto chega ao IDadosDoFinanceiro");
        CaminhoAteOBanco(s, typeof(CDML.Web.Contratos.IMarcacaoNaTela), []).Should().BeNull("o contrato de tela passa pelo PorOperacao");
        CaminhoAteOBanco(s, typeof(CDML.Aplicacao.Consultorio.Dicom.IServicoDeExamesDicom), []).Should().BeNull("o serviço que a tela injeta vem pelo PorOperacao");
    }

    private static string Caminho(string barras) => barras.Replace('/', Path.DirectorySeparatorChar);

    /// <summary>Só a página de servidor (sem circuito) fica de fora; a tela interativa, mesmo na pasta da entrada, é conferida.</summary>
    [Fact]
    public void So_a_pagina_sem_circuito_fica_de_fora()
    {
        SemCircuito(Caminho("Entrada/Paginas/Codigo.razor"), "@page \"/entrar/codigo\"").Should().BeTrue();
        SemCircuito(Caminho("Portal/Paginas/ConsultasNoPortal.razor"), "@page \"/portal/consultas\"").Should().BeTrue();
        SemCircuito(Caminho("Portal/PixDoPortal.razor"), "<p></p>").Should().BeTrue();
        SemCircuito(Caminho("Entrada/Paginas/Acessos.razor"), "@page \"/acessos\"").Should().BeFalse("/acessos é interativa");
        SemCircuito(Caminho("Telas/Recepcao/PedidosDoPortal.razor"), "@page \"/recepcao/pedidos-do-portal\"").Should().BeFalse();
        SemCircuito(Caminho("Telas/Recepcao/ChamadaDosPedidosDoPortal.razor"), "<p></p>").Should().BeFalse("peça sem rota fora do portal vai num circuito");
    }

    /// <summary>
    /// Dentro de uma operação (outro serviço o recebe no construtor), o serviço vem direto, no mesmo banco: a gravação do guia do
    /// profissional com os valores continua numa transação só. Fora dela (a tela), vem o PorOperacao.
    /// </summary>
    [Fact]
    public void Dentro_de_uma_operacao_o_servico_vem_direto_e_na_tela_vem_o_PorOperacao()
    {
        var raiz = Registro();
        using var naTela = raiz.CreateScope();
        naTela.ServiceProvider.GetRequiredService<CDML.Aplicacao.Cadastros.Profissionais.IGravacaoDosValoresDoProfissional>().Should().BeAssignableTo<DispatchProxy>();
        // O escopo que o PorOperacao abre vem marcado antes de resolver a ligação.
        using var operacao = raiz.CreateScope();
        operacao.ServiceProvider.GetRequiredService<DentroDeUmaOperacao>().Sim = true;
        operacao.ServiceProvider.GetRequiredService<CDML.Aplicacao.Cadastros.Profissionais.IGravacaoDosValoresDoProfissional>()
            .Should().BeOfType<CDML.Aplicacao.Financeiro.Particular.GravacaoDosValoresDoProfissional>();
    }
}
