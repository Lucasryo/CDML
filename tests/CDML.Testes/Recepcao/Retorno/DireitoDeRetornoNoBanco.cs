using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Semeia um direito de retorno (o que nasce do prazo do cadastro ao marcar atendido) direto no banco de teste: o pedido de retorno
/// do profissional saiu do sistema em 07/12/2026 (dono), e os testes da lista de Retornos e do "A fazer" partem do direito.
/// </summary>
internal static class DireitoDeRetornoNoBanco
{
    /// <summary>A consulta atendida de <paramref name="dia"/>, às 08:00, dá direito a retorno em <paramref name="dias"/> dias (prazo: dia + dias).</summary>
    public static async Task<Guid> SemearAsync(AmbienteComBanco a, Guid paciente, Guid profissional, DateOnly dia, int dias)
    {
        var autor = new Autor(null, "Joana Recepção");
        var quando = new DateTimeOffset(dia.ToDateTime(new TimeOnly(8, 30)), TimeSpan.FromHours(-3));
        var origem = Agendamento.Marcar(paciente, profissional, dia, new TimeOnly(8, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, quando.AddDays(-7));
        origem.RegistrarChegada(dia, autor, quando.AddMinutes(-40));
        origem.MarcarAtendido(autor, quando);
        var retorno = RetornoDevido.DoDireito(origem, dias, autor, quando)!;
        var banco = a.Banco();
        banco.Add(origem);
        banco.Add(retorno);
        await banco.SaveChangesAsync();
        return retorno.Id;
    }
}
