using CDML.Aplicacao.Portas;
using CDML.Testes.Telas.Apoio;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Telas;

/// <summary>
/// CI da rodada/v98 (30/11/2026, RoteiroDaRecepcaoTests.Recepcao_nao_ve_dinheiro_fora_da_cobranca_dela): a Recepção troca de página
/// inteira várias vezes; o circuito velho é descartado no meio da leitura da moldura, e a leitura lia o IUsuarioAtual depois de um
/// await → ObjectDisposedException ("Unhandled exception in circuit"). A moldura lê quem está na tela UMA vez, antes de esperar, e o
/// circuito que fecha no meio vira "saiu": nada vaza para fora.
/// </summary>
[Collection(SemParalelo.Nome)]
public sealed class MolduraComCircuitoFechadoTests
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(30);

    /// <summary>O usuário do circuito, que lê o próprio escopo (como o UsuarioDaPrevia e o da sessão): descartado, ele lança.</summary>
    private sealed class UsuarioDoEscopo(IServiceProvider escopo) : IUsuarioAtual
    {
        public Guid? Id => escopo.GetRequiredService<Marcador>().Id;

        public string Nome => "Recepção Exemplo";

        public bool Pode(string permissao) => escopo.GetRequiredService<Marcador>() is not null;
    }

    private sealed class Marcador
    {
        public Guid Id { get; } = Guid.NewGuid();
    }

    /// <summary>As contagens do menu: no meio da leitura, a pessoa troca de página inteira e o circuito é descartado.</summary>
    private sealed class ContagensQueFechamOCircuito(IServiceScope circuito) : IContagensDoMenu
    {
        public Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default)
        {
            circuito.Dispose();
            return Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int> { ["receber"] = 1 });
        }
    }

    [Fact]
    public async Task Circuito_descartado_no_meio_da_leitura_da_moldura_nao_vaza_excecao()
    {
        var raiz = new ServiceCollection();
        raiz.AddScoped<Marcador>();
        IServiceScope? circuito = null;
        raiz.AddScoped<IContagensDoMenu>(_ => new ContagensQueFechamOCircuito(circuito!));
        var provedor = raiz.BuildServiceProvider();
        circuito = provedor.CreateScope();
        var usuario = new UsuarioDoEscopo(circuito.ServiceProvider);
        var moldura = new LeituraDaMoldura(circuito.ServiceProvider, usuario, new CacheDaMoldura(), new RelogioParado(), NullLogger<LeituraDaMoldura>.Instance);

        var retrato = await FluentActions.Awaiting(() => moldura.LerAsync().WaitAsync(Prazo)).Should().NotThrowAsync(
            "o circuito fechou no meio: a moldura diz \"saiu\" e não derruba nada");
        retrato.Subject.Should().NotBeNull();

        // Depois de fechado, uma leitura nova (a tela ainda pedindo) também não lança.
        await FluentActions.Awaiting(() => moldura.LerAsync(forcar: true).WaitAsync(Prazo)).Should().NotThrowAsync();
    }
}
