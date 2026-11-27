using System.Reflection;
using Bunit;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Rodada v84 (achado da Qualidade, 27/11/2026): no Contas a receber simples, "Recibo" pedia o recibo com o Id do TÍTULO, e o contrato
/// (IContasAReceber.ReciboAsync, ContasAReceberSobreOMotor) procura pela PARCELA: na clínica o recibo nunca abria ("O recibo não pôde ser
/// montado"). O teste espia a porta e confere que a tela manda o Id da parcela da linha aberta.
/// </summary>
public class ContasSimplesReciboTests : ContextoDasTelas
{
    [Fact]
    public async Task O_recibo_pede_a_parcela_da_linha_e_nao_o_titulo()
    {
        var chamadas = new List<(string Metodo, object?[]? Argumentos)>();
        var original = Services.Last(d => d.ServiceType == typeof(IContasAReceber));
        Services.Remove(original);
        Services.Add(ServiceDescriptor.Describe(typeof(IContasAReceber), sp =>
        {
            var alvo = (IContasAReceber)(original.ImplementationFactory?.Invoke(sp) ?? original.ImplementationInstance
                ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!));
            return Espionar(alvo, chamadas);
        }, original.Lifetime));

        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var t = RenderComponent<ContasAReceber>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("tr[data-linha]").Count > 0);
        var primeira = (await Services.GetRequiredService<IContasSimplesNaTela>().ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber))).Linhas[0];
        primeira.ParcelaId.Should().NotBe(primeira.TituloId);

        NaFila(t, () => t.FindAll("tr[data-linha]")[0].Click());
        Esperar(t, () => t.FindAll("[data-acao=recibo]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=recibo]").Click());
        Esperar(t, () => chamadas.Any(c => c.Metodo == nameof(IContasAReceber.ReciboAsync)));

        var pedido = chamadas.First(c => c.Metodo == nameof(IContasAReceber.ReciboAsync)).Argumentos![0];
        pedido.Should().Be(primeira.ParcelaId, "o recibo é da parcela da linha (o Id da linha no contrato)");
    }

    private static IContasAReceber Espionar(IContasAReceber alvo, List<(string, object?[]?)> chamadas)
    {
        var proxy = DispatchProxy.Create<IContasAReceber, Espiao>();
        ((Espiao)(object)proxy).Ligar(alvo, chamadas);
        return proxy;
    }

    /// <summary>Repassa tudo ao alvo e anota cada chamada (nome e argumentos).</summary>
    public class Espiao : DispatchProxy
    {
        private object _alvo = null!;
        private List<(string, object?[]?)> _chamadas = null!;

        public void Ligar(object alvo, List<(string, object?[]?)> chamadas) => (_alvo, _chamadas) = (alvo, chamadas);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            lock (_chamadas) _chamadas.Add((targetMethod.Name, args));
            try
            {
                return targetMethod.Invoke(_alvo, args);
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }
    }
}
