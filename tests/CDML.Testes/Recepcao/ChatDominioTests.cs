using CDML.Dominio.Equipe;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>As regras do chat da equipe no domínio: grupo com nome e gente, mensagem com texto e tamanho, leitura só avança.</summary>
public class ChatDominioTests
{
    private static readonly Autor Eu = new(Guid.NewGuid(), "Pessoa Fictícia");
    private static readonly DateTimeOffset Agora = new(2026, 11, 21, 9, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Grupo_sem_nome_ou_sem_ninguem_e_recusado()
    {
        FluentActions.Invoking(() => Conversa.Grupo(" ", 2, Eu, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("nome");
        FluentActions.Invoking(() => Conversa.Grupo("Plantão", 0, Eu, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("membros");
        Conversa.Grupo(" Plantão ", 1, Eu, Agora).Nome.Should().Be("Plantão");
    }

    [Fact]
    public void Mensagem_vazia_ou_grande_demais_e_recusada()
    {
        FluentActions.Invoking(() => MensagemDoChat.Enviar(Guid.NewGuid(), "  ", Eu, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("texto");
        FluentActions.Invoking(() => MensagemDoChat.Enviar(Guid.NewGuid(), new string('a', MensagemDoChat.TextoMaximo + 1), Eu, Agora))
            .Should().Throw<RegraVioladaException>();
        MensagemDoChat.Enviar(Guid.NewGuid(), " oi ", Eu, Agora).Texto.Should().Be("oi");
    }

    [Fact]
    public void A_leitura_so_avanca()
    {
        var m = MembroDaConversa.Entrar(Guid.NewGuid(), Guid.NewGuid(), "Pessoa", Agora);
        m.LerAte(Agora.AddMinutes(5));
        m.LerAte(Agora.AddMinutes(1));
        m.LidaAte.Should().Be(Agora.AddMinutes(5));
    }
}
