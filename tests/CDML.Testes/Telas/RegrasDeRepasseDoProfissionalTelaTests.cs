using Bunit;
using Bunit.TestDoubles;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Telas;

/// <summary>
/// v93 (dono, adendo C): o repasse junto do profissional. As regras de repasse (padrão, por atendimento ou procedimento, por
/// convênio) ficam na aba "Valores e repasse" do profissional; Financeiro › Repasses fica só com o fechamento do mês. Sobre a
/// prévia (dados inventados; hoje é 12/11/2026).
/// </summary>
public class RegrasDeRepasseDoProfissionalTelaTests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();

    private async Task<Guid> ProfissionalDaPreviaAsync(string nome) =>
        (await Services.GetRequiredService<IRepasses>().RegrasAsync(true)).First(r => r.Profissional == nome).ProfissionalId;

    private static string Texto(AngleSharp.Dom.IElement e) => System.Text.RegularExpressions.Regex.Replace(e.TextContent, @"\s+", " ").Trim();

    private IRenderedComponent<RegrasDeRepasseDoProfissional> Abrir(Guid profissional)
    {
        var t = RenderComponent<RegrasDeRepasseDoProfissional>(p => p.Add(c => c.ProfissionalId, profissional));
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-regras-do-profissional]").Count == 1);
        return t;
    }

    [Fact]
    public async Task Mostra_so_as_regras_do_profissional_inclui_no_lugar_com_a_recusa_junto_do_campo_e_encerra_com_data()
    {
        var helena = await ProfissionalDaPreviaAsync("Dra. Helena Prado");
        var todas = (await Services.GetRequiredService<IRepasses>().RegrasAsync(true));
        var dela = todas.Count(r => r.ProfissionalId == helena && r.VigenteAte is null);
        todas.Select(r => r.ProfissionalId).Distinct().Should().HaveCountGreaterThan(1, "a prévia tem regras de mais de um profissional");

        var t = Abrir(helena);
        t.FindAll("[data-regra-de]").Should().HaveCount(dela).And.OnlyContain(l => l.GetAttribute("data-regra-de") == "Dra. Helena Prado",
            "a aba do profissional mostra só as regras dele");
        t.FindAll("[data-regra-de]").Select(Texto).Should().Contain(x => x.StartsWith("50% do faturado nos convênios", StringComparison.Ordinal));

        // A encerrada fica escondida até pedir; não some.
        t.Find("[data-filtro-encerradas]").Change(true);
        Esperar(t, () => t.FindAll("[data-regra-de]").Count == dela + 1);
        t.FindAll("[data-regra-de]").Select(Texto).Should().Contain(x => x.Contains("45% do faturado", StringComparison.Ordinal) && x.Contains("Encerrada", StringComparison.Ordinal));

        // Nova regra NO LUGAR (está dentro do pop-out do Editar: nunca pop-out sobre pop-out). Não pede o profissional: é este.
        NaFila(t, () => t.Find("[data-acao=nova-regra]").Click());
        Esperar(t, () => t.FindAll("[data-form-da-regra]").Count == 1);
        t.FindAll("[data-flutuante]").Should().BeEmpty("o formulário abre no lugar");
        t.FindAll("#rg-profissional").Should().BeEmpty("o profissional é o da aba");
        NaFila(t, () => t.Find("[data-acao=salvar-regra]").Click());
        Esperar(t, () => t.FindAll("#rg-valor-erro").Count == 1);
        t.Find("#rg-valor-erro").TextContent.Should().Be("Informe o percentual, como 60 ou 37,5.");
        t.Find("#rg-base-erro").TextContent.Should().Be("Escolha se o repasse é sobre o faturado ou sobre o recebido.");
        t.Find("#rg-de-erro").TextContent.Should().Be("Informe a partir de quando a regra vale.");

        NaFila(t, () => t.Find("#rg-procedimento").Click());
        NaFila(t, () => t.Find("[data-escolha-popout=rg-procedimento] [data-opcao='10101012']").Click());
        t.Find("#rg-valor").Input("37,5");
        NaFila(t, () => t.Find($"#rg-base-{nameof(BaseDoRepasse.Recebido)}").Click());
        t.Find("#rg-de").Change("01/12/2026");
        NaFila(t, () => t.Find("[data-acao=salvar-regra]").Click());
        Esperar(t, () => t.FindAll("[data-form-da-regra]").Count == 0);
        Esperar(t, () => t.FindAll("[data-regra-de]").Count == dela + 2);
        t.FindAll("[data-regra-de]").Select(Texto).Should().Contain(x => x.StartsWith("37,5% do recebido", StringComparison.Ordinal) && x.Contains("Ainda não vale", StringComparison.Ordinal));
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Regra de repasse cadastrada.");
        (await Services.GetRequiredService<IRepasses>().RegrasAsync(true))
            .Should().Contain(r => r.ProfissionalId == helena && r.Valor == 37.5m, "a regra nova é do profissional da aba");

        // Encerrar no lugar: sem a data, a frase junto do campo; com a data, a regra fica com o fim.
        var linha = t.FindAll("[data-regra-de]").First(l => Texto(l).StartsWith("50% do faturado nos convênios", StringComparison.Ordinal));
        NaFila(t, () => linha.QuerySelector("[data-acao=encerrar-regra]")!.Click());
        Esperar(t, () => t.FindAll("#re-ate").Count == 1);
        t.FindAll("[data-acao=encerrar-regra], [data-acao=nova-regra]").Should().BeEmpty("um ato por vez");
        NaFila(t, () => t.Find("[data-acao=confirmar-encerrar]").Click());
        Esperar(t, () => t.FindAll("#re-ate-erro").Count == 1);
        t.Find("#re-ate-erro").TextContent.Should().Be("Informe o último dia em que a regra vale.");
        t.Find("#re-ate").Change("30/11/2026");
        NaFila(t, () => t.Find("[data-acao=confirmar-encerrar]").Click());
        Esperar(t, () => t.FindAll("#re-ate").Count == 0);
        t.FindAll("[data-regra-de]").Select(Texto).Should().Contain(x => x.StartsWith("50% do faturado nos convênios", StringComparison.Ordinal) && x.Contains("01/08/2025 a 30/11/2026", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Regra_so_do_particular_pede_o_atendimento_e_o_calculo_e_nao_pede_convenio_nem_faturado()
    {
        var t = Abrir(await ProfissionalDaPreviaAsync("Bruna Teixeira"));
        NaFila(t, () => t.Find("[data-acao=nova-regra]").Click());
        Esperar(t, () => t.FindAll("#rg-origem").Count == 1);
        t.FindAll("#rg-base, #rg-convenio").Should().HaveCount(2);
        t.FindAll("[data-campos-do-particular]").Should().BeEmpty();

        NaFila(t, () => t.Find("#rg-origem-Particular").Click());
        Esperar(t, () => t.FindAll("[data-campos-do-particular]").Count == 1);
        t.FindAll("#rg-atendimento, #rg-calculo").Should().HaveCount(2);
        t.FindAll("#rg-base, #rg-convenio").Should().BeEmpty("no particular, o repasse é sobre o dinheiro que entrou e não há convênio");
        NaFila(t, () => t.Find("[data-acao=cancelar-regra]").Click());
        Esperar(t, () => t.FindAll("[data-form-da-regra]").Count == 0);
    }

    [Fact]
    public async Task Convenio_sem_guia_deixa_escolher_o_tipo_de_atendimento_e_o_convenio_com_guia_nao()
    {
        var bruna = await ProfissionalDaPreviaAsync("Bruna Teixeira");
        var repasses = Services.GetRequiredService<IRepasses>();
        var opcoes = await repasses.OpcoesDeRegraAsync();
        var semGuia = opcoes.ConveniosDoBalcao.Should().ContainSingle().Subject;
        var comGuia = opcoes.Convenios.First(c => c.Id != semGuia).Id;
        var tipo = opcoes.Procedimentos.First(p => p.Grupo == GrupoDoProcedimento.TipoDeAtendimento);
        var t = Abrir(bruna);
        NaFila(t, () => t.Find("[data-acao=nova-regra]").Click());
        Esperar(t, () => t.FindAll("#rg-convenio").Count == 1);

        void Escolher(string campo, string valor)
        {
            NaFila(t, () => t.Find($"#{campo}").Click());
            NaFila(t, () => t.Find($"[data-escolha-popout={campo}] [data-opcao='{valor}']").Click());
        }

        // Sem guia: paga no balcão. O tipo de atendimento aparece, o "faturado" não.
        Escolher("rg-convenio", semGuia.ToString());
        Esperar(t, () => t.FindAll("#rg-calculo").Count == 1);
        t.FindAll("#rg-base").Should().BeEmpty();
        Escolher("rg-procedimento", tipo.Codigo);

        // Trocar para o convênio com guia tira o tipo escolhido e devolve o "Sobre".
        Escolher("rg-convenio", comGuia.ToString());
        Esperar(t, () => t.FindAll("#rg-base").Count == 1);
        t.FindAll("#rg-calculo").Should().BeEmpty();
        Texto(t.Find("#rg-procedimento")).Should().NotContain(tipo.Descricao);
        NaFila(t, () => t.Find("#rg-procedimento").Click());
        t.FindAll($"[data-escolha-popout=rg-procedimento] [data-opcao='{tipo.Codigo}']").Should().BeEmpty();
        NaFila(t, () => t.Find("#rg-procedimento").Click());

        Escolher("rg-convenio", semGuia.ToString());
        Escolher("rg-procedimento", tipo.Codigo);
        NaFila(t, () => t.Find("#rg-tipo-ValorFixo").Click());
        Esperar(t, () => t.FindAll("#rg-valor").Count == 1);
        t.Find("#rg-valor").Change("81,00");
        t.Find("#rg-de").Change("01/12/2026");
        NaFila(t, () => t.Find("[data-acao=salvar-regra]").Click());
        Esperar(t, () => t.FindAll("[data-form-da-regra]").Count == 0);
        (await repasses.RegrasAsync(true)).Should().Contain(r => r.ProfissionalId == bruna && r.Valor == 81m && r.Alcance.StartsWith(tipo.Descricao, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Quem_nao_configura_repasse_ve_as_regras_sem_as_acoes()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var helena = await ProfissionalDaPreviaAsync("Dra. Helena Prado");
        var t = Abrir(helena);
        t.FindAll("[data-regra-de]").Should().NotBeEmpty();
        t.FindAll("[data-acao=nova-regra], [data-acao=encerrar-regra]").Should().BeEmpty();
    }

    [Fact]
    public async Task A_aba_valores_e_repasse_traz_as_regras_so_no_editar_e_nao_no_guia_novo()
    {
        var helena = await ProfissionalDaPreviaAsync("Dra. Helena Prado");
        var editar = RenderComponent<ValoresERepasseDoProfissional>(p => p.Add(c => c.ProfissionalId, helena).Add(c => c.Especialidade, "Clínica geral"));
        Esperar(editar, () => editar.FindAll("[data-repasse]").Count == 1 && editar.FindAll("[data-regras-do-profissional] [data-regra-de]").Count > 0);
        editar.Find("[data-repasse]").TextContent.Should().NotContain("em Repasses", "as regras não ficam mais em Repasses");

        var novo = RenderComponent<ValoresERepasseDoProfissional>(p => p.Add(c => c.Especialidade, "Clínica geral"));
        Esperar(novo, () => novo.FindAll("[data-repasse]").Count == 1);
        novo.FindAll("[data-regras-do-profissional]").Should().BeEmpty("no guia novo ainda não há profissional para ligar a regra");
        novo.Find("[data-repasse]").TextContent.Should().Contain("Depois de cadastrar, o valor de cada atendimento e convênio fica em Repasses › Valores do repasse");
    }

    [Fact]
    public void Repasses_fica_so_com_o_fechamento_e_a_visao_antiga_de_regras_leva_a_equipe()
    {
        Nav.NavigateTo("repasses?visao=mes");
        var t = RenderComponent<CDML.Web.Telas.Financeiro.Repasses>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-profissional]").Count > 0);
        t.FindAll("#aba-regras, [data-acao=nova-regra], [data-regra-de], [role=tablist]").Should().BeEmpty("as regras saíram da tela de Repasses");
        t.FindAll("#repasses-mes").Should().ContainSingle("o fechamento do mês continua");

        Nav.NavigateTo("repasses?aba=regras");
        RenderComponent<CDML.Web.Telas.Financeiro.Repasses>();
        Nav.Uri.Should().EndWith("configuracao/equipe");
        Nav.History.First().Options.ReplaceHistoryEntry.Should().BeTrue("a rota velha não fica no histórico");
    }

    [Fact]
    public async Task A_equipe_abre_o_profissional_direto_na_aba_valores_e_repasse_pelo_endereco()
    {
        var equipe = await Services.GetRequiredService<IProfissionalCompletoNaTela>().EquipeAsync(false);
        var id = equipe.First(m => m.ProfissionalId is not null).ProfissionalId!.Value;
        Nav.NavigateTo($"configuracao/equipe?profissional={id}&aba=valores");
        var t = RenderComponent<CDML.Web.Telas.Configuracao.Equipe>();
        Esperar(t, () => t.FindAll("[data-aba-do-profissional=valores]").Count == 1);

        // Prova negativa: sem o endereço, a Equipe abre na lista, sem pop-out.
        Nav.NavigateTo("configuracao/equipe");
        var lista = RenderComponent<CDML.Web.Telas.Configuracao.Equipe>();
        Esperar(lista, () => lista.FindAll("[data-acao=editar]").Count > 0);
        lista.FindAll("[data-aba-do-profissional]").Should().BeEmpty();
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Camila Financeiro";
        public bool Pode(string permissao) => permissao is P.Ver;
    }

    [Fact]
    public void Profissional_sem_regra_abre_a_tela_com_o_aviso_e_nao_quebra()
    {
        // v95.2 (produção, 30/11): a aba quebrava 3 vezes seguidas quando o profissional ainda não tinha regra.
        var t = RenderComponent<RegrasDeRepasseDoProfissional>(p => p.Add(c => c.ProfissionalId, Guid.NewGuid()));
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-sem-regras]").Count == 1);
        t.Find("[data-sem-regras]").TextContent.Should().Contain("Nenhuma regra de repasse");
    }
}
