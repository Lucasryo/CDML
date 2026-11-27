using System.Reflection;
using Bunit;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Web.Components.Layout;
using CDML.Web.Contratos;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Moldura;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// O que cada perfil vê, com as permissões de partida de verdade (as mesmas da preparação do acesso): o menu exato, o
/// Ctrl K, o sino e o Início. Tudo sai da permissão; nenhum teste aqui, nem o código, olha o NOME do perfil para decidir.
/// </summary>
public class AcessoPorPerfilTests : ContextoDasTelas
{
    private static readonly CatalogoDePermissoes Catalogo = new(CatalogoDePermissoes.AssembliesDoSistema()
        .Concat([typeof(PerfisDoSistema).Assembly, typeof(Perfil).Assembly, typeof(CDML.Web.RegistroDasTelas).Assembly]).Distinct());

    /// <summary>Quem entrou com o perfil: só as permissões de partida dele (o Master, todas).</summary>
    private sealed class PessoaDoPerfil(string perfil) : IUsuarioAtual
    {
        private readonly HashSet<string> _permissoes = perfil == Perfil.NomeMaster
            ? Catalogo.Codigos.ToHashSet(StringComparer.Ordinal)
            : PerfisDoSistema.PermissoesDePartida(PerfisDoSistema.DePartida.Single(p => p.Nome == perfil).Partida, Catalogo).ToHashSet(StringComparer.Ordinal);

        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa Fictícia";
        public bool Pode(string permissao) => _permissoes.Contains(permissao);
    }

    private static readonly string[] Faturamento = ["Painel do faturamento", "Guias", "Autorizações", "Auditoria e lotes", "Glosas e recursos"];
    private static readonly string[] Financeiro = ["Contas a receber", "Contas a pagar", "Contas recorrentes", "Conciliação", "Previsão de caixa", "Fluxo e resultado", "Repasses", "Estoque", "Notas fiscais", "Fechamento do mês", "DMED"];

    /// <summary>A Recepção com o Particular dentro (dono, 25/11/2026): o Caixa único e os Pacotes; a Régua de cobrança só para quem cobra.</summary>
    private const string Recepcao = " | Recepção: Recepção do dia, Agenda, Pacientes, Entradas e saídas, Pedidos do portal, Orçamentos, Pacotes, Recados e pendências, Pacientes para voltar, Conversas, Rodada do dia, Salas e painel, Mesa do dia";
    /// <summary>
    /// Rodada v84: "Exames de imagem" na Recepção só para quem é da Recepção E anexa (Master e Gerente; o perfil Recepção nasce sem
    /// anexar, e o Profissional, que anexa, não é da Recepção).
    /// </summary>
    private static readonly string RecepcaoQueAnexa = Recepcao.Replace("Recados e pendências, ", "Recados e pendências, Exames de imagem, ", StringComparison.Ordinal);
    private static readonly string RecepcaoComCobranca = RecepcaoQueAnexa + ", Régua de cobrança";
    private const string Consultorio = " | Consultório: Meu dia, Minha agenda, Procedimentos, Documentos, Exames de imagem, Conferir documento";

    /// <summary>A recepção confere o papel que chega (atestado, receita) pelo código, sem ver o prontuário.</summary>
    private const string ConferirNaRecepcao = " | Consultório: Conferir documento";

    /// <summary>A gestão lê quem abriu o prontuário (LGPD), sem ler o prontuário.</summary>
    private const string Gestao = " | Gestão: Auditoria, Quem leu o prontuário";
    private const string GestaoComAcessos = " | Gestão: Auditoria, Quem leu o prontuário, Usuários e acessos";

    /// <summary>Quem RECEBE recado (profissional, faturamento, financeiro, gerência) tem a porta "Recados" no Início; a recepção, não (ela tem Recados e pendências).</summary>
    private const string InicioComRecados = "Início: Início, Recados";

    /// <summary>Treinamento (21/11/2026): os vídeos para toda a equipe, no fim da sidebar; a conta da TV (Painel de chamada) não vê.</summary>
    private const string Treinamento = " | Treinamento: Treinamento";

