using System.Reflection;
using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// B46 (Bot Consultório, produção de teste, 19/11): no Meu dia, "Chamar" respondia "Nada foi gravado. Corrija o campo marcado."
/// sem campo nenhum. A recusa do motor vem com o campo ("sala": "Escolha a sala…"); o
/// aviso agora diz essa frase.
/// </summary>
public class MeuDiaRecusaTests : ContextoDasTelas
{
    // Quem chama e atende é o profissional (o Master vê, sem botões: a gestão nunca assina).
    public MeuDiaRecusaTests()
    {
        Services.AddSingleton(DispatchProxy.Create<IConsultorioNaTela, ConsultorioQueRecusa>());
        VerComoProfissional();
    }

    public const string Frase = "Você ainda não tem sala padrão para chamar o paciente: peça à recepção para escolher a sua em Recepção › Salas e painel.";

    /// <summary>O consultório com uma paciente particular que chegou sem pagar: o motor recusa chamar e iniciar.</summary>
    public class ConsultorioQueRecusa : DispatchProxy
    {
        private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

        private static readonly ResultadoDaAcao Recusa = ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["sala"] = Frase });

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IConsultorioNaTela.FilaAsync) => Task.FromResult(new FilaDoConsultorio(true, Guid.NewGuid(), "Dra. Exemplo", DateOnly.FromDateTime(Agora.DateTime),
                [new LinhaDaFilaDoConsultorio(Guid.NewGuid(), null, Guid.NewGuid(), "Maria Fictícia Souza", 40, new TimeOnly(9, 0), false, "Consulta", true, null,
                    SituacaoDoAtendimentoClinico.Aguardando, Agora.AddMinutes(-10), null, 0, null, 10, 0, [])])),
            nameof(IConsultorioNaTela.ChamarAsync) => Task.FromResult(new ChamadaNaTela(Recusa, null)),
            nameof(IConsultorioNaTela.IniciarAsync) => Task.FromResult(Recusa),
            _ => throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado neste teste."),
        };
    }

    [Theory]
    [InlineData("chamar-proximo")]
    [InlineData("atender-proximo")]
    public void Recusa_do_motor_aparece_com_a_frase_e_nao_com_corrija_o_campo(string acao)
    {
        var t = RenderComponent<MeuDia>();
        Esperar(t, () => t.FindAll($"[data-acao={acao}]").Count == 1);

        NaFila(t, () => t.Find($"[data-acao={acao}]").Click());

        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto == Frase));
        notificacoes.Itens.Should().NotContain(n => n.Texto.Contains("Corrija o campo marcado", StringComparison.Ordinal));
    }

    [Fact]
    public void Frase_sem_campo_e_o_erro_do_campo_ou_a_mensagem()
    {
        ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["sala"] = "Escolha a sala." }).FraseSemCampo.Should().Be("Escolha a sala.");
        ResultadoDaAcao.Recusado("Este atendimento é de outro profissional.").FraseSemCampo.Should().Be("Este atendimento é de outro profissional.");
    }
}
