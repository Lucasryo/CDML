using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Recepcao.DivisaoDasFormas;

/// <summary>
/// v118 (dono, 10/12/2026: "a recepção também corrige sozinha"), num PostgreSQL de verdade com dados fictícios. Quem corrige aqui
/// tem exatamente as permissões do perfil Recepção de partida, nenhuma a mais: troca a forma e corrige a divisão, sempre com
/// motivo, e a trilha guarda o nome de quem fez. Devolver continua sendo de outra pessoa.
/// </summary>
public class RecepcaoCorrigeNoBancoTests
{
    private static void Recepcao(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção",
        [.. PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, a.Servico<CatalogoDePermissoes>())], Guid.NewGuid());

    [FatoComBanco]
    public async Task Com_o_perfil_Recepcao_troca_a_forma_e_corrige_a_divisao_com_motivo_e_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(a);
        a.Usuario.Pode(PermissoesDoFinanceiro.Estornar).Should().BeFalse("a correção não traz o estorno junto");
        a.Usuario.Pode(PermissoesDoFinanceiro.DevolverAoPaciente).Should().BeFalse();
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        var id = recebido.Valor!.RecebimentoId;

        var troca = new TrocaDeForma(id, FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, "Pagou em dinheiro (fictício)");
        (await balcao.TrocarFormaAsync(troca with { Motivo = " " })).Campo.Should().Be("motivo");
        var trocada = await balcao.TrocarFormaAsync(troca);
        trocada.Sucesso.Should().BeTrue(trocada.Mensagem);

        // Depois separa em duas formas pela mesma porta da tela "Corrigir a divisão…".
        var divisao = new DivisaoCorrigida(id, [new(FormaNoBalcao.Dinheiro, 350m)],
            [new(FormaNoBalcao.Dinheiro, 100m), new(FormaNoBalcao.Pix, 250m)], "Eram duas formas (fictício)");
        (await balcao.CorrigirDivisaoAsync(divisao with { Motivo = null })).Campo.Should().Be("motivo");
        var corrigida = await balcao.CorrigirDivisaoAsync(divisao);
        corrigida.Sucesso.Should().BeTrue(corrigida.Mensagem);

        var r = await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(x => x.Id == id);
        r.Partes.Select(p => (p.Forma, p.Valor)).Should().BeEquivalentTo([(FormaNoBalcao.Dinheiro, 100m), (FormaNoBalcao.Pix, 250m)]);
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking()
            .Where(x => x.Motivo == "Pagou em dinheiro (fictício)" || x.Motivo == "Eram duas formas (fictício)").ToListAsync();
        trilha.Select(x => x.UsuarioNome).Should().HaveCount(2).And.OnlyContain(n => n == "Joana Recepção");
    }

    [FatoComBanco]
    public async Task Recebimento_de_outro_dia_a_Recepcao_nao_corrige_e_a_gestao_corrige()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(a);
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        var id = recebido.Valor!.RecebimentoId;
        a.Relogio.Hoje = a.Relogio.Hoje.AddDays(1);

        var troca = new TrocaDeForma(id, FormaNoBalcao.Pix, FormaNoBalcao.CartaoDeDebito, "Era cartão (fictício)");
        (await balcao.TrocarFormaAsync(troca)).Mensagem.Should().Be(QuemCorrigeAForma.SoODeHoje);
        var divisao = new DivisaoCorrigida(id, [new(FormaNoBalcao.Pix, 350m)],
            [new(FormaNoBalcao.Pix, 100m), new(FormaNoBalcao.CartaoDeDebito, 250m)], "Eram duas formas (fictício)");
        (await balcao.CorrigirDivisaoAsync(divisao)).Mensagem.Should().Be(QuemCorrigeAForma.SoODeHoje);
        (await balcao.DivisaoAsync(id))!.Impedimento.Should().Be(QuemCorrigeAForma.SoODeHoje);

        a.Usuario.EntrarComoGestor();
        var trocada = await a.Servico<IServicoDoBalcao>().TrocarFormaAsync(troca);
        trocada.Sucesso.Should().BeTrue(trocada.Mensagem);
    }
}
