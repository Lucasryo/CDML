using System.Reflection;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Recursos;

/// <summary>
/// v111 (dono, 03/12/2026: "melhorar o feature flag"): o catálogo é um lugar só. Estes testes reprovam quando uma tela nasce sem
/// recurso, quando uma área registra uma chave torta, repetida ou com dependência que não fecha, e provam que desligar o recurso
/// de cima desliga o de baixo (e que ligar de volta religa).
/// </summary>
public class CatalogoDeRecursosTests
{
    private static readonly Autor Master = new(Guid.NewGuid(), "Dona Exemplo");
    private static readonly DateTimeOffset Agora = new(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(-3));

    /// <summary>
    /// As telas que ficam de fora de propósito, cada uma com o porquê. Tela nova NÃO entra aqui: ganha um recurso (uma linha no
    /// catálogo da área, com <c>Rotas</c>) ou entra na rota de um recurso que já existe.
    /// </summary>
    private static readonly Dictionary<string, string> DeForaDeProposito = new(StringComparer.Ordinal)
    {
        [""] = "o Início: é para onde a pessoa volta quando uma tela está desligada",
        ["Error"] = "a tela de erro do sistema",
        ["nao-encontrada"] = "a tela de endereço que não existe",
        ["acesso-negado"] = "a tela que diz que a pessoa não tem permissão",
        ["acessos"] = "a administração de acessos: não se esconde quem dá permissão",
        ["cobranca"] = "endereço antigo da régua de cobrança (retirada em v115): só leva a Contas a receber, sem tela",
        ["regua"] = "endereço antigo da régua de cobrança (retirada em v115): só leva a Contas a receber, sem tela",
        ["minha-conta"] = "a senha e a segurança da própria pessoa",
        ["configuracao/recursos"] = "a própria tela que liga e desliga: não se esconde o controle",
        ["configuracao/manual"] = "o manual visual do sistema, só de leitura, para quem configura",
        ["entrar"] = "a entrada no sistema (antes de saber quem é a pessoa)",
        ["entrar/aplicativo"] = "a entrada no sistema",
        ["entrar/codigo"] = "a entrada no sistema",
        ["entrar/esqueci"] = "a entrada no sistema",
        ["entrar/nova-senha"] = "a entrada no sistema",
        ["entrar/recuperacao"] = "a entrada no sistema",
        ["entrar/redefinir/{Token}"] = "a entrada no sistema",
        ["previa/componentes"] = "a vitrine de componentes só existe na prévia (v113): em produção o endereço responde página não encontrada, não há o que desligar",
        ["pacientes/{Id:guid}"] = "a ficha abre a partir da agenda, da recepção e do consultório: desligar Pacientes tira a lista, não o prontuário de quem atende",
        ["pacientes/{PacienteId:guid}/evolucoes/imprimir"] = "a folha das evoluções é parte do prontuário (mesma razão da ficha)",
    };

    private static List<string> RotasDasTelas() => typeof(RotasDosRecursos).Assembly.GetTypes()
        .Where(t => typeof(IComponent).IsAssignableFrom(t))
        .SelectMany(t => t.GetCustomAttributes<RouteAttribute>().Select(r => r.Template.Trim('/')))
        .Distinct(StringComparer.Ordinal).OrderBy(r => r, StringComparer.Ordinal).ToList();

    [Fact]
    public void Toda_tela_tem_um_recurso_ou_esta_de_fora_de_proposito_com_o_porque()
    {
        var telas = RotasDasTelas();
        telas.Should().HaveCountGreaterThan(40, "a reflexão achou as telas do sistema");
        var semRecurso = telas.Where(r => RotasDosRecursos.ChaveDa(r) is null && !DeForaDeProposito.ContainsKey(r)).ToList();
        semRecurso.Should().BeEmpty("tela nova nasce com recurso no catálogo (IRecursosDaArea, com Rotas) para poder ser desligada; "
            + "só entra na lista de fora com um porquê que o dono aceitaria");

        // A lista de fora não envelhece: quem está nela existe e segue sem recurso.
        DeForaDeProposito.Keys.Where(r => !telas.Contains(r)).Should().BeEmpty("rota que saiu do sistema sai da lista de fora");
        DeForaDeProposito.Keys.Where(r => RotasDosRecursos.ChaveDa(r) is not null).Should().BeEmpty("quem ganhou recurso sai da lista de fora");
        DeForaDeProposito.Values.Should().OnlyContain(porque => porque.Length > 15, "cada uma com o porquê");
    }

