using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Acesso;
using FluentAssertions;

namespace CDML.Testes.Acesso;

/// <summary>
/// Documentos profissionais (dono, 26/11/2026): "emitir documento em nome do profissional" é configuração sensível. Nenhum perfil de
/// partida a recebe (só o Master, que tem todas); o Master pode dá-la a uma pessoa. Confere TODOS os perfis de partida, não só o Gerente.
/// </summary>
public class EmitirEmNomeNasPartidasTests
{
    [Fact]
    public void Nenhum_perfil_de_partida_emite_em_nome_so_o_Master()
    {
        var catalogo = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema().Concat([typeof(PerfisDoSistema).Assembly]).Distinct());
        catalogo.Existe(PermissoesDoConsultorio.EmitirEmNome).Should().BeTrue();
        ClassificacaoDasPermissoes.EhAdministracao(PermissoesDoConsultorio.EmitirEmNome).Should().BeTrue("configuração sensível: só o Master de partida");
        foreach (var partida in Enum.GetValues<PerfilDePartida>().Where(p => p != PerfilDePartida.Nenhum))
        {
            PerfisDoSistema.PermissoesDePartida(partida, catalogo).Should().NotContain(PermissoesDoConsultorio.EmitirEmNome, $"o perfil {partida} não emite em nome de outro");
        }
    }
}
