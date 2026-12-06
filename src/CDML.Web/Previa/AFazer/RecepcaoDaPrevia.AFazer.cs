using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.AFazer;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using Microsoft.Extensions.DependencyInjection;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// v115 na prévia: o "A fazer agora" pelo serviço de verdade sobre os dados fictícios da recepção (faltas, cancelamentos, lista de
/// espera, amanhã sem confirmar e retornos vêm da semente) e, para o "cobrar", sobre a régua da prévia (BancoDaPrevia.Regua).
/// Nenhum serviço falso: só os dados são de mentira.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IServicoDoAFazer AFazer(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var regua = sp.GetRequiredService<BancoDaPrevia>().Regua;
        var cobranca = new ConsultasDaCobranca(regua.Repositorio, regua.Titulos, regua.Clinica, regua.Email, regua.Calendario, relogio);
        return new ServicoDoAFazer(dados, usuario, relogio, _calendario,
            new ConsultasDaRecepcao(dados, usuario, relogio, _calendario),
            new ServicoDasPendencias(dados, usuario, relogio, _calendario),
            Recursos(sp), cobranca);
    }

    /// <summary>
    /// O que só o "A fazer" precisa e o resto da semente não tinha: quem faltou no último dia útil sem outro horário e um horário da
    /// Dra. Lívia que vagou (cancelamento) daqui a dois dias úteis (a lista de espera da semente já tem quem combine). Uma
    /// paciente própria, para não mudar a agenda dos outros. Tudo fictício.
    /// </summary>
    private static void SemearAFazer(DadosEmMemoria d, DateOnly hoje, ICalendarioDeDiasUteis calendario, Autor autor, DateTimeOffset agora)
    {
        var livia = d.Ler<ProfissionalDaClinica>().First(p => p.Nome == "Dra. Lívia Moraes");
        Guid Paciente(string nome, string telefone)
        {
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, nome, null, agora);
            c.DefinirContato(null, telefone, null);
            d.Por(c);
            d.Por(CDML.Dominio.Recepcao.Paciente.Criar(c, new FichaInformada(null, null, SexoDoPaciente.NaoInformado, null, null, null, null, null, null), hoje, autor, agora));
            return c.Id;
        }

        var renata = Paciente("Renata Siqueira Exemplo", "(00) 97777-1001");

        // Faltou no último dia útil, às 15h com a Dra. Lívia; nada marcado depois.
        var ontem = hoje.AddDays(-1);
        while (!calendario.EhDiaUtil(ontem)) ontem = ontem.AddDays(-1);
        var falta = d.Por(Agendamento.Marcar(renata, livia.Id, ontem, new TimeOnly(15, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, agora));
        falta.RegistrarFalta(autor, new DateTimeOffset(ontem.ToDateTime(new TimeOnly(15, 40)), TimeSpan.FromHours(-3)), ontem.ToDateTime(new TimeOnly(23, 59)));

        // Daqui a dois dias úteis, às 15h, a Dra. Lívia teve um cancelamento.
        var dia = calendario.ProximoDiaUtil(calendario.ProximoDiaUtil(hoje.AddDays(1)).AddDays(1));
        d.Por(Agendamento.Marcar(renata, livia.Id, dia, new TimeOnly(15, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, agora))
            .Cancelar("O paciente avisou que não vem (exemplo da prévia)", autor, agora);
    }
}
