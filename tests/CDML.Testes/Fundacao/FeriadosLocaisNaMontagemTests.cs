using CDML.Infraestrutura;
using CDML.Integracoes;
using CDML.Integracoes.Calendario;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Fundacao;

/// <summary>Na ordem do Program.cs (infraestrutura antes das integrações), o calendário lê os feriados locais do cadastro.</summary>
public class FeriadosLocaisNaMontagemTests
{
    [Fact]
    public void Com_o_cadastro_do_financeiro_o_calendario_le_os_feriados_locais_dele()
    {
        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Clinica"] = "Host=desenho;Database=cdml" })
            .Build();
        var servicos = new ServiceCollection().AddLogging();
        servicos.AddInfraestrutura(configuracao);
        servicos.AddIntegracoes(configuracao);

        servicos.Single(d => d.ServiceType == typeof(IFeriadosLocais)).ImplementationType
            .Should().Be(typeof(FeriadosLocaisDoCadastro));
    }
}
