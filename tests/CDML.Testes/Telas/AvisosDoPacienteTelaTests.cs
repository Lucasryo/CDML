using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Portal;
using CDML.Web.Contratos;
using CDML.Web.Portal;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111: os botões do paciente no portal ("Confirmar presença", "Cheguei", "Vou me atrasar"), a vez ("estimativa", sem nome de
/// ninguém) e os selos na linha da Recepção do dia. Os cartões e o envio com um dublê do serviço (confere o paciente e o Id que a tela
/// manda); a Recepção do dia sobre a prévia (relógio às 10h de 12/11/2026), com o motor de verdade e dados fictícios.
/// </summary>
public class AvisosDoPacienteTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Guid Paciente = Guid.NewGuid();

    private static ConsultaComAcoesNoPortal Consulta(bool hoje = true, bool confirmar = false, bool cheguei = false, DateTimeOffset? avisou = null, bool atraso = false,
        int? atrasoAvisado = null, bool naClinica = false, VezEstimada? vez = null) =>
        new(Guid.NewGuid(), hoje ? Hoje : Hoje.AddDays(3), new TimeOnly(9, 0), "Dra. Exemplo Tela", "Consulta", hoje, false, confirmar, cheguei, avisou, atraso, atrasoAvisado,
            naClinica, vez);

    /// <summary>O serviço de mentira: guarda o que a tela pediu e só aceita o paciente da sessão.</summary>
    private sealed class AvisosFalsos : IServicoDosAvisosDoPaciente
    {
        public List<ConsultaComAcoesNoPortal> Consultas { get; } = [];

        public List<AvisoDoPacienteNaRecepcao> NaRecepcao { get; } = [];

        public List<string> Pedidos { get; } = [];

        public int LeiturasDaRecepcao { get; private set; }

        public string? Recusa { get; set; }

        private Resultado Gravar(Guid pacienteId, string pedido)
        {
            pacienteId.Should().Be(Paciente, "a tela só manda o paciente da sessão");
            Pedidos.Add(pedido);
            return Recusa is { } frase ? Resultado.Falha(frase) : Resultado.Ok();
        }

        public Task<IReadOnlyList<ConsultaComAcoesNoPortal>> ConsultasComAcoesAsync(Guid pacienteId, CancellationToken ct = default)
        {
            pacienteId.Should().Be(Paciente);
            return Task.FromResult<IReadOnlyList<ConsultaComAcoesNoPortal>>([.. Consultas]);
        }

        public Task<Resultado> AvisarChegadaAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(Gravar(pacienteId, $"cheguei:{agendamentoId}"));

        public Task<Resultado> AvisarAtrasoAsync(Guid pacienteId, Guid agendamentoId, int minutos, CancellationToken ct = default) =>
            Task.FromResult(Gravar(pacienteId, $"atraso{minutos}:{agendamentoId}"));

        public Task<Resultado> ConfirmarPresencaAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(Gravar(pacienteId, $"confirmar:{agendamentoId}"));

        public Task<bool> TemPresencaConfirmadaAsync(Guid pacienteId, CancellationToken ct = default) => Task.FromResult(false);

        public Task<IReadOnlyList<AvisoDoPacienteNaRecepcao>> DoDiaNaRecepcaoAsync(DateOnly dia, CancellationToken ct = default)
        {
            LeiturasDaRecepcao++;
            return Task.FromResult<IReadOnlyList<AvisoDoPacienteNaRecepcao>>([.. NaRecepcao]);
        }
    }

    private sealed class SemAntiforgery : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken? GetAntiforgeryToken() => null;
    }

    private AvisosFalsos ComDuble()
    {
        var falso = new AvisosFalsos();
        Services.AddSingleton<IServicoDosAvisosDoPaciente>(falso);
        Services.AddSingleton<AntiforgeryStateProvider>(new SemAntiforgery());
        return falso;
    }

    // ───── O cartão: cada botão só aparece quando o serviço diz que pode ─────

    [Fact]
    public void Na_janela_o_cartao_mostra_Cheguei_e_Vou_me_atrasar_com_o_Id_da_consulta_em_cada_botao()
    {
        var c = Consulta(confirmar: true, cheguei: true, atraso: true);
        var t = RenderComponent<CartaoDaConsultaComAcoes>(p => p.Add(x => x.Consulta, c));

        t.Find("[data-acao=cheguei]").GetAttribute("value").Should().Be($"cheguei:{c.AgendamentoId}");
        t.Find("[data-acao=cheguei]").TextContent.Should().Be("Cheguei");
        t.Find("[data-acao=confirmar-presenca]").GetAttribute("value").Should().Be($"confirmar:{c.AgendamentoId}");
        t.FindAll("[data-acao=vou-me-atrasar]").Select(b => (b.TextContent, b.GetAttribute("value")))
            .Should().Equal(("10 min", $"atraso10:{c.AgendamentoId}"), ("20 min", $"atraso20:{c.AgendamentoId}"), ("30 min", $"atraso30:{c.AgendamentoId}"));
        t.FindAll("button").Should().OnlyContain(b => b.GetAttribute("type") == "submit" && b.GetAttribute("name") == "Aviso.Acao" && b.ClassList.Contains("botao--toque"),
            "todo botão envia o formulário e tem a altura de toque");
        t.FindAll(".botao--principal").Should().ContainSingle("uma ação principal só: Cheguei");
        t.Markup.Should().NotContain("{").And.NotContain("}");
    }

    [Fact]
    public void Fora_da_janela_o_Cheguei_nao_aparece()
    {
        var t = RenderComponent<CartaoDaConsultaComAcoes>(p => p.Add(x => x.Consulta, Consulta(confirmar: true, cheguei: false, atraso: true)));
        t.FindAll("[data-acao=cheguei]").Should().BeEmpty();
        t.FindAll("[data-acao=confirmar-presenca]").Should().ContainSingle();

        var futura = RenderComponent<CartaoDaConsultaComAcoes>(p => p.Add(x => x.Consulta, Consulta(hoje: false, confirmar: true)));
        futura.FindAll("[data-acao=cheguei]").Should().BeEmpty();
        futura.FindAll("[data-vou-me-atrasar]").Should().BeEmpty("o atraso é só no dia");
        futura.FindAll("button").Should().ContainSingle().Which.TextContent.Should().Be("Confirmar presença");
    }

    [Fact]
    public void Depois_de_avisar_o_cartao_diz_a_hora_e_manda_passar_na_recepcao()
    {
        var quando = new DateTimeOffset(2026, 11, 12, 11, 41, 0, TimeSpan.Zero); // 08:41 em Brasília, gravado em UTC
        var t = RenderComponent<CartaoDaConsultaComAcoes>(p => p.Add(x => x.Consulta, Consulta(avisou: quando)));
        t.Find("[data-chegada-avisada]").TextContent.Should().Be("Você avisou que chegou às 08:41. Passe na recepção para confirmar a chegada.");
        t.FindAll("button").Should().BeEmpty("um aviso por consulta");

        var atrasada = RenderComponent<CartaoDaConsultaComAcoes>(p => p.Add(x => x.Consulta, Consulta(atraso: true, atrasoAvisado: 20)));
        atrasada.Find("[data-atraso-avisado]").TextContent.Should().Be("Você avisou um atraso de 20 min. O horário continua o mesmo.");
    }

    [Fact]
    public void A_vez_e_uma_estimativa_sem_nome_de_ninguem_sem_senha_e_com_o_Atualizar()
    {
        var t = RenderComponent<CartaoDaConsultaComAcoes>(p => p
            .Add(x => x.Consulta, Consulta(naClinica: true, vez: new VezEstimada(2, 25))).Add(x => x.Atualizar, "/portal"));
        t.Find("[data-sua-vez]").TextContent.Should().Be("2 pessoas antes de você · cerca de 25 min");
        t.Find("[data-estimativa]").TextContent.Should().Contain("estimativa");
        t.Find("[data-acao=atualizar-a-vez]").GetAttribute("href").Should().Be("/portal");
        t.Markup.ToLowerInvariant().Should().NotContain("senha").And.NotContain("chamada");
        t.FindAll("button").Should().BeEmpty("quem já chegou não avisa de novo");

        RenderComponent<CartaoDaConsultaComAcoes>(p => p.Add(x => x.Consulta, Consulta(cheguei: true))).FindAll("[data-sua-vez]").Should().BeEmpty("sem chegada registrada não há vez");
    }

    // ───── O envio: o botão tocado vira o pedido certo, com o paciente da sessão ─────

    private IRenderedComponent<AcoesDasConsultasNoPortal> Acoes() => RenderComponent<AcoesDasConsultasNoPortal>(p => p.Add(x => x.PacienteId, Paciente));

    [Theory]
    [InlineData("cheguei")]
    [InlineData("confirmar")]
    [InlineData("atraso20")]
    public void O_botao_tocado_chega_ao_servico_com_o_Id_da_consulta_e_a_pagina_volta_pelo_endereco(string acao)
    {
        var falso = ComDuble();
        var c = Consulta(confirmar: true, cheguei: true, atraso: true);
        falso.Consultas.Add(c);
        var t = Acoes();
        t.FindAll("[data-consulta-com-acoes]").Should().ContainSingle();
        t.Find("h2").TextContent.Should().Be("Sua consulta de hoje");

        t.Instance.Aviso = new AcoesDasConsultasNoPortal.AvisoEnviado { Acao = $"{acao}:{c.AgendamentoId}" };
        t.Find("form").Submit();

        falso.Pedidos.Should().Equal($"{acao}:{c.AgendamentoId}");
        var nav = Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>();
        new Uri(nav.Uri).PathAndQuery.Should().Be(acao == "confirmar" ? "/?avisado=confirmada" : "/", "gravou: volta pelo endereço, e recarregar não envia de novo");
    }

    [Fact]
    public void Recusa_do_servico_aparece_na_tela_e_pedido_torto_nao_chega_ao_servico()
    {
        var falso = ComDuble();
        var c = Consulta(cheguei: true);
        falso.Consultas.Add(c);
        falso.Recusa = "O aviso de chegada vale de 60 minutos antes até o horário da consulta. Fale com a recepção.";
        var t = Acoes();

        t.Instance.Aviso = new AcoesDasConsultasNoPortal.AvisoEnviado { Acao = $"cheguei:{c.AgendamentoId}" };
        t.Find("form").Submit();
        t.Find("[data-erro-do-aviso]").TextContent.Should().Be(falso.Recusa);

        falso.Pedidos.Clear();
        foreach (var torto in new[] { null, "cheguei", "cheguei:nao-e-id", $"apagar:{c.AgendamentoId}", $"atraso15:{c.AgendamentoId}" })
        {
            t.Instance.Aviso = new AcoesDasConsultasNoPortal.AvisoEnviado { Acao = torto };
            t.Find("form").Submit();
            t.Find("[data-erro-do-aviso]").TextContent.Should().Be("Toque de novo no botão da consulta.");
        }

        falso.Pedidos.Should().BeEmpty("ação desconhecida ou Id ilegível nunca vira gravação");
    }

    [Fact]
    public void Sem_nada_a_fazer_o_bloco_nao_aparece()
    {
        ComDuble();
        var t = Acoes();
        t.FindAll("[data-acoes-das-consultas]").Should().BeEmpty();
        t.FindAll("form").Should().BeEmpty();
    }

    // ───── Os selos na linha da Recepção do dia ─────

    [Fact]
    public void O_selo_diz_que_avisou_a_chegada_com_a_hora_ou_o_atraso_e_as_linhas_dividem_uma_leitura()
    {
        var falso = ComDuble();
        var (chegou, atrasa, nada) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        falso.NaRecepcao.Add(new AvisoDoPacienteNaRecepcao(chegou, "Ana Fictícia Tela", new DateTimeOffset(2026, 11, 12, 11, 41, 0, TimeSpan.Zero), null));
        falso.NaRecepcao.Add(new AvisoDoPacienteNaRecepcao(atrasa, "Bruna Fictícia Tela", null, 20));

        var a = RenderComponent<SeloDoAvisoDoPaciente>(p => p.Add(x => x.AgendamentoId, chegou).Add(x => x.Dia, Hoje));
        var b = RenderComponent<SeloDoAvisoDoPaciente>(p => p.Add(x => x.AgendamentoId, atrasa).Add(x => x.Dia, Hoje));
        var c = RenderComponent<SeloDoAvisoDoPaciente>(p => p.Add(x => x.AgendamentoId, nada).Add(x => x.Dia, Hoje));

        var selo = a.Find("[data-selo-avisou-chegada]");
        selo.TextContent.Should().Be("Avisou que chegou às 08:41");
        selo.GetAttribute("title").Should().Be("Ana Fictícia Tela avisou pelo portal que chegou às 08:41. Confirme a chegada na linha.");
        selo.ClassList.Should().Contain("selo--sucesso");
        b.Find("[data-selo-avisou-atraso]").TextContent.Should().Be("Avisou atraso de 20 min");
        b.Find("[data-selo-avisou-atraso]").ClassList.Should().Contain("selo--atencao");
        c.Markup.Trim().Should().BeEmpty("sem aviso, a linha fica como sempre foi");
        falso.LeiturasDaRecepcao.Should().Be(1, "as linhas do dia dividem a mesma leitura (uma ida ao banco, não uma por linha)");

        // O relógio de 30 s redesenha a linha com a mesma versão: nada de banco. A fila relida (versão nova) relê os avisos, uma vez.
        a.SetParametersAndRender(p => p.Add(x => x.Versao, 0));
        falso.LeiturasDaRecepcao.Should().Be(1);
        falso.NaRecepcao.Clear();
        a.SetParametersAndRender(p => p.Add(x => x.Versao, 1));
        b.SetParametersAndRender(p => p.Add(x => x.Versao, 1));
        falso.LeiturasDaRecepcao.Should().Be(2);
        a.FindAll("[data-selo-avisou-chegada]").Should().BeEmpty("chegada registrada: o selo sai");
    }

    [Fact]
    public async Task Na_Recepcao_do_dia_o_aviso_vira_selo_na_linha_e_o_Chegou_continua_la()
    {
        // O teste marca os PRÓPRIOS horários (não depende do que a semente da prévia deixou no dia): às 10:00, dois horários livres
        // de hoje, até as 11:00 (a janela do "Cheguei"), cada um com um paciente.
        var chega = await MarcarHojeAsync([]);
        var atrasa = await MarcarHojeAsync([chega.PacienteId]);
        var avisos = Services.GetRequiredService<IServicoDosAvisosDoPaciente>();
        var r = await avisos.AvisarChegadaAsync(chega.PacienteId, chega.AgendamentoId);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await avisos.AvisarAtrasoAsync(atrasa.PacienteId, atrasa.AgendamentoId, 20)).Sucesso.Should().BeTrue();
        (await avisos.AvisarChegadaAsync(atrasa.PacienteId, chega.AgendamentoId)).Sucesso.Should().BeFalse("na prévia também: a consulta de outro paciente não se avisa");

        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("[data-selo-avisou-chegada]").Count == 1 && t.FindAll("[data-selo-avisou-atraso]").Count == 1);

        var linha = t.FindAll("tr[data-linha]").Single(l => l.QuerySelector($"[data-selo-avisou-chegada='{chega.AgendamentoId}']") is not null);
        linha.QuerySelector("[data-paciente]")!.TextContent.Should().Contain(chega.Paciente);
        linha.QuerySelector("[data-selo-avisou-chegada]")!.TextContent.Should().Be("Avisou que chegou às 10:00");
        linha.QuerySelector("[data-slot=chegada] button").Should().NotBeNull("o aviso não registra a chegada: a ação de sempre continua na linha");
        t.FindAll("tr[data-linha]").Single(l => l.QuerySelector("[data-selo-avisou-atraso]") is not null)
            .QuerySelector("[data-selo-avisou-atraso]")!.TextContent.Should().Be("Avisou atraso de 20 min");
    }

    /// <summary>Marca hoje, pela agenda da tela, um horário livre das 10:00 às 11:00 para um paciente que ainda não está no dia.</summary>
    private async Task<AgendamentoNaTela> MarcarHojeAsync(IReadOnlyCollection<Guid> foraEstes)
    {
        var agenda = Services.GetRequiredService<IAgendaNaTela>();
        var noDia = (await agenda.FilaAsync(Hoje)).Itens.Select(x => x.PacienteId).Concat(foraEstes).ToHashSet();
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync(null)).First(p => !noDia.Contains(p.PacienteId));
        foreach (var profissional in await agenda.ProfissionaisAsync())
        {
            foreach (var inicio in (await agenda.HorariosLivresAsync(profissional.ProfissionalId, Hoje)).Where(h => h >= new TimeOnly(10, 0) && h <= new TimeOnly(11, 0)))
            {
                var r = await agenda.MarcarAsync(new DadosDoAgendamento(paciente.PacienteId, profissional.ProfissionalId, Hoje, inicio, TipoDeAgendamento.Consulta, null));
                if (!r.Ok) continue;
                return (await agenda.FilaAsync(Hoje)).Itens.Single(x => x.PacienteId == paciente.PacienteId && x.ProfissionalId == profissional.ProfissionalId && x.Inicio == inicio);
            }
        }

        throw new InvalidOperationException("Nenhum horário livre das 10:00 às 11:00 para marcar o horário do teste.");
    }
}
