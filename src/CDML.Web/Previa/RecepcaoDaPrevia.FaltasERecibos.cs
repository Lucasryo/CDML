using CDML.Aplicacao.Recepcao.Faltas;
using CDML.Aplicacao.Recepcao.Recibos;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>Recepção v8 na prévia: o paciente faltoso e o recibo anual rodam o MOTOR de verdade sobre os dados fictícios em memória.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IFaltasNaTela Faltas(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new FaltasSobreOMotor(new ServicoDasFaltas(dados, usuario, relogio, _calendario));
    }

    /// <summary>O id de um paciente fictício da prévia pelo nome (os testes e a captura abrem a ficha e o recibo dele).</summary>
    public Guid IdDoPaciente(IServiceProvider sp, string nome)
    {
        var (dados, _, _) = Partes(sp);
        return dados.Ler<CDML.Dominio.Cadastros.Contraparte>().First(c => c.Nome == nome).Id;
    }

    /// <summary>Os recados internos sobre os dados da prévia (o mesmo serviço do real). Na prévia não há usuários em memória: só "Todos".</summary>
    public IRecadosInternosNaTela RecadosInternos(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new RecadosInternosSobreOMotor(new CDML.Aplicacao.Recepcao.ServicoDosRecadosInternos(dados, usuario, relogio, _calendario));
    }

    public IReciboAnualNaTela ReciboAnual(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ReciboAnualSobreOMotor(new ServicoDoReciboAnual(dados, usuario, relogio, _calendario, new LeituraDosPagamentosPeloBalcao(dados)));
    }
}