    [Fact]
    public void O_catalogo_fecha_chave_unica_e_bem_formada_dependencia_que_existe_e_sem_ciclo()
    {
        var todos = CatalogoDeRecursos.Todos;
        todos.Select(r => r.Chave).Should().OnlyHaveUniqueItems("uma chave, um recurso (também entre as áreas)");
        todos.Where(r => !CatalogoDeRecursos.ChaveValida(r.Chave)).Select(r => r.Chave).Should().BeEmpty("chave em minúsculas, números e hífen");
        todos.Where(r => string.IsNullOrWhiteSpace(r.Nome) || string.IsNullOrWhiteSpace(r.Descricao) || string.IsNullOrWhiteSpace(r.Area) || string.IsNullOrWhiteSpace(r.Onde))
            .Select(r => r.Chave).Should().BeEmpty("a tela mostra o nome, o que faz, a área e onde fica: nenhum vazio");
        todos.Where(r => r.Nome.Contains(r.Chave, StringComparison.Ordinal) && r.Chave.Contains('-', StringComparison.Ordinal)).Should().BeEmpty("o nome é para gente, não é a chave");

        foreach (var r in todos.Where(r => r.DependeDe is not null))
        {
            CatalogoDeRecursos.Achar(r.DependeDe!).Should().NotBeNull($"{r.Chave} depende de um recurso que existe");
            var cadeia = CatalogoDeRecursos.CadeiaDe(r.Chave);
            cadeia[0].Should().Be(r.Chave);
            var fim = CatalogoDeRecursos.Achar(cadeia[^1])!;
            fim.DependeDe.Should().BeNull($"a cadeia de {r.Chave} termina num recurso que não depende de ninguém (sem ciclo)");
        }

        // As rotas que os recursos declaram: sem barra nas pontas, sem repetir e nunca as que não se desligam.
        var declaradas = todos.SelectMany(r => (r.Rotas ?? []).Select(rota => (r.Chave, Rota: rota))).ToList();
        declaradas.Where(d => d.Rota != d.Rota.Trim('/') || d.Rota.Length == 0).Should().BeEmpty("a rota vem sem barra no começo nem no fim");
        declaradas.Where(d => d.Rota is "acessos" or "configuracao/recursos").Should().BeEmpty("não se esconde o controle");
        RotasDosRecursos.Rotas.Where(r => CatalogoDeRecursos.Achar(r.Chave) is null).Should().BeEmpty("toda rota aponta para um recurso do catálogo");
        foreach (var d in declaradas) RotasDosRecursos.ChaveDa(d.Rota).Should().NotBeNull($"a rota {d.Rota} de {d.Chave} entrou no mapa");
    }

