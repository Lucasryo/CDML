using CDML.Aplicacao.Implantacao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>Os dados de um paciente na prévia: o serviço de verdade sobre os dados fictícios da prévia.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IDadosDoPacienteNaTela DadosDoPaciente(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new DadosDoPacienteSobreOMotor(new ServicoDosDadosDoPaciente(dados, usuario, relogio));
    }
}
