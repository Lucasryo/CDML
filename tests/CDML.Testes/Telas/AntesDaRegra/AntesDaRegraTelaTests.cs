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

        // v123 (R3-4): na linha, só o selo e uma linha curta; nenhuma frase longa nem link espremido na Situação.
        var comRegra = t.Find("[data-linha-profissional='Dra. Exemplo Antes']");
        comRegra.QuerySelector("[data-motivo-curto]")!.TextContent.Should().Be("21 fora");
        var semRegra = t.Find("[data-linha-profissional='Dr. Exemplo Sem']");
        semRegra.QuerySelector("[data-motivo-curto]")!.TextContent.Should().Be("2 sem regra · 1 sem pagamento");
        t.FindAll("[data-profissionais] tbody :is([data-antes-da-regra-frase], [data-sem-regra], [data-sem-pagamento], .repasses__situacao a)").Should().BeEmpty("a frase inteira e os links moram no pop-out");

        // O pop-out da profissional diz a frase inteira e leva ao "Vale desde".
        NaFila(t, () => t.Find("[data-profissional='Dra. Exemplo Antes']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-regra]").Count == 1);
        t.Find("[data-detalhe] [data-antes-da-regra-frase]").TextContent.Should()
            .Be("21 antes de 07/12, quando a regra começa", "v123 (R3-15): a mesma frase do Dia, do mesmo motivo");
        t.Find("[data-detalhe] [data-acao=vale-desde]").GetAttribute("href").Should().Contain("profissional=", "leva aos valores dela, onde o \"Vale desde\" muda");
        t.FindAll("[data-detalhe] [data-sem-regra], [data-detalhe] [data-sem-pagamento], [data-acao=regra-do-profissional]").Should().BeEmpty("a regra existe e ela não tem atendido sem pagamento");
        NaFila(t, () => t.Find("[data-flutuante=repasse-do-profissional] .flutua__pe button:not([data-mais-acoes])").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-profissional]").Count == 0);

        // v122 (R2-3): o que fica fora diz o valor e o motivo; o atendido sem pagamento tem frase própria.
        NaFila(t, () => t.Find("[data-profissional='Dr. Exemplo Sem']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-regra]").Count == 1 && t.Find("[data-flutuante=repasse-do-profissional] h2").TextContent == "Dr. Exemplo Sem");
        t.Find("[data-detalhe] [data-sem-regra]").TextContent.Trim().Should().StartWith("2 do particular sem regra, ").And.Contain("700,00");
        t.Find("[data-detalhe] [data-sem-pagamento]").TextContent.Trim().Should().StartWith("1 sem pagamento no balcão (R$").And.Contain("350,00")
            .And.EndWith("): entra no mês em que o paciente pagar", "v123 (R3-16): diz quanto falta receber, como o RDO");
        t.Find("[data-acao=regra-do-profissional]").GetAttribute("href").Should().Contain("profissional=");
        t.FindAll("[data-detalhe] [data-antes-da-regra], [data-detalhe] [data-convenio-a-receber]").Should().BeEmpty();
    }

    /// <summary>v123 (R3-14 e R3-15): o detalhe que já diz "de antes da regra" e a guia que espera não se repetem com a frase da linha.</summary>
    [Fact]
    public void O_popout_nao_diz_duas_vezes_o_de_antes_da_regra_nem_a_guia_que_espera()
    {
        Services.AddSingleton<IRepasses>(new RepassesDoMes
        {
            Convenio = 3,
            DeFora = [new ForaDoRepasse(MotivoDeFicarDeFora.AguardandoPagamento, 1, 150m, "1 guia espera o convênio.")],
            Particular = [new ForaDoRepasse(MotivoDeFicarDeFora.SemRegra, 21, 3610m, "21 atendimentos de antes de 07/12/2026.")
                { DoParticular = true, MotivoDoParticular = MotivoDoParticularDeFora.SemRegra, AntesDaRegra = true }],
        });
        Services.GetRequiredService<NavigationManager>().NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Repasses>();
        Esperar(t, () => t.FindAll("[data-linha-profissional]").Count == 2);
        t.Find("[data-linha-profissional='Dra. Exemplo Antes'] [data-motivo-curto]").TextContent.Should().Be("21 fora · 3 de convênio", "o de convênio também tem linha");

        NaFila(t, () => t.Find("[data-profissional='Dra. Exemplo Antes']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-regra]").Count == 1);
        t.FindAll("[data-detalhe] [data-antes-da-regra]").Should().ContainSingle().Which.TextContent.Should().Contain("21 atendimentos de antes de 07/12/2026.").And.NotContain("anterior", "os 21 são os da linha");
        t.FindAll("[data-detalhe] [data-acao=vale-desde]").Should().ContainSingle();
        t.FindAll("[data-acao=regra-do-profissional]").Should().BeEmpty("a regra existe: muda-se o \"Vale desde\"");
        t.Find("[data-detalhe] [data-convenio-a-receber]").TextContent.Trim().Should().StartWith("2 de convênio (R$").And.Contain("300,00")
            .And.EndWith("): entram quando o convênio pagar", "a guia que espera já tem frase própria: não conta de novo");
        t.FindAll("[data-detalhe] [data-aviso-acoes]").Should().ContainSingle("só o aviso com saída tem lugar para o botão");
    }

    /// <summary>v123: a linha conta o mês escolhido e o detalhe traz também o de meses anteriores: a diferença é dita, não parece erro.</summary>
    [Theory]
    [InlineData(22, "1 é de mês anterior.")]
    [InlineData(25, "4 são de meses anteriores.")]
    public void O_popout_diz_quantos_de_antes_da_regra_sao_de_meses_anteriores(int noDetalhe, string frase)
    {
        Services.AddSingleton<IRepasses>(new RepassesDoMes
        {
            Particular = [new ForaDoRepasse(MotivoDeFicarDeFora.SemRegra, noDetalhe, 3610m, $"{noDetalhe} atendimentos de antes de 07/12/2026.")
                { DoParticular = true, MotivoDoParticular = MotivoDoParticularDeFora.SemRegra, AntesDaRegra = true }],
        });
        Services.GetRequiredService<NavigationManager>().NavigateTo("repasses?visao=mes");
        var t = RenderComponent<Repasses>();
        Esperar(t, () => t.FindAll("[data-linha-profissional]").Count == 2);
        t.Find("[data-linha-profissional='Dra. Exemplo Antes'] [data-motivo-curto]").TextContent.Should().Be("21 fora");

        NaFila(t, () => t.Find("[data-profissional='Dra. Exemplo Antes']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-regra]").Count == 1);
        t.Find("[data-detalhe] [data-antes-da-regra]").TextContent.Should().Contain($"{noDetalhe} atendimentos de antes de 07/12/2026. {frase}");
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
        public int Convenio { get; init; }
        public IReadOnlyList<ForaDoRepasse> DeFora { get; init; } = [];
        public IReadOnlyList<ForaDoRepasse> Particular { get; init; } = [];

        public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(
            new ResumoDosRepasses(ano, mes, 90m, 90m, 1, 0, null, 0, 0, 2, 1,
            [
                new ProfissionalNoRepasse(Com, "Dra. Exemplo Antes", null, 90m, SituacaoDoRepasse.AFechar, 0) { AntesDaRegra = 21, RegraDesde = new DateOnly(2026, 12, 7), ConvenioAReceber = Convenio, ValorConvenioAReceber = 150m * Convenio },
                new ProfissionalNoRepasse(Sem, "Dr. Exemplo Sem", null, 0m, SituacaoDoRepasse.AFechar, 2) { ValorSemRegra = 700m, SemPagamento = 1, ValorSemPagamento = 350m },
            ]));

        public Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => Task.FromResult<PreviaDoRepasse?>(
            new PreviaDoRepasse(profissionalId, profissionalId == Com ? "Dra. Exemplo Antes" : "Dr. Exemplo Sem", null, ano, mes, SituacaoDoRepasse.AFechar,
                "Regra do particular desde 07/12/2026: 50% do recebido.", [], DeFora, profissionalId == Com ? 90m : 0m, null, [], null) { ParticularDeFora = Particular });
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
