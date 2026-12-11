using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Consultorio;

/// <summary>Um campo do modelo respondido na evolução ("PA", "120/80", "mmHg").</summary>
public sealed record CampoDaEvolucao(string Rotulo, string Valor, string? Unidade);

/// <summary>
/// Uma evolução finalizada do paciente, inteira: quando, quem, o modelo e os campos, a queixa, os sinais, o texto e os adendos.
/// <paramref name="ModeloId"/>: o modelo de ficha da evolução, para "Copiar a última" levar os campos. <paramref name="Minha"/>:
/// do profissional logado. A fonte é uma só: o atendimento (o texto) e a ficha preenchida (os campos).
/// </summary>
public sealed record EvolucaoAnterior(Guid AtendimentoId, DateTimeOffset Em, Guid ProfissionalId, string Profissional, string Tipo, Guid? ModeloId, string? Modelo,
    string? Queixa, string? Sinais, string? Texto, IReadOnlyList<CampoDaEvolucao> Campos, IReadOnlyList<AdendoNaCopia> Adendos, bool Minha,
    string? ImportadoDe = null, string? Registro = null)
{
    /// <summary>O selo do atendimento que veio de outro sistema ("Importado da Amplimed"); nulo no feito aqui.</summary>
    public string? Selo => ImportadoDe is { } s ? CDML.Dominio.Consultorio.DocumentoImportado.Selo(s) : null;
}

/// <summary>As evoluções do paciente, da mais nova para a mais antiga.</summary>
public sealed record EvolucoesDoPaciente(Guid PacienteId, string Paciente, int? Idade, IReadOnlyList<EvolucaoAnterior> Itens);

/// <summary>O que vai para a folha A4: as evoluções escolhidas (da mais antiga para a mais nova), o recorte e quem gerou.</summary>
public sealed record ImpressaoDeEvolucoes(Guid PacienteId, string Paciente, int? Idade, IReadOnlyList<EvolucaoAnterior> Itens, string Recorte, string GeradaPor,
    DateTimeOffset GeradaEm);

/// <summary>
/// A última evolução para copiar no atendimento de hoje. <paramref name="DoMesmoProfissional"/> falso: veio de outro profissional
/// (o aviso diz de quem).
/// </summary>
public sealed record UltimaEvolucao(EvolucaoAnterior Evolucao, bool DoMesmoProfissional, string Aviso);

/// <summary>Um modelo da evolução para "Usar modelo": os do médico primeiro, depois os compartilhados com a clínica.</summary>
public sealed record ModeloDaEvolucaoNaTela(Guid Id, string Nome, string Texto, bool Meu, string Autor);

/// <summary>
/// "Salvar como modelo" na evolução do atendimento (dono, 06/12/2026). <paramref name="Texto"/>: a evolução como está na tela.
/// <paramref name="AtualizarOExistente"/>: o médico já tem um modelo com esse nome e escolheu trocar o texto dele.
/// </summary>
public sealed record ModeloDaEvolucaoInformado(string? Nome, string? Texto, bool Compartilhar = false, bool AtualizarOExistente = false);

/// <summary>O modelo gravado: se atualizou um existente, quantas vezes o nome do paciente virou lacuna e quantas lacunas ficaram.</summary>
public sealed record ModeloDaEvolucaoSalvo(Guid Id, string Nome, bool Atualizado, int NomesDoPacienteTirados, int Lacunas);

/// <summary>
/// O modelo pronto para a evolução de hoje: o texto com o que o sistema sabe e as lacunas que o médico completa.
/// <paramref name="PreenchidasComSinais"/>: as lacunas de sinal vital que receberam o medido hoje neste atendimento.
/// </summary>
public sealed record ModeloDaEvolucaoPronto(Guid Id, string Nome, string Texto, int Lacunas, int PreenchidasComSinais = 0);

