using CDML.Aplicacao.Portas;
using CDML.Web;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// CI da rodada/v98 (job 142164554820): "Contas: leitura da lista falhou" e "Equipe: lista não lida" com ObjectDisposedException em
/// UsuarioDaPrevia.QuemEntrou. O usuário da prévia guardava o provedor do circuito e resolvia a sessão a cada .Id/.Pode; com o circuito
/// descartado no meio de uma leitura (troca de página inteira), cada pergunta lançava. Agora ele guarda a sessão, não o provedor.
/// </summary>
public class UsuarioDaPreviaTests
{
    [Fact]
    public void Depois_de_o_escopo_ser_descartado_o_usuario_da_previa_ainda_responde()
    {
        var servicos = new ServiceCollection();
        servicos.AddHttpContextAccessor();
        servicos.AddLogging();
        servicos.AddTelas();
        servicos.AddPreviaDasTelas();
        servicos.AddScoped<CDML.Web.Entrada.Sessao.SessaoDaConexao>();
        using var raiz = servicos.BuildServiceProvider();
        var escopo = raiz.CreateScope();
        var usuario = escopo.ServiceProvider.GetRequiredService<IUsuarioAtual>();
        usuario.Should().BeOfType<UsuarioDaPrevia>();
        var antes = (usuario.Id, usuario.Pode("qualquer.permissao"));

        escopo.Dispose();   // a pessoa trocou de página inteira: o circuito (e o provedor dele) foi descartado

        FluentActions.Invoking(() => (usuario.Id, usuario.Pode("qualquer.permissao"))).Should().NotThrow(
            "quem está na tela foi guardado; o provedor descartado não é mais consultado");
        (usuario.Id, usuario.Pode("qualquer.permissao")).Should().Be(antes);
    }
}
