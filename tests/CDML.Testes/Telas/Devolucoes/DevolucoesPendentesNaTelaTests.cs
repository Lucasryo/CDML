using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// LQ4 (v117, teste de leigo): a faixa "Devolver R$ X" parecia ação e era só texto. A frase diz o fato ("A clínica deve R$ X a N pacientes");
/// quem tem a permissão vê o botão "Devolver"; quem não tem lê quem devolve e vê "Ver quem". Dados fictícios.
/// </summary>
public class DevolucoesPendentesNaTelaTests : ContextoDasTelas
{
    private sealed class DuasPendencias : IDevolucoesPendentes
    {
        public Task<IReadOnlyList<DevolucaoPendente>> ListarAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DevolucaoPendente>>(
        [
            new(Guid.NewGuid(), "Paciente Fictícia Um", "Consulta particular", 80m) { RecebimentoId = Guid.NewGuid() },
            new(Guid.NewGuid(), "Paciente Fictícia Um", "Retorno particular", 20m) { RecebimentoId = Guid.NewGuid() },
        ]);
    }

    [Theory]
    [InlineData("master", "Devolver", "A clínica deve R$ 100,00 a 1 paciente")]
    [InlineData("recepcao", "Ver quem", "A clínica deve R$ 100,00 a 1 paciente. Quem devolve: o gestor")]
    public void A_faixa_diz_o_que_a_clinica_deve_e_o_botao_e_de_quem_pode_devolver(string perfil, string botao, string frase)
    {
        Services.AddSingleton<IDevolucoesPendentes>(new DuasPendencias());
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, perfil).Should().BeTrue();
        var t = RenderComponent<DevolucoesPendentesNaTela>();
        Esperar(t, () => t.FindAll("[data-a-devolver-pendente]").Count == 1);
        t.Find("[data-a-devolver-pendente] .aviso__texto").TextContent.Replace(' ', ' ').Should().Be(frase.Replace(' ', ' '));
        t.Find("[data-acao=ver-a-devolver]").TextContent.Trim().Should().Be(botao);
    }
}
