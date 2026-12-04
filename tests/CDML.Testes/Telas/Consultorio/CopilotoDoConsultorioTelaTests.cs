using System.Reflection;
using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Copiloto;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Copiloto;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>Um serviço falso por reflexão: responde ao que o teste disser (o teste anota as chamadas que quiser conferir).</summary>
public class Duble<T> : DispatchProxy where T : class
{
    internal Func<MethodInfo, object?[], object?> Responder { get; set; } = (m, _) => throw new NotSupportedException(m.Name);

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Responder(targetMethod!, args ?? []);
}

public static class Dubles
{
    public static T Criar<T>(Func<MethodInfo, object?[], object?> responder) where T : class
    {
        var p = DispatchProxy.Create<T, Duble<T>>();
        ((Duble<T>)(object)p).Responder = responder;
        return p;
    }
}

/// <summary>
/// v111, Copiloto do consultório, os dois componentes (bUnit). "Antes de entrar": mostra só o que o serviço devolve, cada linha leva
/// ao detalhe, "Primeira vez aqui." sem histórico, e NADA para quem o serviço recusa (nulo) ou com o recurso desligado. "Ações do
/// que você escreveu": a ficha nasce do texto do médico, abre com o trecho, grava só depois da confirmação, com o que ele deixou, e
/// some ao dispensar; negativa e receita não geram ficha. Dados fictícios.
/// </summary>
public class CopilotoDoConsultorioTelaTests : ContextoDasTelas
{
    private static readonly Guid Paciente = Guid.NewGuid();
    private static readonly Guid AtendimentoId = Guid.NewGuid();
    private readonly List<PedidoDoAntesDeEntrar> _pedidos = [];
    private readonly List<(string Ato, object? Dado)> _atos = [];
    private readonly HashSet<string> _desligados = new(StringComparer.Ordinal);
    private AntesDeEntrar? _resumo;

    public CopilotoDoConsultorioTelaTests()
    {
        Services.AddScoped(_ => Dubles.Criar<IServicoDoAntesDeEntrar>((_, args) =>
        {
            _pedidos.Add((PedidoDoAntesDeEntrar)args[0]!);
            return Task.FromResult(_resumo);
        }));
        Services.AddScoped(_ => Dubles.Criar<IServicoDeRecursos>((m, args) => m.Name == nameof(IServicoDeRecursos.EstaLigadoAsync)
            ? Task.FromResult(!_desligados.Contains((string)args[0]!))
            : throw new NotSupportedException(m.Name)));
        Services.AddScoped(_ => Dubles.Criar<IConsultorioV8NaTela>((m, args) => m.Name switch
        {
            nameof(IConsultorioV8NaTela.RetornoAsync) => Task.FromResult<RetornoPedido?>(null),
            nameof(IConsultorioV8NaTela.PedirRetornoAsync) => Feito("retorno", args[1], "Retorno pedido: a recepção agenda."),
            _ => throw new NotSupportedException(m.Name),
        }));
        Services.AddScoped(_ => Dubles.Criar<IConsultorioNaTela>((m, args) => m.Name switch
        {
            nameof(IConsultorioNaTela.PedirExameAsync) => Feito("exame", args[1], "Exame pedido."),
            nameof(IConsultorioNaTela.EmitirAtestadoAsync) => Task.FromResult(new AtestadoEmitido(Anotar("atestado", args[1], "Atestado emitido."), null)),
            _ => throw new NotSupportedException(m.Name),
        }));
        Services.AddScoped(_ => Dubles.Criar<IDocumentosNaTela>((m, args) => m.Name == nameof(IDocumentosNaTela.EmitirAsync)
            ? Task.FromResult(new DocumentoEmitido(Anotar("encaminhamento", args[1], "Encaminhamento emitido."), null))
            : throw new NotSupportedException(m.Name)));
    }

    private ResultadoDaAcao Anotar(string ato, object? dado, string mensagem)
    {
        _atos.Add((ato, dado));
        return ResultadoDaAcao.Feito(mensagem);
    }

    private Task<ResultadoDaAcao> Feito(string ato, object? dado, string mensagem) => Task.FromResult(Anotar(ato, dado, mensagem));

