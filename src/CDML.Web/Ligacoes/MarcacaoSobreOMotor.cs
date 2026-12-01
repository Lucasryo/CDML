using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A agenda de verdade sobre os serviços da recepção: só tradução (o nome do campo do motor vira o da tela).</summary>
public sealed class MarcacaoSobreOMotor(IServicoDaMarcacao servico, IConsultasDaAgenda consultas) : IMarcacaoNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["nome"] = "Nome", ["natureza"] = "Natureza", ["duracao"] = "Duracao", ["especialidade"] = "Especialidade", ["procedimento"] = "Procedimento",
        ["preparo"] = "Preparo", ["meio"] = "Meio", ["resultado"] = "Resultado", ["observacao"] = "Observacao", ["paciente"] = "Paciente",
        ["profissional"] = "Profissional", ["dias"] = "Dias", ["frequencia"] = "Frequencia", ["quantidade"] = "Quantidade", ["tipo"] = "Tipo",
        ["local"] = "Local", ["convenios"] = "Convenios", ["periodos"] = "Periodos", ["convenio"] = "Convenio", ["prioridade"] = "Prioridade", ["motivo"] = "Motivo", ["inicio"] = "Inicio", ["data"] = "Data",
    };

    public Task<GradeDaAgenda> GradeDoDiaAsync(DateOnly data, Guid? profissionalId = null, string? especialidade = null, CancellationToken ct = default) =>
        consultas.GradeDoDiaAsync(data, profissionalId, especialidade, ct);

    public Task<GradeDaAgenda?> GradeDaSemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default) => consultas.GradeDaSemanaAsync(profissionalId, inicio, ct);

    public Task<GradeDaAgenda> GradeDoDiaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct = default) => consultas.GradeDoDiaAsync(data, filtro, ct);

    public Task<GradeDaAgenda?> GradeDaSemanaAsync(Guid profissionalId, DateOnly inicio, FiltroDaAgenda filtro, CancellationToken ct = default) =>
        consultas.GradeDaSemanaAsync(profissionalId, inicio, filtro, ct);

    public Task<FolhaDaAgenda?> FolhaDaAgendaAsync(PedidoDaFolhaDaAgenda pedido, CancellationToken ct = default) => consultas.FolhaDaAgendaAsync(pedido, ct);

    public Task<ListaFiltrada<EsperaNaTela>> ListaDeEsperaAsync(FiltroDaEspera filtro, CancellationToken ct = default) => consultas.ListaDeEsperaAsync(filtro, ct);

    public Task<decimal?> PrecoPrevistoAsync(Guid profissionalId, TipoDeAgendamento tipo, Guid? tipoDeAtendimentoId, DateOnly data, CancellationToken ct = default) =>
        consultas.PrecoPrevistoAsync(profissionalId, tipo, tipoDeAtendimentoId, data, ct);

    public Task<decimal?> PrecoPrevistoAsync(Guid profissionalId, TipoDeAgendamento tipo, Guid? tipoDeAtendimentoId, DateOnly data, Guid? convenioId, CancellationToken ct = default) =>
        consultas.PrecoPrevistoAsync(profissionalId, tipo, tipoDeAtendimentoId, data, convenioId, ct);

    public Task<LivresParaMarcar> LivresDoDiaAsync(Guid profissionalId, DateOnly data, Guid? tipoDeAtendimentoId = null, CancellationToken ct = default) =>
        consultas.LivresDoDiaAsync(profissionalId, data, tipoDeAtendimentoId, ct);

    public Task<ConflitoDeHorario?> ConflitoAsync(Guid profissionalId, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, Guid? ignorarAgendamentoId = null,
        CancellationToken ct = default) =>
        consultas.ConflitoAsync(profissionalId, data, inicio, duracaoEmMinutos, ignorarAgendamentoId, ct);

    public Task<IReadOnlyDictionary<DateOnly, SituacaoDoDiaNaAgenda>> SituacaoDoMesAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) =>
        consultas.SituacaoDoMesAsync(profissionalId, ano, mes, ct);

    public Task<IReadOnlyList<HorarioSugerido>> ProximosHorariosAsync(BuscaDeHorario busca, CancellationToken ct = default) => consultas.ProximosHorariosAsync(busca, ct);

    public Task<IReadOnlyList<TipoDeAtendimentoNaTela>> TiposAsync(bool incluirInativos = false, CancellationToken ct = default) => consultas.TiposAsync(incluirInativos, ct);

    public Task<IReadOnlyList<ContatoNaTela>> ContatosAsync(Guid agendamentoId, CancellationToken ct = default) => consultas.ContatosAsync(agendamentoId, ct);

    public Task<int> FaltasDoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => consultas.FaltasDoPacienteAsync(pacienteId, ct);

    public Task<IReadOnlyList<EsperaNaTela>> ListaDeEsperaAsync(CancellationToken ct = default) => consultas.ListaDeEsperaAsync(ct);

    public Task<QuemCombina> QuemCombinaAsync(VagaPedida vaga, CancellationToken ct = default) => consultas.QuemCombinaAsync(vaga, ct);

    public Task<VagasComEspera> VagasComEsperaAsync(CancellationToken ct = default) => consultas.VagasComEsperaAsync(ct);

    public async Task<ResultadoDaAcao> SalvarTipoAsync(Guid? tipoId, DadosDoTipoDeAtendimento dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((string.IsNullOrWhiteSpace(dados.Nome), "Nome", TipoDeAtendimentoDaAgenda.FraseDoNomeVazio(dados.Natureza)),
                (dados.DuracaoEmMinutos is null, "Duracao", "Informe a duração em minutos (por exemplo, 30).")) is { } falta) return falta;
        if (tipoId is { } id)
        {
            return DaRecepcao.Traduzir(await servico.AlterarTipoAsync(id, dados, ct), $"{dados.Nome!.Trim()} salvo. O que já foi marcado continua com a duração de antes.", Campos, id);
        }

        var r = await servico.CriarTipoAsync(dados, ct);
        return DaRecepcao.Traduzir(r, $"{dados.Nome!.Trim()} incluído nos tipos de atendimento.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> AtivarTipoAsync(Guid tipoId, bool ativo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.AtivarTipoAsync(tipoId, ativo, ct), ativo ? "Tipo reativado." : "Tipo desativado: sai da escolha ao marcar; o que já foi marcado continua.", Campos, tipoId);

    public async Task<ResultadoDaAcao> RegistrarContatoAsync(Guid agendamentoId, MeioDoContato meio, ResultadoDoContato resultado, string? observacao, CancellationToken ct = default)
    {
        var r = await servico.RegistrarContatoAsync(agendamentoId, meio, resultado, observacao, ct);
        var feito = resultado == ResultadoDoContato.Confirmou ? "Contato registrado e presença confirmada." : $"Contato registrado: {ContatoDoAgendamento.Rotulo(resultado).ToLowerInvariant()}.";
        return DaRecepcao.Traduzir(r, feito, Campos, agendamentoId);
    }

    public async Task<RitmoDasSessoes?> RitmoDoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var r = await servico.RitmoDoPacienteAsync(pacienteId, ct);
        return r.Sucesso ? r.Valor : null;
    }

    public async Task<SessoesNaTela> SugerirSessoesAsync(PedidoDeSessoes pedido, CancellationToken ct = default)
    {
        var r = await servico.SugerirSessoesAsync(pedido, ct);
        return new(DaRecepcao.Traduzir(r, string.Empty, Campos), r.Sucesso ? r.Valor! : [], []);
    }

    public async Task<SessoesNaTela> MarcarSessoesAsync(PedidoDeSessoes pedido, CancellationToken ct = default)
    {
        var r = await servico.MarcarSessoesAsync(pedido, null, ct);
        if (!r.Sucesso) return new(DaRecepcao.Traduzir(r, string.Empty, Campos), [], []);
        var s = r.Valor!;
        return new(ResultadoDaAcao.Feito($"{s.Marcadas.Count} {(s.Marcadas.Count == 1 ? "sessão marcada" : "sessões marcadas")}.", s.SerieId), s.Sessoes, s.Marcadas);
    }

    public async Task<SerieNaTela> PreverSerieAsync(DadosDaSerie dados, CancellationToken ct = default)
    {
        var r = await servico.PreverSerieAsync(dados, ct);
        var cabem = r.Sucesso ? r.Valor!.Count(s => s.Cabe) : 0;
        return new(DaRecepcao.Traduzir(r, $"{cabem} de {dados.Quantidade} sessões cabem na agenda.", Campos), r.Sucesso ? r.Valor! : []);
    }

    public async Task<SerieNaTela> MarcarSerieAsync(DadosDaSerie dados, CancellationToken ct = default)
    {
        var r = await servico.MarcarSerieAsync(dados, ct);
        if (!r.Sucesso) return new(DaRecepcao.Traduzir(r, string.Empty, Campos), []);
        var s = r.Valor!;
        var fora = s.Sessoes.Count - s.Marcadas;
        var feito = $"Série marcada: {s.Marcadas} de {s.Sessoes.Count} sessões{(fora > 0 ? $"; {fora} ficaram de fora (veja quais)" : string.Empty)}.";
        if (s.Avisos.Count > 0) feito += $" Atenção: {string.Join(" ", s.Avisos)}";
        return new(ResultadoDaAcao.Feito(feito, s.SerieId), s.Sessoes);
    }

    public async Task<ResultadoDaAcao> CancelarSerieAsync(Guid serieId, string? motivo, CancellationToken ct = default)
    {
        var r = await servico.CancelarSerieAsync(serieId, motivo, ct);
        return DaRecepcao.Traduzir(r, r.Sucesso ? $"Série cancelada: {r.Valor} sessão(ões) por acontecer. O registro fica, com o motivo." : string.Empty, Campos, serieId);
    }

    public async Task<ResultadoDaAcao> IncluirNaEsperaAsync(DadosDaEspera dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((dados.PacienteId == Guid.Empty, "Paciente", "Escolha o paciente (busque pelo nome, CPF ou telefone).")) is { } falta) return falta;
        var r = await servico.IncluirNaEsperaAsync(dados, ct);
        return DaRecepcao.Traduzir(r, "Incluído na lista de espera. Quando abrir uma vaga que combine, a agenda mostra.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> RetirarDaEsperaAsync(Guid esperaId, string? motivo, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.RetirarDaEsperaAsync(esperaId, motivo, ct), "Saiu da lista de espera. O registro fica, com o motivo.", Campos, esperaId);

    public async Task<ResultadoDaAcao> AgendarDaEsperaAsync(Guid esperaId, VagaPedida vaga, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(vaga);
        var r = await servico.AgendarDaEsperaAsync(esperaId, vaga, ct);
        var feito = $"Marcado para {vaga.Data:dd/MM} às {vaga.Inicio:HH\\:mm} e fora da lista de espera.";
        if (r.Valor?.Avisos is { Count: > 0 } avisos) feito += $" Atenção: {string.Join(" ", avisos)}";
        return DaRecepcao.Traduzir(r, feito, Campos, r.Valor?.AgendamentoId);
    }

    public async Task<ResultadoDaAcao> RegistrarRecusaAsync(Guid esperaId, VagaPedida vaga, string? observacao, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.RegistrarRecusaAsync(esperaId, vaga, observacao, ct), "Recusa registrada. Continua na lista de espera.", Campos, esperaId);

    public async Task<ResultadoDaAcao> AvisarVagaAsync(Guid esperaId, VagaPedida vaga, CancellationToken ct = default)
    {
        var r = await servico.AvisarVagaAsync(esperaId, vaga, ct);
        if (!r.Sucesso) return DaRecepcao.Traduzir(r, string.Empty, Campos);
        return r.Valor switch
        {
            RespostaDoAvisoDeVaga.Enviado => ResultadoDaAcao.Feito("Aviso enviado. Ainda não é horário marcado: registre quando o paciente responder.", esperaId),
            // O registro da tentativa foi gravado nos dois casos abaixo (Ok verdadeiro); a frase diz que a mensagem NÃO chegou ou não se sabe.
            RespostaDoAvisoDeVaga.Recusado => ResultadoDaAcao.Feito("O envio recusou o aviso (número ou consentimento): a mensagem não saiu. Ofereça a vaga por telefone.", esperaId),
            _ => ResultadoDaAcao.Feito("Não se sabe se o aviso saiu. Não reenvie agora: confira com o paciente por telefone.", esperaId),
        };
    }
}
