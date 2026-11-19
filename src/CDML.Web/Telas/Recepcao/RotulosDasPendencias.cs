using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Design;

namespace CDML.Web.Telas.Recepcao;

/// <summary>Os selos e frases curtas das pendências (recados, retornos, documentos) que mais de uma tela desenha: um lugar só.</summary>
public static class RotulosDasPendencias
{
    public static readonly IReadOnlyList<Opcao> Meios =
        [.. new[] { MeioDeContato.Telefone, MeioDeContato.WhatsApp, MeioDeContato.Presencial, MeioDeContato.Email, MeioDeContato.Outro }
            .Select(m => new Opcao(m.ToString(), ContatoComPaciente.Rotulo(m)))];

    public static (string Texto, string Tom) Selo(RecadoNaTela r) => r switch
    {
        { Situacao: SituacaoDoRecado.Resolvido } => ("Resolvido", "sucesso"),
        { Atrasado: true } => ("Atrasado", "erro"),
        { Situacao: SituacaoDoRecado.Respondido } => ("Dar o retorno", "atencao"),
        { Destino: DestinoDoRecado.Recepcao } => ("Com a recepção", "atencao"),
        { Urgencia: UrgenciaDoRecado.Urgente } => ("Urgente", "atencao"),
        _ => ("Aguardando resposta", ""),
    };

    /// <summary>
    /// Os retornos que o profissional pediu (ou o encaminhamento que fez) e que ainda não foram marcados, do prazo mais curto ao
    /// mais longo: o bloco "Retornos a marcar" da Recepção do dia. O direito a retorno pelo cadastro fica de fora (não é pedido).
    /// </summary>
    /// <summary>
    /// Os retornos que a recepção ainda precisa marcar: pedidos pelo profissional (ou encaminhamento), nem marcados nem
    /// dispensados. O "direito de retorno" (a janela sem cobrança da última consulta) não é pedido. Uma regra só para o cartão de
    /// Recados e pendências e para a aba Retornos da Recepção do dia (B33): o mesmo número nas duas telas.
    /// </summary>
    public static IEnumerable<RetornoNaTela> PedidosAMarcar(IEnumerable<RetornoNaTela> retornos) =>
        retornos.Where(r => r.Estado is not (EstadoDoRetorno.Marcado or EstadoDoRetorno.Dispensado) && r.Origem != OrigemDoRetorno.DireitoDeRetorno).OrderBy(r => r.Prazo).ThenBy(r => r.Paciente, StringComparer.Ordinal);

    /// <summary>A agenda já com o paciente, o profissional e o dia para marcar o retorno (o mesmo endereço da lista e do bloco).</summary>
    public static string EnderecoDeAgendar(RetornoNaTela r) =>
        $"recepcao/agenda?acao=agendar&paciente={r.PacienteId}&dia={r.DiaParaAgendar:yyyy-MM-dd}{(r.ProfissionalId is { } p ? $"&profissional={p}" : string.Empty)}&retorno=1";

    public static (string Texto, string Tom) Selo(RetornoNaTela r) => r.Estado switch
    {
        EstadoDoRetorno.Marcado => ($"Marcado {(r.MarcadoPara is { } m ? m.ToString("dd/MM", Formato.PtBr) : string.Empty)}".Trim(), "sucesso"),
        EstadoDoRetorno.Vencido => ("Prazo vencido", "erro"),
        EstadoDoRetorno.Vencendo => ("Vencendo", "atencao"),
        EstadoDoRetorno.Dispensado => ("Dispensado", ""),
        _ => ("No prazo", "info"),
    };

    public static (string Texto, string Tom) Selo(DocumentoNaTela d) => d switch
    {
        { Parado: not null } => ("Parado", "erro"),
        { Situacao: SituacaoDoDocumento.Entregue } => (d.Forma == FormaDeEntrega.Retirado ? "Retirado" : "Enviado", "sucesso"),
        { Situacao: SituacaoDoDocumento.Cancelado } => ("Cancelado", ""),
        { Situacao: SituacaoDoDocumento.NaClinica } => ("Avisar o paciente", "atencao"),
        { Situacao: SituacaoDoDocumento.PacienteAvisado } => ("Aguardando retirada", "info"),
        _ => (RegrasDosDocumentos.Rotulo(d.Situacao), ""),
    };

    /// <summary>O prazo do recado como a lista mostra: hora, se é hoje; dia e hora, se não.</summary>
    public static string Prazo(DateTimeOffset prazo, DateOnly hoje)
    {
        var dia = CDML.Dominio.Financeiro.DiaEmBrasilia.De(prazo);
        return dia == hoje ? $"hoje {Formato.Hora(prazo)}"
            : dia == hoje.AddDays(1) ? $"amanhã {Formato.Hora(prazo)}"
            : dia == hoje.AddDays(-1) ? $"ontem {Formato.Hora(prazo)}"
            : $"{dia.ToString("dd/MM", Formato.PtBr)} {Formato.Hora(prazo)}";
    }

    public static string Andamento(TipoDeAndamentoDoRecado t) => t switch
    {
        TipoDeAndamentoDoRecado.Resposta => "Resposta",
        TipoDeAndamentoDoRecado.RetornoAQuemLigou => "Retorno a quem ligou",
        _ => "Resolvido",
    };
}
