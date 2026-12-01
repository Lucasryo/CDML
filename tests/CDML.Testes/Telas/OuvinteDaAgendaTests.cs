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
        var ouvinte = new OuvinteDaAgenda(avisos, m => m.Any(x => x.Dia == Hoje), NoCircuito, respiro: TimeSpan.Zero, reler: async () =>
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

    /// <summary>Revisão da Qualidade do 4f51ddab (1): o Meu dia de um médico não relê a cada ação de OUTRO médico; sem profissional, vale o dia todo.</summary>
    [Fact]
    public async Task So_o_profissional_da_tela_e_uma_rajada_vira_uma_releitura()
    {
        var avisos = new AvisosDaAgenda();
        var outro = Guid.NewGuid();
        var releituras = 0;
        using var ouvinte = new OuvinteDaAgenda(avisos, m => m.Any(x => x.Toca(Hoje, Profissional)), NoCircuito, () => { releituras++; return Task.CompletedTask; },
            respiro: TimeSpan.FromMilliseconds(200));

        avisos.Publicar([new MudancaNaAgenda(Hoje, outro)]);
        await ouvinte.Ultima;   // se tivesse pedido releitura, ela terminaria aqui (depois do respiro)
        releituras.Should().Be(0, "a ação de outro médico não relê este Meu dia");

        avisos.Publicar([new MudancaNaAgenda(Hoje, Profissional)]);
        avisos.Publicar([new MudancaNaAgenda(Hoje, null)]);   // sem profissional (um recebimento sem agendamento lido): vale o dia todo
        avisos.Publicar([new MudancaNaAgenda(Hoje, Profissional)]);
        await ouvinte.Ultima;
        releituras.Should().Be(1, "a rajada, no respiro, vira uma releitura só");
    }

    /// <summary>Revisão da Qualidade do 4f51ddab (2): com a tela gravando, o aviso não se perde; relê quando a gravação termina.</summary>
    [Fact]
    public async Task Gravando_o_aviso_fica_pendente_e_rele_ao_retomar()
    {
        var avisos = new AvisosDaAgenda();
        var gravando = true;
        var releituras = 0;
        using var ouvinte = new OuvinteDaAgenda(avisos, m => m.Any(x => x.Dia == Hoje), NoCircuito, () => { releituras++; return Task.CompletedTask; },
            ocupada: () => gravando, respiro: TimeSpan.Zero);

        avisos.Publicar([new MudancaNaAgenda(Hoje, Profissional)]);
        await ouvinte.Ultima;
        releituras.Should().Be(0, "gravando, a releitura espera");

        gravando = false;
        ouvinte.Retomar();
        await ouvinte.Ultima;
        releituras.Should().Be(1, "o aviso que chegou gravando relê no fim da gravação");
        ouvinte.Retomar();
        await ouvinte.Ultima;
        releituras.Should().Be(1, "sem aviso pendente, retomar não relê");
    }

    /// <summary>Revisão da Qualidade do 4f51ddab (4): ao reconectar o circuito (rede, troca de cor), relê o que pode ter perdido.</summary>
    [Fact]
    public async Task Ao_reconectar_o_circuito_rele()
    {
        var avisos = new AvisosDaAgenda();
        var conexao = new ConexaoDoCircuito();
        var releituras = 0;
        using var ouvinte = new OuvinteDaAgenda(avisos, _ => false, NoCircuito, () => { releituras++; return Task.CompletedTask; }, respiro: TimeSpan.Zero, conexao: conexao);

        await conexao.OnConnectionUpAsync(null!, CancellationToken.None);
        releituras.Should().Be(0, "a primeira conexão não é reconexão");
        await conexao.OnConnectionUpAsync(null!, CancellationToken.None);
        await ouvinte.Ultima;
        releituras.Should().Be(1);
    }
}
