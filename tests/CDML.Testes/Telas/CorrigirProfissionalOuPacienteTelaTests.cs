using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Ligacoes;
using CDML.Web.Previa;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v118 (A1, "errei, e agora?"): na Recepção do dia, a linha de hoje tem "Corrigir profissional ou paciente". O pop-out vem com o
/// profissional e o paciente de agora já escolhidos; sem nada mudado não há prévia e o "Gravar a correção" fica travado; com conta no caixa, o aviso vem no topo ao abrir. Sobre a prévia
/// (relógio às 10h de 12/11/2026), dados fictícios.
/// </summary>
public class CorrigirProfissionalOuPacienteTelaTests : ContextoDasTelas
{
    private const string Linhas = "tr[data-linha][data-situacao=agendado], tr[data-linha][data-situacao=confirmado]";

    /// <summary>Uma frase de bloqueio da conta ao abrir, só para o teste da tela: a parte do Financeiro (ContaNaCorrecaoDoAtendimento)
    /// só bloqueia diante de uma mudança; o desenho do bloqueio ao abrir (revisão do Design [M]) continua provado aqui.</summary>
    private const string FraseDeTeste = "Este horário já tem conta no caixa. Peça a correção ao financeiro.";

    private sealed class ContaQueTravaAoAbrir(ICorrecaoDoHorarioNaTela motor) : ICorrecaoDoHorarioNaTela
    {
        public async Task<CorrecaoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default) =>
            await motor.PrepararAsync(agendamentoId, ct) is { } tela ? tela with { BloqueioDaConta = FraseDeTeste } : null;

