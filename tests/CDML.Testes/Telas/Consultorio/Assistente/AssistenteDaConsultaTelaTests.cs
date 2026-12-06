using Bunit;
using CDML.Aplicacao.Consultorio.Assistente;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Assistente;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio.Assistente;

/// <summary>
/// v115, o assistente da consulta na tela do atendimento (bUnit, prévia com o adaptador falso, sem rede). Desligado por padrão: a
/// tela é a de sempre, sem as duas ações. Ligado: "Organizar em SOAP" abre o pop-out grande com o rascunho ao lado da proposta, e
/// só "Usar" muda o campo. Os estados de sem resposta e recusa, e a trilha do que o médico fez. Dados fictícios.
/// </summary>
public class AssistenteDaConsultaTelaTests : ContextoDasTelas
{
    public AssistenteDaConsultaTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Consultorio => Services.GetRequiredService<IConsultorioNaTela>();

    private async Task<Guid> AtendimentoAbertoAsync()
    {
        var fila = await Consultorio.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Consultorio.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return r.Id!.Value;
    }

    /// <summary>Só o Master liga recursos: liga como Master e volta a ver como quem atende.</summary>
    private async Task LigarAsync()
    {
        VerComoMaster();
        var recursos = Services.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().Recursos(Services);
        var r = await recursos.MudarAsync(new MudancaPedida(RecursosDoAssistente.AssistenteDaConsulta, EscopoDoRecurso.Ambiente, "Production", true, "Teste fictício"));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        VerComoProfissional();
    }

    [Fact]
    public async Task Desligado_por_padrao_o_atendimento_nao_mostra_as_acoes_do_assistente()
    {
        var id = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-campo-evolucao]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Dor de garganta há 2 dias."));
        t.FindAll("[data-assistente]").Should().BeEmpty("o recurso nasce desligado");
        t.FindAll("[data-acao=assistente-soap]").Should().BeEmpty();
        t.FindAll("[data-proposta-do-assistente]").Should().BeEmpty();
    }

    [Fact]
    public async Task Ligado_organiza_em_SOAP_mostra_lado_a_lado_e_so_o_Usar_muda_a_evolucao()
    {
        await LigarAsync();
        var id = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-acao=assistente-soap]").Count == 1);
        t.Find("[data-acao=assistente-soap]").HasAttribute("disabled").Should().BeTrue("sem rascunho, nada a organizar");
        t.Find("[data-aviso-de-nomes]").TextContent.Should().Be("Nomes de outras pessoas citadas no texto não são trocados: revise antes de enviar.");

        const string rascunho = "Dor de garganta há 2 dias. PA 120x80 mmHg. Retorno em 7 dias.";
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input(rascunho));
        NaFila(t, () => t.Find("[data-acao=assistente-soap]").Click());
        Esperar(t, () => t.FindAll("[data-texto-proposto]").Count == 1);

        t.Find("[data-rascunho]").TextContent.Should().Contain(rascunho);
        t.Find("[data-texto-proposto]").TextContent.Should().Contain("S:").And.Contain("P:");
        t.Find("[data-proposta-do-assistente]").TextContent.Should().Contain("Nada entra no prontuário sem o seu clique");
        t.Find("[data-campo-evolucao]").GetAttribute("value").Should().Be(rascunho, "a proposta ainda não foi usada");
        t.Find("[data-acao=assistente-usar]").TextContent.Should().Contain("Usar no lugar do rascunho", "UX 8: o botão diz que o rascunho sai");

        NaFila(t, () => t.Find("[data-acao=assistente-usar]").Click());
        Esperar(t, () => t.FindAll("[data-texto-proposto]").Count == 0);
        t.Find("[data-campo-evolucao]").GetAttribute("value").Should().StartWith("S:");
    }

    [Fact]
    public async Task Ligado_pontos_de_atencao_entram_no_fim_sem_apagar_o_rascunho()
    {
        await LigarAsync();
        var id = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-acao=assistente-pontos]").Count == 1);
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Dor de garganta. Prescrevo dipirona 500 mg."));
        NaFila(t, () => t.Find("[data-acao=assistente-pontos]").Click());
        Esperar(t, () => t.FindAll("[data-pontos]").Count == 1);
        t.FindAll("[data-pontos] li").Should().NotBeEmpty();
        NaFila(t, () => t.Find("[data-acao=assistente-usar]").Click());
        Esperar(t, () => t.FindAll("[data-pontos]").Count == 0);
        t.Find("[data-campo-evolucao]").GetAttribute("value").Should().StartWith("Dor de garganta. Prescrevo dipirona 500 mg.\n\nPontos de atenção:");
    }
}

/// <summary>O componente sozinho, sobre um serviço dublê: os estados que o adaptador falso não produz e a trilha da decisão.</summary>
public class AssistenteDaConsultaEstadosTests : ContextoDasTelas
{
    private static readonly Guid AtendimentoId = Guid.NewGuid();
    private readonly List<DecisaoSobreAProposta> _decisoes = [];
    private readonly Queue<PropostaDoAssistente> _respostas = new();
    private bool _disponivel = true;

    public AssistenteDaConsultaEstadosTests() : base(previa: false)
    {
        Services.AddScoped(_ => Dubles.Criar<IServicoDoAssistenteDaConsulta>((m, args) => m.Name switch
        {
            nameof(IServicoDoAssistenteDaConsulta.DisponivelAsync) => Task.FromResult(_disponivel),
            nameof(IServicoDoAssistenteDaConsulta.ProporAsync) => Task.FromResult(_respostas.Dequeue()),
            nameof(IServicoDoAssistenteDaConsulta.RegistrarDecisaoAsync) => Registrar((DecisaoSobreAProposta)args[0]!),
            _ => throw new NotSupportedException(m.Name),
        }));
    }

