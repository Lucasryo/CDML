using System.Reflection;
using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v98 (carga "depois" na homologação, 30/11/2026): o médico (perfil Profissional) abria a ficha e ela não ficava pronta (22 vezes). As
/// partes da ficha passaram a ser lidas uma por vez, e uma parte negada ou lenta segurava a ficha inteira. Agora o cabeçalho aparece
/// assim que a ficha chega, e a parte que falha fica de fora, sem derrubar a ficha.
/// </summary>
public class FichaComParteNegadaTests : ContextoDasTelas
{
    public FichaComParteNegadaTests()
    {
        var original = Services.Last(d => d.ServiceType == typeof(IConsultorioNaTela));
        Services.Add(ServiceDescriptor.Scoped(sp =>
        {
            var real = (IConsultorioNaTela)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!));
            var proxy = DispatchProxy.Create<IConsultorioNaTela, HistoricoNegado>();
            ((HistoricoNegado)(object)proxy).Real = real;
            return proxy;
        }));
        VerComoProfissional();
    }

    /// <summary>O consultório da prévia, com o histórico negado (como uma permissão que o perfil não tem).</summary>
    public class HistoricoNegado : DispatchProxy
    {
        public IConsultorioNaTela Real { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name == nameof(IConsultorioNaTela.HistoricoAsync)
            ? Task.FromException<CDML.Aplicacao.Consultorio.HistoricoDoPaciente>(new UnauthorizedAccessException("Você não tem permissão para esta ação (fictício)."))
            : targetMethod.Invoke(Real, args);
    }

    [Fact]
    public async Task Uma_parte_negada_nao_segura_a_ficha_do_medico()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pacientes/{helena.PacienteId}");
        var f = RenderComponent<FichaCompleta>(x => x.Add(p => p.Id, helena.PacienteId));

        Esperar(f, () => f.FindAll("[data-ficha-cab]").Count == 1);
        f.Markup.Should().NotContain("Falha ao abrir a ficha", "o histórico negado fica de fora; a ficha abre");
        f.Find("[data-ficha-cab]").TextContent.Should().Contain("Helena");
    }
}
