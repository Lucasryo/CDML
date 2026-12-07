using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>O particular já atendido que não tem conta a receber nem pagamento. <paramref name="Valor"/> nulo: sem preço na tabela.</summary>
public sealed record AtendidoSemConta(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Paciente, string Profissional, string Atendimento, decimal? Valor);

/// <summary>
/// v114 (dono, 05/12/2026; uso real: atendidos particulares sem conta e sem recibo): a lista deles em Contas a receber e o
/// lançamento. A causa fica fechada na conclusão do atendimento (<see cref="ContaDoAgendamento.LancarSeFaltarSemSalvarAsync"/>
/// antes de marcar atendido); aqui ficam os que já passaram e os que não tinham preço, categoria ou mês aberto na hora.
/// </summary>
public interface IAtendidosSemConta
{
    Task<IReadOnlyList<AtendidoSemConta>> ListarAsync(CancellationToken ct = default);

    /// <param name="valorCombinado">Só quando a tabela não tem preço; com preço na tabela, é ignorado.</param>
    Task<Resultado> LancarAsync(Guid agendamentoId, decimal? valorCombinado = null, CancellationToken ct = default);
}

public sealed class ServicoDosAtendidosSemConta(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IAtendidosSemConta
{
    /// <summary>Quanto tempo para trás a lista olha.</summary>
    public const int Dias = 90;

    /// <summary>O histórico importado fica de fora: ele entra atendido sem chegada registrada.</summary>
    private IQueryable<Agendamento> Pendentes()
    {
        var de = Hoje.AddDays(-Dias);
        return Dados.Ler<Agendamento>().Where(a => a.ConvenioId == null && a.Situacao == SituacaoDoAgendamento.Atendido && a.ChegouEm != null && a.Data >= de
            && !Dados.Ler<RecebimentoNoBalcao>().Any(r => r.AgendamentoId == a.Id && r.EstornadoEm == null)
            && !Dados.Ler<ConsumoDePacote>().Any(c => c.AgendamentoId == a.Id && c.DevolvidoEm == null));
    }

    /// <summary>A conta cancelada à mão guarda a chave do atendimento: quem cancelou decidiu, e ela não volta para a lista.</summary>
    private async Task<List<Agendamento>> SemContaAsync(IQueryable<Agendamento> consulta, CancellationToken ct)
    {
        var atendidos = await Dados.ListarAsync(consulta, ct).ConfigureAwait(false);
        var chaves = atendidos.Select(a => ServicoDoBalcao.ChaveDoAtendimento(a.Id)).ToList();
        if (chaves.Count == 0) return atendidos.ToList();
        var comConta = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem))
            .Select(t => t.ChaveDeOrigem!), ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        return atendidos.Where(a => !comConta.Contains(ServicoDoBalcao.ChaveDoAtendimento(a.Id))).ToList();
    }

    public async Task<IReadOnlyList<AtendidoSemConta>> ListarAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        var lista = new List<AtendidoSemConta>();
        var atendidos = await SemContaAsync(Pendentes(), ct).ConfigureAwait(false);
        if (atendidos.Count == 0) return lista;   // v117: o "Precisa de você" lê esta lista a cada moldura; vazia, nada mais vai ao banco
        // Os nomes de uma vez (antes, duas consultas por linha: o paciente e o profissional).
        var pacientesIds = atendidos.Select(a => a.PacienteId).Distinct().ToList();
        var profissionaisIds = atendidos.Select(a => a.ProfissionalId).Distinct().ToList();
        var pacientes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => pacientesIds.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Id, c => c.Nome);
        var profissionais = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => profissionaisIds.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.Nome);
        // A tabela e os procedimentos também de uma vez (DX 11; antes, duas consultas por linha). A escolha do preço é a mesma do
        // atendimento sozinho (ContaDoAgendamento.PrecoNaLista).
        var tipos = atendidos.Select(a => a.Tipo).Distinct().ToList();
        var precos = tipos.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => tipos.Contains(p.Tipo)), ct).ConfigureAwait(false);
        var ids = atendidos.Select(a => a.Id).ToList();
        var procedimentos = (ids.Count == 0 ? [] : await Dados.ListarAsync(ContaDoAgendamento.ProcedimentosQueSomam(Dados).Where(p => ids.Contains(p.AgendamentoId)), ct)
            .ConfigureAwait(false)).ToLookup(p => p.AgendamentoId);
        foreach (var a in atendidos.OrderBy(a => a.Data).ThenBy(a => a.Inicio))
        {
            var preco = ContaDoAgendamento.PrecoNaLista(precos, a);
            var valor = Dominio.Consultorio.RegrasDosProcedimentos.ValorNoBalcao(preco?.Valor, procedimentos[a.Id]);
            if (valor == 0m) continue; // preço zero na tabela: não há o que cobrar
            lista.Add(new AtendidoSemConta(a.Id, a.Data, a.Inicio, pacientes.GetValueOrDefault(a.PacienteId) ?? "Paciente",
                profissionais.GetValueOrDefault(a.ProfissionalId) ?? ContaDoAgendamento.ProfissionalSemNome, preco?.Descricao ?? Agendamento.Rotulo(a.Tipo), valor));
        }

        return lista;
    }

    public Task<Resultado> LancarAsync(Guid agendamentoId, decimal? valorCombinado = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var a = (await SemContaAsync(Pendentes().Where(a => a.Id == agendamentoId), ct).ConfigureAwait(false)).FirstOrDefault()
                ?? throw new RegraVioladaException("Este atendimento já tem conta ou pagamento: recarregue a tela.", "atendimento");
            var preco = await ContaDoAgendamento.PrecoAsync(Dados, a, ct).ConfigureAwait(false);
            var daTabela = await ContaDoAgendamento.ValorDaTabelaAsync(Dados, a, preco, ct).ConfigureAwait(false);
            if (daTabela is not > 0m && valorCombinado is not > 0m)
            {
                throw new RegraVioladaException($"{await ContaDoAgendamento.TabelaDoAtendimentoAsync(Dados, a, ct).ConfigureAwait(false)} não tem preço para este atendimento: informe o valor combinado.", "Valor");
            }

            _ = await ContaDoAgendamento.LancarPrevistaSemSalvarAsync(Dados, a, Autor, Agora, Trilha, ct, "para o atendido sem conta", daTabela is > 0m ? null : valorCombinado,
                    "Atendido sem conta a receber").ConfigureAwait(false)
                ?? throw new RegraVioladaException("A conta não entrou: confira se o mês do atendimento está aberto, se o cadastro do paciente está ativo e se a categoria do balcão está definida.", "atendimento");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