    [Fact]
    public void Toda_classe_de_area_entra_no_catalogo_sozinha_e_recurso_novo_traz_a_rodada()
    {
        var areas = typeof(IRecursosDaArea).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IRecursosDaArea).IsAssignableFrom(t)).ToList();
        foreach (var tipo in areas)
        {
            tipo.IsPublic.Should().BeTrue($"{tipo.Name} é pública");
            tipo.GetConstructor(Type.EmptyTypes).Should().NotBeNull($"{tipo.Name} tem construtor sem parâmetros (o catálogo a cria sozinho)");
            var daArea = ((IRecursosDaArea)Activator.CreateInstance(tipo)!).Recursos;
            daArea.Should().OnlyContain(r => CatalogoDeRecursos.Achar(r.Chave) != null, $"os recursos de {tipo.Name} entram no catálogo");
            daArea.Where(r => r.NovoDesde is null).Select(r => r.Chave).Should().BeEmpty($"recurso registrado por {tipo.Name} é novo: traz a rodada em NovoDesde");
        }
    }

    [Fact]
    public void Desligar_o_recurso_de_cima_desliga_o_de_baixo_e_ligar_de_volta_religa()
    {
        const string pai = CatalogoDeRecursos.PortalDoPaciente;
        const string filho = CatalogoDeRecursos.MarcarPeloPortal;
        var perfil = Guid.NewGuid();
        var (ana, bia) = (Guid.NewGuid(), Guid.NewGuid());
        var pessoas = new[] { (ana, perfil), (bia, perfil) };
        // Os três do núcleo vêm na frente, nesta ordem; cada área acrescenta os dela (Cheguei, Sua vez…), sem número fixo aqui.
        var dependentes = CatalogoDeRecursos.DependentesDe(pai);
        dependentes.Select(d => d.Chave).Take(3).Should().Equal(CatalogoDeRecursos.MarcarPeloPortal, CatalogoDeRecursos.PedidoPeloPortal, CatalogoDeRecursos.PixNoPortal);
        dependentes.Should().OnlyHaveUniqueItems(d => d.Chave).And.OnlyContain(d => d.Chave != pai && CatalogoDeRecursos.CadeiaDe(d.Chave).Contains(pai), "só entra quem depende do portal, direta ou indiretamente");
        CatalogoDeRecursos.Todos.Where(d => d.DependeDe == pai).Select(d => d.Chave).Should().BeSubsetOf(dependentes.Select(d => d.Chave), "nenhum dependente direto fica de fora");
        CatalogoDeRecursos.DependentesDe(filho).Should().BeEmpty();

        var regras = new List<RegraDeRecurso>();
        DecisaoDoRecurso.EstaLigado(filho, regras, "Production", perfil, ana).Should().BeTrue("tudo ligado por padrão");
        AlcanceDoRecurso.Contar(filho, regras, "Production", pessoas).Should().Be((2, 2));

        // O portal desligado no ambiente: marcar pelo portal desliga junto, sem regra própria.
        var regraDoPai = RegraDeRecurso.Criar(pai, EscopoDoRecurso.Ambiente, "Production", false, Master, Agora);
        regras.Add(regraDoPai);
        DecisaoDoRecurso.EstaLigado(filho, regras, "Production", perfil, ana).Should().BeFalse("o de cima desligado desliga o de baixo");
        DecisaoDoRecurso.EstaLigado(filho, regras, "Staging", perfil, ana).Should().BeTrue("em outro ambiente o portal segue ligado");
        DecisaoDoRecurso.EstaLigado(CatalogoDeRecursos.Agenda, regras, "Production", perfil, ana).Should().BeTrue("quem não depende do portal não muda");
        AlcanceDoRecurso.Contar(filho, regras, "Production", pessoas).Should().Be((0, 2), "o \"Para quem\" conta a dependência");

        // Ligar o de baixo para a Ana não vence o de cima desligado: quem manda é o portal.
        regras.Add(RegraDeRecurso.Criar(filho, EscopoDoRecurso.Usuario, ana.ToString(), true, Master, Agora));
        DecisaoDoRecurso.EstaLigado(filho, regras, "Production", perfil, ana).Should().BeFalse();

        // O portal ligado só para a Ana (piloto): só ela volta a ter os dois.
        regras.Add(RegraDeRecurso.Criar(pai, EscopoDoRecurso.Usuario, ana.ToString(), true, Master, Agora));
        DecisaoDoRecurso.EstaLigado(filho, regras, "Production", perfil, ana).Should().BeTrue();
        DecisaoDoRecurso.EstaLigado(filho, regras, "Production", perfil, bia).Should().BeFalse();
        AlcanceDoRecurso.Contar(filho, regras, "Production", pessoas).Should().Be((1, 2));

        // Prova negativa: ligar o portal de volta no ambiente religa para todos.
        regraDoPai.Mudar(true, Master, Agora);
        DecisaoDoRecurso.EstaLigado(filho, regras, "Production", perfil, bia).Should().BeTrue("ligou o de cima, o de baixo volta");
        AlcanceDoRecurso.Contar(filho, regras, "Production", pessoas).Should().Be((2, 2));
    }

    [Fact]
    public void A_busca_acha_por_nome_descricao_e_onde_sem_acento_e_o_aviso_de_desligar_diz_quem_usa_e_o_que_vai_junto()
    {
        var lista = CatalogoDeRecursos.Todos.Select(d => new RecursoNaLista(d.Chave, d.Nome, d.Descricao, d.Area, d.Onde, d.LigadoPorPadrao, d.LigadoPorPadrao, 0, null, null,
            "Production", LigadoPara: 7, Pessoas: 7)).ToList();
        RecursosNaTela.Buscar(lista, "  ").Should().HaveCount(lista.Count, "sem texto, a lista inteira");
        RecursosNaTela.Buscar(lista, "BOLETO").Select(r => r.Chave).Should().Contain(CatalogoDeRecursos.LeituraDoBoleto, "sem acento e sem maiúscula");
        RecursosNaTela.Buscar(lista, "linha digitável").Select(r => r.Chave).Should().Equal([CatalogoDeRecursos.LeituraDoBoleto], "acha pela descrição");
        RecursosNaTela.Buscar(lista, "Financeiro › DMED").Select(r => r.Chave).Should().Equal([CatalogoDeRecursos.Dmed], "acha por onde fica");
        RecursosNaTela.Buscar(lista, "zzz nada disso").Should().BeEmpty("prova negativa: o que não existe não aparece");
        RecursosNaTela.Buscar(lista, CatalogoDeRecursos.BuscaDePacientesNoComando).Should().BeEmpty("a chave técnica não é texto da tela nem da busca");

        var portal = lista.Single(r => r.Chave == CatalogoDeRecursos.PortalDoPaciente);
        RecursosNaTela.AvisoDeDesligar(portal).Should().StartWith("7 pessoas usam agora.")
            .And.Contain("Desliga junto: Marcar pelo portal, Pedido de agendamento pelo portal, PIX no portal", "os três do núcleo continuam na frente")
            .And.Contain($"Desliga junto: {string.Join(", ", CatalogoDeRecursos.DependentesDe(CatalogoDeRecursos.PortalDoPaciente).Select(d => d.Nome))}.", "a frase lista TODOS os que desligam junto")
            .And.Contain("Dá para ligar de novo aqui.");
        RecursosNaTela.AvisoDeDesligar(portal with { LigadoPara = 1 }).Should().StartWith("1 pessoa usa agora.");
        var dmed = lista.Single(r => r.Chave == CatalogoDeRecursos.Dmed) with { LigadoPara = 0 };
        RecursosNaTela.AvisoDeDesligar(dmed).Should().NotContain("usa").And.NotContain("Desliga junto", "ninguém usa e nada depende dele: o aviso não inventa");
        RecursosNaTela.DependeDe(CatalogoDeRecursos.CrmWhatsApp).Should().Be("CRM");
        RecursosNaTela.DependeDe(CatalogoDeRecursos.Dmed).Should().BeNull();
    }
}
