using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v101 (Chefe, 02/12/2026): trocar por um mais barato depois de atendido ou pago, sem a permissão de ajustar o valor, a prévia
/// explica, "Trocar atendimento" fica desabilitado e a tela oferece "Pedir ao gerente". O repasse já fechado aparece como aviso.
/// </summary>
public class TrocaPedeOGerenteTelaTests : ContextoDasTelas
{
    private readonly TrocaFalsa _troca = new();

    public TrocaPedeOGerenteTelaTests() => Services.AddSingleton<ITrocaDeAtendimentoNaTela>(_troca);

    public sealed class TrocaFalsa : ITrocaDeAtendimentoNaTela
    {
        public static readonly Guid Barato = Guid.NewGuid();
        public static readonly Guid Caro = Guid.NewGuid();
        public string? PedeOGerente { get; set; } = "Trocar por um atendimento mais barato depois de pago é como dar desconto: só quem ajusta o valor do atendimento (a gerência) faz. Peça ao gerente.";
        public int Pedidos { get; private set; }
        public int Trocas { get; private set; }

        public Task<TrocaNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default) => Task.FromResult<TrocaNaTela?>(new TrocaNaTela(agendamentoId,
            "Paciente Fictícia", "Dra. Fictícia", new DateOnly(2026, 11, 12), new TimeOnly(9, 0), false, Caro, "Consulta com preventivo", false, 250m, 250m, null, null,
            [new OpcaoDeTroca(Barato, "Consulta sem preventivo", TipoDeAgendamento.Consulta, 30, 180m)]));

        /// <summary>v114: verdadeiro, o tipo novo não tem preço e a conta já tem pagamento (a prévia pede o valor combinado).</summary>
        public bool SemPreco { get; set; }
        public decimal? ValorDaTroca { get; private set; }

        public Task<TrocaNaResposta> PreverTrocaAsync(Guid agendamentoId, Guid? tipoId, decimal? valorInformado = null, CancellationToken ct = default) =>
            Task.FromResult(SemPreco ? PreviaSemPreco(valorInformado) : new TrocaNaResposta(new ResultadoDaAcao(true, "Prévia pronta.", new Dictionary<string, string>()), new PreviaDaTroca("Consulta com preventivo",
                "Consulta sem preventivo", 250m, 180m, 250m, 0m, 70m, false, null, null,
                "O repasse de Dra. Fictícia deste atendimento já foi fechado: a diferença (−R$ 20,00) entra como ajuste no repasse de 12/2026.", PedeOGerente)));

        public Task<TrocaNaResposta> TrocarAsync(Guid agendamentoId, Guid? tipoId, decimal? valorInformado = null, CancellationToken ct = default)
        {
            if (SemPreco && valorInformado is null)
            {
                return Task.FromResult(new TrocaNaResposta(new ResultadoDaAcao(false, "Confira o valor.",
                    new Dictionary<string, string> { ["Valor"] = "Informe o valor combinado." }), null));
            }

            Trocas++;
            ValorDaTroca = valorInformado;
            return PreverTrocaAsync(agendamentoId, tipoId, valorInformado, ct);
        }

        private static TrocaNaResposta PreviaSemPreco(decimal? valor) => new(new ResultadoDaAcao(true, "Prévia pronta.", new Dictionary<string, string>()),
            valor is { } v
                ? new PreviaDaTroca("Consulta com preventivo", "Consulta sem preventivo", 250m, v, 250m, Math.Max(0m, v - 250m), Math.Max(0m, 250m - v), false, null, null)
                : new PreviaDaTroca("Consulta com preventivo", "Consulta sem preventivo", 250m, null, 250m, 0m, 0m, false,
                    "\"Consulta sem preventivo\" não tem preço na tabela: informe o valor combinado.", null, PedeValor: true));

        public Task<TrocaNaResposta> PreverAjusteAsync(Guid agendamentoId, decimal? valor, CancellationToken ct = default) => throw new InvalidOperationException("Não usado.");

        public Task<TrocaNaResposta> AjustarValorAsync(Guid agendamentoId, decimal? valor, MotivoDoAjusteDeValor? motivo, string? detalhe, CancellationToken ct = default) =>
            throw new InvalidOperationException("Não usado.");

