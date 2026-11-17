using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio.Portas;

/// <summary>
/// Porta do consultório para o balcão: o que fica a receber quando o atendimento particular é finalizado. O balcão (Recepção)
/// já recebe o particular de hoje com o paciente presente, pelo agendamento; esta porta só diz o valor da tabela do particular
/// que o balcão vai propor. Não cria título nem recebimento: quem recebe é o balcão; o financeiro não muda.
/// </summary>
public interface ICobrancaDoParticular
{
    /// <summary>A cobrança do agendamento atendido; nula no convênio.</summary>
    Task<CobrancaDoAtendimento?> CobrancaAsync(IDadosDoFinanceiro dados, Agendamento atendido, CancellationToken ct);
}