    private static AntesDeEntrar ComHistorico() => new(Paciente, false,
    [
        new(ParteDoAntesDeEntrar.Horario, "Hoje", "Consulta · Dor lombar"),
        new(ParteDoAntesDeEntrar.UltimaVinda, "Última vinda", "03/10/2026 · Dra. Ana Exemplo · há 40 dias", "Lombalgia mecânica. Orientado alongamento."),
        new(ParteDoAntesDeEntrar.OQueMudou, "Desde então", "Peso +2 kg · 1 exame ou arquivo"),
        new(ParteDoAntesDeEntrar.Alergias, "Alergia", "Dipirona (grave)", Tom: TomDaLinha.Erro),
        new(ParteDoAntesDeEntrar.Exames, "Trouxe hoje", "Hemograma"),
        new(ParteDoAntesDeEntrar.Retorno, "Retorno", "Pedido em 03/10/2026 por Dra. Ana Exemplo · até 12/11/2026 · marcado para 12/11/2026, no prazo"),
        new(ParteDoAntesDeEntrar.Documentos, "Saiu na última vinda", "Prescrição (2 itens)"),
        new(ParteDoAntesDeEntrar.Faltas, "Falta recente", "1 em 6 meses · 20/10/2026", Tom: TomDaLinha.Atencao),
    ], null);

    private IRenderedComponent<AntesDeEntrarDoPaciente> Cartao(Action? verTudo = null) => RenderComponent<AntesDeEntrarDoPaciente>(p => p
        .Add(x => x.PacienteId, Paciente).Add(x => x.AtendimentoId, AtendimentoId).Add(x => x.AgendamentoId, Guid.NewGuid()).Add(x => x.Tipo, "Consulta")
        .Add(x => x.NoAtendimento, true).Add(x => x.OnVerTudo, () => verTudo?.Invoke()));

    [Fact]
    public void Antes_de_entrar_mostra_o_que_esta_registrado_e_cada_linha_leva_ao_detalhe()
    {
        _resumo = ComHistorico();
        var abriu = 0;
        var c = Cartao(() => abriu++);
        Esperar(c, () => c.FindAll("[data-antes-de-entrar=com-historico]").Count == 1);

        c.Find("h2").TextContent.Should().Be("Antes de entrar");
        c.FindAll("dd[data-antes]").Select(d => d.GetAttribute("data-antes")).Should().Equal(
            "Horario", "UltimaVinda", "OQueMudou", "Alergias", "Exames", "Retorno", "Documentos", "Faltas");
        c.Find("[data-antes=UltimaVinda] [data-antes-apoio]").TextContent.Should().Be("Lombalgia mecânica. Orientado alongamento.");
        c.Find("[data-antes=UltimaVinda] a").GetAttribute("href").Should().EndWith("#at-ultimo");
        c.Find("[data-antes=Alergias] a").GetAttribute("href").Should().EndWith("#at-cl-problemas");
        c.Find("[data-antes=Exames] a").GetAttribute("href").Should().EndWith("#at-exames-trazidos");
        c.Find("[data-antes=Alergias] .cor-erro").TextContent.Should().Be("Dipirona (grave)");
        c.FindAll("[data-antes=Horario] a, [data-antes=Horario] button").Should().BeEmpty("o horário de hoje já é a tela aberta");
        c.FindAll("[data-primeira-vez]").Should().BeEmpty();
        c.Markup.Should().NotContain("{").And.NotContain("}");

        c.Find("[data-antes=Retorno] button").Click();
        c.Find("[data-antes=Faltas] button").Click();
        abriu.Should().Be(2, "retorno, documentos e faltas abrem a linha do tempo");
        _pedidos.Should().ContainSingle().Which.Should().Match<PedidoDoAntesDeEntrar>(p => p.PacienteId == Paciente && p.AtendimentoId == AtendimentoId && p.Horario!.Tipo == "Consulta");
    }

    [Fact]
    public void Sem_historico_o_cartao_diz_primeira_vez_aqui()
    {
        _resumo = new AntesDeEntrar(Paciente, true, [new(ParteDoAntesDeEntrar.Horario, "Hoje", "Consulta")], null);
        var c = Cartao();
        Esperar(c, () => c.FindAll("[data-antes-de-entrar=primeira-vez]").Count == 1);
        c.Find("[data-primeira-vez]").TextContent.Should().Be("Primeira vez aqui.");
        c.FindAll("[data-acao=antes-ver-tudo]").Should().BeEmpty("sem histórico não há linha do tempo para abrir");
    }

