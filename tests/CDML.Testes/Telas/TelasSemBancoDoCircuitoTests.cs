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

    /// <summary>Os tipos que as telas injetam (o nome, como está no @inject), por arquivo.</summary>
    private static IEnumerable<(string Arquivo, string Tipo)> InjetadosNasTelas()
    {
        var raiz = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/CDML.Web"));
        foreach (var arquivo in Directory.EnumerateFiles(raiz, "*.razor", SearchOption.AllDirectories))
        {
            if (arquivo.Contains($"{Path.DirectorySeparatorChar}Previa{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            var texto = File.ReadAllText(arquivo);
            if (SemCircuito(Path.GetRelativePath(raiz, arquivo), texto)) continue;
            foreach (Match m in Regex.Matches(texto, @"^@inject\s+([\w.<>]+)\s+\w+", RegexOptions.Multiline))
                yield return (Path.GetRelativePath(raiz, arquivo), m.Groups[1].Value);
        }
    }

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

    private static readonly Assembly[] Assemblies =
        [typeof(RegistroDasTelas).Assembly, typeof(IDadosDoFinanceiro).Assembly, typeof(BancoCdml).Assembly, typeof(CDML.Dominio.Financeiro.Autor).Assembly];

    private static Type? Achar(string nome)
    {
        var simples = nome.Contains('.') ? nome[(nome.LastIndexOf('.') + 1)..] : nome;
        return Assemblies.SelectMany(a => a.GetTypes()).FirstOrDefault(t => t.FullName == nome || (t.Name == simples && (t.IsInterface || t.IsClass)));
    }

    /// <summary>
    /// O caminho até o banco que não passa por um PorOperacao, ou nulo. Uma instância que é DispatchProxy (o PorOperacao) para a busca:
    /// dali em diante cada chamada tem o próprio escopo.
    /// </summary>
    internal static string? CaminhoAteOBanco(IServiceProvider s, Type tipo, HashSet<Type> vistos, int profundidade = 0)
    {
        if (TiposDoBanco.Any(b => b.IsAssignableFrom(tipo))) return tipo.Name;
        if (profundidade > 6 || !vistos.Add(tipo) || tipo.Namespace?.StartsWith("CDML", StringComparison.Ordinal) != true) return null;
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
            if (CaminhoAteOBanco(s, p.ParameterType, vistos, profundidade + 1) is { } resto) return $"{concreto.Name} → {resto}";
        }

        return null;
    }

    [Fact]
    public void Nenhuma_tela_injeta_servico_que_chega_ao_banco_do_circuito()
    {
        var s = Registro();
        var soltos = new List<string>();
        foreach (var grupo in InjetadosNasTelas().GroupBy(x => x.Tipo))
        {
            if (Achar(grupo.Key) is not { } tipo) continue;
            if (CaminhoAteOBanco(s, tipo, []) is { } caminho)
                soltos.Add($"{grupo.Key} ({string.Join(", ", grupo.Select(g => Path.GetFileNameWithoutExtension(g.Arquivo)).Distinct().Take(4))}): {caminho}");
        }

        string.Join("\n", soltos).Should().BeEmpty("a tela fala com o banco só pelo PorOperacao (um escopo e um DbContext por chamada, na vaga do circuito)");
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
