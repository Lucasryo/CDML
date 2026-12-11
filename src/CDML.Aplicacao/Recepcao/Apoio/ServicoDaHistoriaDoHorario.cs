using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recepcao.Apoio;

/// <summary>Um passo da história do horário: quando, quem e o que aconteceu, em frase. <paramref name="Motivo"/>: só quando a ação o mostra.</summary>
public sealed record PassoDaHistoria(DateTimeOffset Quando, string Quem, string Frase, string? Motivo, bool Dinheiro, string Acao);

/// <summary>A história de um agendamento, lida da trilha de auditoria. Só leitura.</summary>
public interface IServicoDaHistoriaDoHorario
{
    /// <summary>
    /// Do mais recente ao mais antigo, até <see cref="ServicoDaHistoriaDoHorario.Maximo"/> passos. Vazio para quem não vê a recepção,
    /// com o recurso desligado ou sem trilha. Os passos de dinheiro (conta, recebimento) só vêm para quem vê o financeiro.
    /// </summary>
    Task<IReadOnlyList<PassoDaHistoria>> LerAsync(Guid agendamentoId, CancellationToken ct = default);
}

/// <inheritdoc cref="IServicoDaHistoriaDoHorario"/>
public sealed class ServicoDaHistoriaDoHorario(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDaHistoriaDoHorario
{
    public const int Maximo = 100;

    public async Task<IReadOnlyList<PassoDaHistoria>> LerAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver)) return [];
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDaRecepcaoAgora.HistoriaDoHorario, ct).ConfigureAwait(false)) return [];

        var veDinheiro = Usuario.Pode(PermissoesDoFinanceiro.Ver);
        // M2 (v118, "errei, e agora?"): quem recebe no balcão vê, na história, o recebimento que ele mesmo faz (e o estorno), com o valor e a
        // forma; as contas (lançada, ajustada, cancelada) continuam só para quem vê o financeiro.
        var veRecebimento = veDinheiro || Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao);
        var doHorario = nameof(Agendamento);
        var doRecebimento = nameof(RecebimentoNoBalcao);
        var trilha = Dados.Ler<RegistroDeAuditoria>();
        IQueryable<RegistroDeAuditoria> consulta;
        if (veDinheiro)
        {
            // O dinheiro do horário fica em outros registros: os recebimentos do balcão e as contas do atendimento e do extra.
            var recebimentos = await RecebimentosAsync(agendamentoId, ct).ConfigureAwait(false);
            string[] chaves = [ServicoDoBalcao.ChaveDoAtendimento(agendamentoId), ServicoDoBalcao.ChaveDoExtra(agendamentoId)];
            var contas = await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem)).Select(t => (Guid?)t.Id), ct).ConfigureAwait(false);
            var daConta = nameof(Titulo);
            consulta = trilha.Where(r => (r.Entidade == doHorario && r.EntidadeId == agendamentoId)
                || (r.Entidade == doRecebimento && recebimentos.Contains(r.EntidadeId))
                || (r.Entidade == daConta && contas.Contains(r.EntidadeId)));
        }
        else if (veRecebimento)
        {
            var recebimentos = await RecebimentosAsync(agendamentoId, ct).ConfigureAwait(false);
            consulta = trilha.Where(r => (r.Entidade == doHorario && r.EntidadeId == agendamentoId) || (r.Entidade == doRecebimento && recebimentos.Contains(r.EntidadeId)));
        }
        else
        {
            consulta = trilha.Where(r => r.Entidade == doHorario && r.EntidadeId == agendamentoId);
        }

        // As linhas de sistema (o andamento da entrega do WhatsApp, o consumo de estoque) ficam de fora já na consulta.
        var deSistema = FrasesDaHistoria.AcoesDeSistema;
        consulta = consulta.Where(r => !r.Acao.StartsWith(FrasesDaHistoria.PrefixoDeSistema) && !deSistema.Contains(r.Acao));
        var linhas = await Dados.ListarAsync(consulta.OrderByDescending(r => r.Momento).ThenByDescending(r => r.Id).Take(Maximo), ct).ConfigureAwait(false);
        var passos = new List<PassoDaHistoria>(linhas.Count);
        foreach (var l in linhas)
        {
            var doBalcao = l.Entidade == doRecebimento;
            var frase = FrasesDaHistoria.Traduzir(l.Acao, l.Resumo, veDinheiro || doBalcao);
            // A conta que nasce gravada no próprio horário (o ajuste de valor antes de a conta existir) também é dinheiro.
            if (frase.Dinheiro && !veDinheiro && !doBalcao) continue;
            passos.Add(new PassoDaHistoria(l.Momento, l.UsuarioNome, frase.Texto, FrasesDaHistoria.MostraOMotivo(l.Acao) ? l.Motivo : null, frase.Dinheiro, l.Acao));
        }

        return passos;
    }

    private Task<List<Guid?>> RecebimentosAsync(Guid agendamentoId, CancellationToken ct) =>
        Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == agendamentoId).Select(r => (Guid?)r.Id), ct);
}
