using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Pacientes sobre IServicoDePacientes: só tradução (o nome do campo do motor vira o da tela).</summary>
public sealed class PacientesSobreOMotor(IServicoDePacientes servico, IServicoDeMescla mescla) : IPacientesNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["nome"] = "Nome", ["nomeSocial"] = "NomeSocial", ["dataDeNascimento"] = "Nascimento", ["cpf"] = "Cpf", ["documento"] = "Cpf",
        ["telefone"] = "Telefone", ["telefoneSecundario"] = "TelefoneSecundario", ["email"] = "Email",
        ["consentimentoOrigem"] = "Consentimento", ["consentimentoEmail"] = "Consentimento", ["consentimentoTelefone"] = "Consentimento",
        ["responsavelNome"] = "Responsavel", ["responsavelParentesco"] = "Responsavel", ["responsavelCpf"] = "ResponsavelCpf",
        ["responsavelTelefone"] = "ResponsavelTelefone", ["observacaoAdministrativa"] = "Observacao", ["homonimo"] = "Homonimo",
        ["numero"] = "Numero", ["convenio"] = "Convenio", ["validade"] = "Validade", ["meio"] = "Meio", ["resumo"] = "Resumo", ["motivo"] = "Motivo",
    };

    public Task<IReadOnlyList<PacienteNaLista>> BuscarAsync(string? texto, CancellationToken ct = default) => servico.BuscarAsync(texto, 50, ct);

    public Task<ListaDePacientes> ListarAsync(PedidoDaListaDePacientes pedido, CancellationToken ct = default) => servico.ListarAsync(pedido, ct);

    public Task<FichaDoPaciente?> ObterAsync(Guid pacienteId, CancellationToken ct = default) => servico.ObterAsync(pacienteId, ct);

    public Task<Resultado<FichaImpressa>> ImprimirFichaAsync(Guid pacienteId, CancellationToken ct = default) => servico.ImprimirFichaAsync(pacienteId, ct);

    public Task<IReadOnlyList<ConvenioDaRecepcao>> ConveniosAsync(CancellationToken ct = default) => servico.ConveniosAsync(ct);

    public Task<Guid?> ConvenioDaUltimaVezAsync(Guid pacienteId, CancellationToken ct = default) => servico.ConvenioDaUltimaVezAsync(pacienteId, ct);

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? pacienteId, DadosDoPaciente dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        // D036 (dossiê 6): sem o nome, o serviço confere o resto da ficha mesmo assim e recusa tudo junto (nada grava). Antes, a
        // tela parava no nome e o e-mail errado só aparecia no clique seguinte.
        if (pacienteId is { } id)
        {
            return DaRecepcao.Traduzir(await servico.AlterarAsync(id, dados, ct), "Ficha salva.", Campos, id);
        }

        var r = await servico.CadastrarAsync(dados, ct);
        return DaRecepcao.Traduzir(r, $"Paciente cadastrado: {dados.Nome?.Trim()}.", Campos, r.Valor);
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

    public async Task<ResultadoDaAcao> PreCadastrarAsync(DadosDoPreCadastro dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var r = await servico.PreCadastrarAsync(dados, ct);
        return DaRecepcao.Traduzir(r, $"{dados.Nome?.Trim()} pré-cadastrado. Complete a ficha depois.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> RegistrarContatoAsync(Guid pacienteId, MeioDeContato? meio, string? resumo, CancellationToken ct = default)
    {
        if (Traducao.Faltando((meio is null, "Meio", "Escolha como foi o contato.")) is { } falta) return falta;
        var r = await servico.RegistrarContatoAsync(pacienteId, meio!.Value, resumo, ct);
        return DaRecepcao.Traduzir(r, "Contato registrado.", Campos, r.Valor);
    }

    public async Task<PrevisaoNaTela> PreverMesclaAsync(Guid ficaId, Guid saiId, CancellationToken ct = default)
    {
        var r = await mescla.PreverAsync(ficaId, saiId, ct);
        return new(DaRecepcao.Traduzir(r, "Confira o que vai passar.", Campos), r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> MesclarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await mescla.MesclarAsync(ficaId, saiId, motivo, ct), "Cadastros mesclados. O duplicado ficou desativado, com a trilha.", Campos, ficaId);

    public async Task<ResultadoDaAcao> PedirMesclaAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await mescla.PedirAsync(ficaId, saiId, motivo, ct), "Mescla pedida ao gerente. Ele vê o pedido em “Precisa de você”.", Campos, ficaId);
}

/// <summary>A chamada, o painel, a prioridade, a chegada sem horário e as salas sobre IServicoDaFila: só tradução.</summary>
public sealed class FilaSobreOMotor(IServicoDaFila servico) : IFilaNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["sala"] = "Sala", ["paciente"] = "Paciente", ["profissional"] = "Profissional", ["convenio"] = "Convenio", ["nome"] = "Nome",
        ["limite"] = "Limite", ["tolerancia"] = "Tolerancia", ["prioridade"] = "Prioridade",
        ["dias"] = "Dias", ["fecha"] = "Fecha", ["duracao"] = "Duracao",
    };

    public Task<HorarioDaClinicaNaTela> HorarioDaClinicaAsync(CancellationToken ct = default) => servico.HorarioDaClinicaAsync(ct);

    public async Task<ResultadoDaAcao> DefinirHorarioDaClinicaAsync(HorarioDaClinicaNaTela horario, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.DefinirHorarioDaClinicaAsync(horario, ct), "Horário da clínica salvo. A agenda de todos os profissionais segue este horário.", Campos);

    public Task<IReadOnlyList<SalaNaRecepcao>> SalasAsync(CancellationToken ct = default) => servico.SalasAsync(ct);

    public Task<ConfiguracaoDaChamada> ConfiguracaoAsync(CancellationToken ct = default) => servico.ConfiguracaoAsync(ct);

    public Task<PainelDeChamada> PainelAsync(CancellationToken ct = default) => servico.PainelAsync(7, ct);

    public Task<IReadOnlyList<ChamadaRecente>> ChamadasRecentesAsync(int minutos = 30, CancellationToken ct = default) => servico.ChamadasRecentesAsync(minutos, ct);

    public async Task<ResultadoDaAcao> ChamarAsync(Guid agendamentoId, Guid? salaId, CancellationToken ct = default)
    {
        var r = await servico.ChamarAsync(agendamentoId, salaId, ct);
        var feito = r.Valor is { } c ? $"{c.NomeNoPainel} chamado(a) para {c.Sala}{(c.Chamadas > 1 ? $" ({c.Chamadas}ª chamada)" : string.Empty)}." : "Chamado.";
        return DaRecepcao.Traduzir(r, feito, Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> MarcarPrioridadeAsync(Guid agendamentoId, CondicaoDePrioridade condicoes, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.MarcarPrioridadeAsync(agendamentoId, condicoes, ct), "Prioridade registrada.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> ChegadaSemHorarioAsync(DadosDaChegadaSemHorario dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((dados.PacienteId == Guid.Empty, "Paciente", "Escolha o paciente (busque, ou faça o pré-cadastro)."),
                (dados.ProfissionalId == Guid.Empty, "Profissional", "Escolha o profissional.")) is { } falta) return falta;
        var r = await servico.ChegadaSemHorarioAsync(dados, ct);
        return DaRecepcao.Traduzir(r, "Chegada registrada, por ordem de chegada.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> RegistrarSaidaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.RegistrarSaidaAsync(agendamentoId, ct), "Saída registrada.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> CriarSalaAsync(string? nome, CancellationToken ct = default)
    {
        var r = await servico.CriarSalaAsync(nome, ct);
        return DaRecepcao.Traduzir(r, "Sala cadastrada.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> RenomearSalaAsync(Guid salaId, string? nome, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.RenomearSalaAsync(salaId, nome, ct), "Sala renomeada. As chamadas antigas mostram o nome de antes.", Campos, salaId);

    public async Task<ResultadoDaAcao> AtivarSalaAsync(Guid salaId, bool ativa, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.AtivarSalaAsync(salaId, ativa, ct), ativa ? "Sala reativada." : "Sala desativada (fica no histórico das chamadas).", Campos, salaId);

    public async Task<ResultadoDaAcao> DefinirAtendimentoAsync(Guid profissionalId, bool porOrdemDeChegada, Guid? salaPadraoId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.DefinirAtendimentoAsync(profissionalId, porOrdemDeChegada, salaPadraoId, ct), "Atendimento do profissional salvo.", Campos, profissionalId);

    public async Task<ResultadoDaAcao> DefinirLimitesAsync(int? limiteDeEspera, int? toleranciaDeAtraso, CancellationToken ct = default)
    {
        if (Traducao.Faltando((limiteDeEspera is null, "Limite", "Informe o limite de espera, em minutos."),
                (toleranciaDeAtraso is null, "Tolerancia", "Informe a tolerância de atraso, em minutos.")) is { } falta) return falta;
        return DaRecepcao.Traduzir(await servico.DefinirLimitesAsync(limiteDeEspera!.Value, toleranciaDeAtraso!.Value, ct), "Limites da fila salvos.", Campos);
    }
}

/// <summary>A agenda, a recepção do dia e a "Minha agenda" sobre os serviços da recepção: só tradução.</summary>
public sealed class AgendaSobreOMotor(IServicoDaAgenda agenda, IServicoDoAtendimento atendimento, IConsultasDaRecepcao consultas) : IAgendaNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["duracao"] = "Duracao", ["turnos"] = "Turnos", ["procedimento"] = "Procedimento", ["usuario"] = "Usuario", ["profissional"] = "Profissional",
        ["de"] = "De", ["ate"] = "Ate", ["horaAte"] = "HoraAte", ["motivo"] = "Motivo", ["paciente"] = "Paciente", ["data"] = "Data",
        ["inicio"] = "Inicio", ["tipo"] = "Tipo", ["convenio"] = "Convenio", ["observacao"] = "Observacao", ["telefone"] = "Telefone",
        ["numero"] = "Carteirinha", ["prioridade"] = "Prioridade", ["endereco"] = "Endereco", ["valor"] = "Valor",
    };

    public Task<IReadOnlyList<ProfissionalNaAgenda>> ProfissionaisAsync(CancellationToken ct = default) => consultas.ProfissionaisAsync(ct);

    public Task<IReadOnlyList<UsuarioParaLigar>> UsuariosAsync(CancellationToken ct = default) => consultas.UsuariosAsync(ct);

    public Task<DiaDaAgenda> DiaAsync(DateOnly data, Guid? profissionalId = null, CancellationToken ct = default) => consultas.DiaAsync(data, profissionalId, ct);

    public Task<SemanaDaAgenda?> SemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default) => consultas.SemanaAsync(profissionalId, inicio, ct);

    public Task<IReadOnlyList<BloqueioNaAgenda>> BloqueiosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) => consultas.BloqueiosAsync(de, ate, ct);

    public Task<IReadOnlyList<TimeOnly>> HorariosLivresAsync(Guid profissionalId, DateOnly data, CancellationToken ct = default) => consultas.HorariosLivresAsync(profissionalId, data, ct);

    public Task<IReadOnlyList<AgendamentoNaTela>> PedemAcaoAsync(CancellationToken ct = default) => consultas.PedemAcaoAsync(ct);

    public Task<IReadOnlyList<AgendamentoNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => consultas.DoPacienteAsync(pacienteId, ct);

    public Task<ListaFiltrada<AgendamentoNaTela>> PedemAcaoAsync(FiltroDaAgenda filtro, CancellationToken ct = default) => consultas.PedemAcaoAsync(filtro, ct);

    public Task<FilaDoDia> FilaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct = default) => consultas.FilaAsync(data, filtro, ct);

    public Task<FilaDoDia> FilaAsync(DateOnly data, CancellationToken ct = default) => consultas.FilaAsync(data, ct);

    public Task<DadosDaChegada?> PrepararChegadaAsync(Guid agendamentoId, CancellationToken ct = default) => consultas.PrepararChegadaAsync(agendamentoId, ct);

    public Task<MinhaAgenda> MinhaAgendaAsync(DateOnly inicio, CancellationToken ct = default) => consultas.MinhaAgendaAsync(inicio, ct);

    public Task<IReadOnlyList<AtendimentoSemGuia>> AtendimentosSemGuiaAsync(CancellationToken ct = default) => consultas.AtendimentosSemGuiaAsync(ct);

    public Task<AvisosDaRecepcao> AvisosAsync(CancellationToken ct = default) => consultas.AvisosAsync(ct);

    public async Task<ResultadoDaAcao> DefinirGradeAsync(DadosDaGrade dados, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await agenda.DefinirGradeAsync(dados, ct), "Grade salva. O que já estava marcado continua como está.", Campos);

    public async Task<ResultadoDaAcao> CadastrarProfissionalComUsuarioAsync(CDML.Aplicacao.Faturamento.DadosDoProfissional dados, Guid usuarioId, CancellationToken ct = default)
    {
        var r = await agenda.CadastrarProfissionalComUsuarioAsync(dados, usuarioId, ct);
        return DaRecepcao.Traduzir(r, "Profissional cadastrado e ligado ao usuário.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> LigarUsuarioAsync(Guid profissionalId, Guid? usuarioId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await agenda.LigarUsuarioAsync(profissionalId, usuarioId, ct),
            usuarioId is null ? "Profissional sem usuário do sistema." : "Usuário ligado ao profissional: ele vê a própria agenda e assina como ele.", Campos);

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
        // A frase concorda com o tipo: "consulta marcada", "retorno marcado", "exame marcado" (a coleta é exame).
        var feito = $"{Agendamento.Rotulo(dados.Tipo)} {(dados.Tipo is TipoDeAgendamento.Consulta or TipoDeAgendamento.Sessao ? "marcada" : "marcado")} para {dados.Data:dd/MM} às {dados.Inicio:HH\\:mm}{(r.Valor?.Encaixe == true ? " (encaixe)" : string.Empty)}.";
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

    public async Task<ResultadoDaAcao> DesfazerChegadaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await atendimento.DesfazerChegadaAsync(agendamentoId, ct), "Chegada desfeita.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> IniciarAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await atendimento.IniciarAtendimentoAsync(agendamentoId, ct), "Em atendimento.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> MarcarAtendidoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await atendimento.MarcarAtendidoAsync(agendamentoId, ct);
        return DaRecepcao.Traduzir(r, DaGuia("Atendido.", r.Valor), Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> RegistrarFaltaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await atendimento.RegistrarFaltaAsync(agendamentoId, ct), "Falta registrada.", Campos, agendamentoId);

    public async Task<ResultadoDaAcao> DesfazerFaltaAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await atendimento.DesfazerFaltaAsync(agendamentoId, ct);
        return DaRecepcao.Traduzir(r, Telas.Recepcao.FaltaDesfeitaNaTela.Mensagem(r.Sucesso ? r.Valor : null), Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> DesfazerAtendidoNoDiaAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await atendimento.DesfazerAtendidoNoDiaAsync(agendamentoId, ct);
        return DaRecepcao.Traduzir(r, r.Sucesso ? r.Valor ?? "Atendido desfeito." : string.Empty, Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> ReativarNoDiaAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await atendimento.ReativarNoDiaAsync(agendamentoId, ct);
        return DaRecepcao.Traduzir(r, r.Sucesso ? r.Valor ?? "Horário reativado." : string.Empty, Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> CorrigirAsync(CorrecaoDoGerente correcao, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(correcao);
        var r = await atendimento.CorrigirAsync(correcao, ct);
        return DaRecepcao.Traduzir(r, r.Sucesso ? r.Valor ?? "Corrigido." : string.Empty, Campos, correcao.AgendamentoId);
    }

    public async Task<PreviaDaFormaNaTela> PreverTrocaDeFormaAsync(Guid agendamentoId, Guid? convenioId, decimal? valorInformado = null, CancellationToken ct = default)
    {
        var r = await atendimento.PreverTrocaDeFormaAsync(agendamentoId, convenioId, valorInformado, ct);
        return r.Sucesso ? new PreviaDaFormaNaTela(r.Valor, null) : new PreviaDaFormaNaTela(null, r.Mensagem ?? "Esta troca não pode ser feita agora.");
    }

    public async Task<ResultadoDaAcao> TrocarFormaAsync(Guid agendamentoId, Guid? convenioId, string? motivo, decimal? valorInformado = null, CancellationToken ct = default)
    {
        var r = await atendimento.TrocarFormaAsync(agendamentoId, convenioId, motivo, valorInformado, ct);
        return DaRecepcao.Traduzir(r, r.Sucesso ? r.Valor?.Feito ?? "Forma trocada." : string.Empty, Campos, agendamentoId);
    }

    public async Task<ResultadoDaAcao> CorrigirDiaAsync(Guid profissionalId, DateOnly dia, string? motivo, CancellationToken ct = default)
    {
        var r = await atendimento.CorrigirDiaAsync(profissionalId, dia, motivo, ct);
        return DaRecepcao.Traduzir(r, r.Sucesso && r.Valor is { } d ? Telas.Recepcao.CorrecoesNaTela.DoDia(d) : string.Empty, Campos);
    }

    public async Task<DeclaracaoNaTela> EmitirDeclaracaoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await atendimento.EmitirDeclaracaoAsync(agendamentoId, ct);
        return new(DaRecepcao.Traduzir(r, "Declaração emitida.", Campos, agendamentoId), r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> CriarGuiaPendenteAsync(Guid agendamentoId, string? codigoDoProcedimento = null, CancellationToken ct = default)
    {
        var r = await atendimento.CriarGuiaPendenteAsync(agendamentoId, codigoDoProcedimento, ct);
        return DaRecepcao.Traduzir(r, DaGuia("Pronto.", r.Valor), CamposDaGuia, agendamentoId);
    }

    /// <summary>v107: o código do procedimento que o faturamento completa em Convênios › Sem guia (campo #sg-codigo).</summary>
    private static readonly IReadOnlyDictionary<string, string> CamposDaGuia = new Dictionary<string, string> { ["procedimento"] = "Procedimento" };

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
        if (r.Erros.Count > 1)
        {
            // Todos os campos de uma vez (B8 da v13); o campo que a tela não tem vira frase no aviso, como no caso de um só.
            var erros = new Dictionary<string, string>();
            var soltas = new List<string>();
            foreach (var e in r.Erros)
            {
                if (campos.TryGetValue(e.Campo, out var naTela)) erros.TryAdd(naTela, e.Frase);
                else soltas.Add(e.Frase);
            }

            // Sem o número: a tela também marca o que ela mesma confere (ex.: data não reconhecida), e a conta do serviço não
            // batia com o que a pessoa vê ("Corrija os 3 campos" com 4 marcados, B8/B9 da v13).
            var cabeca = erros.Count switch
            {
                0 => "Nada foi gravado.",
                1 => "Nada foi gravado. Corrija o campo marcado.",
                _ => "Nada foi gravado. Corrija os campos marcados.",
            };
            return ResultadoDaAcao.Recusado(soltas.Count == 0 ? cabeca : $"{cabeca} {string.Join(" ", soltas)}", erros);
        }

        return r.Campo is null || !campos.ContainsKey(r.Campo)
            ? ResultadoDaAcao.Recusado(r.Mensagem ?? "Nada foi gravado.")
            : Traducao.Acao(r, feito, campos);
    }
}