        public Task<CorrecaoNaResposta> PreverAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, CancellationToken ct = default) =>
            motor.PreverAsync(agendamentoId, profissionalId, pacienteId, ct);

        public Task<CorrecaoNaResposta> CorrigirAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, string? motivo, CancellationToken ct = default) =>
            motor.CorrigirAsync(agendamentoId, profissionalId, pacienteId, motivo, ct);
    }

    /// <summary>Segura a próxima prévia até o teste soltar (a resposta lenta de uma escolha anterior).</summary>
    private sealed class PreviaQueDemora(ICorrecaoDoHorarioNaTela motor) : ICorrecaoDoHorarioNaTela
    {
        public static TaskCompletionSource? Portao { get; set; }

        public Task<CorrecaoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default) => motor.PrepararAsync(agendamentoId, ct);

        public async Task<CorrecaoNaResposta> PreverAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, CancellationToken ct = default)
        {
            if (Portao is { } portao) { Portao = null; await portao.Task; }
            return await motor.PreverAsync(agendamentoId, profissionalId, pacienteId, ct);
        }

        public Task<CorrecaoNaResposta> CorrigirAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, string? motivo, CancellationToken ct = default) =>
            motor.CorrigirAsync(agendamentoId, profissionalId, pacienteId, motivo, ct);
    }

    private const string Opcoes = "[data-escolha-popout='ch-profissional'] [role=option]:not([aria-disabled=true]):not([aria-selected=true])";

    /// <summary>Abre a escolha do profissional e clica a opção, sem esperar a prévia voltar (a pessoa que clica depressa).</summary>
    private static void Escolher(IRenderedFragment t, string valor)
    {
        NaFila(t, () => t.Find("[data-correcao-do-horario] #ch-profissional").Click());
        Esperar(t, () => t.FindAll($"[data-escolha-popout='ch-profissional'] [data-opcao='{valor}']").Count == 1);
        NaFila(t, () => _ = t.Find($"[data-escolha-popout='ch-profissional'] [data-opcao='{valor}']").ClickAsync(new()));
    }

    /// <summary>
    /// CI da v118 (PR #33, robô No_notebook): a pessoa troca o profissional duas vezes antes de a primeira prévia voltar. A resposta
    /// velha, que chega por último, não apaga a prévia da escolha de agora nem trava o Gravar. Prova do contrário: sem a conferência
    /// do pedido mais novo em PreverAsync, a prévia que fica é a da primeira escolha e o teste reprova.
    /// </summary>
    [Fact]
    public void A_previa_de_uma_escolha_anterior_que_volta_depois_nao_vale()
    {
        Services.AddScoped<ICorrecaoDoHorarioNaTela>(sp => new PreviaQueDemora(sp.GetRequiredService<RecepcaoDaPrevia>().CorrecaoDoHorario(sp)));
        try
        {
            var t = AbrirACorrecao();
            NaFila(t, () => t.Find("[data-correcao-do-horario] #ch-profissional").Click());
            Esperar(t, () => t.FindAll(Opcoes).Count > 0);
            var valores = t.FindAll(Opcoes).Select(o => (Valor: o.GetAttribute("data-opcao")!, Nome: o.QuerySelector(".campo-escolha__rotulo")!.TextContent.Trim())).ToList();
            NaFila(t, () => t.Find("[data-escolha-fora]").Click());

            // Acha uma escolha que a prévia aceita (a de agora) e outra qualquer (a velha).
            (string Valor, string Nome)? agora = null;
            foreach (var v in valores)
            {
                Escolher(t, v.Valor);
                Esperar(t, () => t.FindAll("[data-previa-da-correcao], [data-recusa], [data-erro-campo]").Count > 0);
                if (t.FindAll("[data-previa-da-correcao]").Count > 0) { agora = v; break; }
            }

            agora.Should().NotBeNull("a prévia precisa de um outro profissional que aceite o horário");
            valores.Should().HaveCountGreaterThan(1, "a prova pede duas escolhas diferentes");
            var velha = valores.First(v => v.Valor != agora!.Value.Valor);

            var portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            PreviaQueDemora.Portao = portao;
            Escolher(t, velha.Valor);        // a primeira escolha: a prévia fica presa
            Escolher(t, agora!.Value.Valor);  // a escolha de agora, antes da primeira voltar
            NaFila(t, () => portao.SetResult());

            Esperar(t, () => t.FindAll("[data-previa-da-correcao] [data-profissional-para]").Count == 1);
            t.WaitForAssertion(() =>
            {
                t.Find("#ch-profissional").GetAttribute("data-valor").Should().Be(agora.Value.Valor);
                t.Find("[data-previa-da-correcao] [data-profissional-para]").TextContent.Should().Contain(agora.Value.Nome, "vale a prévia da escolha de agora");
                t.Find("[data-acao=confirmar-correcao]").HasAttribute("disabled").Should().BeFalse("a prévia da escolha de agora destrava o Gravar");
            }, TimeSpan.FromSeconds(5));
            t.FindAll("[data-recusa]").Should().BeEmpty();
        }
        finally
        {
            PreviaQueDemora.Portao = null;
        }
    }

    /// <summary>
    /// Abre a correção na primeira linha agendada ou confirmada; com <paramref name="comConta"/>, a conta trava ao abrir (o desenho
    /// do bloqueio, revisão do Design); sem, nenhuma linha da prévia trava ao abrir.
    /// </summary>
    private IRenderedComponent<RecepcaoDoDia> AbrirACorrecao(bool comConta = false)
    {
        if (comConta) Services.AddScoped<ICorrecaoDoHorarioNaTela>(sp => new ContaQueTravaAoAbrir(sp.GetRequiredService<RecepcaoDaPrevia>().CorrecaoDoHorario(sp)));
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll(Linhas).Count > 0);
        var total = t.FindAll(Linhas).Count;
        for (var i = 0; i < total; i++)
        {
            var indice = i;
            NaFila(t, () => t.FindAll(Linhas)[indice].Click());
            Esperar(t, () => t.FindAll("[data-acao=corrigir-profissional-ou-paciente]").Count == 1);
            NaFila(t, () => t.Find("[data-acao=corrigir-profissional-ou-paciente]").Click());
            Esperar(t, () => t.FindAll("[data-correcao-do-horario] #ch-motivo, [data-correcao-bloqueada]").Count > 0);
            if (t.FindAll("[data-correcao-do-horario] [data-bloqueio-da-conta]").Count > 0 == comConta) return t;
            NaFila(t, () => t.FindAll("[data-correcao-do-horario] button").First(b => b.TextContent.Trim() is "Voltar" or "Fechar").Click());
            Esperar(t, () => t.FindAll("[data-correcao-do-horario]").Count == 0);
        }

        throw new InvalidOperationException(comConta ? "a prévia não tem horário de hoje com conta no caixa" : "a prévia não tem horário de hoje sem conta no caixa");
    }

    [Fact]
    public void Com_conta_no_caixa_o_aviso_vem_no_topo_ao_abrir_e_os_campos_ficam_travados()
    {
        var t = AbrirACorrecao(comConta: true);
        var aviso = t.Find("[data-correcao-do-horario] [data-bloqueio-da-conta]");
        aviso.TextContent.Trim().Should().Be(FraseDeTeste);
        t.FindAll("[data-previa-da-correcao] [data-bloqueio-da-conta]").Should().BeEmpty("o aviso fica fora do resumo (sem cartão dentro de cartão)");
        t.Find("[data-campos-da-correcao]").HasAttribute("disabled").Should().BeTrue("a pessoa não preenche o que não vai poder gravar");
        t.FindAll("[data-acao=confirmar-correcao]").Should().BeEmpty("bloqueada pela conta, não há o que gravar (Design, [M])");
        t.FindAll("[data-correcao-do-horario] button").Where(b => b.TextContent.Trim() == "Voltar").Should().BeEmpty();
        t.Find("[data-acao=fechar-correcao]").TextContent.Trim().Should().Be("Fechar");
    }

    [Fact]
    public void O_pop_out_vem_com_o_de_agora_e_sem_mudanca_o_Corrigir_fica_travado()
    {
        var t = AbrirACorrecao();
        t.FindAll("[data-correcao-bloqueada]").Should().BeEmpty("o horário de hoje, vivo, com a permissão, corrige");
        t.FindAll("[data-bloqueio-da-conta]").Should().BeEmpty();
        t.Find("[data-campos-da-correcao]").HasAttribute("disabled").Should().BeFalse("prova negativa do travado: sem conta, os campos abrem");
        t.FindAll("#ch-profissional").Should().ContainSingle();
        t.FindAll("[data-paciente-escolhido]").Should().ContainSingle("o paciente de agora já vem escolhido: a pessoa só troca o que estava errado");
        t.FindAll("[data-previa-da-correcao]").Should().BeEmpty("sem nada mudado não há prévia");
        t.Find("[data-acao=confirmar-correcao]").HasAttribute("disabled").Should().BeTrue("prova negativa: sem mudança não se grava");
        t.Find("[data-acao=confirmar-correcao]").ClassList.Should().Contain("botao--principal");
        t.Find("[data-acao=confirmar-correcao]").TextContent.Trim().Should().Be("Gravar a correção");

        NaFila(t, () => t.FindAll("[data-correcao-do-horario] button").First(b => b.TextContent.Trim() == "Voltar").Click());
        Esperar(t, () => t.FindAll("[data-correcao-do-horario]").Count == 0);
    }

    [Fact]
    public void Trocar_o_paciente_abre_a_busca_e_o_motivo_fica_no_pe()
    {
        var t = AbrirACorrecao();
        NaFila(t, () => t.Find("[data-correcao-do-horario] [data-acao=trocar-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-correcao-do-horario] [data-busca-paciente]").Count == 1);
        t.FindAll("[data-previa-da-correcao]").Should().BeEmpty("com o paciente ainda em busca, não há prévia");
        t.Find("[data-acao=confirmar-correcao]").HasAttribute("disabled").Should().BeTrue();
        t.FindAll("#ch-motivo").Should().ContainSingle();
    }
}
