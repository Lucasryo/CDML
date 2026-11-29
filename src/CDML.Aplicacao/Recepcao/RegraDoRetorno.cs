using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>O retorno sai grátis: a consulta que dá o direito e o último dia dele.</summary>
public sealed record RetornoGratis(Guid ConsultaId, DateOnly ConsultaEm, DateOnly Ate, int Dias);

/// <summary>
/// v93 (dono, "Serviços e preços"): o retorno é uma regra da consulta da especialidade, "grátis em até X dias" (padrão 30; 0 = cobrado
/// pela tabela). A regra mora AQUI, num lugar só: o Agendar (o preço do resumo), a conta prevista da marcação e o balcão da chegada
/// leem dela, por <see cref="ContaDoAgendamento"/>. O X é da especialidade (<see cref="EspecialidadeDaClinica.RetornoGratisEmDias"/>,
/// gravado na tela Serviços e preços); especialidade sem cadastro usa o padrão.
/// </summary>
public static class RegraDoRetorno
{
    /// <summary>
    /// O retorno de <paramref name="pacienteId"/> em <paramref name="data"/> sai grátis? Sim quando o paciente tem consulta da mesma
    /// especialidade (não cancelada nem perdida por falta) nos X dias antes do retorno, a partir do dia seguinte (como o direito de
    /// retorno, <see cref="RetornoDevido.DoDireito"/>; no mesmo dia é outra consulta). Sem especialidade dos dois lados, vale a consulta
    /// com o mesmo profissional. Nulo: o retorno segue o preço da tabela.
    /// </summary>
    public static async Task<RetornoGratis?> GratisAsync(IDadosDoFinanceiro dados, Guid pacienteId, Guid profissionalId, string? especialidade, DateOnly data,
        Guid? ignorarAgendamentoId = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var dias = await DiasAsync(dados, especialidade, ct).ConfigureAwait(false);
        if (dias <= 0) return null;
        var desde = data.AddDays(-dias);
        var consultas = await dados.ListarAsync(dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Tipo == TipoDeAgendamento.Consulta
            && a.Data >= desde && a.Data < data && a.Situacao != SituacaoDoAgendamento.Cancelado && a.Situacao != SituacaoDoAgendamento.Faltou
            && (ignorarAgendamentoId == null || a.Id != ignorarAgendamentoId)), ct).ConfigureAwait(false);
        if (consultas.Count == 0) return null;
        var tipos = await EspecialidadesDosTiposAsync(dados, consultas.Select(c => c.TipoDeAtendimentoId), ct).ConfigureAwait(false);
        var profissionais = await EspecialidadesDosProfissionaisAsync(dados, consultas.Select(c => c.ProfissionalId), ct).ConfigureAwait(false);
        var achada = consultas
            .Where(c => Mesma(especialidade, profissionalId, Especialidade(c, tipos, profissionais), c.ProfissionalId))
            .OrderByDescending(c => c.Data).FirstOrDefault();
        return achada is null ? null : new RetornoGratis(achada.Id, achada.Data, achada.Data.AddDays(dias), dias);
    }

    /// <summary>O retorno do agendamento sai grátis? (Só o retorno; a consulta, o exame e a sessão seguem a tabela.)</summary>
    public static async Task<RetornoGratis?> DoAgendamentoAsync(IDadosDoFinanceiro dados, Agendamento a, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        if (a.Tipo != TipoDeAgendamento.Retorno) return null;
        var especialidade = await EspecialidadeDoAtendimentoAsync(dados, a.ProfissionalId, a.TipoDeAtendimentoId, ct).ConfigureAwait(false);
        return await GratisAsync(dados, a.PacienteId, a.ProfissionalId, especialidade, a.Data, a.Id, ct).ConfigureAwait(false);
    }

    /// <summary>Os dias do retorno grátis da especialidade (o padrão quando ela não tem cadastro).</summary>
    public static async Task<int> DiasAsync(IDadosDoFinanceiro dados, string? especialidade, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (EspecialidadeDaClinica.Limpar(especialidade) is not { } nome) return EspecialidadeDaClinica.RetornoGratisPadrao;
        var cadastro = await dados.ListarAsync(dados.Ler<EspecialidadeDaClinica>(), ct).ConfigureAwait(false);
        return cadastro.FirstOrDefault(e => EspecialidadeDaClinica.MesmoNome(e.Nome, nome))?.RetornoGratisEmDias ?? EspecialidadeDaClinica.RetornoGratisPadrao;
    }

    /// <summary>
    /// A especialidade do atendimento, pelo catálogo: a do serviço escolhido (o tipo de atendimento, "Consulta de Cardiologia") e, sem
    /// ela, a do profissional. É a mesma que o preço usa (<see cref="ContaDoAgendamento.PrecoDoAgendamentoAsync"/>).
    /// </summary>
    public static async Task<string?> EspecialidadeDoAtendimentoAsync(IDadosDoFinanceiro dados, Guid profissionalId, Guid? tipoDeAtendimentoId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (tipoDeAtendimentoId is { } tipo
            && await dados.PrimeiroAsync(dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipo).Select(t => t.Especialidade), ct).ConfigureAwait(false) is { Length: > 0 } doTipo)
        {
            return doTipo;
        }

        return await ContaDoAgendamento.EspecialidadeAsync(dados, profissionalId, ct).ConfigureAwait(false);
    }

    private static bool Mesma(string? especialidade, Guid profissionalId, string? daConsulta, Guid profissionalDaConsulta) =>
        EspecialidadeDaClinica.Limpar(especialidade) is null || EspecialidadeDaClinica.Limpar(daConsulta) is null
            ? profissionalDaConsulta == profissionalId
            : EspecialidadeDaClinica.MesmoNome(especialidade, daConsulta);

    private static string? Especialidade(Agendamento c, Dictionary<Guid, string?> tipos, Dictionary<Guid, string?> profissionais) =>
        (c.TipoDeAtendimentoId is { } t ? tipos.GetValueOrDefault(t) : null) is { Length: > 0 } doTipo ? doTipo : profissionais.GetValueOrDefault(c.ProfissionalId);

    private static async Task<Dictionary<Guid, string?>> EspecialidadesDosTiposAsync(IDadosDoFinanceiro dados, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var lista = ids.OfType<Guid>().Distinct().ToList();
        if (lista.Count == 0) return [];
        var tipos = await dados.ListarAsync(dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => lista.Contains(t.Id)).Select(t => new { t.Id, t.Especialidade }), ct).ConfigureAwait(false);
        return tipos.ToDictionary(t => t.Id, t => t.Especialidade);
    }

    private static async Task<Dictionary<Guid, string?>> EspecialidadesDosProfissionaisAsync(IDadosDoFinanceiro dados, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        var ps = await dados.ListarAsync(dados.Ler<ProfissionalDaClinica>().Where(p => lista.Contains(p.Id)).Select(p => new { p.Id, p.Especialidade }), ct).ConfigureAwait(false);
        return ps.ToDictionary(p => p.Id, p => p.Especialidade);
    }
}

