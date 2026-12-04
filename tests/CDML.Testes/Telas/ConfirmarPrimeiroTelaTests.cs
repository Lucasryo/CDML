using Bunit;
using CDML.Aplicacao.Recepcao.RiscoDeFalta;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CDML.Web.Telas.Recepcao.Crm;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, o bloco "Confirmar primeiro" da Rodada do dia: aparece com quem tem risco alto ou médio e ainda não confirmou (no máximo 8),
/// some quando não há ninguém ou quando o recurso está desligado, e o botão chama a confirmação que a Rodada já tem. Dados fictícios.
/// </summary>
public class ConfirmarPrimeiroTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Dia = new(2026, 11, 13);

    private static RiscoDoHorario Item(string paciente, FaixaDoRiscoDeFalta faixa, string porQue, SituacaoDoAgendamento situacao = SituacaoDoAgendamento.Agendado, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), Guid.NewGuid(), paciente, new TimeOnly(9, 30), "Dra. Exemplo Risco", situacao, faixa, porQue, 0);

    private void Com(params RiscoDoHorario[] itens) =>
        Services.Replace(ServiceDescriptor.Scoped<IRiscoDeFaltaNaTela>(_ => new RiscosFixos(itens)));

    [Fact]
    public void Aparece_com_alto_e_medio_com_o_por_que_o_selo_escrito_e_o_botao_da_confirmacao()
    {
        var alto = Item("Marta Exemplo Faltosa", FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 4 · marcado 40 dias antes da consulta · ainda não confirmou");
        Com(alto, Item("Nair Exemplo Media", FaixaDoRiscoDeFalta.Medio, "Marcado 30 dias antes da consulta · ainda não confirmou"),
            Item("Carla Exemplo Confirmada", FaixaDoRiscoDeFalta.Medio, "Faltou 2 das últimas 4 · já confirmou", SituacaoDoAgendamento.Confirmado),
            Item("Fabiana Exemplo Fiel", FaixaDoRiscoDeFalta.Baixo, string.Empty));
        Guid? confirmado = null;

        var t = RenderComponent<ConfirmarPrimeiro>(p => p.Add(x => x.Data, Dia).Add(x => x.PodeConfirmar, true)
            .Add(x => x.OnConfirmar, EventCallback.Factory.Create<Guid>(this, id => confirmado = id)));
        Esperar(t, () => t.FindAll("[data-confirmar-primeiro]").Count == 1);

        var linhas = t.FindAll("[data-risco-de]");
        linhas.Select(l => l.GetAttribute("data-risco")).Should().Equal(["Alto", "Medio"], "baixo e já confirmado ficam só na tabela da Rodada");
        linhas[0].TextContent.Should().Contain("Marta Exemplo Faltosa").And.Contain("09:30").And.Contain("Dra. Exemplo Risco")
            .And.Contain("Faltou 2 das últimas 4 · marcado 40 dias antes da consulta · ainda não confirmou").And.Contain("Risco alto", "o selo diz o risco em texto, não só na cor");
        linhas[1].TextContent.Should().Contain("Risco médio");
        t.Markup.Should().NotContain("Carla Exemplo Confirmada").And.NotContain("Fabiana Exemplo Fiel");

        NaFila(t, () => linhas[0].QuerySelector("[data-acao=confirmar-primeiro]")!.Click());
        Esperar(t, () => confirmado is not null);
        confirmado.Should().Be(alto.AgendamentoId, "o botão entrega o horário à confirmação que a tela já tem");
    }

    [Fact]
    public void Ao_clicar_o_horario_sai_do_bloco_na_hora_antes_de_a_confirmacao_terminar()
    {
        var alto = Item("Marta Exemplo Faltosa", FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 4 · ainda não confirmou");
        Com(alto, Item("Nair Exemplo Media", FaixaDoRiscoDeFalta.Medio, "Marcado 30 dias antes da consulta · ainda não confirmou"));
        var confirmando = new TaskCompletionSource();
        var cliques = 0;
        var t = RenderComponent<ConfirmarPrimeiro>(p => p.Add(x => x.Data, Dia).Add(x => x.PodeConfirmar, true)
            .Add(x => x.OnConfirmar, EventCallback.Factory.Create<Guid>(this, _ => { cliques++; return confirmando.Task; })));
        Esperar(t, () => t.FindAll("[data-risco-de]").Count == 2);

        NaFila(t, () => t.Find($"[data-risco-de='{alto.AgendamentoId}'] [data-acao=confirmar-primeiro]").Click());

        Esperar(t, () => cliques == 1);
        t.FindAll($"[data-risco-de='{alto.AgendamentoId}']").Should().BeEmpty("com a confirmação ainda em curso, não há mais botão para um segundo clique");
        t.FindAll("[data-risco-de]").Should().ContainSingle("o outro horário continua no bloco");
        confirmando.SetResult();
    }

    [Fact]
    public void Quem_pediu_para_cancelar_ou_remarcar_nao_aparece_no_bloco()
    {
        var cancelar = Item("Marta Exemplo Cancela", FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 4 · ainda não confirmou");
        var remarcar = Item("Nair Exemplo Remarca", FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 4 · ainda não confirmou");
        var semPedido = Item("Carla Exemplo Calada", FaixaDoRiscoDeFalta.Medio, "Marcado 30 dias antes da consulta · ainda não confirmou");
        Com(cancelar, remarcar, semPedido);

        var t = RenderComponent<ConfirmarPrimeiro>(p => p.Add(x => x.Data, Dia).Add(x => x.PodeConfirmar, true)
            .Add(x => x.ComPedido, new HashSet<Guid> { cancelar.AgendamentoId, remarcar.AgendamentoId }));
        Esperar(t, () => t.FindAll("[data-confirmar-primeiro]").Count == 1);

        t.FindAll("[data-risco-de]").Select(l => l.GetAttribute("data-risco-de")).Should().Equal([semPedido.AgendamentoId.ToString()],
            "quem pediu para cancelar ou remarcar não recebe a oferta de marcar como confirmado");
        t.Markup.Should().NotContain("Marta Exemplo Cancela").And.NotContain("Nair Exemplo Remarca");

        // Controle (prova negativa): sem os pedidos, os mesmos três aparecem.
        t.SetParametersAndRender(p => p.Add(x => x.ComPedido, new HashSet<Guid>()));
        t.FindAll("[data-risco-de]").Should().HaveCount(3);
    }

    [Fact]
    public void Mostra_no_maximo_oito_e_sem_poder_confirmar_nao_tem_botao()
    {
        Com(Enumerable.Range(1, 11).Select(n => Item($"Paciente Exemplo {n}", n <= 3 ? FaixaDoRiscoDeFalta.Alto : FaixaDoRiscoDeFalta.Medio, "Marcado 30 dias antes da consulta · ainda não confirmou")).ToArray());

        var t = RenderComponent<ConfirmarPrimeiro>(p => p.Add(x => x.Data, Dia));
        Esperar(t, () => t.FindAll("[data-confirmar-primeiro]").Count == 1);

        t.FindAll("[data-risco-de]").Should().HaveCount(ConfirmarPrimeiro.Maximo);
        t.FindAll("[data-risco=Alto]").Should().HaveCount(3, "os de risco alto vêm primeiro e cabem todos");
        t.FindAll("[data-acao=confirmar-primeiro]").Should().BeEmpty("quem só vê a Rodada não confirma");
    }

    [Fact]
    public void Nao_aparece_sem_risco_alto_ou_medio_nem_com_o_recurso_desligado()
    {
        Com(Item("Fabiana Exemplo Fiel", FaixaDoRiscoDeFalta.Baixo, string.Empty), Item("Nair Exemplo Nova", FaixaDoRiscoDeFalta.Baixo, "Sem consulta anterior registrada · ainda não confirmou"));
        var semRisco = RenderComponent<ConfirmarPrimeiro>(p => p.Add(x => x.Data, Dia));
        semRisco.WaitForAssertion(() => semRisco.Markup.Trim().Should().BeEmpty("sem ninguém em risco, o bloco não ocupa a tela"));
    }

    [Fact]
    public void Com_o_recurso_desligado_o_bloco_nao_aparece_nem_le_o_risco()
    {
        var riscos = new RiscosFixos([Item("Marta Exemplo Faltosa", FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 4 · ainda não confirmou")]);
        Services.Replace(ServiceDescriptor.Scoped<IRiscoDeFaltaNaTela>(_ => riscos));
        Services.Replace(ServiceDescriptor.Scoped<IServicoDeRecursos>(_ => new SemConfirmarPrimeiro()));

        var t = RenderComponent<ConfirmarPrimeiro>(p => p.Add(x => x.Data, Dia));

        t.WaitForAssertion(() => t.Markup.Trim().Should().BeEmpty());
        riscos.Leituras.Should().Be(0, "desligado, a tela nem pergunta");
    }

    [Fact]
    public async Task Na_rodada_do_dia_o_bloco_confirma_pela_mesma_confirmacao_da_linha()
    {
        // O risco é fixo (a prévia não tem faltas certas); o horário é um de verdade da prévia, ainda por confirmar.
        var riscos = new RiscosFixos([]);
        Services.Replace(ServiceDescriptor.Scoped<IRiscoDeFaltaNaTela>(_ => riscos));
        VerComoMaster();
        var relogio = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>();
        var whats = Services.GetRequiredService<IWhatsAppNaTela>();
        var alvo = (await whats.ConfirmacoesAsync(relogio.Hoje)).Itens.First(h => h.SituacaoDoAgendamento == SituacaoDoAgendamento.Agendado);
        riscos.Itens = [Item(alvo.Paciente, FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 4 · ainda não confirmou", id: alvo.AgendamentoId)];

        var t = RenderComponent<RodadaDoDia>();
        Esperar(t, () => t.FindAll($"[data-confirmar-primeiro] [data-risco-de='{alvo.AgendamentoId}']").Count == 1);
        t.FindAll($"tr[data-rodada='{alvo.AgendamentoId}']").Should().ContainSingle("o horário continua na tabela: o bloco só põe na frente");

        riscos.Itens = [];
        NaFila(t, () => t.Find("[data-confirmar-primeiro] [data-acao=confirmar-primeiro]").Click());
        Esperar(t, () => t.Find($"tr[data-rodada='{alvo.AgendamentoId}']").GetAttribute("data-estado") == "Confirmado");
        (await whats.ConfirmacoesAsync(relogio.Hoje)).Itens.Single(h => h.AgendamentoId == alvo.AgendamentoId).SituacaoDoAgendamento
            .Should().Be(SituacaoDoAgendamento.Confirmado, "confirmou NA agenda, pelo mesmo caminho da linha");
        Esperar(t, () => t.FindAll("[data-confirmar-primeiro]").Count == 0);
    }

    private sealed class RiscosFixos(IReadOnlyList<RiscoDoHorario> itens) : IRiscoDeFaltaNaTela
    {
        public IReadOnlyList<RiscoDoHorario> Itens { get; set; } = itens;

        public int Leituras { get; private set; }

        public Task<RiscosDeFaltaDoDia> DoDiaAsync(DateOnly data, CancellationToken ct = default)
        {
            Leituras++;
            return Task.FromResult(new RiscosDeFaltaDoDia(data, true, Itens));
        }
    }

    private sealed class SemConfirmarPrimeiro : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(chave != RecursosDoRiscoDeFalta.ConfirmarPrimeiro);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { RecursosDoRiscoDeFalta.ConfirmarPrimeiro });
    }
}