/// <summary>
/// As evoluções anteriores (dono, 22/11/2026): ver e comparar no atendimento, imprimir em A4 (uma, várias ou todas), copiar a
/// última para o atendimento de hoje e os modelos da evolução do médico. Lê quem lê o prontuário (profissional ligado) e quem
/// tem "Ver e imprimir evoluções" (a recepção). TODA abertura, impressão e cópia vai para "Quem leu o prontuário".
/// </summary>
public interface IServicoDasEvolucoes
{
    Task<Resultado<EvolucoesDoPaciente>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>
    /// A impressão: as escolhidas (<paramref name="escolhidas"/>), as do período (<paramref name="de"/> a <paramref name="ate"/>)
    /// ou todas (nada informado).
    /// </summary>
    Task<Resultado<ImpressaoDeEvolucoes>> ImprimirAsync(Guid pacienteId, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate, CancellationToken ct = default);

    /// <summary>A última evolução finalizada do paciente (do mesmo profissional, senão de qualquer um) para o atendimento de hoje.</summary>
    Task<Resultado<UltimaEvolucao>> CopiarUltimaAsync(Guid atendimentoId, CancellationToken ct = default);

    Task<IReadOnlyList<ModeloDaEvolucaoNaTela>> ModelosAsync(CancellationToken ct = default);

    /// <summary>
    /// Grava o texto da evolução como modelo da evolução do profissional logado (o dono do atendimento). Nome repetido entre os
    /// modelos dele: recusa com <see cref="Modelos.ModelosDaEvolucao.FraseNomeRepetido"/>, ou troca o texto do existente com
    /// <see cref="ModeloDaEvolucaoInformado.AtualizarOExistente"/>. O nome do paciente sai do texto (vira lacuna).
    /// </summary>
    Task<Resultado<ModeloDaEvolucaoSalvo>> SalvarComoModeloAsync(Guid atendimentoId, ModeloDaEvolucaoInformado modelo, CancellationToken ct = default);

    /// <summary>O modelo (do médico ou compartilhado) pronto para a evolução deste atendimento. Nada é gravado.</summary>
    Task<Resultado<ModeloDaEvolucaoPronto>> UsarModeloAsync(Guid atendimentoId, Guid modeloId, CancellationToken ct = default);
}

public sealed class ServicoDasEvolucoes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDeRecursos? recursos = null)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDasEvolucoes
{
    /// <summary>O recurso "Modelos da evolução do médico" desligado: o motor recusa, sem gravar (a tela só esconde o botão).</summary>
    public const string FraseModelosDesligados =
        "Os modelos da evolução estão desligados nesta clínica. O gestor liga em Configuração › Recursos.";

    public const string FraseSemAcesso =
        "As evoluções são do prontuário: abrem para o profissional ligado a um usuário e para quem tem \"Ver e imprimir evoluções\". Peça ao gestor.";

    public Task<Resultado<EvolucoesDoPaciente>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissaoDeLeitura, async () =>
        {
            await ExigirLeituraAsync(ct).ConfigureAwait(false);
            var (paciente, idade) = await PacienteExistenteAsync(pacienteId, ct).ConfigureAwait(false);
            var itens = await EvolucoesAsync(pacienteId, ct).ConfigureAwait(false);
            RegistrarLeitura(pacienteId, OndeFoiLido.Evolucoes, null, $"Evoluções ({itens.Count})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new EvolucoesDoPaciente(pacienteId, paciente, idade, itens.OrderByDescending(e => e.Em).ToList());
        }, ct);

