using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Os recados internos (decisão do dono, 19/11/2026): a gerência, o Master e a recepção mandam para uma pessoa da equipe (com
/// aviso no sino) ou para todos; receber não pede permissão. Dados fictícios.
/// </summary>
public class RecadosInternosTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 19, 10, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Recado_sem_destino_sem_assunto_ou_para_si_mesmo_e_recusado_com_todos_os_erros()
    {
        var eu = new Autor(Guid.NewGuid(), "Renata Gestora");
        var semNada = () => RecadoInterno.Enviar(new DadosDoRecadoInterno(false, null, " ", null, false), null, eu, Agora);
        semNada.Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo).Should().BeEquivalentTo("para", "assunto");
        var paraMim = () => RecadoInterno.Enviar(new DadosDoRecadoInterno(false, eu.Id, "Reunião", null, false), "Renata Gestora", eu, Agora);
        paraMim.Should().Throw<RegraVioladaException>().WithMessage("*outra pessoa*");
    }

    [Fact]
    public void Recado_para_todos_chega_a_todos_menos_a_quem_mandou()
    {
        var eu = new Autor(Guid.NewGuid(), "Renata Gestora");
        var r = RecadoInterno.Enviar(new DadosDoRecadoInterno(true, null, "Reunião às 18h", "Na sala 2.", true), null, eu, Agora);
        r.EhPara(Guid.NewGuid()).Should().BeTrue();
        r.EhPara(eu.Id!.Value).Should().BeFalse();
        r.ParaNome.Should().BeNull();
        r.Urgente.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Gerente_manda_para_uma_pessoa_ela_ve_o_aviso_le_e_quem_mandou_ve_que_foi_lido()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var banco = a.Banco();
        var perfil = new Perfil("Recepção fictícia", false, PerfilDePartida.Recepcao, []);
        banco.Add(perfil);
        var joana = new Usuario("Joana Recepção", "joana@clinica.exemplo", perfil.Id, "hash", Agora, Agora);
        var carlos = new Usuario("Carlos Recepção", "carlos@clinica.exemplo", perfil.Id, "hash", Agora, Agora);
        banco.AddRange(joana, carlos);
        await banco.SaveChangesAsync();
        var recados = a.Servico<IServicoDosRecadosInternos>();
        var renata = Guid.NewGuid();

        a.Usuario.Entrar("Renata Gestora", [PermissoesDasPendencias.Internos], renata);
        (await recados.PessoasAsync()).Select(p => p.Nome).Should().Contain(["Joana Recepção", "Carlos Recepção"]);
        var paraJoana = await recados.EnviarAsync(new DadosDoRecadoInterno(false, joana.Id, "Troca de plantão", "Sábado você cobre a tarde.", false));
        paraJoana.Sucesso.Should().BeTrue(paraJoana.Mensagem);
        var paraTodos = await recados.EnviarAsync(new DadosDoRecadoInterno(true, null, "Reunião às 18h", null, true));
        paraTodos.Sucesso.Should().BeTrue(paraTodos.Mensagem);

        a.Usuario.Entrar("Joana Recepção", [PermissoesDasPendencias.LerDaEquipe], joana.Id);
        var novos = await recados.NovosAsync();
        novos.Quantidade.Should().Be(2);
        novos.Urgentes.Should().Be(1);
        var recebidos = await recados.RecebidosAsync();
        recebidos.Should().HaveCount(2).And.OnlyContain(r => !r.Lido);
        (await recados.MarcarComoLidoAsync(paraJoana.Valor)).Sucesso.Should().BeTrue();
        (await recados.MarcarComoLidoAsync(paraJoana.Valor)).Sucesso.Should().BeTrue("ler de novo não duplica");
        (await recados.NovosAsync()).Quantidade.Should().Be(1);

        a.Usuario.Entrar("Carlos Recepção", [PermissoesDasPendencias.LerDaEquipe], carlos.Id);
        (await recados.RecebidosAsync()).Should().ContainSingle(r => r.Assunto == "Reunião às 18h", "o recado da Joana não é para o Carlos");
        (await recados.MarcarComoLidoAsync(paraJoana.Valor)).Sucesso.Should().BeFalse("ninguém marca como lido o recado de outra pessoa");
        var semPermissao = await recados.EnviarAsync(new DadosDoRecadoInterno(true, null, "Teste", null, false));
        semPermissao.Sucesso.Should().BeFalse("só gerência, Master e recepção mandam");

        a.Usuario.Entrar("Renata Gestora", [PermissoesDasPendencias.Internos], renata);
        var enviados = await recados.EnviadosAsync();
        enviados.Should().Contain(r => r.Assunto == "Troca de plantão" && r.Lido && r.Para == "Joana Recepção");
        enviados.Should().Contain(r => r.Assunto == "Reunião às 18h" && r.ParaTodos && r.Leituras == 0);
    }
}
