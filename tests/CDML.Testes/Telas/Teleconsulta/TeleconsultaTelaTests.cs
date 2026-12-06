using Bunit;
using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Web.Portal.Teleconsulta;
using CDML.Web.Telas.Consultorio.Teleconsulta;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v115, as telas da teleconsulta com um dublê do serviço (a regra é do motor: ConsultorioNoBancoTests.Teleconsulta): no portal,
/// o aceite (texto, "Li e aceito", botão) e depois "Entrar na teleconsulta" ou a hora em que libera, com o teste de câmera; no
/// atendimento, "Abrir a sala" numa nova aba ou o motivo; na agenda, Presencial/Teleconsulta. Desligado: nada aparece.
/// Quinta, 12/11/2026. Dados fictícios.
/// </summary>
public class TeleconsultaTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Guid Paciente = Guid.NewGuid();

    private sealed class TeleFalsa : IServicoDaTeleconsulta
    {
        public List<TeleconsultaNoPortal> NoPortal { get; } = [];

        public TeleconsultaNoHorario? Horario { get; set; }

        public SalaNoAtendimento? Sala { get; set; }

        public List<string> Pedidos { get; } = [];

        public string? Recusa { get; set; }

        public bool FalharLeitura { get; set; }

        public bool FalharAceite { get; set; }

        private Resultado Gravar(string pedido)
        {
            Pedidos.Add(pedido);
            return Recusa is { } frase ? Resultado.Falha(frase) : Resultado.Ok();
        }

        public Task<bool> LigadaAsync(CancellationToken ct = default) => Task.FromResult(true);

        public Task<TeleconsultaNoHorario?> DoHorarioAsync(Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(Horario);

        public Task<Resultado> MarcarAsync(Guid agendamentoId, bool teleconsulta, CancellationToken ct = default) =>
            Task.FromResult(Gravar($"marcar:{teleconsulta}"));

        public Task<Resultado> InformarLinkAsync(Guid agendamentoId, string? link, CancellationToken ct = default) => Task.FromResult(Gravar($"link:{link}"));

        public Task<IReadOnlyList<TeleconsultaNoPortal>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
        {
            pacienteId.Should().Be(Paciente, "a tela só pede as consultas do paciente da sessão");
            if (FalharLeitura) throw new InvalidOperationException("banco fora (teste)");
            return Task.FromResult<IReadOnlyList<TeleconsultaNoPortal>>([.. NoPortal]);
        }

        public Task<Resultado> AceitarAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default)
        {
            pacienteId.Should().Be(Paciente);
            if (FalharAceite) throw new TimeoutException("caiu no meio (teste)");
            return Task.FromResult(Gravar($"aceitar:{agendamentoId}"));
        }

        public Task<Resultado<Uri>> EntrarComoPacienteAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<SalaNoAtendimento?> DoAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(Sala);

        public Task<Resultado<Uri>> AbrirComoMedicoAsync(Guid agendamentoId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<Resultado> EncerrarAsync(Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(Gravar("encerrar"));
    }

    private sealed class SemAntiforgery : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken? GetAntiforgeryToken() => null;
    }

    private TeleFalsa ComDuble()
    {
        var falsa = new TeleFalsa();
        Services.AddSingleton<IServicoDaTeleconsulta>(falsa);
        Services.AddSingleton<AntiforgeryStateProvider>(new SemAntiforgery());
        return falsa;
    }

    private static TeleconsultaNoPortal Consulta(DateTimeOffset? aceite = null, bool podeEntrar = false, string? porQue = null) =>
        new(Guid.NewGuid(), Hoje, new TimeOnly(14, 0), "Dra. Exemplo Tela", true, aceite, Hoje.ToDateTime(new TimeOnly(13, 50)), podeEntrar, porQue);

    private IRenderedComponent<EntrarNaTeleconsulta> Portal() => RenderComponent<EntrarNaTeleconsulta>(p => p.Add(x => x.PacienteId, Paciente));

    // ───── Portal ─────

    [Fact]
    public void Desligada_ou_sem_teleconsulta_o_portal_nao_mostra_nada()
    {
        ComDuble();
        var t = Portal();
        t.Markup.Trim().Should().BeEmpty("o serviço devolve nada com o recurso desligado, e nada aparece");
    }

    [Fact]
    public void Leitura_que_falha_mostra_o_erro_com_a_saida_e_nao_some_como_se_nao_houvesse_consulta()
    {
        var falsa = ComDuble();
        falsa.NoPortal.Add(Consulta());
        falsa.FalharLeitura = true;
        var t = Portal();
        t.Find("[data-teleconsultas-falhou]").TextContent.Should().Be(EntrarNaTeleconsulta.FraseNaoLeu);
        t.Find("[data-teleconsultas-falhou]").GetAttribute("role").Should().Be("alert");
        t.FindAll("[data-teleconsulta]").Should().BeEmpty();
    }

    [Fact]
    public void Erro_sem_consulta_marcada_aparece_no_topo_da_secao()
    {
        var falsa = ComDuble();
        falsa.NoPortal.Add(Consulta());
        var t = Portal();
        t.Instance.Envio = new EntrarNaTeleconsulta.EnvioDoAceite { Acao = "apagar:x" };
        t.Find("form").Submit();
        t.Find("[data-erro-da-teleconsulta]").TextContent.Should().Be("Toque de novo no botão da consulta.");
        t.FindAll("[data-erro-do-aceite]").Should().BeEmpty("o erro não é de nenhuma consulta: fica no topo, uma vez");
        falsa.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public void Excecao_no_aceite_diz_nao_sei_e_manda_conferir()
    {
        var falsa = ComDuble();
        var c = Consulta();
        falsa.NoPortal.Add(c);
        falsa.FalharAceite = true;
        var t = Portal();
        t.Instance.Envio = new EntrarNaTeleconsulta.EnvioDoAceite { Acao = $"aceitar:{c.AgendamentoId}", Concordo = [c.AgendamentoId.ToString()] };
        t.Find("form").Submit();
        t.Find("[data-erro-do-aceite]").TextContent.Should().Be(EntrarNaTeleconsulta.FraseNaoSei);
        t.Markup.Should().NotContain("não foi gravado", "a exceção não diz se o banco gravou");
    }

    [Fact]
    public void Antes_do_aceite_o_portal_mostra_o_texto_simples_a_caixa_e_o_botao_e_sem_a_caixa_nao_grava()
    {
        var falsa = ComDuble();
        var c = Consulta();
        falsa.NoPortal.Add(c);
        var t = Portal();

        t.FindAll("[data-texto-do-aceite] li").Select(l => l.TextContent).Should().Equal(RegrasDaTeleconsulta.TextoDoAceite);
        t.Find("[data-texto-do-aceite]").TextContent.Should().Contain("não é gravada");
        t.Find("[data-concordo]").GetAttribute("value").Should().Be(c.AgendamentoId.ToString());
        t.Find($"label[for=tc-concordo-{c.AgendamentoId:N}]").TextContent.Should().Contain("Li e aceito");
        t.FindAll("[data-acao=entrar-na-teleconsulta]").Should().BeEmpty("sem aceite, não há botão de entrar");
        t.FindAll("[data-testar-camera]").Should().ContainSingle("o teste de câmera vale desde antes do aceite");

        t.Instance.Envio = new EntrarNaTeleconsulta.EnvioDoAceite { Acao = $"aceitar:{c.AgendamentoId}" };
        t.Find("form").Submit();
        t.Find("[data-erro-do-aceite]").TextContent.Should().Be("Marque \"Li e aceito\" para aceitar a teleconsulta.");
        t.Find("[data-concordo]").GetAttribute("aria-invalid").Should().Be("true");
        falsa.Pedidos.Should().BeEmpty();

        t.Instance.Envio = new EntrarNaTeleconsulta.EnvioDoAceite { Acao = "apagar:x", Concordo = [c.AgendamentoId.ToString()] };
        t.Find("form").Submit();
        falsa.Pedidos.Should().BeEmpty("pedido torto nunca vira gravação");
    }

    [Fact]
    public void Com_a_caixa_marcada_o_aceite_chega_ao_servico_e_a_pagina_volta_pelo_endereco()
    {
        var falsa = ComDuble();
        var c = Consulta();
        falsa.NoPortal.Add(c);
        var t = Portal();

        t.Instance.Envio = new EntrarNaTeleconsulta.EnvioDoAceite { Acao = $"aceitar:{c.AgendamentoId}", Concordo = [c.AgendamentoId.ToString()] };
        t.Find("form").Submit();

        falsa.Pedidos.Should().Equal($"aceitar:{c.AgendamentoId}");
        var nav = Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>();
        new Uri(nav.Uri).PathAndQuery.Should().Be("/?teleconsulta=aceita", "recarregar não envia de novo");
    }

    [Fact]
    public void Aceita_o_portal_mostra_quando_libera_e_na_janela_o_link_de_entrar_numa_nova_aba()
    {
        var falsa = ComDuble();
        var aceite = new DateTimeOffset(2026, 11, 10, 18, 30, 0, TimeSpan.FromHours(-3));
        var cedo = Consulta(aceite, false, "O botão libera às 13:50.");
        var agora = Consulta(aceite, true);
        falsa.NoPortal.AddRange([cedo, agora]);
        var t = Portal();

        var cartaoCedo = t.Find($"[data-teleconsulta='{cedo.AgendamentoId}']");
        cartaoCedo.QuerySelector("[data-acao=entrar-na-teleconsulta]")!.HasAttribute("disabled").Should().BeTrue();
        cartaoCedo.QuerySelector("[data-motivo-de-nao-entrar]")!.TextContent.Should().Be("O botão libera às 13:50.");
        cartaoCedo.QuerySelector("[data-aceite-em]")!.TextContent.Should().Contain("10/11/2026").And.Contain("não é gravada");
        cartaoCedo.QuerySelector("[data-concordo]").Should().BeNull("aceito uma vez, a caixa não volta");

        var entrar = t.Find($"[data-teleconsulta='{agora.AgendamentoId}'] a[data-acao=entrar-na-teleconsulta]");
        (entrar.GetAttribute("href"), entrar.GetAttribute("target"), entrar.GetAttribute("rel"))
            .Should().Be(($"/portal/teleconsulta/{agora.AgendamentoId}/entrar", "_blank", "noopener"));
    }

    [Fact]
    public void Com_duas_teleconsultas_so_a_proxima_liberada_tem_o_botao_cheio()
    {
        var falsa = ComDuble();
        var aceite = new DateTimeOffset(2026, 11, 10, 18, 30, 0, TimeSpan.FromHours(-3));
        var cedo = Consulta(aceite, false, "O botão libera às 13:50.");
        var agora = Consulta(aceite, true);
        var semAceite = Consulta();
        falsa.NoPortal.AddRange([cedo, agora, semAceite]);
        var t = Portal();

        t.FindAll("[data-teleconsultas] .botao--principal").Should().ContainSingle("uma ação cheia por vista")
            .Which.GetAttribute("href").Should().Be($"/portal/teleconsulta/{agora.AgendamentoId}/entrar", "a cheia é a da próxima liberada");
        t.Find($"[data-teleconsulta='{cedo.AgendamentoId}'] [data-acao=entrar-na-teleconsulta]").ClassList.Should().Contain("botao--secundario");
        t.Find($"[data-teleconsulta='{semAceite.AgendamentoId}'] [data-acao=aceitar-teleconsulta]").ClassList.Should().Contain("botao--secundario");

        falsa.NoPortal.Remove(agora);
        var semLiberada = Portal();
        semLiberada.FindAll("[data-teleconsultas] .botao--principal").Should().ContainSingle()
            .Which.GetAttribute("data-acao").Should().Be("aceitar-teleconsulta", "sem nenhuma liberada, a cheia é a do aceite que falta");
    }

    [Fact]
    public void Quando_a_sala_nao_abre_o_portal_diz_o_que_fazer()
    {
        var falsa = ComDuble();
        falsa.NoPortal.Add(Consulta(new DateTimeOffset(2026, 11, 12, 9, 0, 0, TimeSpan.FromHours(-3)), true));
        Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>().NavigateTo("/portal/consultas?sala=falhou");
        var t = Portal();
        t.Find("[data-sala-falhou]").TextContent.Should().Contain("ligue para a recepção");
    }

    // ───── Atendimento ─────

    [Fact]
    public void No_atendimento_o_medico_do_horario_abre_a_sala_numa_nova_aba_e_os_outros_veem_o_motivo()
    {
        var falsa = ComDuble();
        var ag = Guid.NewGuid();
        falsa.Sala = new SalaNoAtendimento(ag, true, null, true, null);
        var t = RenderComponent<SalaDaTeleconsulta>(p => p.Add(x => x.AgendamentoId, ag));
        var abrir = t.Find("[data-acao=abrir-sala]");
        (abrir.GetAttribute("href"), abrir.GetAttribute("target")).Should().Be(($"consultorio/teleconsulta/{ag}/sala", "_blank"));
        t.Find("[data-aceite-da-teleconsulta]").TextContent.Should().Contain("ainda não aceitou");
        t.Find("[data-acao=encerrar-sala]").Click();
        t.WaitForAssertion(() => falsa.Pedidos.Should().Equal("encerrar"));

        falsa.Sala = new SalaNoAtendimento(ag, false, ServicoDaTeleconsulta.FraseSoOProfissional, false, new DateTimeOffset(2026, 11, 12, 9, 0, 0, TimeSpan.FromHours(-3)));
        var t2 = RenderComponent<SalaDaTeleconsulta>(p => p.Add(x => x.AgendamentoId, ag));
        t2.Find("[data-acao=abrir-sala]").GetAttribute("href").Should().BeNull("sem poder abrir, não há link");
        t2.Markup.Should().Contain(ServicoDaTeleconsulta.FraseSoOProfissional);
        t2.FindAll("[data-acao=encerrar-sala]").Should().BeEmpty();

        falsa.Sala = null;
        RenderComponent<SalaDaTeleconsulta>(p => p.Add(x => x.AgendamentoId, ag)).Markup.Trim().Should().BeEmpty("desligada ou presencial, nada aparece");
    }

    // ───── Agenda ─────

    [Fact]
    public void Na_agenda_o_horario_escolhe_Presencial_ou_Teleconsulta_e_o_link_externo_e_colado_ali()
    {
        var falsa = ComDuble();
        var ag = Guid.NewGuid();
        falsa.Horario = new TeleconsultaNoHorario(ag, false, true, false, null, null, null);
        var t = RenderComponent<TeleconsultaDoHorario>(p => p.Add(x => x.AgendamentoId, ag).Add(x => x.Id, "agenda"));
        t.Find("[data-teleconsulta-do-horario]").GetAttribute("data-teleconsulta-do-horario").Should().Be("nao");
        t.Markup.Should().Contain("Presencial").And.Contain("Teleconsulta");
        t.FindAll("[data-aceite-do-paciente]").Should().BeEmpty();

        falsa.Horario = new TeleconsultaNoHorario(ag, true, true, true, null, null, null);
        var t2 = RenderComponent<TeleconsultaDoHorario>(p => p.Add(x => x.AgendamentoId, ag).Add(x => x.Id, "agenda"));
        t2.Find("[data-aceite-do-paciente]").TextContent.Should().Contain("ainda não aceitou");
        t2.Find("input[type=url]").Should().NotBeNull();
        t2.FindAll("[data-acao=salvar-link-da-sala]").Should().ContainSingle();

        falsa.Horario = null;
        RenderComponent<TeleconsultaDoHorario>(p => p.Add(x => x.AgendamentoId, ag).Add(x => x.Id, "agenda")).Markup.Trim().Should().BeEmpty();
        falsa.Pedidos.Should().BeEmpty();
    }
}
