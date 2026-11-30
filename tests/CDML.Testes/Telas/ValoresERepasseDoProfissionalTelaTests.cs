using Bunit;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Rodada v88, o componente "Valores e repasse" do guia do profissional (contrato em Shared/CDML/guias-v88/CONTRATOS.md): só desenha
/// e devolve <see cref="ValoresDoProfissional"/>. Os valores de hoje vêm de um falso (dados inventados); quem grava é o "Cadastrar".
/// </summary>
public class ValoresERepasseDoProfissionalTelaTests : ContextoDasTelas
{
    private sealed class ValoresFalsos(ValoresDoProfissional hoje) : IGravacaoDosValoresDoProfissional
    {
        public List<(Guid?, string?)> Lidos { get; } = [];

        public Task<ValoresDoProfissional> LerAsync(Guid? profissionalId, string? especialidade, CancellationToken ct = default)
        {
            Lidos.Add((profissionalId, especialidade));
            return Task.FromResult(hoje);
        }

        public Task<Resultado> GravarAsync(Guid profissionalId, string? especialidade, ValoresDoProfissional valores, CancellationToken ct = default) =>
            throw new InvalidOperationException("O componente não grava: quem grava é o Cadastrar da Clínica.");
    }

    private ValoresFalsos Hoje(ValoresDoProfissional hoje)
    {
        var falso = new ValoresFalsos(hoje);
        Services.AddSingleton<IGravacaoDosValoresDoProfissional>(falso);
        return falso;
    }

    [Fact]
    public void Usar_este_devolve_nulo_e_outro_valor_devolve_o_digitado_com_o_repasse()
    {
        Hoje(new ValoresDoProfissional(300m, null, null, null));
        ValoresDoProfissional? devolvido = null;
        var t = RenderComponent<ValoresERepasseDoProfissional>(p => p
            .Add(c => c.Especialidade, "Clínica geral")
            .Add(c => c.ValoresChanged, v => devolvido = v));
        Esperar(t, () => t.FindAll("[data-precos]").Count == 1);

        // Consulta com preço: "Usar R$ 300,00" marcado. Retorno sem preço: campo vazio com o selo "sem preço".
        t.Find("#vp-consulta-modo-usar").GetAttribute("aria-checked").Should().Be("true");
        t.Find("#vp-consulta-modo-usar").TextContent.Should().Contain("300,00");
        t.Find("[data-preco=PrecoDoRetorno]").TextContent.Should().Contain("sem preço");
        t.Find("#vp-tipo-repasse-depois").GetAttribute("aria-checked").Should().Be("true");

        t.Find("#vp-consulta-modo-outro").Click();
        t.Find("#vp-consulta").Change("350,00");
        t.Find("#vp-retorno").Change("150,00");
        t.Find("#vp-tipo-repasse-Percentual").Click();
        t.Find("#vp-percentual").Input("50");
        devolvido.Should().Be(new ValoresDoProfissional(350m, 150m, TipoDeRepasse.Percentual, 50m));

        // Volta a "usar este": a consulta não muda (nulo); "Depois" no repasse: não mexe.
        t.Find("#vp-consulta-modo-usar").Click();
        t.Find("#vp-tipo-repasse-depois").Click();
        devolvido.Should().Be(new ValoresDoProfissional(null, 150m, null, null));
    }

    [Fact]
    public void Abre_com_o_que_ja_vale_relê_ao_trocar_a_especialidade_e_mostra_o_erro_do_cadastrar()
    {
        var falso = Hoje(new ValoresDoProfissional(300m, 150m, TipoDeRepasse.ValorFixo, 40m));
        var id = Guid.NewGuid();
        var t = RenderComponent<ValoresERepasseDoProfissional>(p => p
            .Add(c => c.ProfissionalId, id)
            .Add(c => c.Especialidade, "Clínica geral")
            .Add(c => c.Valores, new ValoresDoProfissional(320m, null, null, null))
            .Add(c => c.Erros, new Dictionary<string, string> { ["PrecoDaConsulta"] = "Informe o preço da consulta (zero ou mais, duas casas)." }));
        Esperar(t, () => t.FindAll("[data-repasse]").Count == 1);

        // O que veio do passo (Voltar/Próximo) manda: 320 em "Outro valor"; o repasse de hoje já vem marcado.
        t.Find("#vp-consulta-modo-outro").GetAttribute("aria-checked").Should().Be("true");
        t.Find("#vp-consulta").GetAttribute("value").Should().Be("320,00");
        t.Find("[data-preco=PrecoDaConsulta]").TextContent.Should().Contain("Informe o preço da consulta");
        t.Find("#vp-tipo-repasse-ValorFixo").GetAttribute("aria-checked").Should().Be("true");
        t.Find("#vp-fixo").GetAttribute("value").Should().Be("40,00");

        t.SetParametersAndRender(p => p.Add(c => c.Especialidade, "Pediatria"));
        Esperar(t, () => falso.Lidos.Count == 2);
        falso.Lidos.Should().Equal((id, "Clínica geral"), (id, "Pediatria"));
    }

    [Fact]
    public void Na_previa_o_passo_esta_registrado_e_le_o_motor_de_verdade()
    {
        Services.GetRequiredService<PassoDosValoresDoProfissional>().Componente.Should().Be(typeof(ValoresERepasseDoProfissional));
        Services.GetRequiredService<IGravacaoDosValoresDoProfissional>().Should().BeOfType<CDML.Aplicacao.Financeiro.Particular.GravacaoDosValoresDoProfissional>();
        var t = RenderComponent<ValoresERepasseDoProfissional>(p => p.Add(c => c.Especialidade, "Clínica geral"));
        Esperar(t, () => t.FindAll("[data-precos]").Count == 1 && t.FindAll("[data-repasse]").Count == 1);
        t.FindAll(".falha-ao-carregar, [data-valores-sem-permissao]").Should().BeEmpty();
    }

    private sealed class SemPrecoNemRepasse : CDML.Aplicacao.Portas.IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Recepção Fictícia Sem Financeiro";
        public bool Pode(string permissao) => permissao is not (CDML.Aplicacao.Recepcao.PermissoesDoParticular.ConfigurarTabelaDoParticular
            or PermissoesDoFinanceiro.ConfigurarRepasses);
    }

    [Fact]
    public void Sem_permissao_de_preco_nem_de_repasse_mostra_o_aviso_e_nao_quebra()
    {
        // v96.1 (regra atributo-solto, lição 42): o aviso passa data-valores-sem-permissao ao EstadoVazio. Sem o
        // CaptureUnmatchedValues dele, a aba caía para quem não cuida do financeiro, como a Regras de repasse na produção (v95.2).
        Services.AddSingleton<CDML.Aplicacao.Portas.IUsuarioAtual>(new SemPrecoNemRepasse());
        var t = RenderComponent<ValoresERepasseDoProfissional>(p => p.Add(c => c.Especialidade, "Clínica geral"));
        t.Find("[data-valores-sem-permissao]").TextContent.Should().Contain("ficam com a gestão");
    }
}
