using CDML.Aplicacao.Recepcao;
using CDML.Web.Ligacoes;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v98-2, item 4: o ouvinte da tela relê só quando o dia dela mudou, uma releitura por vez (a que chega no meio pede UMA a mais,
/// nunca duas juntas) e para de ouvir ao fechar. Sem banco e sem tela.
/// </summary>
public class OuvinteDaAgendaTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);
    private static readonly Guid Profissional = Guid.NewGuid();

    private static Task NoCircuito(Func<Task> f) => f();

    [Fact]
    public async Task Rele_so_o_dia_da_tela_uma_vez_por_vez_e_para_ao_fechar()
    {
        var avisos = new AvisosDaAgenda();
        var releituras = 0;
        var juntas = 0;
        var maximoJuntas = 0;
        var liberar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ouvinte = new OuvinteDaAgenda(avisos, m => m.Any(x => x.Dia == Hoje), NoCircuito, async () =>
        {
            releituras++;
            maximoJuntas = Math.Max(maximoJuntas, Interlocked.Increment(ref juntas));
            if (releituras == 1) await liberar.Task;   // a primeira releitura demora: os avisos chegam no meio dela
            Interlocked.Decrement(ref juntas);
        });

        avisos.Publicar([new MudancaNaAgenda(Hoje.AddDays(1), Profissional)]);
        releituras.Should().Be(0, "outro dia: a tela não relê");

        avisos.Publicar([new MudancaNaAgenda(Hoje, Profissional)]);
        avisos.Publicar([new MudancaNaAgenda(Hoje, Profissional)]);
        avisos.Publicar([new MudancaNaAgenda(Hoje, Profissional)]);
        liberar.SetResult();
        await ouvinte.Ultima;
        releituras.Should().Be(2, "os três avisos do meio viram UMA releitura a mais");
        maximoJuntas.Should().Be(1, "nunca duas leituras juntas no circuito");

        ouvinte.Dispose();
        avisos.Publicar([new MudancaNaAgenda(Hoje, Profissional)]);
        releituras.Should().Be(2, "fechada a tela, ninguém relê");
    }

    [Fact]
    public void Um_ouvinte_que_falha_nao_impede_os_outros()
    {
        var avisos = new AvisosDaAgenda();
        var ouviu = false;
        avisos.Mudou += _ => throw new ObjectDisposedException("circuito");
        avisos.Mudou += _ => ouviu = true;
        avisos.Publicar([new MudancaNaAgenda(Hoje, Profissional)]);
        ouviu.Should().BeTrue();
    }
}
