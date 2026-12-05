using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Apoio;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao.DiasPassados;

/// <summary>
/// v114 (uso real: 21 horários de dias passados ainda abertos). O caminho de fechar já existia ("Marcar o dia como atendido…" e a
/// falta na linha, na Recepção do dia daquele dia); faltava alguém saber. O "Agora" da recepção avisa quantos são, em quantos dias, e
/// o botão abre o dia mais antigo. Sobre PostgreSQL de verdade, dados fictícios (quinta, 12/11/2026).
/// Prova negativa: sem a regra no ServicoDoAgora (os fatos não lidos), o item não aparece e o teste cai.
/// </summary>
public class DiasPassadosEmAbertoNoBancoTests
{
    private const string Motivo = "Atendido no papel, sistema fora do ar (fictício)";

    [FatoComBanco]
    public async Task O_Agora_avisa_os_horarios_de_dias_passados_em_aberto_e_o_aviso_some_quando_o_dia_fecha()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var quinta = T.Hoje;
        var sexta = T.Hoje.AddDays(1);
        await T.MarcarAsync(c, quinta, 9, 0, c.Com);
        await T.MarcarAsync(c, quinta, 10, 0, c.Com, c.Outro);
        await T.MarcarAsync(c, sexta, 9, 0, c.Com);
        var semana = await T.MarcarAsync(c, quinta.AddDays(4), 9, 0, c.Com);
        a.Relogio.Hoje = quinta.AddDays(4); // segunda: quinta e sexta ficaram para trás; o de hoje não conta
        Task<AgoraDoInicio> Agora() => a.Servico<IServicoDoAgora>().LerAsync(InicioDoAgora.Recepcao);

        a.Usuario.Entrar("Joana Recepção", T.DaRecepcao, Guid.NewGuid());
        (await Agora()).Itens.Select(i => i.Chave).Should().NotContain(RegrasDoAgora.DiasPassadosEmAberto, "quem não pode fechar o dia não recebe o aviso");

        a.Usuario.Entrar("Gerente Exemplo", [.. T.DaRecepcao, P.MarcarAtendidoForaDoSistema], Guid.NewGuid());
        var item = (await Agora()).Itens.Single(i => i.Chave == RegrasDoAgora.DiasPassadosEmAberto);
        (item.Frase, item.Acao, item.Href).Should().Be(("Há 3 horários de dias passados em aberto (em 2 dias)", "Fechar o dia", "recepcao?dia=2026-11-12"));
        item.PorQue.Should().Contain(RegrasDoAgora.MarcarODia, "o porquê diz o caminho");

        // A quinta fecha pelo "Marcar o dia como atendido…": sobra a sexta, e o botão passa a abri-la.
        var dia = await a.Servico<IServicoDoAtendimento>().CorrigirDiaAsync(c.Profissional, quinta, Motivo);
        dia.Sucesso.Should().BeTrue(dia.Mensagem);
        item = (await Agora()).Itens.Single(i => i.Chave == RegrasDoAgora.DiasPassadosEmAberto);
        (item.Frase, item.Href).Should().Be(("Há 1 horário de dias passados em aberto", "recepcao?dia=2026-11-13"));

        (await a.Servico<IServicoDoAtendimento>().CorrigirDiaAsync(c.Profissional, sexta, Motivo)).Sucesso.Should().BeTrue();
        (await Agora()).Itens.Select(i => i.Chave).Should().NotContain(RegrasDoAgora.DiasPassadosEmAberto, "tudo fechado: o aviso some");
        semana.Should().NotBeEmpty();
    }

    [Fact]
    public void A_regra_so_vale_com_a_permissao_de_marcar_o_atendido_e_as_correcoes_ligadas()
    {
        var regra = RegrasDoAgora.Todas.Single(r => r.Chave == RegrasDoAgora.DiasPassadosEmAberto);
        (regra.Inicio, regra.Recurso).Should().Be((InicioDoAgora.Recepcao, RecursosDaClinica.CorrecoesDoGerente));
        regra.Permissoes.Should().Contain(P.MarcarAtendidoForaDoSistema);
        RegrasDoAgora.Valem(InicioDoAgora.Recepcao, _ => true, new HashSet<string> { RecursosDaClinica.CorrecoesDoGerente })
            .Should().NotContain(regra, "com as correções desligadas não há caminho para fechar: sem aviso");
        regra.Avaliar(new FatosDoAgora(T.Hoje, T.Hoje.AddDays(1))).Should().BeNull();
    }
}
