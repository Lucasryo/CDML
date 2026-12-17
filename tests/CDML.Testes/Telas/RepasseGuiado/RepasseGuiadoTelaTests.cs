using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Financeiro.Repasses;

namespace CDML.Testes.Telas;

/// <summary>
/// Issue #10: o fechamento guiado do repasse do mês no mesmo pop-out, em três passos da Trilha viva (Conferir → Confirmar →
/// Pronto). Dados inventados; hoje é 12/11/2026 e a competência de partida é outubro.
/// </summary>
public class RepasseGuiadoTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> AbrirProfissional()
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);
        NaFila(t, () => t.Find("[data-profissional]").Click());
        Esperar(t, () => t.FindAll("[data-passos-do-fechamento]").Count == 1);
        return t;
    }

    [Fact]
    public void Com_aviso_confere_confirma_com_vencimento_e_categoria_prontos_e_mostra_a_conta_gerada()
    {
        var falso = new RepassesGuiados(new ItemDaConferencia(NivelDaConferencia.Aviso, AssuntoDaConferencia.SemRegra,
            "2 atendimentos sem regra de repasse ficam de fora deste fechamento."));
        Services.AddSingleton<IRepasses>(falso);
        var camada = RenderComponent<CamadaDeDialogos>();
        var t = AbrirProfissional();

        t.Find("[data-passos-do-fechamento]").GetAttribute("data-passo").Should().Be("confirmar");
        t.Find("[data-conferencia]").GetAttribute("data-conferencia").Should().Be(nameof(NivelDaConferencia.Aviso));
        t.Find("[data-conferencia-titulo]").TextContent.Should().Contain("Atenção").And.Contain("R$");
        t.Find("[data-item-da-conferencia=SemRegra]").TextContent.Should().Contain("sem regra de repasse");
        t.Find("[data-acao=conferencia-cadastrar-regra]").GetAttribute("href")
            .Should().Be($"configuracao/equipe?profissional={RepassesGuiados.Profissional}&aba=valores");
        t.Find("[data-trilha-do-fechamento]").TextContent.Should().Contain("Conferir antes de fechar").And.Contain("Conta a pagar gerada");

        // Confirmar: o vencimento e a categoria já vêm preenchidos; o aviso não impede.
        t.Find("[data-confirmar] #rp-vencimento").GetAttribute("value").Should().Be("20/11/2026");
        t.Find("#rp-categoria option[selected]").TextContent.Should().Be("5.01 Repasses");
        t.Find("[data-acao=fechar-repasse]").HasAttribute("disabled").Should().BeFalse();

        t.Find("[data-acao=fechar-repasse]").Click();
        camada.WaitForElement("[data-sim]").Click();
        Esperar(t, () => t.FindAll("[data-pronto]").Count == 1);
        falso.Pedidos.Should().ContainSingle().Which.Should().Be(
            new PedidoDeFechamentoDeRepasse(RepassesGuiados.Profissional, 2026, 10, new DateOnly(2026, 11, 20), RepassesGuiados.Categoria));

        t.Find("[data-passos-do-fechamento]").GetAttribute("data-passo").Should().Be("pronto");
        t.Find("[data-pronto]").TextContent.Should().Contain("90,00").And.Contain("20/11/2026");
        t.Find("[data-acao=pronto-ver-conta]").GetAttribute("href").Should().StartWith("pagar").And.NotContain("acao=pagar");
        t.Find("[data-acao=pronto-registrar-pagamento]").GetAttribute("href").Should().Contain("acao=pagar");
        t.FindAll("[data-confirmar]").Should().BeEmpty("depois de fechado não há mais o que confirmar");
    }

    [Fact]
    public void Com_bloqueio_diz_o_que_impede_e_nao_deixa_fechar()
    {
        var falso = new RepassesGuiados(new ItemDaConferencia(NivelDaConferencia.Bloqueio, AssuntoDaConferencia.AcimaDaBase,
            "O repasse (R$ 150,00) passa do que entrou (R$ 100,00). Regra usada: R$ 150,00 por consulta. Confira se está certa."));
        Services.AddSingleton<IRepasses>(falso);
        var t = AbrirProfissional();

        t.Find("[data-passos-do-fechamento]").GetAttribute("data-passo").Should().Be("conferir");
        t.Find("[data-conferencia-titulo]").TextContent.Should().Contain("Não dá para fechar ainda");
        t.Find("[data-item-da-conferencia=AcimaDaBase]").GetAttribute("data-nivel").Should().Be(nameof(NivelDaConferencia.Bloqueio));
        t.Find("[data-item-da-conferencia=AcimaDaBase]").TextContent.Should().Contain("Regra usada");
        t.FindAll("[data-confirmar]").Should().BeEmpty("com bloqueio o passo de confirmar não abre");
        t.Find("[data-acao=fechar-repasse]").HasAttribute("disabled").Should().BeTrue();
        falso.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public void Sem_conferencia_do_servico_fica_o_fechamento_de_antes()
    {
        Services.AddSingleton<IRepasses>(new RepassesGuiados(null));
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);
        NaFila(t, () => t.Find("[data-profissional]").Click());
        Esperar(t, () => t.FindAll("[data-campos-do-fechamento]").Count == 1);
        t.FindAll("[data-passos-do-fechamento]").Should().BeEmpty();
    }

    /// <summary>Um profissional a fechar com uma conferência fixa (ou nenhuma); depois do fechamento o detalhe volta fechado.</summary>
    private sealed class RepassesGuiados(ItemDaConferencia? item) : IRepasses
    {
        public static readonly Guid Profissional = Guid.NewGuid();
        public static readonly Guid Categoria = Guid.NewGuid();

        private readonly bool _semConferencia = item is null;

        public List<PedidoDeFechamentoDeRepasse> Pedidos { get; } = [];

        private bool Fechado => Pedidos.Count > 0;

        public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(
            new ResumoDosRepasses(ano, mes, 90m, Fechado ? 0 : 90m, Fechado ? 0 : 1, 0, null, 0, 0, 0, 0,
                [new ProfissionalNoRepasse(Profissional, "Dra. Exemplo Guiado", null, 90m, Fechado ? SituacaoDoRepasse.Fechado : SituacaoDoRepasse.AFechar, 1)]));

        public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => Task.FromResult<PreviaDoRepasse?>(
            new PreviaDoRepasse(Profissional, "Dra. Exemplo Guiado", null, ano, mes, Fechado ? SituacaoDoRepasse.Fechado : SituacaoDoRepasse.AFechar,
                "Regra vigente desde 01/01/2026: 60% do faturado.",
                [new OrigemDoRepasse("Consulta em consultório", "Particular · 1 atendimento", BaseDoRepasse.Faturado, 150m, "60%", 90m, 1)], [], 90m, null,
                [new OpcaoDeLista(Categoria, "5.01 Repasses")],
                Fechado ? new RepasseFechado(Guid.NewGuid(), new DateTimeOffset(2026, 11, 12, 9, 0, 0, TimeSpan.FromHours(-3)), "Renata Gestora", Guid.NewGuid(), new DateOnly(2026, 11, 20))
                { Conta = "Repasse de outubro de 2026 · Dra. Exemplo Guiado" } : null));

        public Task<ConferenciaDoRepasse?> ConferirAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => Task.FromResult(_semConferencia
            ? null
            : new ConferenciaDoRepasse(Profissional, "Dra. Exemplo Guiado", "outubro de 2026", 90m, 150m, 1, "Regra vigente desde 01/01/2026: 60% do faturado.",
                [item!], new DateOnly(2026, 11, 20)));

        public Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(ResultadoDaAcao.Feito("Repasse fechado: a conta a pagar foi gerada."));
        }

        public Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RegraDeRepasseNaLista>>([]);
        public Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default) => Task.FromResult(new OpcoesDeRegraDeRepasse([], [], []));
        public Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<PreviaDoLoteDeRepasse> PreverLoteAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(new PreviaDoLoteDeRepasse(ano, mes, null, [], []));
        public Task<RespostaDoLote> FecharEmLoteAsync(PedidoDeFechamentoEmLote pedido, CancellationToken ct = default) => Task.FromResult(new RespostaDoLote(ResultadoDaAcao.Recusado("não usado"), null));
    }
}