    private Task Registrar(DecisaoSobreAProposta d)
    {
        _decisoes.Add(d);
        return Task.CompletedTask;
    }

    private static PropostaDoAssistente Soap(string texto) =>
        new(CasoDoAssistente.OrganizarEmSoap, DesfechoExterno.Sucesso, texto, new SoapProposto("a", "b", "c", "d"), [], null);

    private IRenderedComponent<AssistenteDaConsulta> Tela(string texto, List<string>? usados = null) =>
        RenderComponent<AssistenteDaConsulta>(p => p.Add(x => x.AtendimentoId, AtendimentoId).Add(x => x.Texto, texto)
            .Add(x => x.AoUsar, (string novo) => usados?.Add(novo)));

    [Fact]
    public void Indisponivel_nao_desenha_nada()
    {
        _disponivel = false;
        Tela("Rascunho fictício.").Markup.Trim().Should().BeEmpty();
    }

    [Fact]
    public void Sem_resposta_mostra_a_falha_com_tentar_de_novo_e_o_rascunho_fica_intacto()
    {
        _respostas.Enqueue(PropostaDoAssistente.Falha(CasoDoAssistente.OrganizarEmSoap, DesfechoExterno.NaoSeSabe, ConducaoDoAssistente.FraseSemResposta));
        _respostas.Enqueue(Soap("S: a\nO: b\nA: c\nP: d"));
        var usados = new List<string>();
        var t = Tela("Rascunho fictício.", usados);
        NaFila(t, () => t.Find("[data-acao=assistente-soap]").Click());
        Esperar(t, () => t.FindAll("[data-estado=erro]").Count == 1);
        t.Find("[data-estado=erro]").TextContent.Should().Contain("Seu texto está intacto");
        t.Find("[data-status-do-assistente]").TextContent.Should().Be(ConducaoDoAssistente.FraseSemResposta);
        t.FindAll("[data-acao=assistente-usar]").Should().BeEmpty("sem proposta, só Fechar");

        NaFila(t, () => t.Find("[data-estado=erro] button").Click());
        Esperar(t, () => t.FindAll("[data-texto-proposto]").Count == 1);
        usados.Should().BeEmpty();
    }

    [Fact]
    public void Recusa_aparece_como_aviso_e_nao_como_falha_de_leitura()
    {
        _respostas.Enqueue(PropostaDoAssistente.Falha(CasoDoAssistente.OrganizarEmSoap, DesfechoExterno.Recusado, "Não enviei: sobrou um dado que identifica o paciente."));
        var t = Tela("Rascunho fictício.");
        NaFila(t, () => t.Find("[data-acao=assistente-soap]").Click());
        Esperar(t, () => t.FindAll("[data-estado=recusado]").Count == 1);
        t.Find("[data-estado=recusado]").TextContent.Should().Contain("Não enviei");
        t.Find("[data-status-do-assistente]").TextContent.Should().Be("Não enviei: sobrou um dado que identifica o paciente.");
        t.FindAll("[data-estado=erro]").Should().BeEmpty();
    }

    [Fact]
    public void Descartar_registra_a_decisao_e_nao_muda_o_texto()
    {
        _respostas.Enqueue(Soap("S: a\nO: b\nA: c\nP: d"));
        var usados = new List<string>();
        var t = Tela("Rascunho fictício.", usados);
        NaFila(t, () => t.Find("[data-acao=assistente-soap]").Click());
        Esperar(t, () => t.FindAll("[data-acao=assistente-descartar]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=assistente-descartar]").Click());
        Esperar(t, () => _decisoes.Count == 1);
        _decisoes.Single().Decisao.Should().Be(DecisaoDoMedico.Descartou);
        usados.Should().BeEmpty();
    }

    [Fact]
    public void Editar_e_usar_registra_editou_com_o_tamanho_e_entrega_o_texto_editado()
    {
        _respostas.Enqueue(Soap("S: a\nO: b\nA: c\nP: d"));
        var usados = new List<string>();
        var t = Tela("Rascunho fictício.", usados);
        NaFila(t, () => t.Find("[data-acao=assistente-soap]").Click());
        Esperar(t, () => t.FindAll("[data-acao=assistente-editar]").Count == 1);
        var regiao = t.Find("[data-status-do-assistente]");
        (regiao.GetAttribute("role"), regiao.TextContent).Should().Be(("status", "Proposta pronta: confira e use, edite ou descarte"));
        NaFila(t, () => t.Find("[data-acao=assistente-editar]").Click());
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].Should().BeOfType<Microsoft.AspNetCore.Components.ElementReference>("\"Editar\" leva o foco ao campo da proposta");
        NaFila(t, () => t.Find("[data-campo-da-proposta]").Input("S: a\nO: b\nA: c\nP: retorno em 7 dias"));
        NaFila(t, () => t.Find("[data-acao=assistente-usar]").Click());
        Esperar(t, () => _decisoes.Count == 1);
        const string editado = "S: a\nO: b\nA: c\nP: retorno em 7 dias";
        usados.Should().Equal(editado);
        _decisoes.Single().Should().Be(new DecisaoSobreAProposta(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, DecisaoDoMedico.Editou, editado.Length));
    }
}
