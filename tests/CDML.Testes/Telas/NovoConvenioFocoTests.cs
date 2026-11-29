using Bunit;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v91 (robô das mudanças, PR #280): o "Novo convênio" fechava com Esc e o foco não voltava ao botão. O clique lia os cadastros e
/// as categorias com o botão ocupado; botão desabilitado perde o foco, e o pop-out guardava o body como origem. Agora o pop-out abre
/// na hora, sem leitura no clique, e o botão nunca fica desabilitado. A prova: com a leitura das opções travada depois da lista,
/// o clique abre o pop-out e o botão segue habilitado (antes: pop-out fechado e botão desabilitado).
/// </summary>
public class NovoConvenioFocoTests : ContextoDasTelas
{
    private readonly ConveniosTravados _convenios = new();

    public NovoConvenioFocoTests()
    {
        Services.AddScoped<IConveniosDaClinica>(sp => _convenios.Com(new ConveniosDaPrevia(sp.GetRequiredService<FaturamentoDaPrevia>(), sp.GetRequiredService<IRelogio>())));
    }

    [Fact]
    public void Novo_convenio_abre_sem_leitura_no_clique_e_o_botao_nao_fica_desabilitado()
    {
        var t = RenderComponent<Convenios>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-acao=novo-convenio]").Count == 1);

        _convenios.Travar = true;
        NaFila(t, () => t.Find("[data-acao=novo-convenio]").Click());

        Esperar(t, () => t.FindAll("[data-acao=criar-convenio]").Count == 1);
        t.Find("[data-acao=novo-convenio]").HasAttribute("disabled").Should().BeFalse("botão desabilitado perde o foco, e o Esc não o devolve");
        _convenios.LeiturasTravadas.Should().Be(0, "o clique não espera leitura nenhuma");
    }

    /// <summary>O motor da prévia, com as opções do "Novo convênio" travadas (nunca respondem) depois de <see cref="Travar"/>.</summary>
    private sealed class ConveniosTravados
    {
        public bool Travar { get; set; }

        public int LeiturasTravadas { get; private set; }

        public IConveniosDaClinica Com(IConveniosDaClinica motor) => new Decorado(this, motor);

        private Task<T> Talvez<T>(Func<Task<T>> leitura)
        {
            if (!Travar) return leitura();
            LeiturasTravadas++;
            return new TaskCompletionSource<T>().Task;
        }

        private sealed class Decorado(ConveniosTravados dono, IConveniosDaClinica m) : IConveniosDaClinica
        {
            public Task<IReadOnlyList<ItemDeConvenio>> ListarAsync(CancellationToken ct = default) => m.ListarAsync(ct);
            public Task<DetalheDoConvenio?> ObterAsync(Guid convenioId, CancellationToken ct = default) => m.ObterAsync(convenioId, ct);
            public Task<IReadOnlyList<EscolhaDeConvenio>> CadastrosSemFaturamentoAsync(CancellationToken ct = default) => dono.Talvez(() => m.CadastrosSemFaturamentoAsync(ct));
            public Task<IReadOnlyList<EscolhaDeConvenio>> CategoriasDeReceitaAsync(CancellationToken ct = default) => dono.Talvez(() => m.CategoriasDeReceitaAsync(ct));
            public Task<ResultadoDaAcao> SalvarAsync(Guid? convenioId, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default) => m.SalvarAsync(convenioId, dados, ct);
            public Task<ResultadoDaAcao> CriarComCadastroAsync(string nome, string? cnpj, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default) => m.CriarComCadastroAsync(nome, cnpj, dados, ct);
            public Task<ResultadoDaAcao> PausarAsync(Guid convenioId, CancellationToken ct = default) => m.PausarAsync(convenioId, ct);
            public Task<ResultadoDaAcao> ReativarAsync(Guid convenioId, CancellationToken ct = default) => m.ReativarAsync(convenioId, ct);
            public Task<ResultadoDaAcao> EncerrarAsync(Guid convenioId, DateOnly em, CancellationToken ct = default) => m.EncerrarAsync(convenioId, em, ct);
            public Task<ResultadoDaAcao> ExcluirAsync(Guid convenioId, CancellationToken ct = default) => m.ExcluirAsync(convenioId, ct);
            public Task<ResultadoDaAcao> NovoPrecoAsync(NovoPreco preco, CancellationToken ct = default) => m.NovoPrecoAsync(preco, ct);
            public Task<ResultadoDaAcao> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default) => m.EncerrarPrecoAsync(precoId, ultimoDia, ct);
            public Task<ResultadoDaAcao> ExcluirPrecoAsync(Guid precoId, CancellationToken ct = default) => m.ExcluirPrecoAsync(precoId, ct);

            public Task<PreviaDaJuncao> PreverJuncaoAsync(Guid sai, Guid fica, CancellationToken ct = default) => m.PreverJuncaoAsync(sai, fica, ct);

            public Task<ResultadoDaAcao> JuntarAsync(Guid sai, Guid fica, bool ficaEhOperadoraAns, CancellationToken ct = default) => m.JuntarAsync(sai, fica, ficaEhOperadoraAns, ct);
        }
    }
}
