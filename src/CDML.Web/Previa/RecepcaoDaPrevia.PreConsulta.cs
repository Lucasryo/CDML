using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>
/// v111: a pré-consulta na prévia. O portal e o selo da recepção passam pelo motor de verdade (ServicoDaPreConsulta) sobre os dados
/// fictícios; o cartão do atendimento lê a mesma pré-consulta pelo horário do atendimento, que na prévia mora em memória no
/// consultório (ConsultorioDaPrevia), com a mesma regra de quem lê o prontuário. A semente deixa uma respondida num horário de hoje.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IServicoDaPreConsulta PreConsultas(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var motor = new ServicoDaPreConsulta(dados, usuario, relogio, sp.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>());
        return new PreConsultaNaPrevia(motor, dados, usuario, relogio, sp.GetRequiredService<ConsultorioDaPrevia>(), sp.GetRequiredService<IConsultorioNaTela>());
    }

    /// <summary>Uma pré-consulta enviada no primeiro horário de hoje ainda por atender: o selo da recepção e o cartão do médico têm o que mostrar.</summary>
    private static void SemearPreConsulta(DadosEmMemoria d, DateOnly hoje, DateTimeOffset agora)
    {
        var horario = d.Ler<Agendamento>().Where(a => a.Data == hoje && !a.SemHorario && a.Situacao != SituacaoDoAgendamento.Cancelado && a.Situacao != SituacaoDoAgendamento.Faltou
            && a.Situacao != SituacaoDoAgendamento.Atendido).OrderByDescending(a => a.Inicio).FirstOrDefault();
        if (horario is null) return;
        var perguntas = PerguntasDaPreConsulta.Para(horario.Tipo);
        var pre = CDML.Dominio.Portal.PreConsulta.Iniciar(horario.Id, horario.PacienteId, agora.AddHours(-20));
        void R(string chave, string valor, string? qual = null) => pre.Responder(PerguntasDaPreConsulta.Achar(perguntas, chave)!, valor, qual, agora.AddHours(-20));
        R(PerguntasDaPreConsulta.Motivo, "Dor nas costas que piora ao sentar");
        R(PerguntasDaPreConsulta.DesdeQuando, "Semanas");
        R(PerguntasDaPreConsulta.Remedios, "Losartana 50 mg, 1 vez ao dia");
        R(PerguntasDaPreConsulta.Alergia, PerguntasDaPreConsulta.Sim, "Dipirona");
        R(PerguntasDaPreConsulta.Exames, PerguntasDaPreConsulta.Sim);
        pre.Enviar(agora.AddHours(-20));
        d.Por(pre);
    }

    private sealed class PreConsultaNaPrevia(ServicoDaPreConsulta motor, DadosEmMemoria dados, IUsuarioAtual usuario, IRelogio relogio, ConsultorioDaPrevia consultorio,
        IConsultorioNaTela leitura) : IServicoDaPreConsulta
    {
        public Task<bool> LigadaAsync(CancellationToken ct = default) => motor.LigadaAsync(ct);

        public Task<IReadOnlyList<PreConsultaDaConsulta>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => motor.DoPacienteAsync(pacienteId, ct);

        public Task<PreConsultaNoPortal?> AbrirAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) => motor.AbrirAsync(pacienteId, agendamentoId, ct);

        public Task<Resultado> ResponderAsync(Guid pacienteId, Guid agendamentoId, string? chaveDaPergunta, string? valor, string? complemento, CancellationToken ct = default) =>
            motor.ResponderAsync(pacienteId, agendamentoId, chaveDaPergunta, valor, complemento, ct);

        public Task<Resultado> EnviarAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) => motor.EnviarAsync(pacienteId, agendamentoId, ct);

        public Task<IReadOnlySet<Guid>> RespondidasNoDiaAsync(DateOnly dia, CancellationToken ct = default) => motor.RespondidasNoDiaAsync(dia, ct);

        private bool Atende => usuario.Pode(PermissoesDoConsultorio.Atender) && !usuario.Pode(PermissoesDoConsultorio.VerTodos);

        private async Task<(ConsultorioDaPrevia.Registro Atendimento, PreConsulta Pre)?> EnviadaAsync(Guid atendimentoId, CancellationToken ct)
        {
            if (!await leitura.LeProntuarioAsync(ct) || !await motor.LigadaAsync(ct) || !consultorio.Atendimentos.TryGetValue(atendimentoId, out var r)) return null;
            var pre = dados.Ler<PreConsulta>().FirstOrDefault(p => p.AgendamentoId == r.AgendamentoId && p.RespondidaEm != null);
            return pre is null ? null : (r, pre);
        }

        public async Task<CartaoDaPreConsulta?> DoAtendimentoAsync(Guid atendimentoId, CancellationToken ct = default) =>
            await EnviadaAsync(atendimentoId, ct) is { } x
                ? LeituraDaPreConsulta.Montar(x.Pre, PerguntasDaPreConsulta.Gerais, [], Atende && x.Atendimento.Situacao != SituacaoDoAtendimentoClinico.Finalizado)
                : null;

        public async Task<Resultado<string>> CopiarParaAEvolucaoAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            if (!Atende || await EnviadaAsync(atendimentoId, ct) is not { } x) return Resultado.Falha<string>("O paciente não respondeu a pré-consulta deste horário.");
            if (x.Atendimento.Situacao == SituacaoDoAtendimentoClinico.Finalizado) return Resultado.Falha<string>("Este atendimento já foi finalizado: a correção entra como adendo.");
            x.Pre.MarcarCopiada(relogio.Agora);
            return Resultado.Ok(x.Pre.ParagrafoParaAEvolucao(PerguntasDaPreConsulta.Gerais));
        }
    }
}
