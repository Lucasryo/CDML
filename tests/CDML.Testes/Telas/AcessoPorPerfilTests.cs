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

        /// <summary>A pessoa de quem o Master tirou uma permissão do perfil.</summary>
        public PessoaDoPerfil Sem(string permissao)
        {
            _permissoes.Remove(permissao);
            return this;
        }
    }

    // v88 (dono, 28/11/2026, "Tudo até segunda"): o menu de 30 itens; as telas juntadas viram abas da porta (o item leva à
    // primeira visão que o perfil abre e acende em todas).
    private const string Convenios = " | Convênios: Convênios";
    private const string Financeiro = " | Financeiro: Contas a receber, Contas a pagar, Repasses, Conferir o extrato, Fluxo de caixa, Estoque, Fechamento do mês";

    /// <summary>A Recepção com o Particular dentro: o Caixa único e os Pacotes (v89: Orçamentos saiu do menu).</summary>
    private const string Recepcao = " | Recepção: Recepção do dia, Agenda, Pacientes, Entradas e saídas, Contato com pacientes, Recados e pendências, Pacotes";
    /// <summary>v88: "Exames de imagem" é um item só, no Consultório, para quem anexa (a Recepção que anexa também chega por ele).</summary>
    private const string RecepcaoQueAnexa = Recepcao;
    private const string Consultorio = " | Consultório: Meu dia, Procedimentos, Documentos, Exames de imagem";

    /// <summary>A recepção confere o papel que chega (atestado, receita) pelo código, sem ver o prontuário: a porta Documentos leva ao Conferir.</summary>
    private const string ConferirNaRecepcao = " | Consultório: Documentos, Exames de imagem";   // v100: a recepção anexa os exames (e importa o DICOM que o paciente traz)

    /// <summary>A gestão lê quem abriu o prontuário (LGPD), sem ler o prontuário; os números e relatórios moram aqui desde a v88;
    /// Resultado e projeção e Produção e agenda (v122) são só do Master e do Gerente.</summary>
    private const string Gestao = " | Gestão: Números e relatórios, Resultado e projeção, Produção e agenda, Auditoria";

    /// <summary>Quem RECEBE recado (profissional, faturamento, financeiro, gerência) tem a porta "Recados" no Início; a recepção, não (ela tem Recados e pendências).</summary>
    private const string InicioComRecados = "Início: Início, Recados";

    /// <summary>Treinamento (21/11/2026): os vídeos para toda a equipe, no fim da sidebar; a conta da TV (Painel de chamada) não vê.</summary>
    private const string Treinamento = " | Treinamento: Treinamento";

    /// <summary>O menu de cada perfil, módulo a módulo. O profissional vê a própria agenda no módulo Consultório, nunca dentro da Recepção.</summary>
    public static TheoryData<string, string> Perfis() => new()
    {
        { "Master", InicioComRecados + RecepcaoQueAnexa + Consultorio + Financeiro + Convenios + Gestao
            + " | Configuração: Equipe, Serviços e preços, A clínica, Financeiro: cadastros, O que a clínica usa, Dados e integrações" + Treinamento },
        // O Gerente configura o financeiro (15/11/2026): vê as Integrações (só PIX, feriados e dados da clínica); Recursos é só do Master.
        { "Gerente", InicioComRecados + RecepcaoQueAnexa + Consultorio + Financeiro + Convenios + Gestao
            + " | Configuração: Equipe, Serviços e preços, A clínica, Financeiro: cadastros, Dados e integrações" + Treinamento },
        { "Financeiro", InicioComRecados + " | Recepção: Entradas e saídas, Pacotes" + Financeiro + Convenios
            + " | Gestão: Números e relatórios | Configuração: Equipe, Serviços e preços, A clínica, Financeiro: cadastros, Dados e integrações" + Treinamento },
        // "Gerência configura" (16/11/2026): especialidades e tipos são da gerência; a recepção não vê o módulo Cadastros.
        // Relatórios para todos, cada perfil só com os seus: a recepção sem dinheiro, o profissional só os próprios (AcessoAosRelatorios).
        { "Recepção", InicioComRecados + Recepcao + ConferirNaRecepcao + " | Gestão: Números e relatórios | Configuração: A clínica" + Treinamento },   // v93: o horário da clínica
        // v102 (dono, 02/12/2026): o médico acha o paciente e abre o histórico em Consultório › Pacientes (quem tem a Recepção usa a dela).
        { "Profissional", InicioComRecados + " | Consultório: Meu dia, Pacientes, Procedimentos, Documentos, Exames de imagem" + " | Gestão: Números e relatórios" + Treinamento },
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
        // As perguntas prontas ("Pergunte ao CDML") têm marcador próprio: o menu é o que NÃO é pergunta; elas são conferidas abaixo.
        var noComando = m.FindAll(ItensDoMenuNoComando).Select(i => i.TextContent).ToList();
        // Com o chat da equipe ligado (o padrão), "Recados" vira "Pedidos para você" no menu e no Ctrl K (RotasDosRecursos.ComOChat).
        var comOChat = RotasDosRecursos.ComOChat(MenuDoSistema.VisiveisPara(pessoa), new HashSet<string>());
        var rotulos = MenuDoSistema.Todos.Select(i => i.Rotulo).Append("Pedidos para você").ToList();
        noComando.Should().BeSubsetOf(rotulos.Concat(MenuDoSistema.Acoes.Select(a => a.Rotulo)));
        noComando.Where(rotulos.Contains)
            .Should().BeEquivalentTo(comOChat.SelectMany(g => g.Itens).Where(i => !i.Fase2).Select(i => i.Rotulo), "Ctrl K é o mesmo menu");
        foreach (var acao in MenuDoSistema.Acoes.Where(a => noComando.Contains(a.Rotulo)))
            pessoa.Pode(acao.Permissao!).Should().BeTrue($"«{acao.Rotulo}» só aparece para quem pode fazê-la");
        var prontas = m.FindAll(PerguntasProntasNoComando).Select(i => i.TextContent).ToList();
        prontas.Should().OnlyHaveUniqueItems();
        prontas.Where(p => !PerguntaAoAlcance(pessoa, p)).Should().BeEmpty("cada pergunta pronta só aparece para quem a permissão alcança a resposta");
        m.FindAll(".comando__item").Should().HaveCount(noComando.Count + prontas.Count, "no Ctrl K aberto só há o menu, as ações e as perguntas prontas");
    }

    private const string ItensDoMenuNoComando = ".comando__item:not([data-pergunta-pronta])";
    private const string PerguntasProntasNoComando = ".comando__item[data-pergunta-pronta]";

    /// <summary>A permissão que cada pergunta pronta pede (a mesma regra do ServicoDePerguntas.SugestoesAsync); a desconhecida reprova.</summary>
    private static bool PerguntaAoAlcance(CDML.Aplicacao.Portas.IUsuarioAtual pessoa, string pergunta)
    {
        var financeiro = pessoa.Pode(CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver);
        if (pergunta == "quanto recebi hoje") return financeiro || pessoa.Pode(CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.ReceberNoBalcao);
        if (pergunta == "quem faltou hoje" || pergunta.StartsWith("horários livres de ", StringComparison.Ordinal)) return pessoa.Pode(CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Ver);
        return pergunta is "quanto falta receber este mês" or "quanto entrou em pix essa semana" && financeiro;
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
        m.FindAll(ItensDoMenuNoComando).Select(i => i.TextContent).Should().Equal("Início", "Pedidos para você", "Recepção do dia", "Agenda", "Pacientes", "Entradas e saídas", "Contato com pacientes", "Recados e pendências", "Pacotes", "Documentos", "Exames de imagem", "Números e relatórios", "A clínica", "Treinamento", "Lançar saída",
            "Importar exame (DICOM)", "Horário da clínica"); // v100: a recepção anexa exames (Consultorio.Anexar), e o DICOM é um exame trazido. // v93: a recepção configura a agenda e vê A clínica (só a aba Horário e feriados). v91: a recepção configura a agenda (PermissoesDaRecepcao.ConfigurarAgenda) e acha o horário da clínica pelo Ctrl K.
        m.Find(".comando").TextContent.Should().NotContain("R$");
        // As perguntas prontas dela (texto, não valor): só as que a permissão dela alcança; nenhuma do financeiro (a receber, por forma).
        var prontas = m.FindAll(PerguntasProntasNoComando).Select(i => i.TextContent).ToList();
        prontas.Where(p => !PerguntaAoAlcance(pessoa, p)).Should().BeEmpty();
        prontas.Should().NotContain("quanto falta receber este mês").And.NotContain("quanto entrou em pix essa semana");
        prontas.Should().NotContain(p => p.Any(char.IsAsciiDigit), "pergunta pronta não traz número nem valor");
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

        // Receber: o valor DESTA cobrança, o da tabela, só para ler. v117 (dono, 07/12/2026): a recepcionista não muda valor; a tela
        // diz o caminho.
        var marta = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje))
            .Itens.Single(a => a.Paciente == "Marta Coelho Dias");
        var receber = RenderComponent<CDML.Web.Telas.Recepcao.ReceberNoBalcao>(p => p.Add(x => x.AgendamentoId, marta.AgendamentoId));
        Esperar(receber, () => receber.FindAll("[data-valor-da-tabela]").Count == 1);
        receber.FindAll("#rb-desconto, #rb-valor").Should().BeEmpty("sem a permissão não há campo de desconto nem de valor");
        receber.Find("[data-valor-travado]").TextContent.Should().Contain("peça ao gerente");
        pessoa.Pode(CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.DarDesconto).Should().BeFalse();
    }

    /// <summary>v117: na Recepção do dia, o "Ajustar valor" da recepcionista aparece travado, com o porquê à vista, em vez de sumir.</summary>
    [Fact]
    public async Task Recepcao_ve_o_botao_de_ajustar_valor_travado_com_o_porque()
    {
        Entrar("Recepção");
        var particular = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje))
            .Itens.First(a => a.Particular && a.Aberto);
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"recepcao?ag={particular.AgendamentoId}");
        var t = RenderComponent<CDML.Web.Telas.Recepcao.RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("[data-acao=ajustar-valor]").Count == 1);
        t.Find("[data-acao=ajustar-valor]").HasAttribute("disabled").Should().BeTrue();
        t.Find("[data-motivo-do-botao]").TextContent.Should().Contain("Só o gerente muda o valor: peça ao gerente.");
    }

    /// <summary>
    /// v117 (dono, 07/12/2026): a Recepção nasce sem a permissão de ajustar o valor; a tela
    /// "Ajustar valor" abre bloqueada, com a frase de pedir ao gerente, sem campo de valor nem botão de ajustar.
    /// </summary>
    [Fact]
    public async Task Recepcao_sem_a_permissao_de_ajustar_o_valor_ve_o_ajuste_bloqueado_com_a_frase_de_pedir_ao_gerente()
    {
        Entrar("Recepção").Sem(CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.AjustarValorDoAtendimento);
        var particular = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje))
            .Itens.First(a => a.Particular && a.Aberto);
        var t = RenderComponent<CDML.Web.Telas.Recepcao.TrocaDoAtendimento>(p => p.Add(x => x.AgendamentoId, particular.AgendamentoId).Add(x => x.SoValor, true));
        Esperar(t, () => t.FindAll("[data-troca-bloqueada]").Count == 1);
        t.Find("[data-troca-bloqueada]").TextContent.Should().Contain("Você não tem permissão para ajustar o valor do atendimento: peça ao gerente.");
        t.FindAll("#tr-valor, [data-acao=confirmar-ajuste]").Should().BeEmpty("sem a permissão não há o que ajustar");
    }

    /// <summary>
    /// Achado da v80 (o dono vê): sem preço na tabela e sem a permissão de cobrar fora dela, o Receber embutido não mostra valor,
    /// forma nem o botão apagado "Receber R$ 0,00"; só a frase de pedir o preço e "Registrar a chegada".
    /// </summary>
    [Fact]
    public async Task Recepcao_sem_a_permissao_de_cobrar_fora_da_tabela_e_sem_preco_so_registra_a_chegada_com_a_frase_de_pedir_o_preco()
    {
        // v117 (dono, 07/12/2026): a Recepção nasce sem a permissão de cobrar fora da tabela.
        Entrar("Recepção").Sem(CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.CobrarForaDaTabela);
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

        MenuDoSistema.VisiveisPara(pessoa).Select(g => g.Titulo).Should().Equal("Início", "Consultório", "Gestão", "Treinamento");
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
        MenuDoSistema.VisiveisPara(usuario).Select(g => g.Titulo).Should().Equal("Início", "Recepção", "Consultório", "Gestão", "Configuração", "Treinamento"); // v93: Configuração › A clínica (horário)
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