    [Fact]
    public void Quem_o_servico_recusa_nao_ve_cartao_nenhum()
    {
        _resumo = null;   // o serviço devolve nulo a quem não lê o prontuário
        var c = Cartao();
        Esperar(c, () => _pedidos.Count == 1 && c.FindAll("[data-antes-de-entrar=lendo]").Count == 0);
        c.FindAll("[data-antes-de-entrar]").Should().BeEmpty();
        c.Markup.Trim().Should().BeEmpty("sem permissão, nem título, nem linha, nem aviso");
    }

    [Fact]
    public void Com_o_recurso_desligado_o_servico_nem_e_chamado()
    {
        _desligados.Add(RecursosDoConsultorioCopiloto.AntesDeEntrar);
        _resumo = ComHistorico();
        var c = Cartao();
        Esperar(c, () => c.FindAll("[data-antes-de-entrar=lendo]").Count == 0);
        c.FindAll("[data-antes-de-entrar]").Should().BeEmpty();
        _pedidos.Should().BeEmpty();
    }

    [Fact]
    public void Falha_na_leitura_do_resumo_avisa_e_nao_derruba_a_tela()
    {
        Services.AddScoped(_ => Dubles.Criar<IServicoDoAntesDeEntrar>((_, _) => Task.FromException<AntesDeEntrar?>(new InvalidOperationException("banco fora (fictício)"))));
        var c = Cartao();
        Esperar(c, () => c.FindAll("[data-antes-de-entrar=falha]").Count == 1);
        c.Find("[data-antes-de-entrar=falha]").TextContent.Should().Contain("O atendimento segue normal");
    }

