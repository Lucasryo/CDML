using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Apoio;

namespace CDML.Web.Previa;

/// <summary>
/// v111 na prévia: o cartão "Agora", a história do horário e o melhor horário do paciente, pelos serviços de verdade sobre os
/// dados fictícios (nenhum serviço falso). A história aparece no que for feito na própria prévia: a semente não grava trilha.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IServicoDoAgora Agora(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var consultas = new ConsultasDaRecepcao(dados, usuario, relogio, _calendario);
        return new ServicoDoAgora(dados, usuario, relogio, _calendario, consultas, new ServicoDaMesa(dados, usuario, relogio, _calendario, consultas), Recursos(sp));
    }

    public IServicoDaHistoriaDoHorario HistoriaDoHorario(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ServicoDaHistoriaDoHorario(dados, usuario, relogio, Recursos(sp));
    }

    public IServicoDoMelhorHorario MelhorHorario(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ServicoDoMelhorHorario(dados, usuario, relogio, Recursos(sp));
    }
}
