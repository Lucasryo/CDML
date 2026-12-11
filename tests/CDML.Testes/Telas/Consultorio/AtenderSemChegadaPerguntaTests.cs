using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// M5 (v118, errei-e-agora): "Atender" num paciente que ainda não chegou registrava a chegada sem perguntar; um clique na
/// linha errada virava chegada que não houve. Agora o Meu dia pergunta "X ainda não chegou. Atender assim mesmo?"; o Não
/// deixa tudo como estava, o Sim registra a chegada e abre o atendimento.
/// </summary>
public class AtenderSemChegadaPerguntaTests : ContextoDasTelas
{
    public AtenderSemChegadaPerguntaTests() => VerComoProfissional();

    [Fact]
    public async Task Atender_quem_nao_chegou_pergunta_antes_e_o_nao_deixa_tudo_como_estava()
    {
        // Com alguém na sala, o Atender de quem não chegou fica desligado (B22): finaliza quem a prévia deixa em atendimento.
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        // A semente marca o agendamento "em atendimento" sem registro clínico: o Iniciar abre o registro (ou devolve o aberto).
        foreach (var l in (await consultorio.FilaAsync()).Linhas.Where(l => l.DoUsuario && l.Situacao == SituacaoDoAtendimentoClinico.EmAtendimento))
        {
            var id = l.AtendimentoId ?? (await consultorio.IniciarAsync(l.AgendamentoId)).Id!.Value;
            var f = await consultorio.FinalizarAsync(id, new EvolucaoInformada(null, null, null, "Evolução fictícia do teste.", null));
            f.Resultado.Ok.Should().BeTrue(f.Resultado.Mensagem);
        }

        var dialogos = Services.GetRequiredService<Dialogos>();
        var nav = Services.GetRequiredService<NavigationManager>();
        var t = RenderComponent<MeuDia>();
        Esperar(t, () => t.FindAll("[data-acao=atender-sem-chegada]:not([disabled])").Count > 0);
        var antes = t.FindAll("[data-acao=atender-sem-chegada]:not([disabled])").Count;

        NaFila(t, () => t.Find("[data-acao=atender-sem-chegada]:not([disabled])").Click());
        Esperar(t, () => dialogos.Atual is not null);
        dialogos.Atual!.Titulo.Should().EndWith("ainda não chegou. Atender assim mesmo?");
        dialogos.Atual.Confirmar.Should().Be("Atender assim mesmo");
        NaFila(t, () => dialogos.Responder(false));

        Esperar(t, () => dialogos.Atual is null);
        nav.Uri.Should().NotContain("/consultorio/atendimento/", "o Não não abre o atendimento");
        t.FindAll("[data-acao=atender-sem-chegada]:not([disabled])").Should().HaveCount(antes, "o Não não registra chegada");

        NaFila(t, () => t.Find("[data-acao=atender-sem-chegada]:not([disabled])").Click());
        Esperar(t, () => dialogos.Atual is not null);
        NaFila(t, () => dialogos.Responder(true));
        t.WaitForAssertion(() => nav.Uri.Should().Contain("/consultorio/atendimento/"), TimeSpan.FromSeconds(5));
    }
}