    /// <summary>O menu de cada perfil, módulo a módulo. O profissional vê a própria agenda no módulo Consultório, nunca dentro da Recepção.</summary>
    public static TheoryData<string, string> Perfis() => new()
    {
        { "Master", InicioComRecados + RecepcaoComCobranca + Consultorio + " | Financeiro: " + string.Join(", ", Financeiro)
            + " | Faturamento: " + string.Join(", ", Faturamento) + " | Análise: Indicadores, Relatórios" + GestaoComAcessos
            + " | Configuração: Primeira configuração, Convênios e preços, Tabela do particular, Profissionais da clínica, Especialidades e exames, Cadastros, Recursos, Integrações, Importar planilhas, Exportar os dados" + Treinamento },
        // O Gerente configura o financeiro (15/11/2026): vê a Primeira configuração e as Integrações (só PIX, feriados e dados da clínica).
        { "Gerente", InicioComRecados + RecepcaoComCobranca + Consultorio + " | Financeiro: " + string.Join(", ", Financeiro)
            + " | Faturamento: " + string.Join(", ", Faturamento) + " | Análise: Indicadores, Relatórios" + Gestao
            + " | Configuração: Primeira configuração, Convênios e preços, Tabela do particular, Profissionais da clínica, Especialidades e exames, Cadastros, Integrações, Importar planilhas, Exportar os dados" + Treinamento },
        { "Financeiro", InicioComRecados + " | Recepção: Entradas e saídas, Pacotes, Régua de cobrança | Financeiro: " + string.Join(", ", Financeiro)
            + " | Faturamento: " + string.Join(", ", Faturamento) + " | Análise: Indicadores, Relatórios | Configuração: Convênios e preços, Tabela do particular, Profissionais da clínica, Cadastros, Exportar os dados" + Treinamento },
        // "Gerência configura" (16/11/2026): especialidades e tipos são da gerência; a recepção não vê o módulo Cadastros.
        // Relatórios para todos, cada perfil só com os seus: a recepção sem dinheiro, o profissional só os próprios (AcessoAosRelatorios).
        { "Recepção", InicioComRecados + Recepcao + ConferirNaRecepcao + " | Análise: Relatórios" + Treinamento },
        { "Profissional", InicioComRecados + Consultorio + " | Análise: Relatórios" + Treinamento },
        // A enfermagem registra a sala de procedimentos (22/11/2026).
        { "Enfermagem", InicioComRecados + " | Consultório: Procedimentos" + Treinamento },
        { "Painel de chamada", "Início: Início" },
    };

    private PessoaDoPerfil Entrar(string perfil)
    {
        var pessoa = new PessoaDoPerfil(perfil);
        Services.AddScoped<IUsuarioAtual>(_ => pessoa);
        return pessoa;
    }

    [Theory]
    [InlineData("Recepção", "/recepcao/caixa")]
    [InlineData("Financeiro", null)]
    [InlineData("Master", null)]
    public void Favorito_antigo_do_caixa_leva_ao_caixa_que_a_pessoa_tem(string perfil, string? alternativa)
    {
        var pessoa = Entrar(perfil);
        typeof(CDML.Web.Telas.Financeiro.TelaDoCaixa).GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao
            .Should().Be(CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.OperarCaixa, "a tela do caixa do dia só abre para quem opera o caixa");
        PermissaoDasTelas.PodeAbrir(pessoa, "caixa").Should().Be(alternativa is null, "a recepção nunca entra na tela do caixa do dia");
        // A barreira (cookie na primeira carga, SemPermissao no circuito) pergunta à RotaAlternativa antes do "acesso negado".
        RotaAlternativa.Para("/caixa", pessoa).Should().Be(alternativa, "quem só tem o caixa do balcão vai para o dele (achado da homologação, 25/11)");
        RotaAlternativa.Para("/pagar", pessoa).Should().BeNull("só rota com alternativa conhecida muda de destino");
        if (alternativa is not null)
        {
            var nav = Services.GetRequiredService<NavigationManager>();
            nav.NavigateTo("caixa");
            var identidade = new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", "x")], "teste");
            RenderComponent<SemPermissao>(p => p.AddCascadingValue(Task.FromResult(new Microsoft.AspNetCore.Components.Authorization.AuthenticationState(new System.Security.Claims.ClaimsPrincipal(identidade)))));
            nav.ToBaseRelativePath(nav.Uri).Should().Be("recepcao/caixa", "no circuito, a negação de /caixa leva ao caixa do balcão, não ao acesso negado");
        }

        // Caixa simples (dono, 26/11/2026): para quem abre /caixa, o endereço antigo só leva a Entradas e saídas (sem abas de dois caixas).
        if (alternativa is null)
        {
            var nav = Services.GetRequiredService<NavigationManager>();
            RenderComponent<CDML.Web.Telas.Financeiro.TelaDoCaixa>();
            nav.ToBaseRelativePath(nav.Uri).Should().Be("recepcao/caixa", "o caixa do dia virou Entradas e saídas");
        }
    }

