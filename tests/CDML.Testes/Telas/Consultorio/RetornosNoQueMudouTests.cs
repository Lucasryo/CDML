using System.Reflection;
using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Clinico;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v105 (plantão, 02/12/2026): o cartão "O que mudou" pedia a lista inteira de retornos (RetornosDevidos, da recepção); o médico
/// não tem essa permissão e o cartão vinha sem retornos. Agora o médico pede os dele; quem tem a lista inteira segue com ela.
/// O serviço falso recusa a lista inteira como o de verdade recusa ao médico. Dados fictícios.
/// </summary>
public class RetornosNoQueMudouTests : ContextoDasTelas
{
    private static readonly DateTimeOffset Base = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Paciente = Guid.NewGuid();

    private static HistoricoDoPaciente Historico() => new(Paciente, "Paciente Exemplo", true, null,
        [new(TipoNoHistorico.Atendimento, Guid.NewGuid(), Guid.NewGuid(), Base.AddDays(-40), "Consulta com Dra. Ana Exemplo", null, "Dra. Ana Exemplo")]);

    private static RetornoNaTela Retorno() => new(Guid.NewGuid(), Paciente, "Paciente Exemplo", null, OrigemDoRetorno.DireitoDeRetorno, null, "Dra. Ana Exemplo", "Dra. Ana Exemplo",
        new DateOnly(2026, 10, 3), new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), EstadoDoRetorno.NoPrazo, null, 0, null, null, null, new DateOnly(2026, 11, 13));

    [Fact]
    public void O_medico_ve_os_retornos_que_pediu_no_cartao()
    {
        var pedidos = new List<bool>();
        Services.Replace(ServiceDescriptor.Scoped<IPendenciasNaTela>(_ => RetornosSoOsMeus.Criar(Retorno(), pedidos)));
        VerComoProfissional();
        var c = RenderComponent<OQueMudouNoAtendimento>(p => p.Add(x => x.PacienteId, Paciente).Add(x => x.AtendimentoId, Guid.NewGuid()).Add(x => x.Historico, Historico()));
        Esperar(c, () => c.FindAll("[data-mudou=retornos]").Count == 1);
        c.Find("[data-mudou=retornos]").TextContent.Should().Contain("Dra. Ana Exemplo");
        pedidos.Should().Equal([true], "o médico pede só os dele: a lista inteira é da recepção");
    }

    [Fact]
    public void Quem_tem_a_lista_inteira_segue_pedindo_a_lista_inteira()
    {
        var pedidos = new List<bool>();
        Services.Replace(ServiceDescriptor.Scoped<IPendenciasNaTela>(_ => RetornosSoOsMeus.Criar(Retorno(), pedidos, recusaATodos: false)));
        VerComoMaster();
        var c = RenderComponent<OQueMudouNoAtendimento>(p => p.Add(x => x.PacienteId, Paciente).Add(x => x.AtendimentoId, Guid.NewGuid()).Add(x => x.Historico, Historico()));
        Esperar(c, () => c.FindAll("[data-mudou=retornos]").Count == 1);
        pedidos.Should().Equal([false]);
    }
}

/// <summary>Só RetornosAsync responde; com <c>recusaATodos</c>, a lista inteira é recusada como o serviço recusa a quem não tem RetornosDevidos.</summary>
public class RetornosSoOsMeus : DispatchProxy
{
    private RetornoNaTela? _retorno;
    private List<bool>? _pedidos;
    private bool _recusa;

    public static IPendenciasNaTela Criar(RetornoNaTela retorno, List<bool> pedidos, bool recusaATodos = true)
    {
        var p = Create<IPendenciasNaTela, RetornosSoOsMeus>();
        var r = (RetornosSoOsMeus)(object)p;
        (r._retorno, r._pedidos, r._recusa) = (retorno, pedidos, recusaATodos);
        return p;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (targetMethod.Name != nameof(IPendenciasNaTela.RetornosAsync)) throw new NotSupportedException(targetMethod.Name);
        var soOsMeus = (bool)args![0]!;
        _pedidos!.Add(soOsMeus);
        return !soOsMeus && _recusa
            ? Task.FromException<IReadOnlyList<RetornoNaTela>>(new UnauthorizedAccessException("Sem permissão para Recepcao.RetornosDevidos."))
            : Task.FromResult<IReadOnlyList<RetornoNaTela>>([_retorno!]);
    }
}
