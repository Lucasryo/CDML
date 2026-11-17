using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// ─────────────── Recepção v8, parte A: senha por ordem de chegada, orçamento do particular, foto, responsável e espera ───────────────

/// <summary>Uma senha na fila do dia, como a tela mostra.</summary>
public sealed record SenhaNaTela(Guid Id, string Codigo, int Numero, string Nome, Guid? PacienteId, bool Preferencial, SituacaoDaSenha Situacao,
    DateTimeOffset EmitidaEm, DateTimeOffset? ChamadaEm, string? Sala, int Chamadas, int EsperaEmMinutos);

/// <summary>A fila das senhas de hoje: na ordem (preferencial e chegada) e as salas para chamar.</summary>
public sealed record FilaDeSenhas(DateOnly Dia, IReadOnlyList<SenhaNaTela> Senhas, IReadOnlyList<string> Salas)
{
    public int Aguardando => Senhas.Count(s => s.Situacao == SituacaoDaSenha.Aguardando);

    public int Chamadas => Senhas.Count(s => s.Situacao == SituacaoDaSenha.Chamada);

    public int Encerradas => Senhas.Count(s => s.Situacao is SituacaoDaSenha.Atendida or SituacaoDaSenha.Desistiu);
}

/// <summary>Uma chamada de senha no painel da TV: "Senha 012 · Ana P. · Sala 2" (LGPD: primeiro nome e inicial).</summary>
public sealed record SenhaNoPainel(Guid Id, string Codigo, string Nome, string Sala, DateTimeOffset Em);

