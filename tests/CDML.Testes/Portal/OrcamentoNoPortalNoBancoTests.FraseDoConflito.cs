using System.Reflection;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Portal;

/// <summary>
/// v115, revisão da Qualidade: quando o paciente decide pelo portal entre a leitura e a gravação da recepção, a recepção ouve o que
/// aconteceu com ESTE orçamento ("outra pessoa mudou este orçamento agora"), não a frase genérica de lançamento. A gravação de verdade
/// bate na versão do orçamento (PostgreSQL); nada é gravado por cima. Prova negativa (feita): sem o SalvarDizendoAsync, volta a
/// frase genérica e o teste cai.
/// </summary>
public partial class OrcamentoNoPortalNoBancoTests
{
    /// <summary>Os dados de verdade; antes do primeiro salvamento, roda o ato de "outra pessoa" (em outro escopo).</summary>
    public class OutraPessoaAntesDeSalvar : DispatchProxy
    {
        public IDadosDoFinanceiro Real { get; set; } = null!;

        public Func<Task>? Antes { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name == nameof(IDadosDoFinanceiro.SalvarAsync) && Antes is { } antes)
            {
                Antes = null;
                return SalvarDepoisAsync(antes, (CancellationToken)args![0]!);
            }

            return targetMethod.Invoke(Real, args);
        }

        private async Task SalvarDepoisAsync(Func<Task> antes, CancellationToken ct)
        {
            await antes();
            await Real.SalvarAsync(ct);
        }
    }

    [FatoComBanco]
    public async Task Recusar_na_recepcao_depois_da_recusa_no_portal_diz_que_outra_pessoa_mudou_este_orcamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await a.Servico<IServicoDoOrcamentoNoPortal>().EnviarAsync(orcamento)).Valor!;

        var dados = DispatchProxy.Create<IDadosDoFinanceiro, OutraPessoaAntesDeSalvar>();
        var proxy = (OutraPessoaAntesDeSalvar)(object)dados;
        proxy.Real = a.Servico<IDadosDoFinanceiro>();
        proxy.Antes = async () => (await a.Servico<IServicoDoOrcamentoNoPortal>().RecusarAsync(c.Ana, link.Token, null, null)).Sucesso.Should().BeTrue();
        var recepcao = new ServicoDaRecepcaoV8A(dados, a.Usuario, a.Relogio, a.Servico<ICalendarioDeDiasUteis>());

        var r = await recepcao.RecusarOrcamentoAsync(orcamento);
        (r.Sucesso, r.Mensagem, r.Motivo).Should().Be((false, ServicoDaRecepcaoV8A.FraseOrcamentoMudou, MotivoDaFalha.Conflito));
        r.Mensagem.Should().NotContain("lançamento");
        var envio = await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync();
        (envio.RecusadoEm is not null, envio.RevogadoEm).Should().Be((true, (DateTimeOffset?)null), "a recusa do paciente fica; a recepção não grava por cima");
    }
}
