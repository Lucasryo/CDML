using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Achados da Bot Recepção na produção de teste (19/11, dados fictícios), reproduzidos sobre a prévia (hoje é quinta,
/// 12/11/2026, 10h).
/// </summary>
public class AchadosDoBotRecepcaoTests : ContextoDasTelas
{
    private IRenderedComponent<Agenda> AgendarParticularNovo(string nome)
    {
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("button.livre:not(.livre--espera)").Count > 0);
        NaFila(t, () => t.FindAll("button.livre:not(.livre--espera)")[0].Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input(nome));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-4322"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        // v89: o livre da grade abre o guia com o horário escolhido; cadastrado, o paciente leva ao passo 2 e daí ao 3 (confirmar).
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar][data-passo='2']").Count == 1);
        Esperar(t, () => !t.Find("[data-fluxo=paciente-agendar] [data-acao=fluxo-principal]").HasAttribute("disabled"));
        NaFila(t, () => t.Find("[data-fluxo=paciente-agendar] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar][data-passo='3'] [data-confirmacao]").Count == 1);
        return t;
    }

    [Fact]
    public async Task B42_sem_caixa_para_abrir_o_agendar_particular_confirma_o_valor_e_o_pago_agora_fica_livre()
    {
        // Caixa simples (dono, 26/11/2026): mesmo com o caixa antigo fechado, nada trava o "Pago agora" e não há aviso de caixa.
        var fechou = await Services.GetRequiredService<IBalcaoNaTela>().FecharCaixaAsync(490m, 0m, 0m, 0m);
        fechou.Ok.Should().BeTrue(fechou.Mensagem);

        var t = AgendarParticularNovo("Paciente Inventada Sem Caixa");

        t.Find("[data-fluxo=paciente-agendar] [data-valor-do-fluxo]").TextContent.Should().Contain("R$", "o valor do particular aparece");
        t.Find("#fa-pagamento [data-valor=pago]").GetAttribute("aria-checked").Should().Be("true", "o particular paga ao marcar");
        NaFila(t, () => t.Find("[data-fluxo=paciente-agendar] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar] [data-receber-embutido]").Count == 1);
        t.FindAll("[data-caixa-fechado]").Should().BeEmpty();
        // Sem caixa para abrir, o recebimento embutido não traz impedimento (o botão só espera a forma e o PIX conferido).
        t.FindAll("[data-fluxo=paciente-agendar] [data-impedimento]").Should().BeEmpty("sem caixa para abrir, o Pago agora fica livre");
        t.FindAll("[data-fluxo=paciente-agendar] [data-pe-do-receber] [data-acao=receber]").Should().ContainSingle();
    }

    /// <summary>A fila de uma clínica que ainda não cadastrou sala: chamar é recusado com o erro no campo "sala".</summary>
    public class FilaSemSala : DispatchProxy
    {
        public const string Frase = "Escolha a sala: este profissional ainda não tem sala padrão (Recepção › Salas e painel).";

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IFilaNaTela.SalasAsync) => Task.FromResult<IReadOnlyList<SalaNaRecepcao>>([]),
            nameof(IFilaNaTela.ChamarAsync) => Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado.", new Dictionary<string, string> { ["sala"] = Frase })),
            _ => throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado neste teste."),
        };
    }

    [Fact]
    public void R2_chamar_recusado_sem_sala_diz_o_que_fazer_em_vez_de_calar()
    {
        Services.AddSingleton(DispatchProxy.Create<IFilaNaTela, FilaSemSala>());
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        Esperar(t, () => t.FindAll("tr[data-linha]").Any(l => l.TextContent.Contains("Bento Arruda Lins", StringComparison.Ordinal)));
        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Bento Arruda Lins", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-acao=chamar]").Count == 1);
        t.FindAll("#ch-sala").Should().BeEmpty("sem sala cadastrada, o campo \"Chamar para\" nem aparece");

        NaFila(t, () => t.Find("[data-acao=chamar]").Click());

        Esperar(t, () => Services.GetRequiredService<Notificacoes>().Itens.Any(n => n.Texto == FilaSemSala.Frase));
    }

    [Fact]
    public void R11_folha_do_portal_sem_senha_mostra_aspas_e_nao_a_entidade_crua()
    {
        var t = RenderComponent<CDML.Web.Telas.Recepcao.Portal.FolhaDeAcessoAoPortal>(p => p.Add(f => f.Id, Guid.NewGuid()));
        Esperar(t, () => t.Markup.Contains("Gerar nova senha", StringComparison.Ordinal));

        t.Markup.Should().Contain("“Gerar nova senha”").And.NotContain("&amp;quot;");
    }

    [Fact]
    public async Task R14_a_busca_do_agendar_mostra_o_cpf_mascarado_como_em_pacientes()
    {
        var comCpf = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a")).First(p => p.Cpf is not null);
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".pagina__cab .botao--principal").Count == 1);
        NaFila(t, () => t.Find(".pagina__cab .botao--principal").Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);

        NaFila(t, () => t.Find("#ep-busca").Input(comCpf.Nome));
        Esperar(t, () => t.FindAll($"[data-achado='{comCpf.PacienteId}']").Count == 1);

        var apoio = t.Find($"[data-achado='{comCpf.PacienteId}']").TextContent;
        apoio.Should().Contain(ServicoDoBalcao.CpfMascarado(comCpf.Cpf)!).And.NotContain(comCpf.Cpf!);
    }

    [Fact]
    public void R5_depois_de_cadastrar_a_lista_continua_inteira_com_o_novo_no_topo()
    {
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 1);
        var antes = t.FindAll("tr[data-linha]").Count;

        NaFila(t, () => t.Find("[data-acao=novo-paciente]").Click());
        Esperar(t, () => t.FindAll("#pa-nome").Count == 1);
        NaFila(t, () => t.Find("#pa-nome").Input("Paciente Inventada Recém Cadastrada"));
        NaFila(t, () => t.Find("#pa-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pa-telefone").Input("(00) 90000-4323"));
        NaFila(t, () => t.Find("[data-acao=salvar-paciente]").Click());

        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => t.FindAll("#pa-nome").Count == 0 && notificacoes.Itens.Any(n => n.Tipo == "sucesso"));
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 1);
        t.Find("#pa-busca").GetAttribute("value").Should().BeNullOrEmpty("nenhuma busca escondida: a lista continua inteira, não presa no recém-cadastrado");
        antes.Should().BeGreaterThan(1);
    }

    /// <summary>A espera do dia que muda a cada leitura: a 1ª sem ninguém esperando, depois com alguém há 3 min.</summary>
    public class EsperaQueMuda : DispatchProxy
    {
        public static int Leituras { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "EsperaDoDiaAsync" => Task.FromResult(++Leituras == 1 ? new EsperaDoDia(0, null, 0, null, 30) : new EsperaDoDia(0, null, 1, 3, 30)),
            _ => throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado neste teste."),
        };
    }

    [Fact]
    public void R8_a_maior_espera_rele_junto_com_a_recepcao_do_dia()
    {
        EsperaQueMuda.Leituras = 0;
        Services.AddSingleton(DispatchProxy.Create<IRecepcaoV8ANaTela, EsperaQueMuda>());
        var t = RenderComponent<EsperaDoDiaNaRecepcao>(p => p.Add(e => e.Versao, 1));
        Esperar(t, () => t.FindAll("[data-maior-espera]").Count == 1);
        t.Find("[data-maior-espera]").TextContent.Should().Be("ninguém esperando");

        t.SetParametersAndRender(p => p.Add(e => e.Versao, 2));

        Esperar(t, () => t.Find("[data-maior-espera]").TextContent == "3 min");
        EsperaQueMuda.Leituras.Should().Be(2, "uma leitura por recarga da tela, sem esperar os 30 s");
    }
}
