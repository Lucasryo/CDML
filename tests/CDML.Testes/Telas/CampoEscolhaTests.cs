using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Testes.Telas;

/// <summary>
/// O pop-out de escolha (CampoEscolha; docs/design-system/padroes-de-ux.md): abre do campo, busca sem acento, anda pelo
/// teclado, escolhe com Enter, não deixa escolher a opção fora (e diz por quê), mostra o vazio da busca e devolve o valor.
/// Dados inventados.
/// </summary>
public class CampoEscolhaTests : ContextoDasTelas
{
    private static readonly IReadOnlyList<OpcaoDeEscolha> Profissionais =
    [
        new("p1", "Dra. Exemplo Um", Apoio: "Clínica geral", Selo: "30 min"),
        new("p2", "Dr. Exemplo Dois", Apoio: "Cardiologia", Selo: "20 min"),
        new("p3", "Psic. Exemplo Três", Apoio: "Psicologia", Motivo: "De férias até sexta"),
        new("p4", "Fono. Exemplo Quatro", Apoio: "Fonoaudiologia"),
        new("p5", "Dra. Exemplo Cinco", Apoio: "Pediatria"),
        new("p6", "Dr. Exemplo Seis", Apoio: "Ortopedia"),
        new("p7", "Dra. Exemplo Sete", Apoio: "Dermatologia"),
        new("p8", "Dr. Exemplo Oito", Apoio: "Clínica geral"),
    ];

    private sealed class Escolhas
    {
        public List<string?> Valores { get; } = [];
    }

    private IRenderedComponent<CampoEscolha> Campo(IReadOnlyList<OpcaoDeEscolha> opcoes, Escolhas escolhas, string? valor = null, bool grade = false)
    {
        IRenderedComponent<CampoEscolha>? campo = null;
        campo = RenderComponent<CampoEscolha>(p => p
            .Add(c => c.Rotulo, "Profissional")
            .Add(c => c.Id, "ce")
            .Add(c => c.Opcoes, opcoes)
            .Add(c => c.Valor, valor)
            .Add(c => c.Grade, grade)
            .Add(c => c.Escolha, "Escolha o profissional")
            .Add(c => c.ValorChanged, v =>
            {
                escolhas.Valores.Add(v);
                campo!.SetParametersAndRender(q => q.Add(c => c.Valor, v));
            }));
        return campo;
    }

    [Fact]
    public void Sem_valor_o_campo_fica_tracejado_com_o_texto_de_escolha_e_fechado()
    {
        var t = Campo(Profissionais, new Escolhas());
        var botao = t.Find("#ce");
        botao.ClassList.Should().Contain("escolha--vazia", "o sistema não sabe: o campo fica marcado, nunca um palpite");
        botao.TextContent.Should().Contain("Escolha o profissional");
        botao.GetAttribute("aria-expanded").Should().Be("false");
        t.FindAll("[data-escolha-popout]").Should().BeEmpty();
    }

    [Fact]
    public void Clique_abre_o_popout_com_busca_lista_apoio_selo_e_a_opcao_fora_com_o_motivo()
    {
        var t = Campo(Profissionais, new Escolhas());
        t.Find("#ce").Click();
        t.Find("#ce").GetAttribute("aria-expanded").Should().Be("true");
        t.FindAll("[data-escolha-busca]").Should().ContainSingle("com 8 opções ou mais a busca aparece sozinha");
        t.FindAll("[role=option]").Should().HaveCount(8);
        t.Find("[data-opcao=p1]").TextContent.Should().Contain("Clínica geral").And.Contain("30 min");
        var fora = t.Find("[data-opcao=p3]");
        fora.GetAttribute("aria-disabled").Should().Be("true");
        fora.TextContent.Should().Contain("De férias até sexta", "a opção fora diz por quê");
    }

    [Fact]
    public void Busca_ignora_acento_e_caixa_e_procura_no_apoio()
    {
        var t = Campo(Profissionais, new Escolhas());
        t.Find("#ce").Click();
        t.Find("[data-escolha-busca]").Input("CLINICA");
        t.FindAll("[role=option]").Select(o => o.GetAttribute("data-opcao")).Should().BeEquivalentTo(["p1", "p8"]);
        t.Find("[data-escolha-busca]").Input("ortopédia");
        t.FindAll("[role=option]").Select(o => o.GetAttribute("data-opcao")).Should().Equal("p6");
    }

    [Fact]
    public void Busca_sem_achado_diz_o_que_foi_digitado()
    {
        var t = Campo(Profissionais, new Escolhas());
        t.Find("#ce").Click();
        t.Find("[data-escolha-busca]").Input("zzz");
        t.FindAll("[role=option]").Should().BeEmpty();
        t.Find("[data-escolha-nada]").TextContent.Should().Contain("zzz");
    }

