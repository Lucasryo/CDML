using Bunit;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// A confirmação por WhatsApp no CARTÃO da agenda e na agenda do médico (dono, 21/11): a marca curta vem do mesmo motor do selo
/// (SelosAsync), lida em lote (uma chamada por carga), some com o recurso "crm-whatsapp" desligado e, no médico, é só leitura.
/// Prévia: dados fictícios com pacientes em cada estado.
/// </summary>
public class MarcaDoWhatsAppNaAgendaTests : ContextoDasTelas
{
    private static readonly string[] SoDoMedico = ["Confirmou", "Pediu para remarcar", "Pediu para cancelar"];

    private int _chamadas;

    private void ContarAsLeituras()
    {
        var original = Services.Last(d => d.ServiceType == typeof(IWhatsAppNaTela));
        Services.Replace(ServiceDescriptor.Scoped<IWhatsAppNaTela>(sp =>
        {
            var real = (IWhatsAppNaTela)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!));
            return ContadorDeSelos.Criar(real, () => _chamadas++);
        }));
    }

    private sealed class RecursosSemWhatsApp : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(chave != CatalogoDeRecursos.CrmWhatsApp);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { CatalogoDeRecursos.CrmWhatsApp });
    }

    /// <summary>A agenda aberta no dia seguinte: a prévia manda a confirmação de amanhã hoje, com os pedidos e as respostas.</summary>
    private IRenderedComponent<Agenda> AbrirAmanha()
    {
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".grade-agenda__bloco").Count > 0);
        NaFila(t, () => t.Find("[data-acao=proximo]").Click());
        Esperar(t, () => t.FindAll(".grade-agenda__bloco [data-marca-whatsapp]").Count > 0);
        return t;
    }

    [Fact]
    public void O_cartao_da_agenda_da_recepcao_mostra_a_marca_e_o_pedido_aberto_em_atencao()
    {
        var t = AbrirAmanha();
        var marcas = t.FindAll(".grade-agenda__bloco [data-marca-whatsapp]").Select(m => m.GetAttribute("data-marca-whatsapp")).ToList();
        marcas.Should().Contain("Confirmou").And.Contain(m => m!.StartsWith("Pediu para", StringComparison.Ordinal));
        // O pedido aberto deixa o bloco inteiro em atenção (data-pedido) e o ponto em atenção; o texto vai na dica e no leitor de tela.
        var pedido = t.FindAll(".grade-agenda__bloco [data-pedido]")[0];
        pedido.QuerySelector(".marca-wa--atencao").Should().NotBeNull();
        pedido.TextContent.Should().Contain("WhatsApp: Pediu para");
        t.FindAll("[data-whatsapp-falhou]").Should().BeEmpty("a leitura deu certo");
    }

    [Fact]
    public void A_agenda_le_o_whatsapp_em_lote_uma_chamada_por_carga()
    {
        ContarAsLeituras();
        var t = AbrirAmanha();
        var blocos = t.FindAll(".grade-agenda__bloco").Count;
        t.FindAll(".grade-agenda__bloco [data-marca-whatsapp]").Count.Should().BeGreaterThan(1);
        blocos.Should().BeGreaterThan(5);
        // Uma chamada por carga da grade (a abertura relê uma vez; depois, o dia seguinte), com todos os ids visíveis. Dia sem
        // horário não chama nada.
        _chamadas.Should().BeLessThanOrEqualTo(3, "nunca uma por cartão (LeiturasEmParaleloNoBanco)");
        var antes = _chamadas;
        NaFila(t, () => t.Find("[data-acao=anterior]").Click());
        Esperar(t, () => _chamadas > antes);
        _chamadas.Should().Be(antes + 1, "trocar de dia é uma leitura só, por mais cartões que o dia tenha");
    }

    [Fact]
    public void Com_o_whatsapp_desligado_nenhuma_marca_aparece()
    {
        Services.Replace(ServiceDescriptor.Scoped<IServicoDeRecursos, RecursosSemWhatsApp>());
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".grade-agenda__bloco").Count > 0);
        t.FindAll("[data-marca-whatsapp], [data-legenda-whatsapp], [data-whatsapp-falhou], .grade-agenda__bloco [data-pedido]").Should().BeEmpty();
    }

    [Fact]
    public void Na_agenda_do_medico_a_marca_e_so_leitura_e_so_o_que_interessa_a_ele()
    {
        VerComoProfissional();
        var t = RenderComponent<MinhaAgenda>();
        Esperar(t, () => t.FindAll("tr").Count > 1);
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.StartsWith("Semana", StringComparison.Ordinal)).Click());
        var marcas = t.FindAll("[data-marca-whatsapp]");
        marcas.Should().NotBeEmpty("a prévia tem pacientes do médico que confirmaram ou pediram pelo WhatsApp");
        marcas.Select(m => m.GetAttribute("data-marca-whatsapp")).Should().OnlyContain(m => SoDoMedico.Contains(m), "o médico vê confirmou e o pedido; o resto é da recepção");
        marcas.Should().OnlyContain(m => m.QuerySelector("button, a") == null && m.GetAttribute("title") == null, "só leitura: sem ação e sem o texto da conversa");
    }

    [Fact]
    public void Na_agenda_do_medico_quem_confirmou_pelo_WhatsApp_tem_um_selo_so()
    {
        VerComoProfissional();
        var t = RenderComponent<MinhaAgenda>();
        Esperar(t, () => t.FindAll("tr").Count > 1);
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.StartsWith("Semana", StringComparison.Ordinal)).Click());
        var linhas = t.FindAll("tr").Where(tr => tr.QuerySelector("[data-marca-whatsapp='Confirmou']") is not null).ToList();
        linhas.Should().NotBeEmpty("a prévia tem paciente do médico que confirmou pelo WhatsApp");
        foreach (var tr in linhas)
            tr.QuerySelectorAll(".selo").Select(x => x.TextContent.Trim()).Should().NotContain("Confirmado",
                "QA de Design: 'Confirmado' e 'Confirmou' juntos diziam a mesma coisa; fica o do paciente");
    }

    [Fact]
    public void A_marca_vem_do_motor_e_o_medico_nao_ve_o_que_e_da_recepcao()
    {
        var aguardando = new SeloDoWhatsApp("WhatsApp entregue", "", "Chegou ao celular", Marca: "Aguardando confirmação");
        MarcaDoWhatsApp.De(aguardando, soLeitura: false, aindaAgendado: true).Should().Be(("Aguardando confirmação", ""));
        MarcaDoWhatsApp.De(aguardando, soLeitura: false, aindaAgendado: false).Should().BeNull("confirmado por telefone não aguarda mais");
        MarcaDoWhatsApp.De(aguardando, soLeitura: true, aindaAgendado: true).Should().BeNull();
        var pedido = new SeloDoWhatsApp("Pediu para remarcar", "atencao", null, Guid.NewGuid(), "Pediu para remarcar", "atencao");
        MarcaDoWhatsApp.De(pedido, soLeitura: true, aindaAgendado: false).Should().Be(("Pediu para remarcar", "atencao"));
        MarcaDoWhatsApp.De(null, false, true).Should().BeNull("sem mensagem, nada");
    }
}

/// <summary>Conta as chamadas de SelosAsync por cima do serviço da prévia (o resto passa direto).</summary>
public class ContadorDeSelos : DispatchProxy
{
    private IWhatsAppNaTela? _real;
    private Action? _contar;

    public static IWhatsAppNaTela Criar(IWhatsAppNaTela real, Action contar)
    {
        var p = Create<IWhatsAppNaTela, ContadorDeSelos>();
        var c = (ContadorDeSelos)(object)p;
        (c._real, c._contar) = (real, contar);
        return p;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (targetMethod.Name == nameof(IWhatsAppNaTela.SelosAsync)) _contar!();
        return targetMethod.Invoke(_real, args);
    }
}
