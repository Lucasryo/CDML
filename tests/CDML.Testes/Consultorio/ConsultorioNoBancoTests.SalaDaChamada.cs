using CDML.Aplicacao.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>
/// B53 (Bot Consultório, 19/11): o Chamar do consultório nunca funcionava para o profissional sem sala padrão, e a tela dizia só
/// "Corrija o campo marcado", sem campo. Agora usa a sala da última chamada dele ou a única sala ativa; sem como saber, a
/// recusa vem sem campo, com o caminho escrito (a tela mostra a frase).
/// </summary>
public partial class ConsultorioNoBancoTests
{
    [FatoComBanco]
    public async Task Sem_sala_padrao_o_Chamar_usa_a_unica_sala_ativa_e_depois_a_da_ultima_chamada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var fila = a.Servico<IServicoDaFila>();
        (await fila.DefinirAtendimentoAsync(c.Profissional, false, null)).Sucesso.Should().BeTrue("a recepção tira a sala padrão");
        var ag = await ChegouAsync(c, 14);

        Dra(c);
        var chamada = await Atos(a).ChamarAsync(ag, null);
        chamada.Sucesso.Should().BeTrue(chamada.Mensagem);
        chamada.Valor!.Sala.Should().Be("Consultório 3", "é a única sala ativa da clínica");

        Recepcao(c);
        (await fila.CriarSalaAsync("Consultório 4")).Sucesso.Should().BeTrue();
        Dra(c);
        var deNovo = await Atos(a).ChamarAsync(ag, null);
        deNovo.Sucesso.Should().BeTrue(deNovo.Mensagem);
        deNovo.Valor!.Sala.Should().Be("Consultório 3", "com duas salas, vale a da última chamada dela");
    }

    [FatoComBanco]
    public async Task Sem_sala_padrao_nem_chamada_antes_e_com_varias_salas_a_recusa_diz_o_caminho_sem_campo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDaFila>().CriarSalaAsync("Consultório 4")).Sucesso.Should().BeTrue();
        var ag = await ChegouComOutroAsync(c, 15);

        OutroDr(c);
        var r = await Atos(a).ChamarAsync(ag, null);
        r.Sucesso.Should().BeFalse();
        r.Campo.Should().BeNull("a tela do consultório não tem campo de sala: a frase precisa aparecer inteira");
        r.Mensagem.Should().Contain("Salas e painel").And.Contain("Atender");
    }
}
