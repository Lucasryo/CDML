using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// ─────────────── Recepção v8, parte A: orçamento do particular, foto, responsável e espera (a senha saiu na rodada v13) ───────────────

public sealed record ItemDoOrcamentoNaTela(string Descricao, int Quantidade, decimal ValorUnitario, decimal Total);

public sealed record OrcamentoNaTela(Guid Id, int Numero, Guid? PacienteId, string Nome, string? Telefone, IReadOnlyList<ItemDoOrcamentoNaTela> Itens,
    decimal Subtotal, decimal Desconto, decimal Total, DateOnly ValidoAte, bool Vencido, SituacaoDoOrcamento Situacao, string? Observacao,
    DateTimeOffset CriadoEm, string CriadoPor, Guid? AgendamentoId);

public sealed record NovoOrcamento(Guid? PacienteId, string? Nome, string? Telefone, IReadOnlyList<ItemInformado> Itens, decimal Desconto, DateOnly ValidoAte, string? Observacao);

/// <summary>O responsável ou acompanhante do cadastro (menor ou dependente), para a chegada e os documentos.</summary>
public sealed record ResponsavelDoPaciente(string Nome, string? Parentesco, string? Documento, string? Telefone, bool MenorDeIdade);

/// <summary>A foto do paciente para mostrar (data: URL fica com a tela).</summary>
public sealed record FotoNaTela(Guid PacienteId, byte[] Conteudo, string TipoDeConteudo, DateTimeOffset TiradaEm, string TiradaPor);

/// <summary>A espera de hoje: a média de quem já entrou (chegada → início do atendimento) e a maior de quem ainda espera.</summary>
public sealed record EsperaDoDia(int Atendidos, int? MediaEmMinutos, int Esperando, int? MaiorEsperaEmMinutos, int LimiteEmMinutos);

public interface IServicoDaRecepcaoV8A
{
    Task<IReadOnlyList<OrcamentoNaTela>> OrcamentosAsync(CancellationToken ct = default);

    /// <summary>
    /// Os preços vigentes da tabela do particular, para montar o orçamento, com a permissão de agendar (a da recepção). A tela
    /// de configuração da tabela continua com a permissão de configurar (B38: cada tela lê com a permissão do próprio ato).
    /// </summary>
    Task<IReadOnlyList<PrecoNaTabela>> PrecosDoOrcamentoAsync(CancellationToken ct = default);

    Task<OrcamentoNaTela?> OrcamentoAsync(Guid id, CancellationToken ct = default);

    Task<Resultado<Guid>> CriarOrcamentoAsync(NovoOrcamento novo, CancellationToken ct = default);

    /// <summary>Liga o orçamento ao horário marcado na agenda (a cobrança vai ao balcão com o horário).</summary>
    Task<Resultado> ConverterOrcamentoAsync(Guid orcamentoId, Guid agendamentoId, CancellationToken ct = default);

    Task<Resultado> RecusarOrcamentoAsync(Guid orcamentoId, CancellationToken ct = default);

    Task<FotoNaTela?> FotoAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado> SalvarFotoAsync(Guid pacienteId, byte[]? conteudo, string? tipo, CancellationToken ct = default);

    Task<ResponsavelDoPaciente?> ResponsavelAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>O responsável do paciente do horário (a declaração de comparecimento só conhece o horário).</summary>
    Task<ResponsavelDoPaciente?> ResponsavelDoHorarioAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<EsperaDoDia> EsperaDoDiaAsync(CancellationToken ct = default);
}

