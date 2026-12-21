using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Repasses = CDML.Web.Telas.Financeiro.Repasses;
using Cadastros = CDML.Web.Telas.Configuracao.Cadastros;

namespace CDML.Testes.Telas;

/// <summary>
/// Telas lidas por quem não é técnico (dados inventados): no Mês, quem tem regra do particular desde 07/12 não vê "Cadastrar regra"
/// pelos atendimentos de antes dela; em Clientes e fornecedores, o cadastro do repasse se diz "Profissional (recebe repasse)".
/// </summary>
public class AntesDaRegraTelaTests : ContextoDasTelas
{
    private static readonly Guid Com = Guid.NewGuid();
    private static readonly Guid Sem = Guid.NewGuid();

    [Fact]
    public void Atendimento_de_antes_da_regra_diz_desde_quando_vale_e_nao_manda_cadastrar_regra()
    {
        Services.AddSingleton<IRepasses>(new RepassesDoMes());
        Services.GetRequiredService<NavigationManager>().NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Repasses>();
        Esperar(t, () => t.FindAll("[data-linha-profissional]").Count == 2);

        var comRegra = t.Find("[data-linha-profissional='Dra. Exemplo Antes']");
        comRegra.QuerySelector("[data-antes-da-regra-frase]")!.TextContent.Should()
            .Be("21 antes de 07/12, quando a regra começa", "v123 (R3-15): a mesma frase do Dia, do mesmo motivo");
        comRegra.QuerySelector("[data-acao=vale-desde-na-linha]")!.GetAttribute("href").Should().Contain("profissional=", "leva aos valores dela, onde o \"Vale desde\" muda");
        comRegra.QuerySelector("[data-acao=regra-na-linha]").Should().BeNull("a regra existe: não há o que cadastrar");
        comRegra.QuerySelector("[data-sem-regra]").Should().BeNull();

        var semRegra = t.Find("[data-linha-profissional='Dr. Exemplo Sem']");
        semRegra.QuerySelector("[data-sem-regra]")!.TextContent.Should().Contain("Definir valores");
        semRegra.QuerySelector("[data-antes-da-regra]").Should().BeNull();

        // v122 (R2-3): o que fica fora diz o valor e o motivo; o atendido sem pagamento tem frase própria (antes não aparecia).
        semRegra.QuerySelector("[data-sem-regra]")!.TextContent.Should().StartWith("2 do particular sem regra, ").And.Contain("700,00");
        semRegra.QuerySelector("[data-sem-pagamento]")!.TextContent.Should().StartWith("1 sem pagamento no balcão (R$").And.Contain("350,00")
            .And.EndWith("): entra no mês em que o paciente pagar", "v123 (R3-16): diz quanto falta receber, como o RDO");
        comRegra.QuerySelector("[data-sem-pagamento]").Should().BeNull("ela não tem atendido sem pagamento no mês");
    }

    [Fact]
    public void Cadastro_criado_pelo_repasse_aparece_como_profissional_e_o_fornecedor_antigo_continua_fornecedor()
    {
        Services.AddScoped<ICadastros>(sp => new CadastrosComProfissional(ActivatorUtilities.CreateInstance<CadastrosDaPrevia>(sp)));
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/cadastros?aba=contrapartes");
        var t = RenderComponent<Cadastros>();
        Esperar(t, () => t.FindAll("tbody tr").Count >= 2);

        var linhas = t.FindAll("tbody tr");
        linhas.Single(l => l.TextContent.Contains("Dra. Exemplo Repasse")).TextContent.Should().Contain("Profissional (recebe repasse)");
        var antigo = linhas.Single(l => l.TextContent.Contains("Fornecedor Exemplo Antigo")).TextContent;
        antigo.Should().Contain("Fornecedor").And.NotContain("recebe repasse");
    }

    private sealed class CadastrosComProfissional(ICadastros real) : ICadastros
    {
        public Task<IReadOnlyList<Contraparte>> ContrapartesAsync(string busca, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Contraparte>>(
        [
            new Contraparte(Guid.NewGuid(), "Dra. Exemplo Repasse", null, PapelDaContraparte.Fornecedor, null, null, null, true, false, TipoDeCadastro.Profissional),
            new Contraparte(Guid.NewGuid(), "Fornecedor Exemplo Antigo", null, PapelDaContraparte.Fornecedor, null, null, null, true, false, TipoDeCadastro.Fornecedor),
        ]);

        public Task<IReadOnlyList<ContaFinanceira>> ContasAsync(CancellationToken ct = default) => real.ContasAsync(ct);
        public Task<ResultadoDaAcao> SalvarContaAsync(ContaFinanceira conta, CancellationToken ct = default) => real.SalvarContaAsync(conta, ct);
        public Task<IReadOnlyList<Categoria>> CategoriasAsync(CancellationToken ct = default) => real.CategoriasAsync(ct);
        public Task<ResultadoDaAcao> SalvarCategoriaAsync(Categoria categoria, CancellationToken ct = default) => real.SalvarCategoriaAsync(categoria, ct);
        public Task<ResultadoDaAcao> CarregarPlanoInicialAsync(CancellationToken ct = default) => real.CarregarPlanoInicialAsync(ct);
        public Task<IReadOnlyList<CentroDeCusto>> CentrosAsync(CancellationToken ct = default) => real.CentrosAsync(ct);
        public Task<ResultadoDaAcao> SalvarCentroAsync(CentroDeCusto centro, CancellationToken ct = default) => real.SalvarCentroAsync(centro, ct);
        public Task<ResultadoDaAcao> SalvarContraparteAsync(Contraparte contraparte, CancellationToken ct = default) => real.SalvarContraparteAsync(contraparte, ct);
        public Task<RespostaDeCnpj> ConsultarCnpjAsync(string cnpj, CancellationToken ct = default) => real.ConsultarCnpjAsync(cnpj, ct);
    }

    private sealed class RepassesDoMes : IRepasses
    {
        public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(
            new ResumoDosRepasses(ano, mes, 90m, 90m, 1, 0, null, 0, 0, 2, 1,
            [
                new ProfissionalNoRepasse(Com, "Dra. Exemplo Antes", null, 90m, SituacaoDoRepasse.AFechar, 0) { AntesDaRegra = 21, RegraDesde = new DateOnly(2026, 12, 7) },
                new ProfissionalNoRepasse(Sem, "Dr. Exemplo Sem", null, 0m, SituacaoDoRepasse.AFechar, 2) { ValorSemRegra = 700m, SemPagamento = 1, ValorSemPagamento = 350m },
            ]));

        public Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => Task.FromResult<PreviaDoRepasse?>(null);
        public Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RegraDeRepasseNaLista>>([]);
        public Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default) => Task.FromResult(new OpcoesDeRegraDeRepasse([], [], []));
        public Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<PreviaDoLoteDeRepasse> PreverLoteAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(new PreviaDoLoteDeRepasse(ano, mes, null, [], []));
        public Task<RespostaDoLote> FecharEmLoteAsync(PedidoDeFechamentoEmLote pedido, CancellationToken ct = default) => Task.FromResult(new RespostaDoLote(ResultadoDaAcao.Recusado("não usado"), null));
    }
}