/// <summary>
/// v93: o "Novo serviço" do tipo Consulta, na tela Serviços e preços, tem como nome a especialidade. Escolhida da lista ou digitada
/// nova, ela passa a existir no cadastro de especialidades (o mesmo que o profissional, o Agendar e os filtros usam).
/// </summary>
public static class CatalogoDeEspecialidades
{
    /// <summary>
    /// A especialidade pelo nome (sem diferença de maiúscula nem de espaço): a que existe (reativada se estava desativada) ou uma nova,
    /// no fim da lista. Só ADICIONA, não salva: quem chama grava no mesmo salvamento do serviço (tudo ou nada) e audita.
    /// </summary>
    public static async Task<EspecialidadeDaClinica> GarantirAsync(IDadosDoFinanceiro dados, string? nome, Autor autor, DateTimeOffset agora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        var limpo = EspecialidadeDaClinica.Limpar(nome);
        var todas = await dados.ListarAsync(dados.Consultar<EspecialidadeDaClinica>(), ct).ConfigureAwait(false);
        if (limpo is not null && todas.FirstOrDefault(e => EspecialidadeDaClinica.MesmoNome(e.Nome, limpo)) is { } existente)
        {
            if (!existente.Ativa) existente.Reativar(autor, agora);
            return existente;
        }

        var ordem = Math.Min(EspecialidadeDaClinica.OrdemMaxima, todas.Count == 0 ? 0 : todas.Max(e => e.Ordem) + 1);
        var nova = EspecialidadeDaClinica.Criar(limpo, null, ordem, autor, agora); // nome vazio ou longo: recusa no campo "nome"
        dados.Adicionar(nova);
        return nova;
    }
}
