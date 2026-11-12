using System.Reflection;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Acesso;
using FluentAssertions;

namespace CDML.Testes.Fundacao;

/// <summary>
/// Permissão que o serviço confere e o catálogo não conhece é permissão que o gestor não consegue dar:
/// a função existe e ninguém além do Gestor a alcança. Achado na integração da etapa 1.
/// </summary>
public class PermissoesNoCatalogoTests
{
    private static readonly CatalogoDePermissoes Catalogo = new(CatalogoDePermissoes.AssembliesDoSistema()
        .Concat([typeof(PermissoesDoFinanceiro).Assembly, typeof(PermissoesDoAcesso).Assembly]).Distinct());

    public static IEnumerable<object[]> ClassesDePermissao() =>
    [
        [typeof(PermissoesDoFinanceiro)],
        [typeof(PermissoesDaCobranca)],
        [typeof(PermissoesDoAcesso)],
    ];

    [Theory]
    [MemberData(nameof(ClassesDePermissao))]
    public void Toda_constante_de_permissao_esta_no_catalogo(Type classe)
    {
        var codigos = classe.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(c => c.IsLiteral && c.FieldType == typeof(string))
            .Select(c => (string)c.GetRawConstantValue()!)
            .ToList();

        codigos.Should().NotBeEmpty();
        codigos.Where(c => !Catalogo.Existe(c)).Should().BeEmpty("cada constante precisa de [Permissao] para o gestor poder concedê-la");
    }

    [Fact]
    public void Perfis_de_partida_do_financeiro_vem_dos_atributos()
    {
        PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"].Should().Contain([PermissoesDoFinanceiro.Pagar, PermissoesDoFinanceiro.Conciliar])
            .And.NotContain([PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.ReabrirMes]);
        PermissoesDoFinanceiro.SugestaoPorPerfil["Faturamento"].Should().Contain(PermissoesDoFinanceiro.Receber)
            .And.NotContain(PermissoesDoFinanceiro.Pagar);
    }
}
