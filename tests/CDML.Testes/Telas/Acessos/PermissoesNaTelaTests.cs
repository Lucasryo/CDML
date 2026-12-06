using Bunit;
using CDML.Aplicacao.Acesso;
using CDML.Web.Entrada.Componentes;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v114 (dono, 05/12/2026: "não dá para saber o que cada caixinha libera"): a grade de permissões de Usuários e acessos agrupa as
/// áreas pelos setores do menu e cada marca mostra, à vista, a frase curta do que libera. Prova negativa: na main ff6743ec a grade
/// é uma tabela por área, a frase só existe no title (e 24 permissões nem a têm) e estes fatos caem.
/// </summary>
public class PermissoesNaTelaTests : ContextoDasTelas
{
    private static readonly CatalogoDePermissoes Catalogo = new(CatalogoDePermissoes.AssembliesDoSistema());

    [Fact]
    public void Toda_permissao_do_catalogo_tem_frase_curta_e_setor_do_menu()
    {
        Catalogo.Todas.Should().NotBeEmpty();
        Catalogo.Todas.Where(p => string.IsNullOrWhiteSpace(PermissoesNaTela.Frase(p))).Select(p => p.Codigo).Should().BeEmpty(
            "permissão nova pede Descricao no [Permissao] (ou a frase em PermissoesNaTela): a caixinha sem frase não diz o que libera");
        Catalogo.Todas.Select(p => p.Modulo).Distinct().Where(m => !PermissoesNaTela.TemSetor(m)).Should().BeEmpty(
            "módulo novo pede o setor do menu em PermissoesNaTela.SetorDoModulo");
        Catalogo.Todas.Select(p => PermissoesNaTela.Frase(p)!).Should().OnlyContain(f => f.EndsWith('.') && !f.TrimEnd('.').Contains(". ", StringComparison.Ordinal), "uma frase só, com ponto final");
        Catalogo.Todas.Where(p => string.IsNullOrWhiteSpace(p.Descricao)).Select(p => PermissoesNaTela.Frase(p)!).Should().OnlyContain(f => f.Length <= 110, "a frase escrita para a tela é curta");
        // A descrição de duas frases mostra a primeira; a inteira fica na dica do ponteiro.
        var anexar = Catalogo.Todas.Single(p => p.Codigo == "Consultorio.Anexar");
        PermissoesNaTela.Frase(anexar).Should().Be("Enviar um arquivo para a ficha do paciente (resultado de exame, laudo, documento).");
        PermissoesNaTela.Detalhe(anexar).Should().Be(anexar.Descricao);
        PermissoesNaTela.Detalhe(Catalogo.Todas.Single(p => p.Codigo == "Recepcao.Ver")).Should().BeNull("a frase única já está toda à vista");
        PermissoesNaTela.PorSetor(Catalogo.Todas).Select(s => s.Nome).Should().Equal(PermissoesNaTela.Setores, "os setores vêm na ordem do menu");
        PermissoesNaTela.PorSetor(Catalogo.Todas).Sum(s => s.Permissoes.Count).Should().Be(Catalogo.Todas.Count(p => !PermissoesNaTela.Aposentada(p, Catalogo.Todas)), "só a antiga que virou outras (e não libera nada) sai da grade");
    }

