using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Portal;
using CDML.Web.Design;
using CDML.Web.Portal;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, a pré-consulta nas telas: a conversa do portal (uma pergunta por tela, com o campo do tipo dela e o que já foi respondido;
/// o resumo para conferir), o cartão "O paciente contou" do atendimento (copiar para a evolução, e a alergia que só entra na ficha
/// quando o médico confirma) e o selo da Recepção do dia, que nunca traz o conteúdo. Sobre a prévia. Dados fictícios.
/// </summary>
public class PreConsultaTelaTests : ContextoDasTelas
{
    private const string Paragrafo = "Paciente refere, em pré-consulta pelo portal: motivo da consulta: Dor no joelho fictícia.";

    private static readonly IReadOnlyList<PerguntaDaPreConsulta> Perguntas = PerguntasDaPreConsulta.Gerais;

    private static PerguntaDaPreConsulta P(string chave) => PerguntasDaPreConsulta.Achar(Perguntas, chave)!;

    private IRenderedComponent<PassoDaPreConsulta> Passo(string chave, RespostaDaPreConsulta? resposta = null, string? erro = null) =>
        RenderComponent<PassoDaPreConsulta>(p => p.Add(x => x.Pergunta, P(chave)).Add(x => x.Resposta, resposta).Add(x => x.Erro, erro));

    [Fact]
    public void Cada_pergunta_vem_sozinha_com_o_campo_do_tipo_dela_e_o_que_ja_foi_respondido()
    {
        var motivo = Passo(PerguntasDaPreConsulta.Motivo, new RespostaDaPreConsulta(PerguntasDaPreConsulta.Motivo, "Dor no joelho fictícia"));
        motivo.Find("label[for=pq-valor]").TextContent.Should().Be("O que traz você à consulta?");
        var texto = motivo.Find("textarea#pq-valor");
        (texto.GetAttribute("name"), texto.GetAttribute("maxlength"), texto.TextContent).Should().Be(("Envio.Valor", "300", "Dor no joelho fictícia"));
        texto.ClassList.Should().Contain("portal__entrada-texto", "o campo do portal tem 48 de toque e texto de 16");
        motivo.FindAll("input[type=radio]").Should().BeEmpty();
        motivo.FindAll("[data-erro-passo]").Should().BeEmpty();

        var desde = Passo(PerguntasDaPreConsulta.DesdeQuando, new RespostaDaPreConsulta(PerguntasDaPreConsulta.DesdeQuando, "Semanas"));
        desde.Find("legend").TextContent.Should().Be("Desde quando?");
        var opcoes = desde.FindAll("label.portal__opcao input[type=radio][name='Envio.Valor']");
        opcoes.Select(o => o.GetAttribute("value")).Should().Equal("Hoje", "Alguns dias", "Semanas", "Meses", "Mais de um ano");
        opcoes.Where(o => o.HasAttribute("checked")).Select(o => o.GetAttribute("value")).Should().Equal("Semanas");
        desde.FindAll("textarea, #pq-qual").Should().BeEmpty();

        Passo(PerguntasDaPreConsulta.Remedios).Find("label[for=pq-valor]").TextContent.Should().Contain("Está usando algum remédio?").And.Contain("(opcional)");

        var alergia = Passo(PerguntasDaPreConsulta.Alergia, new RespostaDaPreConsulta(PerguntasDaPreConsulta.Alergia, "Sim", "Dipirona"));
        alergia.FindAll("input[type=radio]").Select(o => o.GetAttribute("value")).Should().Equal("Não", "Sim");
        var qual = alergia.Find("input#pq-qual");
        (qual.GetAttribute("name"), qual.GetAttribute("value"), qual.GetAttribute("maxlength")).Should().Be(("Envio.Qual", "Dipirona", "200"));
        alergia.Find("label[for=pq-qual]").TextContent.Should().Be("Se sim: Qual remédio?");

        var semResposta = Passo(PerguntasDaPreConsulta.Exames, erro: "Escolha uma das opções.");
        semResposta.FindAll("input[type=radio]").Should().HaveCount(2).And.OnlyContain(o => !o.HasAttribute("checked"), "o sistema nunca escolhe por palpite");
        semResposta.Find("[data-erro-passo]").GetAttribute("role").Should().Be("alert");
        semResposta.FindAll("#pq-qual").Should().BeEmpty("só a pergunta do 'sim: qual' tem o complemento");
    }

    [Fact]
    public void O_resumo_mostra_cada_pergunta_com_a_resposta_e_leva_de_volta_a_ela()
    {
        IReadOnlyList<RespostaDaPreConsulta> respostas =
        [
            new(PerguntasDaPreConsulta.Motivo, "Dor no joelho fictícia"),
            new(PerguntasDaPreConsulta.Alergia, "Sim", "Dipirona"),
        ];
        var t = RenderComponent<ResumoDaPreConsulta>(p => p.Add(x => x.Perguntas, Perguntas).Add(x => x.Respostas, respostas)
            .Add(x => x.EnderecoDoPasso, n => $"/portal/consultas/preparar/x?passo={n}"));

        t.FindAll("[data-resposta]").Select(l => l.GetAttribute("data-resposta")).Should().Equal(Perguntas.Select(p => p.Chave));
        t.Find("[data-resposta=motivo]").TextContent.Should().Contain("Motivo da consulta").And.Contain("Dor no joelho fictícia");
        t.Find("[data-resposta=alergia] .portal__resposta").TextContent.Should().Be("Sim · Dipirona");
        t.FindAll("[data-respondida=nao]").Should().HaveCount(4).And.OnlyContain(l => l.TextContent.Contains("Não respondida"));
        var mudar = t.Find("[data-resposta=alergia] a[data-acao=mudar-resposta]");
        (mudar.GetAttribute("href"), mudar.TextContent, mudar.GetAttribute("aria-label")).Should().Be(("/portal/consultas/preparar/x?passo=4", "Mudar", "Mudar: Alergia a remédio"));
        t.Find("[data-resposta=exames] a").TextContent.Should().Be("Responder");
        t.FindAll("a.botao--toque").Should().HaveCount(6, "todo alvo de toque do portal tem 48");

        // Só leitura (depois da hora da consulta): as respostas, sem "Mudar".
        var soLeitura = RenderComponent<ResumoDaPreConsulta>(p => p.Add(x => x.Perguntas, Perguntas).Add(x => x.Respostas, respostas));
        soLeitura.FindAll("a").Should().BeEmpty();
        soLeitura.Find("[data-resposta=motivo]").TextContent.Should().Contain("Dor no joelho fictícia");
    }

    private PreConsultaFalsa ComAFalsa(CartaoDaPreConsulta? cartao)
    {
        var falsa = new PreConsultaFalsa { Cartao = cartao };
        Services.Replace(ServiceDescriptor.Scoped<IServicoDaPreConsulta>(_ => falsa));
        VerComoProfissional();
        return falsa;
    }

    private static CartaoDaPreConsulta Cartao(Guid paciente, string? alergia = null, bool podeCopiar = true) =>
        new(Guid.NewGuid(), paciente, new DateTimeOffset(2026, 11, 11, 15, 0, 0, TimeSpan.FromHours(-3)), new DateTimeOffset(2026, 11, 11, 15, 0, 0, TimeSpan.FromHours(-3)),
            [new LinhaDaPreConsulta("Motivo da consulta", "Dor no joelho fictícia"), new LinhaDaPreConsulta("Desde quando", "Semanas")], alergia, false, null, podeCopiar);

    [Fact]
    public void O_cartao_mostra_o_que_o_paciente_contou_com_a_data_e_copia_o_paragrafo_para_a_evolucao()
    {
        var falsa = ComAFalsa(Cartao(Guid.NewGuid()));
        var atendimento = Guid.NewGuid();
        string? copiado = null;
        var t = RenderComponent<PreConsultaNoAtendimento>(p => p.Add(x => x.AtendimentoId, atendimento)
            .Add(x => x.AoCopiar, EventCallback.Factory.Create<string>(this, texto => copiado = texto)));

        Esperar(t, () => t.FindAll("[data-pre-consulta]").Count == 1);
        falsa.Lidos.Should().Equal([atendimento], "o serviço recebe o Id do ATENDIMENTO (lição 5), uma leitura só");
        t.Find("h2").TextContent.Should().Be("O paciente contou");
        t.Find("[data-respondida-em]").TextContent.Should().Be("Pelo portal, em 11/11/2026 às 15:00");
        t.FindAll("[data-resposta-do-paciente]").Select(l => l.TextContent.Trim()).Should().HaveCount(2).And.Contain(x => x.Contains("Dor no joelho fictícia"));
        t.FindAll("[data-alergia-informada], [data-acao=registrar-alergia], [data-pre-consulta-copiada]").Should().BeEmpty();

        NaFila(t, () => t.Find("[data-acao=copiar-pre-consulta]").Click());
        Esperar(t, () => t.FindAll("[data-pre-consulta-copiada]").Count == 1);
        copiado.Should().Be(Paragrafo).And.StartWith(PreConsulta.Abertura);
        falsa.Copiados.Should().Equal(atendimento);
    }

    [Fact]
    public void Sem_pre_consulta_enviada_nada_aparece_e_quem_so_le_nao_copia_nem_registra()
    {
        ComAFalsa(null);
        var vazio = RenderComponent<PreConsultaNoAtendimento>(p => p.Add(x => x.AtendimentoId, Guid.NewGuid()));
        vazio.WaitForAssertion(() => vazio.Markup.Trim().Should().BeEmpty());

        var falsa = Services.GetRequiredService<IServicoDaPreConsulta>().Should().BeOfType<PreConsultaFalsa>().Subject;
        falsa.Cartao = Cartao(Guid.NewGuid(), "Dipirona", podeCopiar: false);
        var soLeitura = RenderComponent<PreConsultaNoAtendimento>(p => p.Add(x => x.AtendimentoId, Guid.NewGuid()));
        Esperar(soLeitura, () => soLeitura.FindAll("[data-pre-consulta]").Count == 1);
        soLeitura.FindAll("[data-resposta-do-paciente]").Should().HaveCount(2);
        soLeitura.FindAll("button").Should().BeEmpty("quem não atende este horário lê, mas não copia nem registra a alergia");
    }

    [Fact]
    public async Task A_alergia_informada_so_entra_na_ficha_quando_o_medico_confirma()
    {
        var paciente = Guid.NewGuid();
        var falsa = ComAFalsa(Cartao(paciente, "Cetoprofeno"));
        var clinico = Services.GetRequiredService<IClinicoNaTela>();
        var dialogos = Services.GetRequiredService<Dialogos>();
        var t = RenderComponent<PreConsultaNoAtendimento>(p => p.Add(x => x.AtendimentoId, Guid.NewGuid()));
        Esperar(t, () => t.FindAll("[data-acao=registrar-alergia]").Count == 1);
        t.Find("[data-alergia-informada]").GetAttribute("data-alergia-informada").Should().Be("Cetoprofeno");
        (await clinico.ProblemasAsync(paciente)).Should().NotContain(p => p.Descricao == "Cetoprofeno", "só ler o cartão não registra nada");

        // O médico desiste na pergunta: nada entra.
        NaFila(t, () => t.Find("[data-acao=registrar-alergia]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        dialogos.Atual!.Titulo.Should().Be("Registrar alergia a Cetoprofeno?");
        NaFila(t, () => dialogos.Responder(false));
        Esperar(t, () => t.Find("[data-acao=registrar-alergia]").GetAttribute("aria-busy") != "true");
        (await clinico.ProblemasAsync(paciente)).Should().NotContain(p => p.Descricao == "Cetoprofeno");
        t.FindAll("[data-alergia-registrada]").Should().BeEmpty();

        // Confirma: entra pelo serviço de alergias de sempre, no paciente do cartão.
        NaFila(t, () => t.Find("[data-acao=registrar-alergia]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        NaFila(t, () => dialogos.Responder(true));
        Esperar(t, () => t.FindAll("[data-alergia-registrada]").Count == 1);
        (await clinico.ProblemasAsync(paciente)).Should().ContainSingle(p => p.Descricao == "Cetoprofeno" && p.Tipo == TipoDeProblema.Alergia);
        t.FindAll("[data-acao=registrar-alergia]").Should().BeEmpty("registrada, não oferece de novo");
        falsa.Copiados.Should().BeEmpty();
    }

    [Fact]
    public void Na_recepcao_do_dia_so_o_selo_aparece_nunca_o_que_o_paciente_contou()
    {
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0 && t.FindAll("[data-pre-consulta-respondida]").Count > 0);

        var selo = t.FindAll("[data-pre-consulta-respondida]").Should().ContainSingle("a semente da prévia deixa uma pré-consulta enviada hoje").Subject;
        selo.TextContent.Should().Be("Pré-consulta respondida");
        selo.Closest("tr[data-linha]").Should().NotBeNull("o selo fica na linha do horário");
        t.Markup.Should().NotContain("Dor nas costas que piora ao sentar").And.NotContain("Losartana", "a recepção não lê o conteúdo: é dado clínico");
    }

    private sealed class PreConsultaFalsa : IServicoDaPreConsulta
    {
        public CartaoDaPreConsulta? Cartao { get; set; }

        public List<Guid> Lidos { get; } = [];

        public List<Guid> Copiados { get; } = [];

        public Task<bool> LigadaAsync(CancellationToken ct = default) => Task.FromResult(true);

        public Task<CartaoDaPreConsulta?> DoAtendimentoAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            Lidos.Add(atendimentoId);
            return Task.FromResult(Cartao);
        }

        public Task<Resultado<string>> CopiarParaAEvolucaoAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            Copiados.Add(atendimentoId);
            return Task.FromResult(Resultado.Ok(Paragrafo));
        }

        public Task<IReadOnlySet<Guid>> RespondidasNoDiaAsync(DateOnly dia, CancellationToken ct = default) => Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());

        public Task<IReadOnlyList<PreConsultaDaConsulta>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<PreConsultaNoPortal?> AbrirAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<Resultado> ResponderAsync(Guid pacienteId, Guid agendamentoId, string? chaveDaPergunta, string? valor, string? complemento, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Resultado> EnviarAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