    private static string Menu(IReadOnlyList<GrupoDoMenu> grupos) =>
        string.Join(" | ", grupos.Select(g => $"{g.Titulo}: {string.Join(", ", g.Itens.Select(i => i.Rotulo))}"));

    [Theory]
    [MemberData(nameof(Perfis))]
    public void Cada_perfil_ve_exatamente_o_menu_dele_no_trilho_e_no_Ctrl_K(string perfil, string menuEsperado)
    {
        var pessoa = Entrar(perfil);

        Menu(MenuDoSistema.VisiveisPara(pessoa)).Should().Be(menuEsperado);

        var m = RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));
        var visiveis = RotasDosRecursos.ComOChat(MenuDoSistema.VisiveisPara(pessoa), new HashSet<string>());
        m.FindAll(".trilho__setores [data-setor]").Select(t => t.GetAttribute("data-setor"))
            .Should().Equal(MenuDoSistema.Setores(visiveis).Select(g => g.Titulo), "o trilho mostra só os setores que sobram");
        foreach (var g in MenuDoSistema.Setores(visiveis))
            m.Find($".trilho__setores [data-setor='{g.Titulo}']").GetAttribute("href").Should().Be(MenuDoSistema.Entrada(g).Href, $"o setor {g.Titulo} abre a primeira função dele");
        m.FindAll(".trilho__pe [data-setor]").Select(t => t.GetAttribute("data-setor")).Should().Equal(visiveis.Any(g => g.Titulo == MenuDoSistema.Ajuda) ? [MenuDoSistema.Ajuda] : Array.Empty<string>());
        m.FindAll("[data-mapa-do-menu] a").Select(a => a.GetAttribute("data-funcao")).Should().Equal(visiveis.SelectMany(g => g.Itens).Select(i => i.Rotulo), "o mapa do menu tem tudo o que a pessoa vê");
        m.FindAll("[data-mapa-do-menu] a[data-atalho]").Select(a => a.GetAttribute("href")).Should().BeEquivalentTo(
            visiveis.SelectMany(g => g.Itens).Where(i => i.Atalho is not null).Select(i => i.Href), "G e a letra só levam às telas que a pessoa vê");
        NaFila(m, () => m.Find(".comando-gatilho").Click());
        var noComando = m.FindAll(".comando__item").Select(i => i.TextContent).ToList();
        // Com o chat da equipe ligado (o padrão), "Recados" vira "Pedidos para você" no menu e no Ctrl K (RotasDosRecursos.ComOChat).
        var comOChat = RotasDosRecursos.ComOChat(MenuDoSistema.VisiveisPara(pessoa), new HashSet<string>());
        var rotulos = MenuDoSistema.Todos.Select(i => i.Rotulo).Append("Pedidos para você").ToList();
        noComando.Should().BeSubsetOf(rotulos.Concat(MenuDoSistema.Acoes.Select(a => a.Rotulo)));
        noComando.Where(rotulos.Contains)
            .Should().BeEquivalentTo(comOChat.SelectMany(g => g.Itens).Where(i => !i.Fase2).Select(i => i.Rotulo), "Ctrl K é o mesmo menu");
        foreach (var acao in MenuDoSistema.Acoes.Where(a => noComando.Contains(a.Rotulo)))
            pessoa.Pode(acao.Permissao!).Should().BeTrue($"«{acao.Rotulo}» só aparece para quem pode fazê-la");
    }

    [Fact]
    public async Task Recepcao_nao_ve_nenhum_valor_no_Inicio_no_sino_nem_no_Ctrl_K()
    {
        var pessoa = Entrar("Recepção");

        // Início: não desenha o painel financeiro; segue para o início dela (a tela da recepção, quando existir).
        var inicio = RenderComponent<Inicio>();
        inicio.FindAll("[data-destaque], [data-destaque-particular], [data-fila], .valor").Should().BeEmpty();
        inicio.Markup.Should().NotContain("R$");
        Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/" + InicioDaPessoa.Destino(pessoa));
        InicioDaPessoa.Destino(p => pessoa.Pode(p) || p == InicioDaPessoa.PermissaoDaRecepcao, _ => true)
            .Should().Be(InicioDaPessoa.Recepcao, "com a tela e a permissão da recepção (que a frente dela declara), é para lá que ela vai");

        // Sino: as fontes da prévia têm avisos de dinheiro e de guia; nenhum chega a ela. Só os da recepção, sem valor.
        var avisos = (await Services.GetRequiredService<IAvisosDaCentral>().LerAsync());
        avisos.Itens.Should().OnlyContain(a => a.Href.StartsWith("recepcao", StringComparison.Ordinal), "só pendências da recepção (confirmar, carteirinha)");
        avisos.Itens.Should().OnlyContain(a => !(a.Titulo + a.Apoio).Contains("R$", StringComparison.Ordinal));

        // Ctrl K: só o Início; nenhuma ação de dinheiro.
        var m = RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));
        NaFila(m, () => m.Find(".comando-gatilho").Click());
        m.FindAll(".comando__item").Select(i => i.TextContent).Should().Equal("Início", "Pedidos para você", "Recepção do dia", "Agenda", "Pacientes", "Entradas e saídas", "Pedidos do portal", "Orçamentos", "Pacotes", "Recados e pendências", "Pacientes para voltar", "Conversas", "Rodada do dia", "Salas e painel", "Mesa do dia", "Conferir documento", "Relatórios", "Treinamento", "Lançar saída");
        m.Find(".comando").TextContent.Should().NotContain("R$");
    }

    /// <summary>
    /// A exceção do balcão (decisão do dono, 15/11/2026; caixa simples, 26/11/2026): a recepção vê dinheiro em DOIS lugares e só
    /// neles — o valor da cobrança que ela está fazendo (receber no balcão) e Entradas e saídas (o dia, com quem lançou). Nunca
    /// título, indicador nem relatório. Fora dessas duas portas, continua sem R$ (Início, sino, Ctrl K, fila do dia, agenda, pacientes).
    /// </summary>
    [Fact]
    public async Task Recepcao_ve_dinheiro_so_na_cobranca_dela_e_nos_recebimentos_dela_de_hoje()
    {
        var pessoa = Entrar("Recepção");

        // O que a recepção lê do motor não tem campo de saldo, esperado nem diferença (a conferência é de outro contrato, do financeiro).
        string[] proibidos = ["Saldo", "Esperado", "Diferenca", "TotalDoDia", "Titulo"];
        foreach (var tipo in new[] { typeof(CDML.Aplicacao.Recepcao.CobrancaNoBalcao), typeof(CDML.Aplicacao.Recepcao.TurnoNoBalcao), typeof(CDML.Aplicacao.Recepcao.RecebimentoDoTurno),
                     typeof(CDML.Aplicacao.Recepcao.GavetaDoBalcao), typeof(CDML.Aplicacao.Recepcao.ComprovanteDoBalcao) })
            tipo.GetProperties().Select(p => p.Name).Should().NotContain(n => proibidos.Any(x => n.Contains(x, StringComparison.Ordinal)), $"{tipo.Name} é lido pela recepção");

        // Entradas e saídas (caixa simples, dono, 26/11/2026: "saber o que entrou e quem lançou"): a recepção vê o dia, com o valor e
        // QUEM LANÇOU; nada de abrir, fechar, contar ou gaveta.
        var caixa = RenderComponent<CDML.Web.Telas.Recepcao.EntradasESaidas>();
        Esperar(caixa, () => caixa.FindAll("tr[data-linha]").Count > 0);
        caixa.FindAll("tr[data-linha]").Select(l => l.TextContent).Should().Contain(t => t.Contains("Otávio Rezende Lima", StringComparison.Ordinal));
        caixa.FindAll("[data-lancado-por]").Should().NotBeEmpty("cada lançamento diz quem lançou");
        caixa.Markup.Should().NotContain("Abrir o caixa").And.NotContain("Fechar o caixa").And.NotContain("gaveta");
        caixa.FindAll("[data-acao=abrir], [data-acao=fechar], [data-contagem-cega]").Should().BeEmpty();

        // Receber: o valor DESTA cobrança, preenchido da tabela; sem campo de desconto nem de valor (permissões do gerente).
        var marta = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje))
            .Itens.Single(a => a.Paciente == "Marta Coelho Dias");
        var receber = RenderComponent<CDML.Web.Telas.Recepcao.ReceberNoBalcao>(p => p.Add(x => x.AgendamentoId, marta.AgendamentoId));
        Esperar(receber, () => receber.FindAll("[data-valor-da-tabela]").Count == 1);
        receber.Find("[data-valor-da-tabela]").TextContent.Should().Contain("350,00");
        receber.FindAll("#rb-desconto, #rb-valor").Should().BeEmpty("desconto e valor fora da tabela só com a permissão própria");
        pessoa.Pode(CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.DarDesconto).Should().BeFalse();
    }

    /// <summary>
    /// Achado da v80 (o dono vê): sem preço na tabela e sem a permissão de cobrar fora dela, o Receber embutido não mostra valor,
    /// forma nem o botão apagado "Receber R$ 0,00"; só a frase de pedir o preço e "Registrar a chegada".
    /// </summary>
    [Fact]
    public async Task Recepcao_sem_preco_na_tabela_so_registra_a_chegada_com_a_frase_de_pedir_o_preco()
    {
        Entrar("Recepção");
        var balcao = Services.GetRequiredService<IBalcaoNaTela>();
        var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje);
        Guid? semPreco = null;
        foreach (var a in fila.Itens.Where(a => a.Aberto && a.AReceber))
        {
            if (await balcao.CobrancaAsync(a.AgendamentoId) is { Comprovante: null, Impedimento: null, ValorSugerido: null, PodeCobrarForaDaTabela: false }) { semPreco = a.AgendamentoId; break; }
        }
        semPreco.Should().NotBeNull("a prévia tem um particular sem preço na tabela (o exame)");

        var fechou = false;
        var r = RenderComponent<CDML.Web.Telas.Recepcao.ReceberNoBalcao>(p => p.Add(x => x.AgendamentoId, semPreco).Add(x => x.Embutido, true)
            .Add(x => x.RotuloDaAcao, t => $"Receber {t} e registrar chegada").Add(x => x.RotuloDoCancelar, "Só registrar a chegada").Add(x => x.RotuloSemPreco, "Registrar a chegada")
            .Add(x => x.OnFechar, () => fechou = true));
        Esperar(r, () => r.FindAll("[data-sem-preco]").Count == 1);
        r.Find("[data-sem-preco]").TextContent.Should().Contain("Peça ao financeiro para cadastrar o preço");
        r.FindAll("[data-acao=receber], [data-formas], [data-falta-pix]").Should().BeEmpty("sem preço não há valor, forma nem botão apagado de R$ 0,00");
        var unico = r.FindAll("[data-pe-do-receber] button").Should().ContainSingle().Which;
        unico.TextContent.Trim().Should().Be("Registrar a chegada");
        unico.ClassList.Should().Contain("botao--principal");
        NaFila(r, () => unico.Click());
        fechou.Should().BeTrue("o ato de quem hospeda segue sem receber");
    }

    [Fact]
    public async Task O_sino_do_Master_tem_avisos_de_dinheiro_e_o_da_recepcao_nao_a_mesma_fonte()
    {
        Entrar("Master");
        (await Services.GetRequiredService<IAvisosDaCentral>().LerAsync()).Itens.Should().NotBeEmpty("a prévia tem pendências: o filtro é que esvazia o sino da recepção");
    }

    [Fact]
    public async Task Profissional_nao_ve_recepcao_nem_financas_e_o_inicio_dele_e_a_propria_agenda()
    {
        var pessoa = Entrar("Profissional");

        MenuDoSistema.VisiveisPara(pessoa).Select(g => g.Titulo).Should().Equal("Início", "Consultório", "Análise", "Treinamento");
        InicioDaPessoa.Destino(pessoa.Pode, _ => true).Should().Be(InicioDaPessoa.MeuDia, "quem atende começa pelo Meu dia (pedido do dono, 17/11/2026), nunca numa tela vazia");
        InicioDaPessoa.Destino(p => p == InicioDaPessoa.PermissaoDaPropriaAgenda, _ => true).Should().Be(InicioDaPessoa.MinhaAgenda);

        // O sino do profissional: só o que a recepção pede a ELE (recados e documentos), com o número e nunca o assunto (LGPD).
        var avisos = (await Services.GetRequiredService<IAvisosDaCentral>().LerAsync()).Itens;
        avisos.Should().NotBeEmpty("a prévia tem recados e documentos pedidos à Dra. Lívia");
        // Os documentos emitidos em nome dela pelo Master (documentos profissionais, dono 26/11/2026) também chegam a ela.
        avisos.Should().OnlyContain(a => a.Href.StartsWith("recados", StringComparison.Ordinal) || a.Href.StartsWith("consultorio/documentos", StringComparison.Ordinal));
        avisos.Should().Contain(a => a.Chave == "consultorio:documentos-em-meu-nome", "a semente da prévia deixa um laudo emitido em nome da Dra. Lívia");
        avisos.Should().OnlyContain(a => !(a.Titulo + a.Apoio).Contains("remédio", StringComparison.OrdinalIgnoreCase) && !(a.Titulo + a.Apoio).Contains("perícia", StringComparison.OrdinalIgnoreCase),
            "o aviso leva só a contagem, nunca o assunto do recado");
    }

    [Fact]
    public void Inicio_de_cada_perfil_segue_as_permissoes_na_ordem()
    {
        InicioDaPessoa.Destino(_ => true, _ => true).Should().Be(InicioDaPessoa.Painel, "Master e Gerente veem o painel do Início");
        InicioDaPessoa.Destino(p => p == CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver, _ => true).Should().Be(InicioDaPessoa.PainelDoFaturamento);
        InicioDaPessoa.Destino(p => p == InicioDaPessoa.PermissaoDaRecepcao, _ => true).Should().Be(InicioDaPessoa.Recepcao);
        InicioDaPessoa.Destino(p => p == InicioDaPessoa.PermissaoDoPainel, _ => true).Should().Be(InicioDaPessoa.PainelDeChamada, "a conta da TV abre direto no painel");
        InicioDaPessoa.Destino(p => p == InicioDaPessoa.PermissaoDaRecepcao, h => h != InicioDaPessoa.Recepcao).Should().Be(InicioDaPessoa.MinhaConta, "tela que ainda não existe não é destino");
        InicioDaPessoa.Destino(_ => false, _ => true).Should().Be(InicioDaPessoa.MinhaConta);
        InicioDaPessoa.Destino(new PessoaDoPerfil("Gerente")).Should().Be(InicioDaPessoa.Painel);
        InicioDaPessoa.Destino(new PessoaDoPerfil("Enfermagem")).Should().Be(InicioDaPessoa.SalaDeProcedimentos, "a enfermagem começa pela sala, nunca em Minha conta");
        InicioDaPessoa.PermissaoDaSala.Should().Be(CDML.Aplicacao.Consultorio.PermissoesDaSala.Registrar, "o texto aqui e a permissão são a mesma");
        InicioDaPessoa.Destino(new PessoaDoPerfil("Financeiro")).Should().Be(InicioDaPessoa.Painel);
    }

    [Fact]
    public void Quem_ve_o_financeiro_tem_o_painel_no_proprio_Inicio()
    {
        Entrar("Gerente");
        var inicio = RenderComponent<Inicio>();
        Esperar(inicio, () => inicio.FindAll("[data-destaque-particular]").Count == 1);
        Services.GetRequiredService<NavigationManager>().Uri.Should().Be("http://localhost/", "o painel é desenhado no lugar, sem trocar o endereço");
    }

    /// <summary>
    /// A barreira por endereço vale para TODA rota (achadas por reflexão: tela nova entra sozinha): ou a tela exige
    /// permissão, ou está na lista curta das que toda sessão abre (a entrada, a própria conta, os recados e o Início, que
    /// por sua vez só mostra o painel a quem tem Financeiro.Ver).
    /// </summary>
    [Fact]
    public void Toda_rota_exige_permissao_salvo_as_portas_que_toda_sessao_abre()
    {
        string[] livres = ["/", "/minha-conta", "/acesso-negado", "/nao-encontrada", "/Error"];
        var rotas = typeof(CDML.Web.RegistroDasTelas).Assembly.GetTypes()
            .Where(t => typeof(IComponent).IsAssignableFrom(t))
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>().Select(r => (Tipo: t, r.Template)))
            .ToList();
        rotas.Should().HaveCountGreaterThan(20);

        foreach (var (tipo, rota) in rotas)
        {
            var exige = tipo.GetCustomAttributes<ExigePermissaoAttribute>().Any();
            var anonima = tipo.GetCustomAttribute<AllowAnonymousAttribute>() is not null;
            // A entrada da equipe e o portal do paciente: o portal confere a SESSÃO DO PACIENTE em cada página (PaginaDoPortal).
            var daEntrada = rota.StartsWith("/entrar", StringComparison.Ordinal) || rota == "/portal" || rota.StartsWith("/portal/", StringComparison.Ordinal);
            (exige || livres.Contains(rota) || (daEntrada && anonima)).Should().BeTrue($"{tipo.Name} ({rota}) precisa de [ExigePermissao] ou de entrar na lista das livres");
            foreach (var p in tipo.GetCustomAttributes<ExigePermissaoAttribute>().SelectMany(a => a.Permissao.Split(ExigePermissaoAttribute.Ou, ExigePermissaoAttribute.E)))
                Catalogo.Existe(p).Should().BeTrue($"{tipo.Name} exige {p}, que precisa estar declarada");
        }

        typeof(CDML.Web.Telas.Financeiro.Painel).GetCustomAttributes<RouteAttribute>().Should().BeEmpty("o painel financeiro não tem endereço próprio: só o Início o desenha, a quem pode");
    }

    [Fact]
    public void Na_previa_ver_como_recepcao_fecha_a_barreira_das_telas_e_o_Master_abre_tudo()
    {
        var verComo = Services.GetRequiredService<VerComoNaPrevia>();
        var usuario = Services.GetRequiredService<IUsuarioAtual>();   // o da prévia
        usuario.Pode(CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver).Should().BeTrue("sem escolha, a prévia continua como a gestora fictícia");

        verComo.Escolher(UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        usuario.Pode(CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver).Should().BeFalse();
        MenuDoSistema.VisiveisPara(usuario).Select(g => g.Titulo).Should().Equal("Início", "Recepção", "Consultório", "Análise", "Treinamento");
        Services.GetRequiredService<ILimiteDePermissoes>().Permite(UsuarioDaPrevia.IdFixo, CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver)
            .Should().BeFalse("a barreira por endereço consulta o mesmo teto");

        verComo.Escolher(UsuarioDaPrevia.IdFixo, "inexistente").Should().BeFalse();
        verComo.Atual(UsuarioDaPrevia.IdFixo).Nome.Should().Be("Recepção", "código desconhecido não muda nada");
        verComo.Escolher(UsuarioDaPrevia.IdFixo, "master").Should().BeTrue();
        usuario.Pode(CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver).Should().BeTrue();
        VerComoNaPrevia.Perfis.Select(p => p.Nome).Should().Equal("Master", "Gerente", "Financeiro", "Recepção", "Profissional", "Enfermagem", "Painel de chamada");
    }

    [Fact]
    public void Fora_da_previa_o_ver_como_nao_existe()
    {
        using var semPrevia = new ContextoDasTelas(previa: false);
        semPrevia.Services.GetService<VerComoNaPrevia>().Should().BeNull();
        semPrevia.Services.GetService<ILimiteDePermissoes>().Should().BeNull("em produção nada limita as permissões por cima");
    }

    [Fact]
    public void Os_atalhos_G_sao_unicos_e_cada_um_leva_a_uma_tela_de_verdade()
    {
        var comAtalho = MenuDoSistema.Todos.Where(i => i.Atalho is not null).ToList();
        comAtalho.Select(i => i.Atalho).Should().OnlyHaveUniqueItems("a mesma letra não pode levar a duas telas");
        comAtalho.Should().OnlyContain(i => !i.Fase2 && !i.EmConstrucao);
        MenuDoSistema.Todos.Single(i => i.Href == "recepcao").TeclasDoAtalho.Should().Be("G R");
    }
}