    [Fact]
    public void A_grade_mostra_os_setores_do_menu_e_a_frase_a_vista_em_cada_marca()
    {
        var marcadas = new HashSet<string>(StringComparer.Ordinal) { "Recepcao.Ver", "Recepcao.RegistrarChegada" };
        var t = RenderComponent<TabelaDePermissoes>(p => p.Add(x => x.Catalogo, Catalogo).Add(x => x.Marcadas, marcadas).Add(x => x.Legenda, "Permissões do perfil Recepção"));

        t.Find("[data-permissoes]").GetAttribute("aria-label").Should().Be("Permissões do perfil Recepção");
        t.FindAll("[data-setor]").Select(s => s.GetAttribute("data-setor")).Should().Equal(PermissoesNaTela.Setores);
        t.FindAll("table").Should().BeEmpty("a grade deixou de ser tabela: são grupos com título");
        t.FindAll("[data-permissao]").Should().HaveCount(Catalogo.Todas.Count(p => !PermissoesNaTela.Aposentada(p, Catalogo.Todas)));
        t.FindAll("[data-permissao='Recepcao.CorrigirAtendimento']").Should().BeEmpty("v114: a antiga não libera nada; quem manda são as quatro que nasceram dela");
        foreach (var nova in new[] { "Recepcao.CorrigirSituacao", "Recepcao.MarcarAtendidoForaDoSistema", "Recepcao.DesfazerAtendido", "Recepcao.TrocarFormaDoAtendimento" })
            t.Find($"[data-permissao='{nova}']").Closest("[data-setor]")!.GetAttribute("data-setor").Should().Be("Recepção", "as correções nasceram da Recepção do dia");
        t.FindAll("[data-permissao]").Should().OnlyContain(l => l.QuerySelector("[data-frase-da-permissao]") != null && l.QuerySelector("[data-frase-da-permissao]")!.TextContent.Trim().Length > 10,
            "cada marca diz o que libera, sem precisar parar o ponteiro");
        t.FindAll("[data-permissao]").Should().OnlyContain(l => l.QuerySelector("input")!.GetAttribute("aria-describedby") == l.QuerySelector("[data-frase-da-permissao]")!.Id,
            "o leitor de tela ouve a frase junto da marca");

        var chegada = t.Find("[data-permissao='Recepcao.RegistrarChegada']");
        chegada.Closest("[data-setor]")!.GetAttribute("data-setor").Should().Be("Recepção");
        chegada.QuerySelector(".permissao__rotulo")!.TextContent.Trim().Should().StartWith("Registrar chegada", "o rótulo começa com maiúscula");
        chegada.QuerySelector("input")!.HasAttribute("checked").Should().BeTrue();
        t.Find("[data-permissao='Faturamento.Baixar']").Closest("[data-setor]")!.GetAttribute("data-setor").Should().Be("Convênios");
        t.Find("[data-permissao='Financeiro.Estornar'] [data-frase-da-permissao]").TextContent.Should().Be("Desfazer uma baixa, uma saída lançada ou um movimento de estoque.",
            "v114: devolver e cancelar viraram permissões próprias; a antiga não promete mais isso");
        foreach (var nova in new[] { "Financeiro.CancelarDocumentos", "Financeiro.DevolverAoPaciente", "Financeiro.CorrigirFormaDePagamento" })
            t.Find($"[data-permissao='{nova}']").Closest("[data-setor]")!.GetAttribute("data-setor").Should().Be("Financeiro", "as que nasceram do Estornar ficam no setor dele");
        t.Find("[data-permissao='Cobranca.ConfigurarRegua']").Closest("[data-setor]")!.GetAttribute("data-setor").Should().Be("Financeiro");

        // A conta do setor acompanha a marca.
        var conta = () => t.Find("[data-setor='Recepção'] [data-marcadas-no-setor]").TextContent.Trim();
        var antes = conta();
        antes.Should().StartWith("2 de ");
        t.Find("[data-permissao='Recepcao.Agendar'] input").Change(true);
        marcadas.Should().Contain("Recepcao.Agendar");
        conta().Should().StartWith("3 de ");
        t.Find("[data-permissao='Recepcao.Ver'] input").Change(false);
        marcadas.Should().NotContain("Recepcao.Ver");
        conta().Should().StartWith("2 de ");
    }

    [Fact]
    public void Administrar_acessos_fica_travado_fora_do_master_com_a_frase_do_porque_e_o_ajuste_da_pessoa_ganha_selo()
    {
        var doPerfil = new HashSet<string>(StringComparer.Ordinal) { "Recepcao.Ver" };
        var marcadas = new HashSet<string>(StringComparer.Ordinal) { "Recepcao.Ver", "Recepcao.Agendar" };
        var t = RenderComponent<TabelaDePermissoes>(p => p.Add(x => x.Catalogo, Catalogo).Add(x => x.Marcadas, marcadas).Add(x => x.Base, doPerfil).Add(x => x.Legenda, "Acessos de Fulana Fictícia"));

        var gerenciar = t.Find("[data-permissao='Acessos.Gerenciar']");
        gerenciar.QuerySelector("input")!.HasAttribute("disabled").Should().BeTrue();
        gerenciar.QuerySelector("[data-frase-da-permissao]")!.TextContent.Should().Be("Só o perfil Master administra acessos.");
        t.Find("[data-permissao='Recepcao.Agendar'] .selo").TextContent.Should().Be("além do perfil");
        t.FindAll("[data-permissao='Recepcao.Ver'] .selo").Should().BeEmpty();

        var soLeitura = RenderComponent<TabelaDePermissoes>(p => p.Add(x => x.Catalogo, Catalogo).Add(x => x.Marcadas, marcadas).Add(x => x.SoLeitura, true).Add(x => x.Legenda, "Permissões"));
        soLeitura.FindAll("[data-permissao] input").Should().OnlyContain(i => i.HasAttribute("disabled"));
    }
}
