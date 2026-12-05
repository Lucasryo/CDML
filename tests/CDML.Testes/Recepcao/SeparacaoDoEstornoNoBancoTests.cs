using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v114 (dono, 05/12/2026): cada ato que antes pedia "estornar" pede a sua permissão, e a saída ligada a um atendimento (dinheiro
/// que volta ao paciente) deixa de bastar com "receber no balcão". Cada recusa é provada com a pessoa que tem TODAS as outras.
/// </summary>
public class SeparacaoDoEstornoNoBancoTests
{
    private static void Sem(AmbienteComBanco a, string permissao) =>
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes.Concat([PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao]).Where(p => p != permissao)], Guid.NewGuid());

    [FatoComBanco]
    public async Task Cada_ato_recusa_sem_a_sua_permissao_e_a_saida_do_paciente_pede_a_de_devolver()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        ComoRecepcao(a);
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 280m));
        var recebimento = await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.AgendamentoId == id);
        var balcao = a.Servico<IServicoDoBalcao>();
        var saidas = a.Servico<IServicoDasEntradasESaidas>();
        var categoria = (await saidas.CategoriasDeSaidaAsync())[0].Id;
        SaidaInformada Devolucao() => new(10m, FormaNoBalcao.Dinheiro, "Devolução fictícia", categoria, Guid.NewGuid(), AgendamentoId: id);

        // A Recepção como nasce na produção: não devolve, nem pela saída; a despesa comum continua dela.
        (await saidas.LancarSaidaAsync(Devolucao())).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await saidas.LancarSaidaAsync(new SaidaInformada(10m, FormaNoBalcao.Dinheiro, "Material fictício", categoria, Guid.NewGuid()))).Sucesso.Should().BeTrue();

        Sem(a, PermissoesDoFinanceiro.DevolverAoPaciente);
        (await saidas.LancarSaidaAsync(Devolucao())).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await balcao.EstornarAsync(recebimento.Id, "Teste fictício")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Sem(a, PermissoesDoFinanceiro.CorrigirFormaDePagamento);
        (await balcao.TrocarFormaAsync(new TrocaDeForma(recebimento.Id, FormaNoBalcao.Dinheiro, FormaNoBalcao.Pix, "Teste fictício"))).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Sem(a, PermissoesDoFinanceiro.CancelarDocumentos);
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(recebimento.TituloId, "Teste fictício")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Sem(a, PermissoesDoFinanceiro.Estornar);
        var movimento = recebimento.Partes.Count > 0 ? recebimento.Partes[0].MovimentoId : Guid.Empty;
        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(movimento, "Teste fictício")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);

        // Só com a de devolver, a saída ligada ao atendimento entra.
        a.Usuario.Entrar("Fernanda Financeiro", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDoFinanceiro.DevolverAoPaciente], Guid.NewGuid());
        var devolvida = await saidas.LancarSaidaAsync(Devolucao());
        devolvida.Sucesso.Should().BeTrue(devolvida.Mensagem);
    }
}