    [Fact]
    public void Setas_e_Enter_escolhem_pulando_nada_e_fecham_devolvendo_o_valor()
    {
        var escolhas = new Escolhas();
        var t = Campo(Profissionais, escolhas);
        t.Find("#ce").Click();
        var busca = t.Find("[data-escolha-busca]");
        busca.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        t.Find("[data-escolha-busca]").GetAttribute("aria-activedescendant").Should().Be("ce-op-1");
        t.Find("[data-escolha-busca]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        escolhas.Valores.Should().Equal("p2");
        t.FindAll("[data-escolha-popout]").Should().BeEmpty("escolher fecha o pop-out");
        t.Find("#ce").TextContent.Should().Contain("Dr. Exemplo Dois");
        t.Find("#ce").GetAttribute("data-valor").Should().Be("p2");
    }

    [Fact]
    public void Esc_fecha_so_o_popout_e_nao_chega_a_janela_em_volta()
    {
        var t = Campo(Profissionais, new Escolhas());
        t.Find("#ce").Click();
        t.Find("[data-campo-escolha=ce]").HasAttribute("blazor:onkeydown:stopPropagation").Should().BeTrue("aberto, o teclado fica com a escolha");
        t.Find("[data-escolha-popout]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        t.FindAll("[data-escolha-popout]").Should().BeEmpty();
    }

    [Fact]
    public void Opcao_fora_nao_e_escolhida_nem_pelo_clique()
    {
        var escolhas = new Escolhas();
        var t = Campo(Profissionais, escolhas);
        t.Find("#ce").Click();
        t.Find("[data-opcao=p3]").Click();
        escolhas.Valores.Should().BeEmpty();
        t.FindAll("[data-escolha-popout]").Should().ContainSingle("continua aberto para outra escolha");
    }

    [Fact]
    public void Grade_agrupa_os_horarios_em_pilulas_sem_busca_e_marca_o_escolhido()
    {
        IReadOnlyList<OpcaoDeEscolha> horas =
        [
            new("08:00", "08:00", Grupo: "Manhã"), new("08:30", "08:30", Grupo: "Manhã"), new("14:00", "14:00", Grupo: "Tarde"),
        ];
        var t = Campo(horas, new Escolhas(), valor: "08:30", grade: true);
        t.Find("#ce").Click();
        t.FindAll("[data-escolha-busca]").Should().BeEmpty("três horários cabem à vista");
        t.Find(".campo-escolha__lista").ClassList.Should().Contain("campo-escolha__lista--grade");
        t.FindAll(".campo-escolha__grupo").Select(g => g.TextContent).Should().Equal("Manhã", "Tarde");
        t.Find("[data-opcao='08:30']").GetAttribute("aria-selected").Should().Be("true");
    }

    [Fact]
    public void Sem_opcoes_o_campo_diz_o_vazio()
    {
        var t = RenderComponent<CampoEscolha>(p => p
            .Add(c => c.Rotulo, "Horário livre").Add(c => c.Id, "cv").Add(c => c.Opcoes, Array.Empty<OpcaoDeEscolha>())
            .Add(c => c.Vazio, "Sem horário livre"));
        t.Find("#cv").TextContent.Should().Contain("Sem horário livre");
        t.Find("#cv").Click();
        t.Find("[data-escolha-nada]").TextContent.Should().Contain("Sem horário livre");
    }

    [Fact]
    public void Busca_de_escolha_poe_os_sem_grupo_primeiro_e_os_grupos_na_ordem_em_que_surgem()
    {
        IReadOnlyList<OpcaoDeEscolha> opcoes =
        [
            new("c1", "Convênio A", Grupo: "Convênios"), new("particular", "Particular"), new("c2", "Convênio B", Grupo: "Convênios"),
        ];
        BuscaDeEscolha.EmOrdemDeGrupo(opcoes).Select(o => o.Valor).Should().Equal(["particular", "c1", "c2"]);
        BuscaDeEscolha.Filtrar(opcoes, "  ").Should().HaveCount(3, "busca vazia mostra tudo");
        BuscaDeEscolha.Filtrar(opcoes, "conv b").Select(o => o.Valor).Should().ContainSingle().Which.Should().Be("c2", "cada palavra precisa aparecer");
    }

    /// <summary>v95 (dono: "Nada com DIU" no Agendar): a sigla do dia a dia acha o tipo com o nome por extenso, e o contrário segue valendo.</summary>
    [Fact]
    public void Busca_de_escolha_acha_pela_sigla_do_dia_a_dia()
    {
        IReadOnlyList<OpcaoDeEscolha> tipos =
        [
            new("usg", "Ultrassonografia", "Exame"), new("ecg", "Eletrocardiograma", "Exame"), new("diu", "Colocação de dispositivo intrauterino", "Procedimento ou sessão"),
            new("usgm", "USG mama", "Exame"), new("cons", "Consulta de ginecologia", "Consulta"),
        ];
        BuscaDeEscolha.Filtrar(tipos, "USG").Select(o => o.Valor).Should().BeEquivalentTo(["usg", "usgm"], "a sigla acha o nome por extenso e o nome com a sigla");
        BuscaDeEscolha.Filtrar(tipos, "ecg").Select(o => o.Valor).Should().Equal(["ecg"]);
        BuscaDeEscolha.Filtrar(tipos, "diu").Select(o => o.Valor).Should().Equal(["diu"]);
        BuscaDeEscolha.Filtrar(tipos, "usg mama").Select(o => o.Valor).Should().Equal(["usgm"], "cada palavra ainda precisa aparecer");
        BuscaDeEscolha.Filtrar(tipos, "xqzw").Should().BeEmpty("sem sigla nem nome, nada");
    }
}