        public Task<ResultadoDaAcao> PedirAoGerenteAsync(Guid agendamentoId, Guid? tipoId, CancellationToken ct = default)
        {
            Pedidos++;
            return Task.FromResult(new ResultadoDaAcao(true, "Pedido enviado à gerência: o recado está em Recados.", new Dictionary<string, string>()));
        }
    }

    private IRenderedComponent<TrocaDoAtendimento> Prevista()
    {
        var t = RenderComponent<TrocaDoAtendimento>(p => p.Add(x => x.AgendamentoId, Guid.NewGuid()));
        Esperar(t, () => t.FindAll("#tr-tipo").Count == 1);
        EscolherNoChip(t, "tr-tipo", "Consulta sem preventivo");
        Esperar(t, () => t.FindAll("[data-previa-da-troca]").Count == 1);
        return t;
    }

    [Fact]
    public void Sem_a_permissao_explica_desabilita_a_troca_e_pede_ao_gerente()
    {
        var t = Prevista();
        t.Find("[data-pede-o-gerente]").TextContent.Should().Contain("Peça ao gerente");
        t.Find("[data-aviso-do-repasse]").TextContent.Should().Contain("entra como ajuste no repasse de 12/2026");
        t.Find("[data-acao=confirmar-troca]").HasAttribute("disabled").Should().BeTrue("a troca fica desabilitada");
        NaFila(t, () => t.Find("[data-acao=confirmar-troca]").Click());
        _troca.Trocas.Should().Be(0);

        NaFila(t, () => t.Find("[data-acao=pedir-ao-gerente]").Click());
        Esperar(t, () => _troca.Pedidos == 1);
        Esperar(t, () => t.Find("[data-acao=pedir-ao-gerente]").HasAttribute("disabled"));
        t.Find("[data-acao=pedir-ao-gerente]").TextContent.Should().Contain("Pedido enviado", "não pede duas vezes");
    }

    /// <summary>
    /// v114 (Qualidade, B1): atendimento pago trocado por um tipo sem preço. A prévia pede o valor e a tela TEM o campo: sem valor,
    /// o erro aparece nele e nada grava; com o valor, a prévia se refaz e a troca vai com ele.
    /// </summary>
    [Fact]
    public void Pago_e_sem_preco_no_tipo_novo_a_tela_pede_o_valor_combinado_e_troca_com_ele()
    {
        (_troca.PedeOGerente, _troca.SemPreco) = (null, true);
        var t = Prevista();
        t.FindAll("#tr-valor-combinado").Should().HaveCount(1, "a prévia pede o valor: o campo aparece");
        t.Find("[data-valor-da-troca=sem-conta]").TextContent.Should().Contain("informe o valor combinado");

        NaFila(t, () => t.Find("[data-acao=confirmar-troca]").Click());
        Esperar(t, () => t.Markup.Contains("Informe o valor combinado.", StringComparison.Ordinal));
        _troca.Trocas.Should().Be(0, "sem o valor, nada grava e o erro fica no campo");
        t.FindAll("[data-recusa]").Should().BeEmpty("o erro é do campo, não um aviso solto");

        NaFila(t, () => t.Find("#tr-valor-combinado").Change("300,00"));
        Esperar(t, () => t.FindAll("[data-a-receber]").Count == 1);
        t.Find("[data-a-receber]").TextContent.Should().Contain("50,00");
        t.FindAll("#tr-valor-combinado").Should().HaveCount(1, "o campo fica na tela para corrigir o valor");
        NaFila(t, () => t.Find("[data-acao=confirmar-troca]").Click());
        Esperar(t, () => _troca.Trocas == 1);
        _troca.ValorDaTroca.Should().Be(300m);
    }

    [Fact]
    public void Com_a_permissao_nao_ha_pedido_e_a_troca_fica_ativa()
    {
        _troca.PedeOGerente = null;
        var t = Prevista();
        t.FindAll("[data-pede-o-gerente], [data-acao=pedir-ao-gerente]").Should().BeEmpty();
        t.Find("[data-acao=confirmar-troca]").HasAttribute("disabled").Should().BeFalse();
    }
}
