using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A conta a receber do atendimento particular desde a marcação (decisão do dono, 20/11/2026): marcou sem pagar, a conta entra
/// em Contas a receber como prevista, vencendo no dia do atendimento. É o MESMO título que o balcão recebe
/// (<see cref="ServicoDoBalcao.ChaveDoAtendimento"/>), nunca um segundo. A regra mora aqui, num lugar só, e quem mexe no
/// agendamento (marcar, remarcar, cancelar, falta, troca de convênio) chama <see cref="AlinharAsync"/> antes do mesmo salvar:
/// <list type="bullet">
/// <item>marcado ou confirmado, particular, sem pacote que cubra e com preço na tabela: a conta existe e vence no dia;</item>
/// <item>remarcado: a conta acompanha a data (vencimento e descrição);</item>
/// <item>cancelado, falta, virou convênio ou passou a ser coberto por pacote: a conta sem pagamento é cancelada, com o motivo e a
///   trilha. Com pagamento, fica: o dinheiro se devolve pelo estorno (que pede motivo e permissão), nunca por aqui.</item>
/// </list>
/// Sem a categoria da receita do particular configurada, sem preço ou com o cadastro do paciente inativo, não cria nada e não
/// impede a marcação: o balcão cobra na chegada, como antes. Chegou, em atendimento e atendido não mudam aqui (a finalização
/// e o balcão cuidam da conta).
/// </summary>
public static class ContaDoAgendamento
{
    public const string MotivoDaFalta = "O paciente faltou";
    /// <summary>v112: o começo do motivo da conta que o cancelamento do horário cancelou (o desfazer procura por ele).</summary>
    public const string MotivoDoCancelamento = "Consulta cancelada";
    public const string MotivoDoConvenio = "O atendimento passou para convênio";

    /// <summary>A trilha de quem chama (o Auditar do serviço), para o ato e a conta entrarem no mesmo salvar.</summary>
    public delegate void Trilha(string acao, string entidade, Guid? id, string resumo, string? motivo);

    public static async Task AlinharAsync(IDadosDoFinanceiro dados, Agendamento a, Autor autor, DateTimeOffset agora, DateOnly hoje, Trilha auditar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(auditar);
        // Chegou, em atendimento e atendido: a conta é do balcão e da finalização. Só a troca para convênio na chegada cancela.
        var emCurso = a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido;
        if (emCurso && a.ConvenioId is null) return;

        var chave = ServicoDoBalcao.ChaveDoAtendimento(a.Id);
        var titulo = await dados.PrimeiroAsync(dados.Consultar<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null), ct).ConfigureAwait(false);

        string? motivoParaCancelar = a.Situacao switch
        {
            SituacaoDoAgendamento.Cancelado => string.IsNullOrWhiteSpace(a.MotivoDoCancelamento) ? MotivoDoCancelamento : $"{MotivoDoCancelamento}: {a.MotivoDoCancelamento}",
            SituacaoDoAgendamento.Faltou => MotivoDaFalta,
            _ when a.ConvenioId is not null => MotivoDoConvenio,
            _ => null,
        };
        if (emCurso && motivoParaCancelar is null) return;
        var pacote = motivoParaCancelar is null ? await PacoteQueCobre.DoAtendimentoAsync(dados, a, hoje, ct).ConfigureAwait(false) : null;
        motivoParaCancelar ??= pacote is not null ? $"Coberto pelo pacote {pacote.Nome}" : null;

        if (motivoParaCancelar is not null)
        {
            if (titulo is null) return;
            if (titulo.Parcelas.Any(p => p.ValorBaixado != 0))
            {
                // Q5 (v117): o horário pago que se cancela deixa TODO o recebido para devolver (a conta fica, com a trilha); a devolução
                // pelo recibo ou pela saída do caixa baixa a pendência. A falta não devolve nada sozinha (regra da clínica, à parte).
                if (a.Situacao == SituacaoDoAgendamento.Cancelado)
                {
                    var antes = titulo.ADevolver ?? 0m;
                    await ServicoDasDevolucoesPendentes.MarcarSemSalvarAsync(dados, titulo, a.Id, 0m, ct).ConfigureAwait(false);
                    if ((titulo.ADevolver ?? 0m) != antes)
                    {
                        auditar("titulo.a-devolver", nameof(Titulo), titulo.Id,
                            $"Horário cancelado com a conta paga: a devolver {titulo.ADevolver:N2} (antes {antes:N2})", motivoParaCancelar);
                    }
                }

                return;
            }

            titulo.Cancelar(motivoParaCancelar, autor, agora);
            titulo.LiberarChaveDeOrigem();
            auditar("titulo.cancelado", nameof(Titulo), titulo.Id, $"Conta a receber do atendimento cancelada com o horário: {titulo.Descricao}", motivoParaCancelar);
            return;
        }

