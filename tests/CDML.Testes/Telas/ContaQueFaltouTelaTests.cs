using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Financeiro;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v104 (dono, 02/12/2026): o particular de hoje sem valor. Na Recepção do dia, o importado sem tipo mostra o selo "A receber ·
/// escolher o tipo", que abre a troca de tipo (o Receber da linha continua); o que só não tem preço continua "A receber" (o preço é
/// do financeiro). Em Contas a receber, uma linha diz quantos são e por quê, com o caminho para resolver. Prévia com dados fictícios;
/// a fila da prévia passa por um filtro que marca o primeiro particular aberto como sem tipo e o segundo como sem preço.
/// </summary>
public class ContaQueFaltouTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    public ContaQueFaltouTelaTests() =>
        Services.AddScoped<IAgendaNaTela>(sp => FilaComSemValor.Criar(sp.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().Agenda(sp)));

    public class FilaComSemValor : DispatchProxy
    {
        private IAgendaNaTela? _real;

        public static Guid? SemTipo { get; private set; }

        public static Guid? SemPreco { get; private set; }

        public static IAgendaNaTela Criar(IAgendaNaTela real)
        {
            var p = Create<IAgendaNaTela, FilaComSemValor>();
            ((FilaComSemValor)(object)p)._real = real;
            return p;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            var r = targetMethod.Invoke(_real, args);
            return targetMethod.Name == nameof(IAgendaNaTela.FilaAsync) ? MarcarAsync((Task<FilaDoDia>)r!) : r;
        }

        private static async Task<FilaDoDia> MarcarAsync(Task<FilaDoDia> lida)
        {
            var fila = await lida;
            var abertos = fila.Itens.Where(a => a.Data == Hoje && a.Aberto && a.AReceber).ToList();
            (SemTipo, SemPreco) = (abertos.ElementAtOrDefault(0)?.AgendamentoId, abertos.ElementAtOrDefault(1)?.AgendamentoId);
            return fila with
            {
                Itens = fila.Itens.Select(a => a.AgendamentoId == SemTipo ? a with { SemTipo = true, SemConta = true, SemPreco = true, ValorAReceber = null }
                    : a.AgendamentoId == SemPreco ? a with { SemTipo = false, SemConta = true, SemPreco = true, ValorAReceber = null }
                    : a with { SemTipo = false, SemConta = false, SemPreco = false }).ToList(),
            };
        }
    }

    [Fact]
    public void Na_Recepcao_do_dia_o_selo_do_sem_tipo_abre_a_troca_e_o_Receber_continua()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("[data-acao=escolher-o-tipo]").Count == 1);
        FilaComSemValor.SemTipo.Should().NotBeNull("a prévia tem particular aberto hoje");
        var semTipo = t.Find($"[data-agendamento='{FilaComSemValor.SemTipo}']");
        semTipo.QuerySelector($"[data-pagamento='{RotulosDaRecepcao.EscolherOTipo}'] button[data-acao=escolher-o-tipo]").Should().NotBeNull("o selo é o botão");
        semTipo.QuerySelector("[data-acao-rapida=receber]").Should().NotBeNull("o Receber continua (com o valor informado, por quem pode)");

        // Prova negativa: o que só não tem preço não ganha o botão (o tipo já existe; o preço é do financeiro).
        var semPreco = t.Find($"[data-agendamento='{FilaComSemValor.SemPreco}']");
        semPreco.QuerySelector("[data-acao=escolher-o-tipo]").Should().BeNull();
        semPreco.QuerySelector($"[data-pagamento='{RotulosDaRecepcao.EscolherOTipo}']").Should().BeNull();

        NaFila(t, () => t.Find($"[data-agendamento='{FilaComSemValor.SemTipo}'] [data-acao=escolher-o-tipo]").Click());
        Esperar(t, () => t.FindAll("#tr-tipo").Count == 1);
        t.FindAll("[data-chegada]").Should().BeEmpty("o clique no selo não abre o detalhe da linha");
    }

    [Fact]
    public void Em_Contas_a_receber_a_linha_diz_quantos_estao_sem_valor_e_leva_a_Recepcao()
    {
        var t = RenderComponent<AtendimentosSemValor>();
        Esperar(t, () => t.FindAll("[data-atendimentos-sem-valor]").Count == 1);
        t.Find("[data-atendimentos-sem-valor]").TextContent.Should().Contain("2 atendimentos de hoje sem valor (1 sem tipo, 1 sem preço).");
        t.Find("[data-acao=resolver-sem-valor]").GetAttribute("href").Should().Be("recepcao");
    }

    [Fact]
    public void A_frase_conta_so_o_que_ha_e_o_selo_so_vale_para_o_sem_tipo()
    {
        var a = new AgendamentoNaTela(Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictícia", null, Guid.NewGuid(), "Dra. Fictícia", Hoje, new TimeOnly(9, 0),
            new TimeOnly(9, 30), CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta, null, null, false, CDML.Dominio.Recepcao.SituacaoDoAgendamento.Agendado, null, null,
            null, null, CDML.Dominio.Recepcao.GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0);
        AtendimentosSemValor.Frase([a with { SemConta = true, SemPreco = true }]).Should().Be("1 atendimento de hoje sem valor (1 sem preço).");
        AtendimentosSemValor.Frase([a with { SemConta = true, SemPreco = true, SemTipo = true }, a with { SemConta = true, SemPreco = true, SemTipo = true }])
            .Should().Be("2 atendimentos de hoje sem valor (2 sem tipo).");
        RotulosDaRecepcao.Pagamento(a with { SemConta = true, SemPreco = true, SemTipo = true })!.Value.Texto.Should().Be(RotulosDaRecepcao.EscolherOTipo);
        RotulosDaRecepcao.Pagamento(a with { SemConta = true, SemPreco = false, SemTipo = true })!.Value.Texto.Should().Be("A receber", "com preço geral, o balcão já tem o valor");
        RotulosDaRecepcao.Pagamento(a with { SemConta = false, SemTipo = true })!.Value.Texto.Should().Be("A receber", "com conta, o tipo vazio não importa");
        RotulosDaRecepcao.Pagamento(a with { SemConta = true, SemPreco = true, SemTipo = true, Pago = true })!.Value.Texto.Should().StartWith("Pago");
    }
}
