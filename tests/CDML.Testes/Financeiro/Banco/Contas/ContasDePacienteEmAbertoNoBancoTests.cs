using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v115 (dono, 06/12/2026): o paciente paga no ato; não existe conta de paciente vencida. Mas o dinheiro que ficou em aberto (a saída sem
/// receber, o "a receber no dia" de ontem) não some da lista: em Contas a receber segue em A vencer, sem virar "Vencida". Só o convênio vence.
/// </summary>
public class ContasDePacienteEmAbertoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 16);

    [FatoComBanco]
    public async Task Conta_de_paciente_que_ficou_em_aberto_aparece_em_A_vencer_no_dia_seguinte_e_nunca_em_Vencidas()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        a.Usuario.EntrarComoGestor();
        await a.PlanoInicialAsync();
        var categoria = await a.CategoriaAsync("1.01");
        var contas = a.Servico<IServicoDasContasSimples>();

        async Task<Guid> QuemAsync(string nome, TipoDeContraparte tipo)
        {
            var r = await a.Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(tipo, nome, null, null, null, null, null, null, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var paciente = await QuemAsync("Paciente Exemplo", TipoDeContraparte.Paciente);
        var convenio = await QuemAsync("Convênio Exemplo", TipoDeContraparte.Convenio);
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Receber, paciente, 90m, Hoje.AddDays(-3), categoria, 1, "A receber do atendimento de ontem"))).Sucesso.Should().BeTrue();
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Receber, convenio, 500m, Hoje.AddDays(-3), categoria, 1, "Lote fictício"))).Sucesso.Should().BeTrue();

        var aVencer = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer));
        aVencer.Linhas.Select(l => (l.Quem, l.Saldo)).Should().Equal([("Paciente Exemplo", 90m)], "o dinheiro do paciente não some da lista");
        aVencer.Linhas.Single().DePaciente.Should().BeTrue("a tela diz \"em aberto desde\" e não \"atrasada\"");
        var vencidas = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Vencidas));
        vencidas.Linhas.Select(l => l.Quem).Should().Equal(["Convênio Exemplo"], "só o convênio vence");
        vencidas.Linhas.Single().DePaciente.Should().BeFalse();
        vencidas.Abas.Should().Equal(new TotalDaAba(AbaDasContas.AVencer, 1, 90m), new TotalDaAba(AbaDasContas.Vencidas, 1, 500m), new TotalDaAba(AbaDasContas.Pagas, 0, 0m));

        var busca = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, Busca: "paciente exemplo"));
        busca.Linhas.Should().ContainSingle("a busca também acha a conta em aberto do paciente");
    }
}