    public Task<Resultado<ImpressaoDeEvolucoes>> ImprimirAsync(Guid pacienteId, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate,
        CancellationToken ct = default) =>
        ExecutarAsync(PermissaoDeLeitura, async () =>
        {
            await ExigirLeituraAsync(ct).ConfigureAwait(false);
            if (de is { } d0 && ate is { } d1 && d1 < d0) throw new RegraVioladaException("O fim do período vem depois do começo.", "ate");
            var (paciente, idade) = await PacienteExistenteAsync(pacienteId, ct).ConfigureAwait(false);
            var todas = await EvolucoesAsync(pacienteId, ct).ConfigureAwait(false);
            var (itens, recorte) = Recortar(todas, escolhidas, de, ate);
            if (itens.Count == 0) throw new RegraVioladaException("Nenhuma evolução neste recorte: escolha outro período ou outras evoluções.", "de");
            RegistrarLeitura(pacienteId, OndeFoiLido.ImpressaoDeEvolucoes, null, $"{itens.Count} {(itens.Count == 1 ? "evolução" : "evoluções")} ({recorte})");
            Auditar("consultorio.evolucoes-impressas", nameof(Contraparte), pacienteId, $"Evoluções impressas em A4: {itens.Count} ({recorte})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new ImpressaoDeEvolucoes(pacienteId, paciente, idade, itens.OrderBy(e => e.Em).ToList(), recorte, AutorClinico.Nome, Agora);
        }, ct);

    /// <summary>A regra do recorte, num lugar só (o motor e a prévia): as escolhidas, senão o período, senão todas.</summary>
    public static (List<EvolucaoAnterior> Itens, string Recorte) Recortar(IEnumerable<EvolucaoAnterior> todas, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate)
    {
        ArgumentNullException.ThrowIfNull(todas);
        if (escolhidas is { Count: > 0 })
        {
            var lista = todas.Where(e => escolhidas.Contains(e.AtendimentoId)).ToList();
            return (lista, lista.Count == 1 ? "uma evolução" : $"{lista.Count} escolhidas");
        }

        if (de is not null || ate is not null)
        {
            var lista = todas.Where(e => (de is not { } a || Dia(e.Em) >= a) && (ate is not { } b || Dia(e.Em) <= b)).ToList();
            var texto = (de, ate) switch
            {
                ({ } a, { } b) => $"de {a:dd/MM/yyyy} a {b:dd/MM/yyyy}",
                ({ } a, null) => $"a partir de {a:dd/MM/yyyy}",
                (null, { } b) => $"até {b:dd/MM/yyyy}",
                _ => "todas",
            };
            return (lista, texto);
        }

        return (todas.ToList(), "todas");
    }

    public Task<Resultado<UltimaEvolucao>> CopiarUltimaAsync(Guid atendimentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            if (at.Finalizado) throw new RegraVioladaException("Este atendimento já foi finalizado: a correção entra como adendo.", "texto");
            var anteriores = (await EvolucoesAsync(at.PacienteId, ct).ConfigureAwait(false)).Where(e => e.AtendimentoId != at.Id).ToList();
            var (ultima, doMesmo) = Escolher(anteriores, at.ProfissionalId);
            if (ultima is null) throw new RegraVioladaException("Este paciente ainda não tem evolução finalizada para copiar.", "texto");
            var aviso = doMesmo
                ? $"Copiada a sua evolução de {Dia(ultima.Em):dd/MM/yyyy}. Confira e ajuste antes de salvar."
                : $"Você ainda não tem evolução com este paciente: copiada a de {ultima.Profissional}, de {Dia(ultima.Em):dd/MM/yyyy}. Confira e ajuste.";
            RegistrarLeitura(at.PacienteId, OndeFoiLido.EvolucaoCopiada, ultima.AtendimentoId, "Última evolução copiada para o atendimento de hoje");
            Auditar("consultorio.evolucao-copiada", nameof(AtendimentoClinico), at.Id,
                $"Copiada a evolução de {Dia(ultima.Em):dd/MM/yyyy} ({(doMesmo ? "do mesmo profissional" : ultima.Profissional)})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new UltimaEvolucao(ultima, doMesmo, aviso);
        }, ct);

    /// <summary>A regra da cópia, num lugar só: a última do mesmo profissional; sem ela, a última de qualquer um.</summary>
    public static (EvolucaoAnterior? Ultima, bool DoMesmoProfissional) Escolher(IEnumerable<EvolucaoAnterior> anteriores, Guid profissionalId)
    {
        ArgumentNullException.ThrowIfNull(anteriores);
        var lista = anteriores.OrderByDescending(e => e.Em).ToList();
        var minha = lista.FirstOrDefault(e => e.ProfissionalId == profissionalId);
        return minha is not null ? (minha, true) : (lista.FirstOrDefault(), false);
    }

    public async Task<IReadOnlyList<ModeloDaEvolucaoNaTela>> ModelosAsync(CancellationToken ct = default)
    {
        // Quem não atende (a recepção) não tem modelo da evolução: lista vazia, sem erro.
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender) || await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu) return [];
        var linhas = await Dados.ListarAsync(
            from m in Dados.Ler<ModeloDeTexto>().Where(m => m.Ativo && m.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao && (m.ProfissionalId == eu.Id || m.Compartilhado))
            join p in Dados.Ler<ProfissionalDaClinica>() on m.ProfissionalId equals p.Id
            select new { m.Id, m.Nome, m.Texto, m.ProfissionalId, Autor = p.Nome }, ct).ConfigureAwait(false);
        return linhas.Select(l => new ModeloDaEvolucaoNaTela(l.Id, l.Nome, l.Texto, l.ProfissionalId == eu.Id, l.Autor))
            .OrderByDescending(m => m.Meu).ThenBy(m => m.Nome, StringComparer.Create(PtBr, true)).ToList();
    }

    public Task<Resultado<ModeloDaEvolucaoSalvo>> SalvarComoModeloAsync(Guid atendimentoId, ModeloDaEvolucaoInformado modelo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(modelo);
            await ExigirModelosLigadosAsync(ct).ConfigureAwait(false);
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var nomeCivil = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == at.PacienteId).Select(c => c.Nome), ct).ConfigureAwait(false);
            var nomeSocial = await Dados.PrimeiroAsync(Dados.Ler<CDML.Dominio.Recepcao.Paciente>().Where(p => p.Id == at.PacienteId).Select(p => p.NomeSocial), ct)
                .ConfigureAwait(false);
            var (texto, tirados) = Modelos.ModelosDaEvolucao.SemOPaciente(modelo.Texto, [nomeCivil, nomeSocial]);

            // Uma regra, um lugar: o nome repetido é entre os modelos da evolução ATIVOS do próprio médico.
            var meus = await Dados.ListarAsync(Dados.Consultar<ModeloDeTexto>()
                .Where(m => m.ProfissionalId == eu.Id && m.Ativo && m.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao), ct).ConfigureAwait(false);
            var existente = meus.FirstOrDefault(m => Modelos.ModelosDaEvolucao.MesmoNome(m.Nome, modelo.Nome));
            if (existente is not null && !modelo.AtualizarOExistente)
            {
                throw new RegraVioladaException(Modelos.ModelosDaEvolucao.FraseNomeRepetido, "nome");
            }

            var alvo = existente ?? ModeloDeTexto.Criar(eu.Id, TipoDeModeloDeTexto.ModeloDaEvolucao, modelo.Nome, texto, Agora);
            if (existente is not null) existente.Alterar(existente.Nome, texto, Agora);
            alvo.Compartilhar(modelo.Compartilhar, Agora);
            if (existente is null) Dados.Adicionar(alvo);
            Auditar("consultorio.modelo-da-evolucao", nameof(ModeloDeTexto), alvo.Id,
                $"Modelo da evolução \"{alvo.Nome}\" {(existente is null ? "criado" : "atualizado")} a partir de um atendimento{(alvo.Compartilhado ? "; compartilhado com a clínica" : string.Empty)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new ModeloDaEvolucaoSalvo(alvo.Id, alvo.Nome, existente is not null, tirados, Modelos.ModelosDaEvolucao.QuantasLacunas(alvo.Texto));
        }, ct);

    public Task<Resultado<ModeloDaEvolucaoPronto>> UsarModeloAsync(Guid atendimentoId, Guid modeloId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            await ExigirModelosLigadosAsync(ct).ConfigureAwait(false);
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            if (at.Finalizado) throw new RegraVioladaException("Este atendimento já foi finalizado: a correção entra como adendo.", "texto");
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var m = await Dados.PrimeiroAsync(Dados.Ler<ModeloDeTexto>().Where(x => x.Id == modeloId && x.Ativo && x.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao
                && (x.ProfissionalId == eu.Id || x.Compartilhado)), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Modelo não encontrado: ele pode ter sido arquivado. Recarregue a tela.");
            var texto = m.Texto;
            // Só o modelo antigo tem chave: aí lê a ficha (o mesmo cabeçalho dos documentos) e escreve o que o sistema sabe.
            if (texto.Contains('{', StringComparison.Ordinal))
            {
                var data = await Dados.PrimeiroAsync(Dados.Ler<CDML.Dominio.Recepcao.Agendamento>().Where(x => x.Id == at.AgendamentoId).Select(x => (DateOnly?)x.Data), ct)
                    .ConfigureAwait(false) ?? Hoje;
                var ficha = await FichaDoDocumento.LerAsync(Dados, at.PacienteId, at.Id, Hoje, ct).ConfigureAwait(false);
                var valores = ficha?.Valores(AutorClinico.Nome, data)
                    ?? new Dictionary<string, string?>(StringComparer.Ordinal) { [MarcadoresDoDocumento.Profissional] = AutorClinico.Nome };
                texto = Modelos.ModelosDaEvolucao.ParaUsar(texto, valores);
            }

            // Os sinais medidos HOJE neste atendimento entram na lacuna do rótulo ("PA: ___"); de outro dia, nunca.
            var glicemia = await Dados.PrimeiroAsync(Dados.Ler<GlicemiaNoAtendimento>().Where(g => g.AtendimentoId == at.Id).OrderByDescending(g => g.MedidaEm)
                .Select(g => new { g.Valor, g.MedidaEm }), ct).ConfigureAwait(false);
            // O atendimento não guarda a hora de cada sinal, e EvolucaoAlteradaEm muda a cada salvamento (salvar o texto hoje reenvia
            // os sinais de ontem). O dia seguro é o do começo do atendimento: começou hoje, tudo o que ele mediu é de hoje; começou
            // em outro dia e segue aberto, não dá para saber quando foi medido, e a lacuna fica (nunca um palpite).
            var comecouEm = at.IniciadoEm ?? at.CriadoEm;
            var medidos = new Modelos.SinaisDoAtendimento(at.EvolucaoAlteradaEm is null ? null : Dia(comecouEm), ParaTela(at),
                glicemia is null ? null : Dia(glicemia.MedidaEm), glicemia?.Valor);
            var (comSinais, preenchidas) = Modelos.ModelosDaEvolucao.ComOsSinaisDeHoje(texto, medidos, Hoje);
            return new ModeloDaEvolucaoPronto(m.Id, m.Nome, comSinais, Modelos.ModelosDaEvolucao.QuantasLacunas(comSinais), preenchidas);
        }, ct);

    // ─────────────────────────── Por dentro ───────────────────────────

    /// <summary>Salvar e usar modelo conferem o recurso no motor; sem o serviço ou com a leitura falhando, vale o padrão (ligado).</summary>
    private async Task ExigirModelosLigadosAsync(CancellationToken ct)
    {
        if (!await RecursoNoMotor.LigadoAsync(recursos, CatalogoDeRecursos.ModelosDoMedico, ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException(FraseModelosDesligados, (string?)null);
        }
    }

    private static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static DateOnly Dia(DateTimeOffset em) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(em, Fuso).DateTime);

    /// <summary>Quem tem "Ver e imprimir evoluções" entra por ela; o profissional, pelo prontuário.</summary>
    private string PermissaoDeLeitura => Usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes) ? PermissoesDoConsultorio.VerEImprimirEvolucoes : PermissoesDoConsultorio.VerProntuario;

    private async Task ExigirLeituraAsync(CancellationToken ct)
    {
        if (Usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes) || await LeProntuarioInternoAsync(ct).ConfigureAwait(false)) return;
        throw new SemPermissaoException(FraseSemAcesso);
    }

    private async Task<(string Nome, int? Idade)> PacienteExistenteAsync(Guid pacienteId, CancellationToken ct)
    {
        if (!await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId), ct).ConfigureAwait(false))
        {
            throw new NaoEncontradoException("Paciente não encontrado: recarregue a tela.");
        }

        return await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
    }

    /// <summary>As evoluções finalizadas do paciente: o texto do atendimento e os campos da ficha de evolução (uma fonte só).</summary>
    private async Task<List<EvolucaoAnterior>> EvolucoesAsync(Guid pacienteId, CancellationToken ct)
    {
        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        // Leituras uma depois da outra, no mesmo contexto (nunca em paralelo).
        var atendimentos = await Dados.ListarAsync(
            from at in Dados.Ler<AtendimentoClinico>().Where(x => x.PacienteId == pacienteId && x.Situacao == SituacaoDoAtendimentoClinico.Finalizado
                // v118 (A7): o registro lançado no paciente errado sai das evoluções (o texto já foi lacrado e retirado).
                && x.PacienteErradoEm == null)
            join ag in Dados.Ler<CDML.Dominio.Recepcao.Agendamento>() on at.AgendamentoId equals ag.Id
            join p in Dados.Ler<ProfissionalDaClinica>() on at.ProfissionalId equals p.Id
            select new { At = at, ag.Tipo, Profissional = p.Nome, Prof = p }, ct).ConfigureAwait(false);
        var ids = atendimentos.Select(a => a.At.Id).ToList();
        var fichas = ids.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<FichaPreenchida>()
            .Where(f => ids.Contains(f.AtendimentoId) && f.Uso == UsoDoModeloDeFicha.Evolucao), ct).ConfigureAwait(false)).ToDictionary(f => f.AtendimentoId);
        var adendos = ids.Count == 0 ? Enumerable.Empty<AdendoDaEvolucao>().ToLookup(d => d.AtendimentoId)
            : (await Dados.ListarAsync(Dados.Ler<AdendoDaEvolucao>().Where(d => ids.Contains(d.AtendimentoId)), ct).ConfigureAwait(false)).ToLookup(d => d.AtendimentoId);
        return atendimentos.Select(x =>
        {
            var ficha = fichas.GetValueOrDefault(x.At.Id);
            var campos = ficha?.Respostas.Where(r => !string.IsNullOrWhiteSpace(r.Valor)).OrderBy(r => r.Ordem)
                .Select(r => new CampoDaEvolucao(r.Rotulo, r.Valor!, r.Unidade)).ToList() ?? [];
            return new EvolucaoAnterior(x.At.Id, x.At.FinalizadoEm ?? x.At.IniciadoEm ?? x.At.CriadoEm, x.At.ProfissionalId, autor(x.Profissional)!,
                CDML.Dominio.Recepcao.Agendamento.Rotulo(x.Tipo), ficha?.ModeloId, ficha?.ModeloNome, x.At.Queixa, ServicoDoClinico.SinaisEmLinha(x.At), x.At.Evolucao,
                campos, adendos[x.At.Id].OrderBy(d => d.Em).Select(d => new AdendoNaCopia(d.Em, autor(d.AutorNome)!, d.Texto)).ToList(), eu?.Id == x.At.ProfissionalId,
                x.At.ImportadoDe, ConsultasDoConsultorio.RegistroNaAssinatura(x.Prof));
        }).ToList();
    }
}