        if (titulo is not null)
        {
            // Remarcado: a conta acompanha o dia. Paga (ou parcelada pelo financeiro), não muda.
            var parcela = titulo.Parcelas.Count == 1 ? titulo.Parcelas[0] : null;
            if (parcela is null || parcela.ValorBaixado != 0 || parcela.Valor == 0 || parcela.Vencimento == a.Data) return; // v100: cortesia (zero) fica como está
            var antes = parcela.Vencimento;
            parcela.AlterarVencimento(a.Data, a.Data);
            titulo.DefinirDescricao(await ReferenteAsync(dados, a, ct).ConfigureAwait(false), titulo.Documento);
            auditar("titulo.vencimento", nameof(Titulo), titulo.Id, $"Conta a receber do atendimento acompanhou a remarcação: vencimento de {antes:dd/MM/yyyy} para {a.Data:dd/MM/yyyy}", null);
            return;
        }

        // v104: o agendamento já gravado que ainda não tinha conta (marcado antes do preço, ou sem tipo) ganha a conta agora.
        var depois = await dados.ExisteAsync(dados.Ler<Agendamento>().Where(x => x.Id == a.Id), ct).ConfigureAwait(false);
        await LancarPrevistaSemSalvarAsync(dados, a, autor, agora, auditar, ct, depois ? "depois da marcação" : "na marcação", motivo: depois ? MotivoDaContaDepois : null)
            .ConfigureAwait(false);
    }

    /// <summary>v104 (dono, 02/12/2026): a trilha da conta que nasce depois da marcação.</summary>
    public const string MotivoDaContaDepois = "Lançada depois: o preço não existia na marcação";

    /// <summary>
    /// v104 (dono, 02/12/2026: "11 particulares hoje e só 8 contas"): o particular ativo (marcado, confirmado, chegou, em atendimento)
    /// sem conta, sem pagamento no balcão e sem pacote que cubra ganha a conta prevista se AGORA há preço. A mesma chave do balcão: nunca
    /// duplica; conta cancelada à mão (a chave fica) não volta. Atendido, falta e cancelado não mudam aqui. Sem salvar; devolve a conta.
    /// </summary>
    /// <param name="motivo">O motivo na trilha da conta lançada (padrão: <see cref="MotivoDaContaDepois"/>).</param>
    /// <param name="valorCombinado">O valor no lugar do preço da tabela (v110: a conta que a falta cancelou volta com o valor dela).</param>
    public static async Task<Titulo?> LancarSeFaltarSemSalvarAsync(IDadosDoFinanceiro dados, Agendamento a, Autor autor, DateTimeOffset agora, DateOnly hoje, Trilha auditar,
        string quando, CancellationToken ct, string? motivo = null, decimal? valorCombinado = null)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        if (a.ConvenioId is not null || !(a.Aberto || a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento)) return null;
        if (await dados.ExisteAsync(dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null), ct).ConfigureAwait(false)) return null;
        if (await PacoteQueCobre.DoAtendimentoAsync(dados, a, hoje, ct).ConfigureAwait(false) is not null) return null;
        return await LancarPrevistaSemSalvarAsync(dados, a, autor, agora, auditar, ct, quando, valorCombinado, motivo ?? MotivoDaContaDepois).ConfigureAwait(false);
    }

    /// <summary>
    /// v111 (correção do gerente): o atendimento que passou de convênio a particular DEPOIS da chegada ganha a conta pelo preço da
    /// tabela, também o já atendido. As mesmas travas: nada com recebimento no balcão ou com pacote que cubra; a chave nunca duplica.
    /// </summary>
    public static async Task<Titulo?> LancarNaCorrecaoSemSalvarAsync(IDadosDoFinanceiro dados, Agendamento a, Autor autor, DateTimeOffset agora, DateOnly hoje, Trilha auditar,
        string motivo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        if (a.ConvenioId is not null) return null;
        if (await dados.ExisteAsync(dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null), ct).ConfigureAwait(false)) return null;
        if (await PacoteQueCobre.DoAtendimentoAsync(dados, a, hoje, ct).ConfigureAwait(false) is not null) return null;
        return await LancarPrevistaSemSalvarAsync(dados, a, autor, agora, auditar, ct, "na correção do gerente", null, motivo).ConfigureAwait(false);
    }

    /// <summary>
    /// v110 (falta desfeita; revisão da Qualidade): a conta que a falta cancelou volta COMO ESTAVA, no mesmo salvar e uma só. O valor
    /// é o da conta cancelada, não o da tabela: o combinado no "Ajustar valor" (R$ 150 com a tabela a R$ 200) não se perde. A cortesia
    /// (zero) volta pela tabela e desce a zero com o mesmo ajuste do "Ajustar valor". Sem conta cancelada pela falta (marcado sem
    /// preço, ou cancelada à mão antes: v104), segue a regra de sempre. Pacote, convênio e pagamento no balcão: nada volta.
    /// </summary>
    public static async Task VoltarDaFaltaSemSalvarAsync(IDadosDoFinanceiro dados, Agendamento a, Autor autor, DateTimeOffset agora, DateOnly hoje, Trilha auditar,
        string motivo, CancellationToken ct, string motivoDaConta = MotivoDaFalta, string quando = "na falta desfeita")
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(auditar);
        var cancelada = $"{ServicoDoBalcao.ChaveDoAtendimento(a.Id)}:cancelado:";
        var daFalta = (await dados.ListarAsync(dados.Consultar<Titulo>().Where(t => t.ChaveDeOrigem != null && t.ChaveDeOrigem.StartsWith(cancelada)
                && t.MotivoDoCancelamento != null && t.MotivoDoCancelamento.StartsWith(motivoDaConta)), ct).ConfigureAwait(false))
            .OrderByDescending(t => t.CanceladoEm).FirstOrDefault();
        var valor = daFalta?.ValorTotal;
        var novo = await LancarSeFaltarSemSalvarAsync(dados, a, autor, agora, hoje, auditar, quando, ct, motivo, valor is > 0m ? valor : null).ConfigureAwait(false);
        if (novo is null || valor != 0m || novo.ValorTotal == 0m) return;
        dados.Adicionar(novo.AbaterDoValor(novo.ValorTotal, hoje, novo.Competencia, ServicoDaTrocaDeAtendimento.OrigemDoAjuste, a.Id, $"Cortesia mantida: {motivo}", autor, agora));
        auditar("titulo.valor-ajustado", nameof(Titulo), novo.Id, "Conta a receber do atendimento voltou como cortesia (R$ 0,00), como estava antes", motivo);
    }

    /// <summary>
    /// A conta a receber prevista do particular, pelo preço da tabela, sem salvar (no mesmo ato de quem chama: a marcação, ou o
    /// pacote cancelado que deixa o horário sem cobertura). Não lança sem preço, sem a categoria do balcão, em mês fechado ou com o
    /// cadastro fora de uso: aí o balcão cobra na chegada. Devolve o título lançado, ou nulo.
    /// </summary>
    /// <param name="valorCombinado">v100: o valor do "Ajustar valor" no lugar do preço da tabela (o particular marcado sem conta).</param>
    /// <param name="liberarCancelada">
    /// v114 (dono, 05/12/2026): na troca e no ajuste, feitos de propósito e com motivo, a conta cancelada à mão solta a chave e a
    /// conta nova entra. Nas regras automáticas (marcação, chegada, passada) continua valendo o que quem cancelou decidiu.
    /// </param>
    public static async Task<Titulo?> LancarPrevistaSemSalvarAsync(IDadosDoFinanceiro dados, Agendamento a, Autor autor, DateTimeOffset agora, Trilha auditar, CancellationToken ct,
        string quando = "na marcação", decimal? valorCombinado = null, string? motivo = null, bool liberarCancelada = false)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(auditar);
        var chave = ServicoDoBalcao.ChaveDoAtendimento(a.Id);
        // v104: a conta cancelada à mão guarda a chave (a regra libera a dela): quem cancelou decidiu, e a chave única recusaria a segunda.
        // v109 (defeito da chegada): a conta lançada neste mesmo ato e ainda não salva também conta (a troca para particular lança no
        // Alinhar e a chegada chama o LancarSeFaltar logo depois; o banco ainda não a vê e a chave única recusava o salvar).
        if (a.ConvenioId is not null || dados.Pendentes<Titulo>().Any(t => t.ChaveDeOrigem == chave)
            || await dados.ExisteAsync(dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chave && (!liberarCancelada || t.CanceladoEm == null)), ct).ConfigureAwait(false))
        {
            return null;
        }

        var canceladas = liberarCancelada ? await dados.ListarAsync(dados.Consultar<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm != null), ct).ConfigureAwait(false) : [];

        var preco = await PrecoAsync(dados, a, ct).ConfigureAwait(false);
        var valor = valorCombinado ?? await ValorDaTabelaAsync(dados, a, preco, ct).ConfigureAwait(false);
        if (valor is not > 0m) return null;
        var categoria = await dados.PrimeiroAsync(dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico).Select(c => c.CategoriaDaReceitaId), ct).ConfigureAwait(false);
        if (categoria is not { } categoriaId) return null;
        if (await MesFechadoAsync(dados, a.Data, ct).ConfigureAwait(false)) return null;
        try
        {
            await ValidacaoDeCadastros.ConferirAsync(dados, NaturezaDoTitulo.Receber, a.PacienteId, categoriaId, null, ct).ConfigureAwait(false);
        }
        catch (RegraVioladaException)
        {
            return null; // cadastro do paciente ou categoria fora de uso: a marcação segue e o balcão cobra na chegada
        }

        var referente = Referente(a, preco, await NomeDoProfissionalAsync(dados, a.ProfissionalId, ct).ConfigureAwait(false));
        var novo = Titulo.Criar(NaturezaDoTitulo.Receber, a.PacienteId, referente, null, categoriaId, a.Data, [new ParcelaPlanejada(valor.Value, a.Data, a.Data)], null, null,
            OrigemDoTitulo.Atendimento, autor, agora, chave);
        foreach (var cancelada in canceladas) cancelada.LiberarChaveDeOrigem();
        dados.Adicionar(novo);
        auditar("titulo.lancado", nameof(Titulo), novo.Id, $"Conta a receber prevista lançada {quando}: {referente}, {Dinheiro.Formatar(valor.Value)}", motivo);
        return novo;
    }

    internal static Task<PrecoDoParticular?> PrecoAsync(IDadosDoFinanceiro dados, Agendamento a, CancellationToken ct) => PrecoDoAgendamentoAsync(dados, a, ct);

    /// <summary>
    /// O preço da tabela para o agendamento, num lugar só (a conta prevista, o balcão, o consultório e o portal): com a especialidade
    /// do profissional e o tipo de atendimento da agenda (dono, 24/11/2026: preço por especialidade e por tipo de atendimento).
    /// </summary>
    public static async Task<PrecoDoParticular?> PrecoDoAgendamentoAsync(IDadosDoFinanceiro dados, Agendamento a, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        var precos = await dados.ListarAsync(dados.Ler<PrecoDoParticular>().Where(p => p.Tipo == a.Tipo), ct).ConfigureAwait(false);
        return PrecoNaLista(precos, a);
    }

    /// <summary>
    /// A mesma escolha de <see cref="PrecoDoAgendamentoAsync"/> sobre preços já lidos (a lista que junta vários agendamentos lê a tabela
    /// UMA vez, DX 11). A lista pode trazer preços de outros tipos: a escolha filtra pelo tipo do agendamento.
    /// </summary>
    internal static PrecoDoParticular? PrecoNaLista(IEnumerable<PrecoDoParticular> precos, Agendamento a)
    {
        // v92: o particular que veio por cartão ou assistência sem ANS paga o preço da tabela desse convênio.
        return PrecoPeloCatalogo(precos.Where(p => p.Tipo == a.Tipo), a.Tipo, a.CodigoDoProcedimento, a.ProfissionalId, a.Data, a.TipoDeAtendimentoId, a.TabelaDoConvenioId);
    }

    /// <summary>
    /// O preço pelo catálogo, num lugar só (o Agendar, a conta prevista, o balcão, o consultório, o portal). v95 (dono, 29/11/2026:
    /// "retirar todo vínculo de especialidade"): o preço é o TIPO de atendimento + a tabela (particular ou o convênio) + a exceção do
    /// profissional dentro do tipo. A especialidade não entra (nem a do profissional, nem a guardada no tipo antigo): o preço antigo
    /// por especialidade foi copiado para o tipo dele (ServicosSemEspecialidade). Sem tipo (agendamento antigo), vale o geral da natureza.
    /// </summary>
    public static Task<PrecoDoParticular?> PrecoPeloCatalogoAsync(IDadosDoFinanceiro dados, IReadOnlyList<PrecoDoParticular> precos, TipoDeAgendamento tipo, string? codigo,
        Guid profissionalId, DateOnly data, Guid? tipoDeAtendimentoId, Guid? convenioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return Task.FromResult(PrecoPeloCatalogo(precos, tipo, codigo, profissionalId, data, tipoDeAtendimentoId, convenioId));
    }

    private static PrecoDoParticular? PrecoPeloCatalogo(IEnumerable<PrecoDoParticular> precos, TipoDeAgendamento tipo, string? codigo, Guid profissionalId, DateOnly data,
        Guid? tipoDeAtendimentoId, Guid? convenioId)
    {
        var id = tipoDeAtendimentoId == Guid.Empty ? null : tipoDeAtendimentoId;
        return TabelaDoParticular.PrecoPara(precos, tipo, codigo, profissionalId, data, null, id, convenioId);
    }

    public const string MotivoDaTabela = "O atendimento passou para a tabela de outro convênio";

    /// <summary>
    /// v92: o particular trocou de tabela (cartão sem ANS, ou voltou à do particular) antes da chegada. A conta prevista SEM
    /// pagamento acompanha o preço da tabela nova no mesmo salvar (valor somado ou abatido, com o ajuste gravado e a trilha); sem
    /// preço na tabela nova, sai (o balcão cobra na chegada). Com pagamento, fica como está: a diferença se acerta no balcão. Sem
    /// conta, entra a prevista pela tabela nova.
    /// </summary>
    public static async Task RefazerPrevistaAsync(IDadosDoFinanceiro dados, Agendamento a, Autor autor, DateTimeOffset agora, DateOnly hoje, Trilha auditar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(auditar);
        var chave = ServicoDoBalcao.ChaveDoAtendimento(a.Id);
        var titulo = await dados.PrimeiroAsync(dados.Consultar<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null), ct).ConfigureAwait(false);
        if (titulo is null)
        {
            await AlinharAsync(dados, a, autor, agora, hoje, auditar, ct).ConfigureAwait(false);
            return;
        }

        if (titulo.Parcelas.Count != 1 || titulo.Parcelas.Any(p => p.ValorBaixado != 0)) return;
        var preco = await PrecoAsync(dados, a, ct).ConfigureAwait(false);
        var valor = await ValorDaTabelaAsync(dados, a, preco, ct).ConfigureAwait(false);
        var antes = titulo.ValorTotal;
        if (valor is not > 0m)
        {
            titulo.Cancelar(MotivoDaTabela, autor, agora);
            titulo.LiberarChaveDeOrigem();
            auditar("titulo.cancelado", nameof(Titulo), titulo.Id, $"Conta a receber do atendimento cancelada: a tabela nova não tem preço para {titulo.Descricao}", MotivoDaTabela);
            return;
        }

        if (valor.Value == antes) return;
        if (valor.Value > antes)
        {
            dados.Adicionar(titulo.DevolverAoValor(valor.Value - antes, hoje, titulo.Competencia, "Tabela", a.Id, MotivoDaTabela, autor, agora));
        }
        else
        {
            dados.Adicionar(titulo.AbaterDoValor(antes - valor.Value, hoje, titulo.Competencia, "Tabela", a.Id, MotivoDaTabela, autor, agora));
        }

        titulo.DefinirDescricao(Referente(a, preco, await NomeDoProfissionalAsync(dados, a.ProfissionalId, ct).ConfigureAwait(false)), titulo.Documento);
        auditar("titulo.valor", nameof(Titulo), titulo.Id, $"Conta a receber do atendimento acompanhou a troca de tabela: de {Dinheiro.Formatar(antes)} para {Dinheiro.Formatar(valor.Value)}", MotivoDaTabela);
    }

    /// <summary>A especialidade do profissional (a do cadastro de especialidades); nula sem cadastro.</summary>
    public static async Task<string?> EspecialidadeAsync(IDadosDoFinanceiro dados, Guid profissionalId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return await dados.PrimeiroAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId).Select(p => p.Especialidade), ct).ConfigureAwait(false);
    }

    /// <summary>O valor da tabela para o balcão: a consulta mais os procedimentos marcados no consultório (mesma conta da finalização).</summary>
    internal static async Task<decimal?> ValorDaTabelaAsync(IDadosDoFinanceiro dados, Agendamento a, PrecoDoParticular? preco, CancellationToken ct)
    {
        // v109: o que a recepção acrescentou já está na conta do extra (cobrado no ato): a tabela da consulta não o soma de novo.
        var procedimentos = await dados.ListarAsync(ProcedimentosQueSomam(dados).Where(p => p.AgendamentoId == a.Id), ct).ConfigureAwait(false);
        // v95 (dono, 29/11: "Retira isso de retorno grátis"): o retorno é um tipo comum e cobra o preço dele na tabela (que pode ser R$ 0,00).
        return Dominio.Consultorio.RegrasDosProcedimentos.ValorNoBalcao(preco?.Valor, procedimentos);
    }

    /// <summary>Os procedimentos que somam no valor da tabela (o filtro de <see cref="ValorDaTabelaAsync"/>, num lugar só).</summary>
    internal static IQueryable<Dominio.Consultorio.ProcedimentoNoAtendimento> ProcedimentosQueSomam(IDadosDoFinanceiro dados) =>
        dados.Ler<Dominio.Consultorio.ProcedimentoNoAtendimento>().Where(p => p.Ativo && !p.AcrescentadoNaRecepcao);

    internal static string Referente(Agendamento a, PrecoDoParticular? preco, string profissional) =>
        $"{NomeNoRecibo(preco?.Descricao) ?? Agendamento.Rotulo(a.Tipo)} com {profissional} em {a.Data:dd/MM/yyyy}";

    /// <summary>
    /// v117 (Qualidade, Q13): o preço geral do tipo ("Consulta (qualquer)", da tabela antiga) não leva o "(qualquer)" ao recibo nem a
    /// Entradas e saídas: o nome é o do tipo ("Consulta"). O "(qualquer)" é da tela de Serviços e preços, não do paciente.
    /// </summary>
    internal static string? NomeNoRecibo(string? descricao) =>
        descricao is { } d && d.EndsWith(SufixoDoGeral, StringComparison.Ordinal) ? d[..^SufixoDoGeral.Length] : descricao;

    private const string SufixoDoGeral = " (qualquer)";

    /// <summary>O que a frase mostra quando o profissional não é achado.</summary>
    internal const string ProfissionalSemNome = "o profissional";

    internal static async Task<string> NomeDoProfissionalAsync(IDadosDoFinanceiro dados, Guid id, CancellationToken ct) =>
        await dados.PrimeiroAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == id).Select(p => p.Nome), ct).ConfigureAwait(false) ?? ProfissionalSemNome;

    /// <summary>
    /// v114 (bloco 3, h): a tabela que dá o preço do atendimento, para as frases de "sem preço": "A tabela do particular" ou
    /// "A tabela de [convênio sem ANS]" (a assistência, o cartão). Antes a frase culpava sempre a do particular.
    /// </summary>
    public static async Task<string> TabelaDoAtendimentoAsync(IDadosDoFinanceiro dados, Agendamento a, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        if (a.TabelaDoConvenioId is not { } id) return "A tabela do particular";
        var nome = await dados.PrimeiroAsync(from c in dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == id)
            join p in dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            select p.Nome, ct).ConfigureAwait(false);
        return nome is null ? "A tabela do convênio" : $"A tabela de {nome}";
    }

    private static async Task<string> ReferenteAsync(IDadosDoFinanceiro dados, Agendamento a, CancellationToken ct) =>
        Referente(a, await PrecoAsync(dados, a, ct).ConfigureAwait(false), await NomeDoProfissionalAsync(dados, a.ProfissionalId, ct).ConfigureAwait(false));

    private static Task<bool> MesFechadoAsync(IDadosDoFinanceiro dados, DateOnly data, CancellationToken ct) =>
        dados.ExisteAsync(dados.Ler<FechamentoDeMes>().Where(f => f.Ano == data.Year && f.Mes == data.Month && f.ReabertoEm == null), ct);
}
