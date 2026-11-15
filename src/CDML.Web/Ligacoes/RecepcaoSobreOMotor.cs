using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Pacientes sobre IServicoDePacientes: só tradução (o nome do campo do motor vira o da tela).</summary>
public sealed class PacientesSobreOMotor(IServicoDePacientes servico) : IPacientesNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["nome"] = "Nome", ["nomeSocial"] = "NomeSocial", ["dataDeNascimento"] = "Nascimento", ["cpf"] = "Cpf", ["documento"] = "Cpf",
        ["telefone"] = "Telefone", ["telefoneSecundario"] = "TelefoneSecundario", ["email"] = "Email",
        ["consentimentoOrigem"] = "Consentimento", ["consentimentoEmail"] = "Consentimento", ["consentimentoTelefone"] = "Consentimento",
        ["responsavelNome"] = "Responsavel", ["responsavelParentesco"] = "Responsavel", ["responsavelCpf"] = "ResponsavelCpf",
        ["responsavelTelefone"] = "ResponsavelTelefone", ["observacaoAdministrativa"] = "Observacao", ["homonimo"] = "Homonimo",
        ["numero"] = "Numero", ["convenio"] = "Convenio", ["validade"] = "Validade",
    };

    public Task<IReadOnlyList<PacienteNaLista>> BuscarAsync(string? texto, CancellationToken ct = default) => servico.BuscarAsync(texto, 50, ct);

    public Task<FichaDoPaciente?> ObterAsync(Guid pacienteId, CancellationToken ct = default) => servico.ObterAsync(pacienteId, ct);

    public Task<IReadOnlyList<ConvenioDaRecepcao>> ConveniosAsync(CancellationToken ct = default) => servico.ConveniosAsync(ct);

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? pacienteId, DadosDoPaciente dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((string.IsNullOrWhiteSpace(dados.Nome), "Nome", "Informe o nome completo, como no documento.")) is { } falta) return falta;
        if (pacienteId is { } id)
        {
            return DaRecepcao.Traduzir(await servico.AlterarAsync(id, dados, ct), "Ficha salva.", Campos, id);
        }

        var r = await servico.CadastrarAsync(dados, ct);
        return DaRecepcao.Traduzir(r, $"{dados.Nome.Trim()} cadastrado.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> IncluirCarteirinhaAsync(Guid pacienteId, Guid? convenioId, string? numero, DateOnly? validade, CancellationToken ct = default)
    {
        if (Traducao.Faltando((convenioId is null, "Convenio", "Escolha o convênio."), (string.IsNullOrWhiteSpace(numero), "Numero", "Informe o número da carteirinha.")) is { } falta) return falta;
        var r = await servico.IncluirCarteirinhaAsync(pacienteId, convenioId!.Value, numero, validade, ct);
        return DaRecepcao.Traduzir(r, "Carteirinha incluída.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> AlterarCarteirinhaAsync(Guid carteirinhaId, string? numero, DateOnly? validade, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.AlterarCarteirinhaAsync(carteirinhaId, numero, validade, ct), "Carteirinha salva.", Campos);

    public async Task<ResultadoDaAcao> DesativarCarteirinhaAsync(Guid carteirinhaId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.DesativarCarteirinhaAsync(carteirinhaId, ct), "Carteirinha desativada (fica no histórico).", Campos);
}

/// <summary>A agenda, a recepção do dia e a "Minha agenda" sobre os serviços da recepção: só tradução.</summary>
public sealed class AgendaSobreOMotor(IServicoDaAgenda agenda, IServicoDoAtendimento atendimento, IConsultasDaRecepcao consultas) : IAgendaNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["duracao"] = "Duracao", ["turnos"] = "Turnos", ["procedimento"] = "Procedimento", ["usuario"] = "Usuario", ["profissional"] = "Profissional",
        ["de"] = "De", ["ate"] = "Ate", ["horaAte"] = "HoraAte", ["motivo"] = "Motivo", ["paciente"] = "Paciente", ["data"] = "Data",
        ["inicio"] = "Inicio", ["tipo"] = "Tipo", ["convenio"] = "Convenio", ["observacao"] = "Observacao", ["telefone"] = "Telefone",
        ["numero"] = "Carteirinha",
    };

    public Task<IReadOnlyList<ProfissionalNaAgenda>> ProfissionaisAsync(CancellationToken ct = default) => consultas.ProfissionaisAsync(ct);

    public Task<IReadOnlyList<UsuarioParaLigar>> UsuariosAsync(CancellationToken ct = default) => consultas.UsuariosAsync(ct);

    public Task<DiaDaAgenda> DiaAsync(DateOnly data, Guid? profissionalId = null, CancellationToken ct = default) => consultas.DiaAsync(data, profissionalId, ct);

    public Task<SemanaDaAgenda?> SemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default) => consultas.SemanaAsync(profissionalId, inicio, ct);

    public Task<IReadOnlyList<BloqueioNaAgenda>> BloqueiosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) => consultas.BloqueiosAsync(de, ate, ct);

    public Task<IReadOnlyList<TimeOnly>> HorariosLivresAsync(Guid profissionalId, DateOnly data, CancellationToken ct = default) => consultas.HorariosLivresAsync(profissionalId, data, ct);

    public Task<IReadOnlyList<AgendamentoNaTela>> PedemAcaoAsync(CancellationToken ct = default) => consultas.PedemAcaoAsync(ct);

    public Task<FilaDoDia> FilaAsync(DateOnly data, CancellationToken ct = default) => consultas.FilaAsync(data, ct);

    public Task<DadosDaChegada?> PrepararChegadaAsync(Guid agendamentoId, CancellationToken ct = default) => consultas.PrepararChegadaAsync(agendamentoId, ct);

    public Task<MinhaAgenda> MinhaAgendaAsync(DateOnly inicio, CancellationToken ct = default) => consultas.MinhaAgendaAsync(inicio, ct);

    public Task<IReadOnlyList<AtendimentoSemGuia>> AtendimentosSemGuiaAsync(CancellationToken ct = default) => consultas.AtendimentosSemGuiaAsync(ct);

    public Task<AvisosDaRecepcao> AvisosAsync(CancellationToken ct = default) => consultas.AvisosAsync(ct);

    public async Task<ResultadoDaAcao> DefinirGradeAsync(DadosDaGrade dados, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await agenda.DefinirGradeAsync(dados, ct), "Grade salva. O que já estava marcado continua como está.", Campos);

    public async Task<ResultadoDaAcao> BloquearAsync(DadosDoBloqueio dados, CancellationToken ct = default)
    {
        var r = await agenda.BloquearAsync(dados, ct);
        return DaRecepcao.Traduzir(r, "Agenda bloqueada. Quem já estava marcado continua: remarque se for o caso.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> RemoverBloqueioAsync(Guid bloqueioId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await agenda.RemoverBloqueioAsync(bloqueioId, ct), "Bloqueio removido.", Campos);

    public async Task<ResultadoDaAcao> MarcarAsync(DadosDoAgendamento dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((dados.PacienteId == Guid.Empty, "Paciente", "Escolha o paciente (busque pelo nome, CPF ou telefone)."),
                (dados.ProfissionalId == Guid.Empty, "Profissional", "Escolha o profissional.")) is { } falta) return falta;
        var r = await agenda.MarcarAsync(dados, ct);
        var feito = $"{Agendamento.Rotulo(dados.Tipo)} marcada para {dados.Data:dd/MM} às {dados.Inicio:HH\\:mm}{(dados.Encaixe ? " (encaixe)" : string.Empty)}.";
        return DaRecepcao.Traduzir(r, ComAvisos(feito, r.Valor?.Avisos), Campos, r.Valor?.AgendamentoId);
    }

    public async Task<ResultadoDaAcao> RemarcarAsync(Guid agendamentoId, DateOnly? data, TimeOnly? inicio, bool encaixe, CancellationToken ct = default)
    {
        if (Traducao.Faltando((data is null, "Data", "Escolha o dia novo."), (inicio is null, "Inicio", "Escolha o horário novo.")) is { } falta) return falta;
        var r = await agenda.RemarcarAsync(agendamentoId, data!.Value, inicio!.Value, encaixe, ct);
        return DaRecepcao.Traduzir(r, ComAvisos($"Remarcado para {data:dd/MM} às {inicio:HH\\:mm}.", r.Valor?.Avisos), Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> ConfirmarAsync(Guid agendamentoId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await agenda.ConfirmarAsync(agendamentoId, ct), "Presença confirmada.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> CancelarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await agenda.CancelarAsync(agendamentoId, motivo, ct), "Horário cancelado. O registro fica, com o motivo.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> RegistrarChegadaAsync(Guid agendamentoId, ConferenciaDaChegada conferencia, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await atendimento.RegistrarChegadaAsync(agendamentoId, conferencia, ct), "Chegada registrada.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> IniciarAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await atendimento.IniciarAtendimentoAsync(agendamentoId, ct), "Em atendimento.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> MarcarAtendidoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await atendimento.MarcarAtendidoAsync(agendamentoId, ct);
        return DaRecepcao.Traduzir(r, DaGuia("Atendido.", r.Valor), Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> RegistrarFaltaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await atendimento.RegistrarFaltaAsync(agendamentoId, ct), "Falta registrada.", Campos, agendamentoId);

    public async Task<DeclaracaoNaTela> EmitirDeclaracaoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await atendimento.EmitirDeclaracaoAsync(agendamentoId, ct);
        return new(DaRecepcao.Traduzir(r, "Declaração emitida.", Campos, agendamentoId), r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> CriarGuiaPendenteAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await atendimento.CriarGuiaPendenteAsync(agendamentoId, ct);
        return DaRecepcao.Traduzir(r, DaGuia("Pronto.", r.Valor), Campos, agendamentoId);
    }

    /// <summary>O que a recepção lê sobre a guia: enviada ou pendente, com o motivo. Nunca valor.</summary>
    internal static string DaGuia(string inicio, AtendimentoConcluido? concluido) => concluido?.Guia switch
    {
        GuiaDoAtendimento.Enviada => $"{inicio} Guia enviada ao faturamento.",
        GuiaDoAtendimento.Pendente => $"{inicio} A guia ficou pendente para o faturamento: {concluido.MotivoDaGuiaPendente}",
        _ => inicio,
    };

    private static string ComAvisos(string feito, IReadOnlyList<string>? avisos) =>
        avisos is { Count: > 0 } ? $"{feito} Atenção: {string.Join(" ", avisos)}" : feito;
}

/// <summary>A tradução comum da recepção: campo que a tela não tem vira a frase no aviso do formulário (nada se perde).</summary>
internal static class DaRecepcao
{
    public static ResultadoDaAcao Traduzir(Resultado r, string feito, IReadOnlyDictionary<string, string> campos, Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Sucesso) return ResultadoDaAcao.Feito(feito, id);
        return r.Campo is null || !campos.ContainsKey(r.Campo)
            ? ResultadoDaAcao.Recusado(r.Mensagem ?? "Nada foi gravado.")
            : Traducao.Acao(r, feito, campos);
    }
}