    private static AtendimentoNaTela Atendimento(bool podeEditar = true, params string[] examesJaPedidos) => new(
        AtendimentoId, Guid.NewGuid(), Paciente, "Paciente Exemplo", 40, "Dra. Ana Exemplo", new DateOnly(2026, 11, 12), "Consulta", true, null,
        SituacaoDoAtendimentoClinico.EmAtendimento, null, null, null, null, null, new SinaisVitais(), null, null, null, [], [], [],
        examesJaPedidos.Select(e => new PedidoDeExameNaTela(Guid.NewGuid(), e, null, "Dra. Ana Exemplo", new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3)))).ToList(),
        [], podeEditar);

    private IRenderedComponent<AcoesDoQueEscreveu> Fichas(string texto, AtendimentoNaTela? atendimento = null, Action? aoFazer = null) =>
        RenderComponent<AcoesDoQueEscreveu>(p => p.Add(x => x.Atendimento, atendimento ?? Atendimento()).Add(x => x.Texto, texto).Add(x => x.AoFazer, () => aoFazer?.Invoke()));

    private static List<string> Rotulos(IRenderedComponent<AcoesDoQueEscreveu> c) => c.FindAll("[data-acao=abrir-ficha]").Select(b => b.TextContent.Trim()).ToList();

    [Fact]
    public void O_texto_do_medico_vira_fichas_e_a_receita_e_a_negativa_nao()
    {
        var c = Fichas("Retorno em 30 dias. Solicito hemograma, TSH. Prescrevo dipirona 500 mg por 3 dias. Sem necessidade de atestado. Encaminho ao cardiologista.");
        Esperar(c, () => c.FindAll("[data-acoes-do-texto]").Count == 1);
        Rotulos(c).Should().Equal("Retorno em 30 dias", "Pedir exames: hemograma, TSH", "Encaminhar: Cardiologista");
        c.Markup.Should().NotContain("{").And.NotContain("✨");
        _atos.Should().BeEmpty("nada é gravado sem a confirmação do médico");
    }

    [Fact]
    public void A_ficha_do_retorno_mostra_o_trecho_e_so_grava_ao_confirmar()
    {
        var releu = 0;
        var c = Fichas("Paciente estável. Retorno em trinta dias.", aoFazer: () => releu++);
        Esperar(c, () => Rotulos(c).Count == 1);
        c.Find("[data-ficha=Retorno] [data-acao=abrir-ficha]").Click();
        c.Find("[data-ficha-aberta=Retorno] [data-trecho] q").TextContent.Should().Be("Retorno em trinta dias");
        c.Find("#ficha-dias").GetAttribute("value").Should().Be("30");
        _atos.Should().BeEmpty();

        c.Find("[data-acao=confirmar-ficha]").Click();
        Esperar(c, () => releu == 1);
        _atos.Should().ContainSingle().Which.Should().Be(("retorno", (object?)new RetornoInformado(30, null)));
        c.FindAll("[data-ficha-aberta]").Should().BeEmpty("gravou, o pop-out fecha");
        Rotulos(c).Should().BeEmpty("o retorno é um por atendimento: a ficha não volta");
    }

    [Fact]
    public void O_pedido_de_exame_vai_so_com_os_itens_que_o_medico_deixou()
    {
        var c = Fichas("Solicito hemograma, TSH e creatinina");
        Esperar(c, () => Rotulos(c).Count == 1);
        c.Find("[data-acao=abrir-ficha]").Click();
        c.FindAll("[data-itens-da-ficha] [data-item]").Select(i => i.TextContent).Should().Equal("hemograma", "TSH", "creatinina");
        c.FindAll("[data-acao=tirar-item]")[1].Click();
        c.Find("[data-acao=confirmar-ficha]").TextContent.Should().Contain("Pedir 2 exames");

        c.Find("[data-acao=confirmar-ficha]").Click();
        Esperar(c, () => _atos.Count == 2 && c.FindAll("[data-ficha-aberta]").Count == 0);
        _atos.Select(a => ((PedidoDeExameInformado)a.Dado!).Exame).Should().Equal("hemograma", "creatinina");
    }

    [Fact]
    public void O_atestado_e_o_encaminhamento_saem_com_o_que_esta_escrito()
    {
        var c = Fichas("Atestado de 3 dias. Encaminho à ortopedia para avaliação.");
        Esperar(c, () => Rotulos(c).Count == 2);
        c.Find("[data-ficha=Atestado] [data-acao=abrir-ficha]").Click();
        c.Find("[data-acao=confirmar-ficha]").Click();
        Esperar(c, () => _atos.Count == 1 && c.FindAll("[data-ficha-aberta]").Count == 0);
        _atos[0].Should().Be(("atestado", (object?)new AtestadoInformado(3, null, false, null)));

        c.Find("[data-ficha=Encaminhamento] [data-acao=abrir-ficha]").Click();
        c.Find("#ficha-para").GetAttribute("value").Should().Be("Ortopedia");
        c.Find("[data-campo-motivo]").Input("Lombalgia há 3 meses.");
        c.Find("[data-acao=confirmar-ficha]").Click();
        Esperar(c, () => _atos.Count == 2);
        _atos[1].Dado.Should().BeOfType<DocumentoInformado>().Which.Should().Match<DocumentoInformado>(d =>
            d.Tipo == TipoDeDocumentoClinico.Encaminhamento && d.Especialidade == "Ortopedia" && d.Texto == "Lombalgia há 3 meses.");
    }

    [Fact]
    public void Dispensar_tira_a_ficha_sem_gravar_nada()
    {
        var c = Fichas("Retorno em 15 dias. Atestado de 2 dias.");
        Esperar(c, () => Rotulos(c).Count == 2);
        c.Find("[data-ficha=Retorno] [data-acao=dispensar-ficha]").Click();
        Rotulos(c).Should().Equal("Atestado de 2 dias");
        _atos.Should().BeEmpty();
    }

    [Fact]
    public void O_que_ja_foi_pedido_no_atendimento_nao_vira_ficha_de_novo()
    {
        var c = Fichas("Solicito hemograma, TSH", Atendimento(true, "Hemograma"));
        Esperar(c, () => Rotulos(c).Count == 1);
        Rotulos(c).Should().Equal("Pedir exame: TSH");
    }

    [Theory]
    [InlineData("Sem necessidade de retorno. Não solicito exames.", true, false)]
    [InlineData("Retorno em 30 dias.", false, false)]
    [InlineData("Retorno em 30 dias.", true, true)]
    public void Negativa_atendimento_fechado_e_recurso_desligado_nao_mostram_ficha(string texto, bool podeEditar, bool desligado)
    {
        if (desligado) _desligados.Add(RecursosDoConsultorioCopiloto.AcoesDoQueEscreveu);
        var c = Fichas(texto, Atendimento(podeEditar));
        c.WaitForAssertion(() => c.FindAll("[data-acoes-do-texto]").Should().BeEmpty());
        c.FindAll("[data-acao=abrir-ficha]").Should().BeEmpty();
    }
}
