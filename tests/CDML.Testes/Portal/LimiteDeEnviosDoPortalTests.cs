using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Portal;
using FluentAssertions;

namespace CDML.Testes.Portal;

/// <summary>
/// v112: o limite de tentativas dos envios do portal, por paciente e por endereço, na memória do servidor. Quem usa de verdade
/// passa; a rajada é recusada; passado um minuto, volta a passar. Quinta, 12/11/2026, 10:00. Endereços de exemplo (documentação).
/// </summary>
public class LimiteDeEnviosDoPortalTests
{
    private const string Endereco = "endereco-de-exemplo-1";
    private readonly RelogioFalso _relogio = new(new DateOnly(2026, 11, 12));

    [Fact]
    public void O_uso_legitimo_passa_a_rajada_do_paciente_e_recusada_e_volta_a_passar_depois_de_um_minuto()
    {
        var limite = new LimiteDeEnviosDoPortal(_relogio);
        var (ana, bruna) = (Guid.NewGuid(), Guid.NewGuid());
        Enumerable.Range(0, LimiteDeEnviosDoPortal.PorPaciente).Select(_ => limite.Permite(ana, Endereco)).Should().OnlyContain(passou => passou,
            "a pré-consulta inteira e os avisos do dia cabem com folga");
        limite.Permite(ana, Endereco).Should().BeFalse("a rajada passa do teto do paciente");
        limite.Permite(ana, "endereco-de-exemplo-2").Should().BeFalse("trocar de endereço não zera o paciente");
        limite.Permite(bruna, Endereco).Should().BeTrue("outra paciente, na mesma sala de espera, não paga pela rajada");

        _relogio.Hora = new TimeOnly(10, 0, 59);
        limite.Permite(ana, Endereco).Should().BeFalse("ainda dentro do minuto");
        _relogio.Hora = new TimeOnly(10, 1, 0);
        limite.Permite(ana, Endereco).Should().BeTrue("passado um minuto, volta a passar");
    }

    [Fact]
    public void A_rajada_de_um_endereco_com_muitos_pacientes_e_recusada_e_o_envio_sem_endereco_conta_so_o_paciente()
    {
        var limite = new LimiteDeEnviosDoPortal(_relogio);
        Enumerable.Range(0, LimiteDeEnviosDoPortal.PorEndereco).Select(_ => limite.Permite(Guid.NewGuid(), Endereco)).Should().OnlyContain(passou => passou);
        limite.Permite(Guid.NewGuid(), Endereco).Should().BeFalse("o endereço passou do teto, mesmo trocando de paciente");
        limite.Permite(Guid.NewGuid(), "endereco-de-exemplo-2").Should().BeTrue("outro endereço não é afetado");
        limite.Permite(Guid.NewGuid(), null).Should().BeTrue("sem endereço conhecido, vale só o teto do paciente");
    }
}
