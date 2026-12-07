using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao;

/// <summary>Relógio parado às 8h30 de 12/11/2026, antes da chamada semeada das 9h04 (a prévia aberta de manhã cedo).</summary>
public sealed class RelogioDeManhaCedo : IRelogio
{
    public DateTimeOffset Agora { get; } = new(2026, 11, 12, 8, 30, 0, TimeSpan.FromHours(-3));
    public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);
}

/// <summary>
/// O defeito do dono (17/11): o painel da TV parava em "José A. → Consultório 1". A prévia semeava essa chamada às 9h04; aberta
/// antes disso, ela ficava "no futuro", no topo, e toda chamada de verdade (mais antiga que ela) entrava por baixo. Agora a
/// chamada com hora depois de agora não conta (ServicoDaFila.PainelAsync) e a semente nunca passa de agora.
/// </summary>
public class PainelTrocaNaChamadaTests : ContextoDasTelas
{
    public PainelTrocaNaChamadaTests()
    {
        Services.AddSingleton<IRelogio, RelogioDeManhaCedo>();
    }

    // Quem chama na prévia é a médica fictícia; o Master só vê o consultório (D042), mas é quem lê o painel da recepção.
    private async Task<T> ComoProfissional<T>(Func<Task<T>> acao)
    {
        VerComoProfissional();
        try { return await acao(); }
        finally { VerComoMaster(); }
    }

    [Fact]
    public async Task Chamar_pelo_consultorio_poe_o_paciente_no_topo_do_painel_mesmo_de_manha_cedo()
    {
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        var fila = Services.GetRequiredService<IFilaNaTela>();
        var antes = await fila.PainelAsync();
        antes.Chamadas.Should().OnlyContain(c => c.Em <= new RelogioDeManhaCedo().Agora, "nenhuma chamada do painel fica depois de agora");

        var linhas = (await ComoProfissional(() => consultorio.FilaAsync())).Linhas.Where(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando).ToList();
        linhas.Should().NotBeEmpty("a prévia tem paciente esperando a Dra. Lívia");
        var r = await ComoProfissional(() => consultorio.ChamarAsync(linhas[0].AgendamentoId));
        r.Resultado.Ok.Should().BeTrue(r.Resultado.Mensagem);

        var depois = await fila.PainelAsync();
        depois.Chamadas[0].Nome.Should().Be(r.Chamada!.NomeNoPainel, "a chamada que acabou de acontecer é o destaque do painel");
        depois.Chamadas[0].ChamadaId.Should().NotBe(antes.Chamadas.Count > 0 ? antes.Chamadas[0].ChamadaId : Guid.Empty);
    }

    [Fact]
    public async Task Chamar_de_novo_a_mesma_pessoa_e_uma_chamada_nova_no_topo()
    {
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        var fila = Services.GetRequiredService<IFilaNaTela>();
        var linha = (await ComoProfissional(() => consultorio.FilaAsync())).Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        (await ComoProfissional(() => consultorio.ChamarAsync(linha.AgendamentoId))).Resultado.Ok.Should().BeTrue();
        var primeira = (await fila.PainelAsync()).Chamadas[0];
        (await ComoProfissional(() => consultorio.ChamarAsync(linha.AgendamentoId))).Resultado.Ok.Should().BeTrue();

        // O relógio do teste está parado: as duas chamadas têm a mesma hora. O que importa é a rechamada ser chamada NOVA
        // (outro id): o painel a anuncia e toca de novo (ChamadasNovasDoPainel).
        (await fila.PainelAsync()).Chamadas.Where(c => c.Nome == primeira.Nome).Select(c => c.ChamadaId).Distinct().Should().HaveCount(2);
    }
}

/// <summary>
/// A Mesa do dia sem os "retornos a marcar": saíram em 07/12/2026 com o pedido de retorno (dono). O "Agendar o retorno" do
/// direito de retorno (Recados e pendências › Retornos) continua abrindo a agenda pelo endereço, uma vez só.
/// </summary>
public class RetornosAMarcarTelaTests : ContextoDasTelas
{
    [Fact]
    public void A_mesa_do_dia_nao_tem_mais_a_aba_dos_retornos_pedidos()
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("recepcao/mesa");
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("#aba-profissionais").Count == 1);
        t.FindAll("#aba-retornos").Should().BeEmpty();
        t.FindAll("[data-retornos-a-marcar]").Should().BeEmpty();
        t.Markup.Should().NotContain("Pedir retorno");
    }

    [Fact]
    public void Agendar_pelo_endereco_abre_uma_vez_e_tira_a_acao_do_endereco()
    {
        // B28: depois de abrir o Agendar pelo endereço (do "Agendar o retorno"), recarregar ou voltar não reabre nem marca outro.
        var paciente = Guid.NewGuid();
        var agendar = $"recepcao/agenda?acao=agendar&paciente={paciente}&dia=2026-11-20&retorno=1";
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo(agendar);
        var agenda = RenderComponent<CDML.Web.Telas.Recepcao.Agenda>();
        // v89: o Agendar pelo endereço abre o guia "Paciente novo + agendar" (o pop-out antigo saiu).
        Esperar(agenda, () => agenda.FindAll("[data-fluxo=paciente-agendar]").Count == 1);
        nav.Uri.Should().NotContain("acao=").And.NotContain("paciente=").And.NotContain("retorno=");
    }
}
