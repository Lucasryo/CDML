using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>Cada chamada a um contrato de tela roda no próprio escopo, fechado quando a tarefa termina.</summary>
public sealed class PorOperacaoTests
{
    public interface IContratoDeTeste
    {
        Task<Guid> EscopoAsync();
        Task FalharAsync();
        int Soma(int a, int b);
    }

    public sealed class Recurso : IDisposable
    {
        public Guid Id { get; } = Guid.NewGuid();
        public bool Fechado { get; private set; }
        public void Dispose() => Fechado = true;
    }

    public sealed class LigacaoDeTeste(Recurso recurso) : IContratoDeTeste
    {
        public static List<Recurso> Vistos { get; } = [];

        public async Task<Guid> EscopoAsync()
        {
            Vistos.Add(recurso);
            await Task.Yield();
            recurso.Fechado.Should().BeFalse("o escopo só fecha depois que a tarefa termina");
            return recurso.Id;
        }

        public async Task FalharAsync()
        {
            await Task.Yield();
            throw new InvalidOperationException("falhou de propósito");
        }

        public int Soma(int a, int b) => a + b;
    }

    private static IContratoDeTeste Montar()
    {
        var s = new ServiceCollection();
        s.AddScoped<Recurso>();
        s.AddScoped<LigacaoDeTeste>();
        var raiz = s.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        return PorOperacao.Criar<IContratoDeTeste, LigacaoDeTeste>(raiz.CreateScope().ServiceProvider);
    }

    [Fact]
    public async Task Cada_chamada_abre_um_escopo_novo_e_fecha_ao_terminar()
    {
        LigacaoDeTeste.Vistos.Clear();
        var contrato = Montar();

        var a = await contrato.EscopoAsync();
        var b = await contrato.EscopoAsync();

        a.Should().NotBe(b);
        LigacaoDeTeste.Vistos.Should().HaveCount(2).And.OnlyContain(r => r.Fechado);
        contrato.Soma(2, 3).Should().Be(5);
    }

    [Fact]
    public async Task Erro_da_ligacao_chega_a_tela_como_e_sem_embrulho()
    {
        var contrato = Montar();
        await FluentActions.Awaiting(contrato.FalharAsync).Should().ThrowAsync<InvalidOperationException>().WithMessage("falhou de propósito");
    }
}
