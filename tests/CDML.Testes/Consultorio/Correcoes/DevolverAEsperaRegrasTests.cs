using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>v120: as regras de domínio do "Devolver à espera", sem banco. Dados fictícios.</summary>
public class DevolverAEsperaRegrasTests
{
    [Fact]
    public void A_frase_da_recusa_junta_o_que_foi_lancado_e_aponta_a_saida()
    {
        CDML.Aplicacao.Consultorio.OQueTemNoAtendimento.Frase(["receita", "atestado"])
            .Should().Be("Não dá para devolver à espera: o atendimento já tem receita e atestado. Apague ou cancele o que foi lançado, ou finalize o atendimento.");
    }

    [Fact]
    public void O_recurso_nasce_ligado()
    {
        CDML.Dominio.Recursos.CatalogoDeRecursos.Todos.Should().Contain(r => r.Chave == CDML.Dominio.Recursos.RecursosDoConsultorioV120.DevolverAEspera && r.LigadoPorPadrao);
    }
}
