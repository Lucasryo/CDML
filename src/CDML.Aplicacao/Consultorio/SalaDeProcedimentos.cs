using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>A permissão da sala de procedimentos: registrar o que foi feito (assinado com o registro no conselho).</summary>
public static class PermissoesDaSala
{
    [Permissao("Sala de procedimentos", "registrar", PerfisDePartida = PerfilDePartida.Enfermagem | PerfilDePartida.Profissional,
        Descricao = "Ver os procedimentos marcados hoje pelos profissionais e registrar o que foi feito na sala (ou por que não foi), assinado com o registro no conselho.")]
    public const string Registrar = "SalaDeProcedimentos.Registrar";
}

/// <summary>Um procedimento na fila da sala. <paramref name="Desfecho"/> nulo: ainda por fazer.</summary>
public sealed record ProcedimentoNaSala(
    Guid ProcedimentoId,
    Guid AgendamentoId,
    string Paciente,
    int? Idade,
    string Procedimento,
    int Quantidade,
    string Profissional,
    DateTimeOffset MarcadoEm,
    int EsperaEmMinutos,
    ClassificacaoDeRisco? Risco,
    IReadOnlyList<string> Alergias,
    DesfechoNaSala? Desfecho,
    string? Observacao,
    string? RegistradaPor,
    string? RegistroNoConselho,
    DateTimeOffset? RegistradaEm);

/// <summary>A sala de hoje: o que falta fazer primeiro (pelo risco da triagem e pela hora em que foi marcado), depois o que já saiu.</summary>
/// <param name="Assinante">Quem está registrando, como vai no registro ("Enf. Nome · COREN-SP 123"); nulo sem profissional ligado.</param>
/// <param name="SemConselho">O profissional ligado não tem o número no conselho: "feito na sala" vai ser recusado.</param>
public sealed record FilaDaSala(DateOnly Hoje, IReadOnlyList<ProcedimentoNaSala> Itens, string? Assinante = null, bool SemConselho = false)
{
    public int PorFazer => Itens.Count(i => i.Desfecho is null);

    public int Feitos => Itens.Count(i => i.Desfecho == DesfechoNaSala.Feito);

    public int NaoRealizados => Itens.Count(i => i.Desfecho == DesfechoNaSala.NaoRealizado);
}

public interface IServicoDaSala
{
    Task<FilaDaSala> FilaAsync(CancellationToken ct = default);

    /// <summary>Registra o desfecho. Campos: Desfecho, Observacao, Conselho. Um por procedimento.</summary>
    Task<Resultado> RegistrarAsync(Guid procedimentoId, DesfechoNaSala desfecho, string? observacao, CancellationToken ct = default);
}

/// <inheritdoc cref="IServicoDaSala"/>
public sealed class ServicoDaSala(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDaSala
{
    public Task<Resultado> RegistrarAsync(Guid procedimentoId, DesfechoNaSala desfecho, string? observacao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaSala.Registrar, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var prof = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == eu.Id), "Cadastro de profissional não encontrado.", null, ct).ConfigureAwait(false);
            var p = await ObterAsync(Dados.Ler<ProcedimentoNoAtendimento>().Where(x => x.Id == procedimentoId), "Procedimento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<ExecucaoNaSala>().Where(x => x.ProcedimentoId == procedimentoId), ct).ConfigureAwait(false))
            {
                throw new Dominio.Financeiro.RegraVioladaException("Este procedimento já foi registrado na sala.", "desfecho");
            }

            var e = ExecucaoNaSala.Registrar(p, desfecho, observacao, RegrasDaTriagem.Registro(prof.Conselho, prof.NumeroNoConselho, prof.UfDoConselho), AutorClinico, Agora);
            Dados.Adicionar(e);

            // A trilha diz o que aconteceu e com qual procedimento; o detalhe clínico (via, local, motivo) fica no registro.
            Auditar("sala.registrado", nameof(Agendamento), p.AgendamentoId, $"Sala de procedimentos: {p.Descricao} · {ExecucaoNaSala.Rotulo(e.Desfecho)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<FilaDaSala> FilaAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaSala.Registrar);
        var hoje = Hoje;
        var linhas = await Dados.ListarAsync(
            from p in Dados.Ler<ProcedimentoNoAtendimento>().Where(p => p.Ativo)
            join a in Dados.Ler<Agendamento>().Where(a => a.Data == hoje) on p.AgendamentoId equals a.Id
            join c in Dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            join f in Dados.Ler<Paciente>() on a.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            join pr in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals pr.Id
            join t in Dados.Ler<TriagemDoAtendimento>() on a.Id equals t.AgendamentoId into ts
            from t in ts.DefaultIfEmpty()
            join e in Dados.Ler<ExecucaoNaSala>() on p.Id equals e.ProcedimentoId into es
            from e in es.DefaultIfEmpty()
            select new
            {
                P = p, a.PacienteId, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, Nascimento = f == null ? null : f.DataDeNascimento, Profissional = pr.Nome,
                Risco = t == null ? (ClassificacaoDeRisco?)null : t.Classificacao, E = e,
            }, ct).ConfigureAwait(false);
        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        var registro = eu is { } e1
            ? await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == e1.Id)
                .Select(p => new { p.Conselho, p.NumeroNoConselho, p.UfDoConselho }), ct).ConfigureAwait(false)
            : null;
        var conselho = registro is null ? string.Empty : RegrasDaTriagem.Registro(registro.Conselho, registro.NumeroNoConselho, registro.UfDoConselho);
        var assinante = eu is { } e2 ? (conselho.Length > 0 ? $"{e2.Nome} · {conselho}" : e2.Nome) : null;
        var semConselho = eu is not null && conselho.Length == 0;
        if (linhas.Count == 0)
        {
            return new FilaDaSala(hoje, [], assinante, semConselho);
        }

        // As alergias ativas vão junto: quem aplica medicação precisa ver antes (a lista é do prontuário; a sala tem a permissão).
        var pacientes = linhas.Select(l => l.PacienteId).Distinct().ToList();
        var alergias = (await Dados.ListarAsync(Dados.Ler<ProblemaDoPaciente>()
                .Where(x => pacientes.Contains(x.PacienteId) && x.Tipo == TipoDeProblema.Alergia && x.Situacao == SituacaoDoProblema.Ativo)
                .Select(x => new { x.PacienteId, x.Descricao }), ct).ConfigureAwait(false))
            .ToLookup(x => x.PacienteId, x => x.Descricao);
        var agora = Agora;
        var itens = linhas.Select(l => new ProcedimentoNaSala(l.P.Id, l.P.AgendamentoId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial),
                l.Nascimento is { } n ? Paciente.Idade(n, hoje) : null, l.P.Descricao, l.P.Quantidade, l.Profissional, l.P.MarcadoEm,
                Math.Max(0, (int)((l.E?.RegistradaEm ?? agora) - l.P.MarcadoEm).TotalMinutes), l.Risco, alergias[l.PacienteId].ToList(),
                l.E?.Desfecho, l.E?.Observacao, l.E?.RegistradaPorNome, l.E?.RegistroNoConselho, l.E?.RegistradaEm))
            .OrderBy(i => i.Desfecho is null ? 0 : 1)
            .ThenBy(i => i.Risco ?? ClassificacaoDeRisco.NaoUrgente)
            .ThenBy(i => i.MarcadoEm)
            .ToList();
        return new FilaDaSala(hoje, itens, assinante, semConselho);
    }
}
