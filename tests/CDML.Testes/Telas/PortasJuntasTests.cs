using CDML.Aplicacao.Portas;
using CDML.Web.Moldura;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>Telas juntadas numa porta só (dono, 28/11/2026): toda visão aponta para uma tela que existe, e a aba só aparece
/// para quem pode abrir a tela dela.</summary>
public class PortasJuntasTests
{
    private sealed class Pessoa(Func<string, bool> pode) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa de teste";
        public bool Pode(string permissao) => pode(permissao);
    }

    [Fact]
    public void Toda_visao_aponta_para_uma_tela_que_existe()
    {
        var todos = new Pessoa(_ => true);
        foreach (var visao in PortasDaAnaliseEGestao.Todos.SelectMany(g => g.Visoes))
            PermissaoDasTelas.PodeAbrir(todos, visao.Endereco).Should().BeTrue($"a visão {visao.Id} ({visao.Endereco}) precisa ser uma tela do sistema");
    }

    [Fact]
    public void Sem_permissao_nenhuma_nenhuma_visao_abre()
    {
        var ninguem = new Pessoa(_ => false);
        PortasDaAnaliseEGestao.Todos.SelectMany(g => g.Visoes).Where(v => PermissaoDasTelas.PodeAbrir(ninguem, v.Endereco)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("indicadores", true)]
    [InlineData("/relatorios?tipo=Rdo", true)]
    [InlineData("recepcao/agenda", false)]
    public void O_item_do_menu_acende_em_todas_as_visoes(string endereco, bool esperado) =>
        PortasDaAnaliseEGestao.NumerosERelatorios.Contem(endereco).Should().Be(esperado);

    [Fact]
    public void Nenhuma_tela_esta_em_duas_portas() =>
        PortasDaAnaliseEGestao.Todos.SelectMany(g => g.Visoes).GroupBy(v => v.Endereco).Where(g => g.Count() > 1).Should().BeEmpty();
}
