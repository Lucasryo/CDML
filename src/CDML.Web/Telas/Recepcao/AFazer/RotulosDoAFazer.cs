using System.Globalization;
using CDML.Aplicacao.Recepcao.AFazer;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// O que a tela do "A fazer agora" desenha de cada sugestão: o selo do tipo e o endereço que a ação abre (o caminho que já existe).
/// A regra de QUANDO a sugestão aparece fica no motor (RegrasDoAFazer); aqui só a cara e o destino.
/// </summary>
public static class RotulosDoAFazer
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Até esta urgência (RegrasDoAFazer.Urgencia), o selo é de atenção: a vaga de hoje e quem faltou.</summary>
    public const int UrgenciaDeAtencao = 20;

    public static string Selo(TipoDeSugestao tipo) => tipo switch
    {
        TipoDeSugestao.Vaga => "Vaga",
        TipoDeSugestao.Falta => "Falta",
        TipoDeSugestao.Confirmar => "Confirmar",
        TipoDeSugestao.Cobrar => "Conta vencida",
        TipoDeSugestao.Retorno => "Retorno",
        _ => "Sugestão",
    };

    public static string TomDoSelo(SugestaoNaTela s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s.Urgencia <= UrgenciaDeAtencao ? "atencao" : "contorno";
    }

    /// <summary>O nome da aba de cada tipo.</summary>
    public static string Aba(TipoDeSugestao tipo) => RegrasDoAFazer.Definicao(tipo).Nome;

    /// <summary>
    /// O endereço que a ação principal abre. Falta: o Agendar já preenchido com o paciente e o profissional; retorno: o mesmo da
    /// lista de retornos; confirmar: a agenda do dia; cobrar: a régua já no devedor. A vaga não tem endereço: quem combina abre no
    /// próprio detalhe (o mesmo da agenda).
    /// </summary>
    public static string? Endereco(SugestaoNaTela s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s.Tipo switch
        {
            TipoDeSugestao.Falta when s.PacienteId is { } p => $"recepcao/agenda?acao=agendar&paciente={p}" + (s.ProfissionalId is { } pr ? $"&profissional={pr}" : string.Empty),
            TipoDeSugestao.Retorno when s.Retorno is { } r => RotulosDasPendencias.EnderecoDeAgendar(r),
            TipoDeSugestao.Confirmar when s.Data is { } d => $"recepcao/agenda?dia={d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            TipoDeSugestao.Cobrar when s.DevedorId is { } dv => $"cobranca?devedor={dv}",
            _ => null,
        };
    }

    /// <summary>"Adiada até 12/12" ou "Dispensada".</summary>
    public static string Decisao(SugestaoDeixada d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return d.Decisao == DecisaoDaSugestao.Adiada && d.Ate is { } ate ? $"Adiada até {ate.ToString("dd/MM", PtBr)}" : "Dispensada";
    }

    /// <summary>A data da sugestão na linha: "hoje 15:00", "ontem 09:30", "12/12".</summary>
    public static string? Quando(SugestaoNaTela s, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.Data is not { } d) return null;
        var dia = RegrasDoAFazer.Dia(d, hoje);
        return s.Hora is { } h ? $"{dia} {RegrasDoAFazer.Hora(h)}" : dia;
    }
}
