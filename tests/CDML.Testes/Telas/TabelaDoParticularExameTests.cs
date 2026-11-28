using Bunit;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v90 (dono, testado na produção): no "Novo preço", com o tipo Exame o 2º campo vira "Exame" e lista SÓ os exames do cadastro;
/// com Consulta ou Retorno, SÓ as especialidades. Trocar o tipo limpa a escolha que não vale mais. Sobre a prévia (dados fictícios).
/// </summary>
public class TabelaDoParticularExameTests : ContextoDasTelas
{
    private IRenderedComponent<TelaDaTabelaDoParticular> AbrirNovoPreco()
    {
        var t = RenderComponent<TelaDaTabelaDoParticular>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-acao=novo-preco]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=novo-preco]").Click());
        Esperar(t, () => t.FindAll("#np-especialidade").Count == 1);
        return t;
    }

    private static List<string> OpcoesDo(IRenderedComponent<TelaDaTabelaDoParticular> t, string id)
    {
        t.Find(id).Click();
        return t.FindAll($"[data-escolha-popout='{id.TrimStart('#')}'] [role=option] .campo-escolha__rotulo").Select(o => o.TextContent.Trim()).ToList();
    }

    [Fact]
    public async Task Com_Exame_so_exames_com_Consulta_so_especialidades()
    {
        var dados = await Services.GetRequiredService<ITabelaDoParticularNaTela>().LerAsync();
        var exames = dados.Exames.Select(e => e.Rotulo).ToList();
        exames.Should().NotBeEmpty("a prévia tem exames no cadastro");
        dados.Especialidades.Should().NotBeEmpty();

        var t = AbrirNovoPreco();
        // Consulta (o tipo que vem marcado): só especialidades, nenhum exame.
        t.FindAll("#np-exame").Should().BeEmpty();
        var daConsulta = OpcoesDo(t, "#np-especialidade");
        daConsulta.Should().BeEquivalentTo(dados.Especialidades);
        daConsulta.Should().NotIntersectWith(exames, "com Consulta, nenhum exame aparece");

        // Exame: o campo vira "Exame", busca "Nome do exame", e lista só exames.
        NaFila(t, () => t.Find("#np-tipo-Exame").Click());
        Esperar(t, () => t.FindAll("#np-exame").Count == 1);
        t.FindAll("#np-especialidade").Should().BeEmpty();
        t.Find("label[for=np-exame], #np-exame-rotulo").TextContent.Should().Contain("Exame");
        var doExame = OpcoesDo(t, "#np-exame");
        doExame.Should().BeEquivalentTo(exames);
        doExame.Should().NotIntersectWith(dados.Especialidades, "com Exame, nenhuma especialidade aparece");
        t.FindComponents<CDML.Web.Design.CampoEscolha>().Single(c => c.Instance.Id == "np-exame").Instance.Procurar.Should().Be("Nome do exame");
        t.FindAll("[data-foco]").Should().ContainSingle().Which.Id.Should().Be("np-exame", "o foco cai num botão dentro do pop-out");
    }

    [Fact]
    public void Trocar_o_tipo_limpa_a_escolha_que_nao_vale_mais()
    {
        var t = AbrirNovoPreco();
        var especialidade = OpcoesDo(t, "#np-especialidade")[0];
        NaFila(t, () => t.FindAll("[data-escolha-popout=np-especialidade] [role=option]")[0].Click());
        Esperar(t, () => t.Find("#np-especialidade").TextContent.Contains(especialidade, StringComparison.Ordinal));

        NaFila(t, () => t.Find("#np-tipo-Exame").Click());
        Esperar(t, () => t.FindAll("#np-exame").Count == 1);
        var exame = OpcoesDo(t, "#np-exame")[0];
        NaFila(t, () => t.FindAll("[data-escolha-popout=np-exame] [role=option]")[0].Click());
        Esperar(t, () => t.Find("#np-exame").TextContent.Contains(exame, StringComparison.Ordinal));

        NaFila(t, () => t.Find("#np-tipo-Consulta").Click());
        Esperar(t, () => t.FindAll("#np-especialidade").Count == 1);
        t.Find("#np-especialidade").TextContent.Should().NotContain(especialidade, "a especialidade de antes foi limpa ao ir para Exame");
        NaFila(t, () => t.Find("#np-tipo-Exame").Click());
        Esperar(t, () => t.FindAll("#np-exame").Count == 1);
        t.Find("#np-exame").TextContent.Should().NotContain(exame, "o exame foi limpo ao voltar para Consulta");
    }

    [Fact]
    public async Task O_preco_de_exame_fica_ligado_ao_exame_e_a_linha_mostra_o_nome_do_exame()
    {
        var tabela = Services.GetRequiredService<ITabelaDoParticularNaTela>();
        var dados = await tabela.LerAsync();
        var exame = dados.Exames[0];
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;

        var t = AbrirNovoPreco();
        NaFila(t, () => t.Find("#np-tipo-Exame").Click());
        Esperar(t, () => t.FindAll("#np-exame").Count == 1);
        t.Find("#np-exame").Click();
        NaFila(t, () => t.Find($"[data-escolha-popout=np-exame] [data-opcao='{exame.Id}']").Click());
        t.Find("#np-descricao").Input("Exame fictício de teste");
        t.Find("#np-valor").Change("123,45");
        NaFila(t, () => t.Find("[data-acao=confirmar-preco]").Click());
        Esperar(t, () => t.FindAll("tr[data-preco='Exame fictício de teste']").Count == 1);

        var linha = t.Find("tr[data-preco='Exame fictício de teste']");
        linha.QuerySelector("[data-exame]")!.TextContent.Trim().Should().Be(exame.Rotulo);
        linha.TextContent.Should().NotContain("só em");
        var gravado = (await tabela.LerAsync()).Precos.Single(p => p.Descricao == "Exame fictício de teste");
        (gravado.Tipo, gravado.TipoDeAtendimentoId, gravado.Especialidade, gravado.VigenteDe).Should().Be((TipoDeAgendamento.Exame, exame.Id, (string?)null, hoje));
    }

    [Fact]
    public async Task O_servico_recusa_especialidade_em_exame_e_exame_em_consulta()
    {
        var tabela = Services.GetRequiredService<ITabelaDoParticularNaTela>();
        var dados = await tabela.LerAsync();
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        var exame = dados.Exames[0].Id;
        var naoExame = dados.TiposDeAtendimento.First(t => dados.Exames.All(e => e.Id != t.Id)).Id;

        var r = await tabela.IncluirPrecoAsync(TipoDeAgendamento.Exame, null, null, "x", 10m, hoje, dados.Especialidades[0]);
        r.Erro("Especialidade").Should().NotBeNull("o erro fica junto do campo, não no aviso do topo");
        (await tabela.IncluirPrecoAsync(TipoDeAgendamento.Consulta, null, null, "x", 10m, hoje, null, exame)).Erro("TipoDeAtendimento").Should().NotBeNull();
        (await tabela.IncluirPrecoAsync(TipoDeAgendamento.Exame, null, null, "x", 10m, hoje, null, naoExame)).Erro("TipoDeAtendimento").Should().NotBeNull();
    }
}