/// <summary>Os casos de uso da parte A da recepção v8. Permissões existentes da recepção; auditoria no mesmo salvamento do ato.</summary>
public sealed class ServicoDaRecepcaoV8A(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDaRecepcaoV8A
{
    // ───────── Orçamentos ─────────

    public async Task<IReadOnlyList<PrecoNaTabela>> PrecosDoOrcamentoAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Agendar);
        var nomes = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false);
        var nome = nomes.ToDictionary(p => p.Id, p => p.Nome);
        // v114 (bloco 3, h): o orçamento oferecia só a tabela do particular. Entram também os preços dos convênios sem ANS (a
        // assistência, o cartão), com o nome da tabela: o paciente da assistência sai com o orçamento pelo preço dela.
        var semAns = (await Dados.ListarAsync(from c in Dados.Ler<CDML.Dominio.Faturamento.ConvenioDeFaturamento>().Where(c => !c.EhOperadoraAns && c.Situacao == CDML.Dominio.Faturamento.SituacaoDoConvenio.Ativo)
            join p in Dados.Ler<CDML.Dominio.Cadastros.Contraparte>() on c.ContraparteId equals p.Id
            select new { c.Id, p.Nome }, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>(), ct).ConfigureAwait(false);
        return precos.Where(p => p.VigenteEm(Hoje) && (p.ConvenioId is not { } c || semAns.ContainsKey(c)))
            .OrderBy(p => p.ConvenioId is { } c ? semAns[c] : string.Empty, StringComparer.CurrentCulture).ThenBy(p => p.Descricao, StringComparer.CurrentCulture)
            .Select(p => new PrecoNaTabela(p.Id, p.Tipo, p.CodigoDoProcedimento, p.ProfissionalId, p.ProfissionalId is { } id ? nome.GetValueOrDefault(id) : null,
                p.Descricao, p.Valor, p.VigenteDe, p.VigenteAte, true, p.CriadoPorNome, Tabela: p.ConvenioId is { } c ? semAns[c] : null))
            .ToList();
    }

    public async Task<IReadOnlyList<OrcamentoNaTela>> OrcamentosAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var lista = await Dados.ListarAsync(PaginaDeOrcamentos(Dados.Ler<OrcamentoDoParticular>()), ct).ConfigureAwait(false);
        return lista.Select(NaTela).ToList();
    }

    /// <summary>Quantos orçamentos a tela mostra: os mais recentes pelo número.</summary>
    public const int OrcamentosPorPagina = 200;

    /// <summary>
    /// A página da tela de orçamentos, num lugar só: a lista e o andamento no portal (<c>ServicoDoOrcamentoNoPortal.AndamentosAsync</c>)
    /// leem os mesmos orçamentos.
    /// </summary>
    public static IQueryable<OrcamentoDoParticular> PaginaDeOrcamentos(IQueryable<OrcamentoDoParticular> orcamentos) =>
        orcamentos.OrderByDescending(o => o.Numero).Take(OrcamentosPorPagina);

    public async Task<OrcamentoNaTela?> OrcamentoAsync(Guid id, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var o = await Dados.PrimeiroAsync(Dados.Ler<OrcamentoDoParticular>().Where(x => x.Id == id), ct).ConfigureAwait(false);
        return o is null ? null : NaTela(o);
    }

    private OrcamentoNaTela NaTela(OrcamentoDoParticular o) =>
        new(o.Id, o.Numero, o.PacienteId, o.Nome, o.Telefone, o.Itens.Select(i => new ItemDoOrcamentoNaTela(i.Descricao, i.Quantidade, i.ValorUnitario, i.Total)).ToList(),
            o.Subtotal, o.Desconto, o.Total, o.ValidoAte, o.Vencido(Hoje), o.Situacao, o.Observacao, o.CriadoEm, o.CriadoPorNome, o.AgendamentoId);

    public Task<Resultado<Guid>> CriarOrcamentoAsync(NovoOrcamento novo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            ArgumentNullException.ThrowIfNull(novo);
            var nome = novo.Nome;
            var telefone = novo.Telefone;
            if (novo.PacienteId is { } pid)
            {
                var c = await ObterAsync(Dados.Ler<Contraparte>().Where(x => x.Id == pid && x.Tipo == TipoDeContraparte.Paciente), "Paciente não encontrado.", "paciente", ct).ConfigureAwait(false);
                nome ??= c.Nome;
            }

            var numeros = await Dados.ListarAsync(Dados.Ler<OrcamentoDoParticular>().Select(o => o.Numero), ct).ConfigureAwait(false);
            var o = OrcamentoDoParticular.Criar(numeros.DefaultIfEmpty(0).Max() + 1, novo.PacienteId, nome, telefone, novo.Itens, novo.Desconto, novo.ValidoAte, novo.Observacao, Hoje, Autor, Agora);
            Dados.Adicionar(o);
            Auditar("recepcao.orcamento", nameof(OrcamentoDoParticular), o.Id,
                $"Orçamento nº {o.Numero} para {o.Nome}: {o.Itens.Count} itens, {Moeda(o.Total)}{(o.Desconto > 0 ? $" (desconto de {Moeda(o.Desconto)})" : string.Empty)}, válido até {o.ValidoAte:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return o.Id;
        }, ct);

    /// <summary>
    /// v115, revisão: o orçamento mudou entre a leitura e a gravação (o paciente recusou ou aceitou pelo portal, outra tela converteu).
    /// A tela recarrega a lista ao receber esta frase.
    /// </summary>
    public const string FraseOrcamentoMudou = "Outra pessoa mudou este orçamento agora. Recarreguei a lista: confira e tente de novo.";

    public Task<Resultado> ConverterOrcamentoAsync(Guid orcamentoId, Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var o = await ObterAsync(Dados.Consultar<OrcamentoDoParticular>().Where(x => x.Id == orcamentoId), "Orçamento não encontrado.", "orcamento", ct).ConfigureAwait(false);
            var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), "O horário não foi encontrado na agenda.", "agendamento", ct).ConfigureAwait(false);
            if (o.PacienteId is { } p && a.PacienteId != p) throw new RegraVioladaException("O horário é de outro paciente.", "agendamento");
            o.Converter(agendamentoId, Hoje, Agora);
            Auditar("recepcao.orcamento-convertido", nameof(OrcamentoDoParticular), o.Id, $"Orçamento nº {o.Numero} virou horário em {a.Data:dd/MM} às {a.Inicio:HH\\:mm}");
            await SalvarDizendoAsync(FraseOrcamentoMudou, ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RecusarOrcamentoAsync(Guid orcamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var o = await ObterAsync(Dados.Consultar<OrcamentoDoParticular>().Where(x => x.Id == orcamentoId), "Orçamento não encontrado.", "orcamento", ct).ConfigureAwait(false);
            o.Recusar();
            // O link do portal que ainda espera o paciente é encerrado no mesmo salvamento: mexer na linha do envio faz a versão (xmin)
            // segurar o aceite que chegue ao mesmo tempo (um dos dois volta com "a clínica acabou de mexer"). O aceite já gravado fica
            // na trilha; o portal passa a mostrar "resolvido na recepção", sem PIX.
            var abertos = await Dados.ListarAsync(Dados.Consultar<EnvioDoOrcamento>()
                .Where(e => e.OrcamentoId == orcamentoId && e.RevogadoEm == null && e.AceitoEm == null && e.RecusadoEm == null), ct).ConfigureAwait(false);
            foreach (var e in abertos) e.Revogar(Autor, Agora);
            Auditar("recepcao.orcamento-recusado", nameof(OrcamentoDoParticular), o.Id,
                $"Orçamento nº {o.Numero} recusado" + (abertos.Count > 0 ? "; o link do portal foi encerrado" : string.Empty));
            await SalvarDizendoAsync(FraseOrcamentoMudou, ct).ConfigureAwait(false);
        }, ct);

    // ───────── Foto e responsável ─────────

    public async Task<FotoNaTela?> FotoAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda)) return null;
        var f = await Dados.PrimeiroAsync(Dados.Ler<FotoDoPaciente>().Where(x => x.PacienteId == pacienteId), ct).ConfigureAwait(false);
        return f is null ? null : new FotoNaTela(f.PacienteId, f.Conteudo, f.TipoDeConteudo, f.TiradaEm, f.TiradaPorNome);
    }

    public Task<Resultado> SalvarFotoAsync(Guid pacienteId, byte[]? conteudo, string? tipo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), "Paciente não encontrado.", "paciente", ct).ConfigureAwait(false);
            var atual = await Dados.PrimeiroAsync(Dados.Consultar<FotoDoPaciente>().Where(x => x.PacienteId == pacienteId), ct).ConfigureAwait(false);
            if (atual is null) Dados.Adicionar(FotoDoPaciente.Nova(pacienteId, conteudo, tipo, Autor, Agora));
            else atual.Trocar(conteudo, tipo, Autor, Agora);
            Auditar(atual is null ? "recepcao.foto" : "recepcao.foto-trocada", "FotoDoPaciente", pacienteId, atual is null ? "Foto do paciente tirada no balcão" : "Foto do paciente trocada");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<ResponsavelDoPaciente?> ResponsavelAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda)) return null;
        var p = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(x => x.Id == pacienteId), ct).ConfigureAwait(false);
        if (p?.ResponsavelNome is not { Length: > 0 } nome) return null;
        var menor = Paciente.MenorDeIdade(p.DataDeNascimento, Hoje);
        return new ResponsavelDoPaciente(nome, p.ResponsavelParentesco, p.ResponsavelCpf is { } cpf && DocumentoFiscal.TentarLer(cpf, out var doc, out _) ? doc!.Formatado : null, p.ResponsavelTelefone, menor);
    }

    public async Task<ResponsavelDoPaciente?> ResponsavelDoHorarioAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var paciente = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(a => a.Id == agendamentoId).Select(a => (Guid?)a.PacienteId), ct).ConfigureAwait(false);
        return paciente is { } p ? await ResponsavelAsync(p, ct).ConfigureAwait(false) : null;
    }

    // ───────── Espera do dia ─────────

    public async Task<EsperaDoDia> EsperaDoDiaAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var hoje = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == Hoje && a.ChegouEm != null), ct).ConfigureAwait(false);
        var entraram = hoje.Where(a => a.AtendimentoIniciadoEm is not null).Select(a => (a.AtendimentoIniciadoEm!.Value - a.ChegouEm!.Value).TotalMinutes).Where(m => m >= 0).ToList();
        var esperando = hoje.Where(a => a.Situacao == SituacaoDoAgendamento.Chegou).Select(a => (Agora - a.ChegouEm!.Value).TotalMinutes).ToList();
        var limite = (await PreferenciasAsync(ct).ConfigureAwait(false)).LimiteDeEsperaEmMinutos;
        return new EsperaDoDia(entraram.Count, entraram.Count == 0 ? null : (int)Math.Round(entraram.Average(), MidpointRounding.AwayFromZero),
            esperando.Count, esperando.Count == 0 ? null : (int)esperando.Max(), limite);
    }
}