/// <summary>A senha emitida, pronta para a impressão térmica.</summary>
public sealed record SenhaEmitida(Guid Id, string Codigo, string Nome, bool Preferencial, DateTimeOffset EmitidaEm, int NaFrente);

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
    Task<FilaDeSenhas> SenhasAsync(CancellationToken ct = default);

    Task<Resultado<SenhaEmitida>> EmitirSenhaAsync(string? nome, Guid? pacienteId, bool preferencial, CancellationToken ct = default);

    Task<Resultado<SenhaNoPainel>> ChamarSenhaAsync(Guid senhaId, string? sala, CancellationToken ct = default);

    Task<Resultado> EncerrarSenhaAsync(Guid senhaId, bool atendida, CancellationToken ct = default);

    /// <summary>As chamadas de senha de hoje, da mais recente para a mais antiga (o painel da TV junta com as chamadas da agenda).</summary>
    Task<IReadOnlyList<SenhaNoPainel>> SenhasNoPainelAsync(CancellationToken ct = default);

    Task<IReadOnlyList<OrcamentoNaTela>> OrcamentosAsync(CancellationToken ct = default);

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
    // ───────── Senhas ─────────

    public async Task<FilaDeSenhas> SenhasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var hoje = await Dados.ListarAsync(Dados.Ler<SenhaDeChegada>().Where(s => s.Data == Hoje), ct).ConfigureAwait(false);
        var salas = await Dados.ListarAsync(Dados.Ler<SalaDeAtendimento>().Where(s => s.Ativa).OrderBy(s => s.Nome).Select(s => s.Nome), ct).ConfigureAwait(false);
        var ordem = SenhaDeChegada.NaOrdem(hoje.Where(s => s.Situacao == SituacaoDaSenha.Aguardando))
            .Concat(hoje.Where(s => s.Situacao == SituacaoDaSenha.Chamada).OrderByDescending(s => s.ChamadaEm))
            .Concat(hoje.Where(s => s.Situacao is SituacaoDaSenha.Atendida or SituacaoDaSenha.Desistiu).OrderByDescending(s => s.EncerradaEm));
        return new FilaDeSenhas(Hoje, ordem.Select(NaTela).ToList(), salas);
    }

    private SenhaNaTela NaTela(SenhaDeChegada s)
    {
        var ate = s.ChamadaEm ?? (s.Situacao == SituacaoDaSenha.Aguardando ? Agora : s.EncerradaEm ?? Agora);
        return new SenhaNaTela(s.Id, s.Codigo, s.Numero, s.Nome, s.PacienteId, s.Preferencial, s.Situacao, s.EmitidaEm, s.ChamadaEm, s.Sala, s.Chamadas,
            Math.Max(0, (int)(ate - s.EmitidaEm).TotalMinutes));
    }

    public Task<Resultado<SenhaEmitida>> EmitirSenhaAsync(string? nome, Guid? pacienteId, bool preferencial, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            if (pacienteId is { } p && !await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == p && c.Tipo == TipoDeContraparte.Paciente && c.Ativa), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Paciente não encontrado: busque de novo ou escreva só o nome.", "paciente");
            }

            var ultimo = await Dados.ListarAsync(Dados.Ler<SenhaDeChegada>().Where(s => s.Data == Hoje).Select(s => s.Numero), ct).ConfigureAwait(false);
            var s = SenhaDeChegada.Emitir(Hoje, ultimo.DefaultIfEmpty(0).Max() + 1, nome, pacienteId, preferencial, Autor, Agora);
            var naFrente = await Dados.ContarAsync(Dados.Ler<SenhaDeChegada>().Where(x => x.Data == Hoje && x.Situacao == SituacaoDaSenha.Aguardando
                && (x.Preferencial || !preferencial)), ct).ConfigureAwait(false);
            Dados.Adicionar(s);
            Auditar("recepcao.senha-emitida", nameof(SenhaDeChegada), s.Id, $"Senha {s.Codigo} emitida para {s.NomeNoPainel}{(preferencial ? " (preferencial)" : string.Empty)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new SenhaEmitida(s.Id, s.Codigo, s.Nome, s.Preferencial, s.EmitidaEm, naFrente);
        }, ct);

    public Task<Resultado<SenhaNoPainel>> ChamarSenhaAsync(Guid senhaId, string? sala, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Chamar, async () =>
        {
            var s = await ObterAsync(Dados.Consultar<SenhaDeChegada>().Where(x => x.Id == senhaId), "Senha não encontrada.", "senha", ct).ConfigureAwait(false);
            s.Chamar(sala, Agora);
            Auditar("recepcao.senha-chamada", nameof(SenhaDeChegada), s.Id, $"Senha {s.Codigo} chamada para {s.Sala} ({s.Chamadas}ª vez)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new SenhaNoPainel(s.Id, s.Codigo, s.NomeNoPainel, s.Sala!, s.ChamadaEm!.Value);
        }, ct);

    public Task<Resultado> EncerrarSenhaAsync(Guid senhaId, bool atendida, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            var s = await ObterAsync(Dados.Consultar<SenhaDeChegada>().Where(x => x.Id == senhaId), "Senha não encontrada.", "senha", ct).ConfigureAwait(false);
            s.Encerrar(atendida, Agora);
            Auditar(atendida ? "recepcao.senha-atendida" : "recepcao.senha-desistiu", nameof(SenhaDeChegada), s.Id, $"Senha {s.Codigo} {(atendida ? "atendida" : "desistiu")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<SenhaNoPainel>> SenhasNoPainelAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.VerPainel);
        var chamadas = await Dados.ListarAsync(Dados.Ler<SenhaDeChegada>().Where(s => s.Data == Hoje && s.ChamadaEm != null), ct).ConfigureAwait(false);
        return chamadas.OrderByDescending(s => s.ChamadaEm).Take(8).Select(s => new SenhaNoPainel(s.Id, s.Codigo, s.NomeNoPainel, s.Sala!, s.ChamadaEm!.Value)).ToList();
    }

    // ───────── Orçamentos ─────────

    public async Task<IReadOnlyList<OrcamentoNaTela>> OrcamentosAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var lista = await Dados.ListarAsync(Dados.Ler<OrcamentoDoParticular>().OrderByDescending(o => o.Numero).Take(200), ct).ConfigureAwait(false);
        return lista.Select(NaTela).ToList();
    }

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

    public Task<Resultado> ConverterOrcamentoAsync(Guid orcamentoId, Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var o = await ObterAsync(Dados.Consultar<OrcamentoDoParticular>().Where(x => x.Id == orcamentoId), "Orçamento não encontrado.", "orcamento", ct).ConfigureAwait(false);
            var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), "O horário não foi encontrado na agenda.", "agendamento", ct).ConfigureAwait(false);
            if (o.PacienteId is { } p && a.PacienteId != p) throw new RegraVioladaException("O horário é de outro paciente.", "agendamento");
            o.Converter(agendamentoId, Hoje, Agora);
            Auditar("recepcao.orcamento-convertido", nameof(OrcamentoDoParticular), o.Id, $"Orçamento nº {o.Numero} virou horário em {a.Data:dd/MM} às {a.Inicio:HH\\:mm}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RecusarOrcamentoAsync(Guid orcamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var o = await ObterAsync(Dados.Consultar<OrcamentoDoParticular>().Where(x => x.Id == orcamentoId), "Orçamento não encontrado.", "orcamento", ct).ConfigureAwait(false);
            o.Recusar();
            Auditar("recepcao.orcamento-recusado", nameof(OrcamentoDoParticular), o.Id, $"Orçamento nº {o.Numero} recusado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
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
