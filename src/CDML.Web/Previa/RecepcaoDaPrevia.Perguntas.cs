using CDML.Aplicacao.Perguntas;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

public sealed partial class RecepcaoDaPrevia
{
    /// <summary>v111: "Pergunte ao CDML" na prévia: o motor de verdade sobre os dados fictícios (os números batem com as telas).</summary>
    public IPerguntasNaTela Perguntas(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var recursos = sp.GetRequiredService<CDML.Aplicacao.Recursos.IServicoDeRecursos>();
        return new PerguntasSobreOMotor(
            new ServicoDePerguntas(dados, usuario, relogio, new ConsultasDaRecepcao(dados, usuario, relogio, _calendario), new ServicoDePacientes(dados, usuario, relogio, _calendario), recursos),
            usuario, recursos);
    }

    /// <summary>Agenda por comando escrito na prévia: o motor de verdade (a busca de paciente e os livres do Agendar) sobre os dados fictícios.</summary>
    public IComandoDaAgendaNaTela ComandoDaAgenda(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var recursos = sp.GetRequiredService<CDML.Aplicacao.Recursos.IServicoDeRecursos>();
        return new ComandoDaAgendaSobreOMotor(
            new CDML.Aplicacao.Recepcao.ComandoDaAgenda.ServicoDoComandoDaAgenda(dados, usuario, relogio, new ConsultasDaRecepcao(dados, usuario, relogio, _calendario),
                new ServicoDePacientes(dados, usuario, relogio, _calendario)),
            usuario, recursos);
    }
}
