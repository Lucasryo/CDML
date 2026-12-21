using System.Globalization;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Repasses aos profissionais sobre as guias de convênio (docs/decisoes/financeiro-repasses.md). O
/// cálculo mora no domínio (<see cref="MotorDeRepasse"/>); aqui se juntam os dados, se monta a prévia
/// em frase e se fecha: as linhas e a conta a pagar entram no mesmo salvamento, com a trilha.
/// O profissional é o do cadastro de profissionais da clínica; as guias dele são as que levam o mesmo
/// registro no conselho (sigla, número e UF), que é o que a guia copia no atendimento.
/// </summary>
public sealed partial class ServicoDeRepasses(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    Repasses.ISessoesDePacoteParaRepasse? sessoesDePacote = null, CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeRepasses
{
    private readonly Repasses.ISessoesDePacoteParaRepasse pacotes = sessoesDePacote ?? new Repasses.SemSessoesDePacote();

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly SituacaoDaGuia[] Faturadas =
        [SituacaoDaGuia.Baixada, SituacaoDaGuia.Paga, SituacaoDaGuia.Glosada, SituacaoDaGuia.EmRecurso, SituacaoDaGuia.Perda];

    /// <summary>Chave da conta a pagar do repasse (única entre os títulos): um por profissional e competência.</summary>
    public static string ChaveDoTitulo(Guid profissionalId, int ano, int mes) =>
        string.Create(CultureInfo.InvariantCulture, $"repasse:{profissionalId:N}:{ano:0000}-{mes:00}");

    /// <summary>
    /// Chave da conta a pagar do repasse do dia (item 18): o dia pode ter mais de um fechamento, por isso leva também o fechamento.
    /// </summary>
    public static string ChaveDoTituloDoDia(Guid profissionalId, DateOnly dia, Guid fechamentoId) =>
        string.Create(CultureInfo.InvariantCulture, $"repasse:{profissionalId:N}:{dia:yyyy-MM-dd}:{fechamentoId:N}");

    // ───────────── Regras ─────────────

    public async Task<IReadOnlyList<RegraDeRepasseNaLista>> ListarRegrasAsync(bool incluirEncerradas = false, CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>(), ct).ConfigureAwait(false);
        var profissionais = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nome);
        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        return regras
            .Where(r => incluirEncerradas || r.ValeApartirDe(hoje))
            .Select(r => new RegraDeRepasseNaLista(r.Id, r.ProfissionalId, profissionais.GetValueOrDefault(r.ProfissionalId, "Profissional"), Alcance(r, convenios), r.EmFrase(),
                r.Tipo, r.Valor, r.Base, r.VigenteDe, r.VigenteAte, r.VigenteEm(hoje), r.CriadaPorNome) { Origem = r.Origem, TipoDoAtendimento = r.TipoDoAtendimento, CalculoDoParticular = r.CalculoDoParticular })
            .OrderBy(r => r.Profissional, StringComparer.Create(PtBr, ignoreCase: true))
            .ThenByDescending(r => r.VigenteAte is null)
            .ThenByDescending(r => r.VigenteDe)
            .ThenBy(r => r.Alcance, StringComparer.Create(PtBr, ignoreCase: true))
            .ToList();
    }

    public async Task<OpcoesDeRegraDeRepasse> OpcoesParaRegraAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).OrderBy(p => p.Nome).Select(p => new OpcaoDeLista(p.Id, p.Nome, null)), ct).ConfigureAwait(false);
        var convenios = (await NomesDosConveniosAsync(ct).ConfigureAwait(false))
            .Select(c => new OpcaoDeLista(c.Key, c.Value)).OrderBy(c => c.Rotulo, StringComparer.Create(PtBr, ignoreCase: true)).ToList();
        return new OpcoesDeRegraDeRepasse(profissionais, convenios, await ProcedimentosParaRegraAsync(ct).ConfigureAwait(false))
        {
            ConveniosDoBalcao = await ConveniosDoBalcaoAsync(ct).ConfigureAwait(false),
        };
    }

    /// <summary>Os convênios sem guia (cartão ou assistência): o atendimento deles é particular no dinheiro.</summary>
    private async Task<IReadOnlyList<Guid>> ConveniosDoBalcaoAsync(CancellationToken ct) =>
        await Dados.ListarAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => !c.EhOperadoraAns).Select(c => c.Id), ct).ConfigureAwait(false);

    /// <summary>
    /// Todos os procedimentos que a clínica usa, sem repetição (rodada v86; antes só a TUSS dos convênios, e a clínica é particular):
    /// os tipos de atendimento (Consulta, Retorno, Exame e os do cadastro), os itens com código da tabela do particular e os TUSS. O
    /// item do particular sem código é o próprio tipo de atendimento (não se repete). Código que está nas duas tabelas aparece uma vez,
    /// nos dois "Vale para".
    /// </summary>
    private async Task<List<OpcaoDeProcedimento>> ProcedimentosParaRegraAsync(CancellationToken ct)
    {
        var porNome = StringComparer.Create(PtBr, ignoreCase: true);
        const string Tipo = "Tipo de atendimento";
        var hoje = Hoje;
        var opcoes = new Dictionary<string, OpcaoDeProcedimento>(StringComparer.Ordinal);
        void Por(OpcaoDeProcedimento o) => opcoes.TryAdd(o.Codigo, o);

        // 1. Os tipos: a natureza (Consulta, Retorno, Exame) e os do cadastro com outro nome (o "Consulta" do cadastro é a natureza).
        var naturezas = Enum.GetValues<TipoDeAgendamento>().ToDictionary(n => n, NomeDoTipo);
        foreach (var (natureza, nome) in naturezas)
        {
            Por(new OpcaoDeProcedimento(EscolhaDoProcedimento.DaNatureza(natureza), nome, GrupoDoProcedimento.TipoDeAtendimento, Tipo, NoParticular: true, NoConvenio: false));
        }

        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo && t.Local == LocalDoAtendimento.NaClinica).Select(t => new { t.Id, t.Nome }), ct)
            .ConfigureAwait(false);
        var tiposComOutroNome = tipos.Where(t => !naturezas.Values.Contains(t.Nome.Trim(), porNome)).ToList();
        foreach (var t in tiposComOutroNome)
        {
            Por(new OpcaoDeProcedimento(EscolhaDoProcedimento.DoTipo(t.Id), t.Nome.Trim(), GrupoDoProcedimento.TipoDeAtendimento, Tipo, NoParticular: true, NoConvenio: false));
        }

        // 2. A tabela do particular (vigente): o item com código é um procedimento; sem código, é o tipo (já listado acima).
        var particular = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.CodigoDoProcedimento != null && p.ConvenioId == null && (p.VigenteAte == null || p.VigenteAte >= hoje))
            .Select(p => new { Codigo = p.CodigoDoProcedimento!, p.Descricao, p.VigenteDe }), ct).ConfigureAwait(false);
        var codigosDoParticular = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in particular.GroupBy(p => p.Codigo))
        {
            codigosDoParticular.Add(g.Key);
            Por(new OpcaoDeProcedimento(g.Key, g.OrderByDescending(p => p.VigenteDe).First().Descricao, GrupoDoProcedimento.Particular, $"Particular · cód. {g.Key}",
                NoParticular: true, NoConvenio: false));
        }

        // 3. Os TUSS dos convênios, como antes. O código que também é do particular vira uma opção só, nos dois.
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDeProcedimento>().Select(p => new { p.CodigoTuss, p.Descricao, p.VigenteDe }), ct).ConfigureAwait(false);
        foreach (var g in precos.GroupBy(p => p.CodigoTuss))
        {
            if (opcoes.TryGetValue(g.Key, out var doParticular))
            {
                opcoes[g.Key] = doParticular with { Apoio = $"Particular e TUSS {g.Key}", NoConvenio = true };
                continue;
            }

            Por(new OpcaoDeProcedimento(g.Key, g.OrderByDescending(p => p.VigenteDe).First().Descricao, GrupoDoProcedimento.Convenio, $"TUSS {g.Key}",
                NoParticular: codigosDoParticular.Contains(g.Key), NoConvenio: true));
        }

        return [.. opcoes.Values.OrderBy(o => o.Grupo).ThenBy(o => o.Descricao, porNome)];
    }

    public Task<Resultado<Guid>> IncluirRegraAsync(NovaRegraDeRepasse regra, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.ConfigurarRepasses, async () =>
        {
            ArgumentNullException.ThrowIfNull(regra);
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == regra.ProfissionalId), "Escolha o profissional.", "profissional", ct).ConfigureAwait(false);
            string? nomeDoConvenio = null;
            if (regra.ConvenioId is { } convenioId)
            {
                nomeDoConvenio = (await NomesDosConveniosAsync(ct).ConfigureAwait(false)).GetValueOrDefault(convenioId)
                    ?? throw new NaoEncontradoException("Convênio não encontrado: escolha de novo.", "convenio");
            }

            // O procedimento escolhido: um código, um tipo de atendimento do cadastro ou a natureza (rodada v86).
            var (codigoEscolhido, tipoDeAtendimentoId, natureza) = EscolhaDoProcedimento.Ler(regra.CodigoDoProcedimento);
            var codigo = codigoEscolhido ?? string.Empty;
            string? descricao = null;
            var origem = regra.Origem;
            if (tipoDeAtendimentoId is not null || natureza is not null || (regra.ConvenioId is not null && regra.TipoDoAtendimento is not null))
            {
                // v120: vale no particular e no convênio sem guia (cartão ou assistência), que paga no balcão. Guia não tem tipo.
                if (regra.ConvenioId is { } doTipo ? !(await ConveniosDoBalcaoAsync(ct).ConfigureAwait(false)).Contains(doTipo) : origem == OrigemDaRegra.Convenio)
                {
                    throw new RegraVioladaException("Tipo de atendimento só vale para o particular e para convênio sem guia: escolha esse convênio, \"Só o particular\" ou um procedimento TUSS.",
                        "procedimento");
                }

                if (natureza is not null && regra.TipoDoAtendimento is { } outro && outro != natureza)
                {
                    throw new RegraVioladaException("O procedimento e o atendimento escolhidos são diferentes: deixe um só.", "procedimento");
                }

                if (regra.ConvenioId is null) origem = OrigemDaRegra.Particular; // tipo de atendimento só existe no balcão
            }

            if (tipoDeAtendimentoId is { } tipoId)
            {
                descricao = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipoId).Select(t => t.Nome), ct).ConfigureAwait(false)
                    ?? throw new NaoEncontradoException("Tipo de atendimento não encontrado: escolha de novo.", "procedimento");
            }

            if (codigo.Length > 0)
            {
                descricao = await Dados.PrimeiroAsync(Dados.Ler<PrecoDeProcedimento>().Where(p => p.CodigoTuss == codigo).OrderByDescending(p => p.VigenteDe).Select(p => p.Descricao), ct).ConfigureAwait(false)
                    ?? await Dados.PrimeiroAsync(Dados.Ler<CDML.Dominio.Recepcao.PrecoDoParticular>().Where(p => p.CodigoDoProcedimento == codigo).OrderByDescending(p => p.VigenteDe).Select(p => p.Descricao), ct).ConfigureAwait(false)
                    ?? throw new RegraVioladaException("Este procedimento não está em nenhuma tabela de preço: confira o código.", "procedimento");
            }

            var nova = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(profissional.Id, regra.ConvenioId, codigo, descricao, regra.Tipo, regra.Valor,
                origem == OrigemDaRegra.Particular ? BaseDoRepasse.Recebido : regra.Base, regra.VigenteDe, origem, natureza ?? regra.TipoDoAtendimento, regra.CalculoDoParticular,
                tipoDeAtendimentoId), Autor, Agora);
            var doProfissional = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == profissional.Id), ct).ConfigureAwait(false);
            var emConflito = doProfissional.Where(r => r.TemOMesmoAlcance(nova.ProfissionalId, nova.ConvenioId, nova.CodigoDoProcedimento, nova.Origem, nova.TipoDoAtendimento,
                    nova.TipoDeAtendimentoId) && r.ValeApartirDe(nova.VigenteDe))
                .OrderBy(r => r.VigenteDe).FirstOrDefault();
            if (emConflito is not null)
            {
                throw new RegraVioladaException(
                    $"{profissional.Nome} já tem regra para este alcance desde {emConflito.VigenteDe:dd/MM/yyyy} ({emConflito.EmFrase()}): encerre-a com data antes de {nova.VigenteDe:dd/MM/yyyy}, ou comece a nova depois dela.",
                    "vigenteDe");
            }

            Dados.Adicionar(nova);
            var alcance = Alcance(nova, nomeDoConvenio is null ? [] : new Dictionary<Guid, string> { [regra.ConvenioId!.Value] = nomeDoConvenio });
            Auditar("repasse.regra.incluida", nameof(RegraDeRepasse), nova.Id,
                $"Regra de repasse de {profissional.Nome}: {nova.EmFrase()}, {alcance.ToLower(PtBr)}, a partir de {nova.VigenteDe:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return nova.Id;
        }, ct);

    public Task<Resultado> EncerrarRegraAsync(Guid regraId, DateOnly ultimoDia, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.ConfigurarRepasses, async () =>
        {
            var regra = await ObterAsync(Dados.Consultar<RegraDeRepasse>().Where(r => r.Id == regraId), "Regra não encontrada: recarregue a lista.", null, ct).ConfigureAwait(false);
            regra.Encerrar(ultimoDia, Autor, Agora);
            var nome = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == regra.ProfissionalId).Select(p => p.Nome), ct).ConfigureAwait(false);
            Auditar("repasse.regra.encerrada", nameof(RegraDeRepasse), regra.Id, $"Regra de repasse de {nome} ({regra.EmFrase()}) encerrada: vale até {ultimoDia:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ───────────── Competência ─────────────

    public async Task<bool> PodeTerAFecharAsync(int ano, int mes, CancellationToken ct = default)
    {
        ExigirVer();
        return await Dados.ExisteAsync(Dados.Ler<RegraDeRepasse>(), ct).ConfigureAwait(false)
            || await Dados.ExisteAsync(Dados.Ler<AjusteDeRepasse>().Where(a => a.Ano == ano && a.Mes == mes && a.CanceladoEm == null && a.Valor > 0), ct).ConfigureAwait(false);
    }

    public async Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default)
    {
        ExigirVer();
        var fim = FechamentoDeRepasse.FimDaCompetencia(ano, mes);
        var inicio = new DateOnly(ano, mes, 1);
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>(), ct).ConfigureAwait(false);
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>(), ct).ConfigureAwait(false);
        var guias = await GuiasPendentesAsync(fim, null, ct).ConfigureAwait(false);
        // Uma leitura só: os fechamentos vigentes do mês (o do mês e os do dia, item 18), separados em memória.
        var vigentes = await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.Ano == ano && f.Mes == mes && f.EstornadoEm == null)
            .Select(f => new { f.ProfissionalId, f.Total, f.TituloId, f.Dia }), ct).ConfigureAwait(false);
        var fechamentos = vigentes.Where(f => f.Dia == null).ToList();
        var porDia = vigentes.Where(f => f.Dia != null).GroupBy(f => f.ProfissionalId).ToDictionary(g => g.Key, g => g.Sum(f => f.Total));

        var porRegistro = guias.ToLookup(Registro);
        var linhas = new List<ProfissionalNoRepasse>();
        decimal aFechar = 0, fica = 0;
        int profissionaisAFechar = 0, guiasQueFicam = 0, guiasSemRegra = 0, convenioAReceber = 0;
        var desativados = await ComCadastroDesativadoAsync(profissionais.Select(p => p.Id).ToList(), ct).ConfigureAwait(false);
        var semGuia = await ConvenioSemGuiaFaturadaAsync(inicio, fim, ct).ConfigureAwait(false);
        foreach (var p in profissionais)
        {
            var fechadoNoDia = porDia.GetValueOrDefault(p.Id);
            var (aCaminho, valorACaminho) = semGuia.GetValueOrDefault(p.Id);
            convenioAReceber += aCaminho;
            fica += valorACaminho;
            if (fechamentos.FirstOrDefault(f => f.ProfissionalId == p.Id) is { } fechado)
            {
                linhas.Add(new ProfissionalNoRepasse(p.Id, p.Nome, null, fechado.Total, SituacaoDoRepasse.Fechado, 0)
                {
                    FechadoNoDia = fechadoNoDia, ConvenioAReceber = aCaminho, ValorConvenioAReceber = valorACaminho,
                });
                continue;
            }

            // O que os fechamentos do dia levaram já está nas chaves fechadas: o cálculo do mês traz só o que falta.
            var (calculo, _) = await CalcularTudoAsync(p, ano, mes, regras.Where(r => r.ProfissionalId == p.Id).ToList(), porRegistro[Registro(p)], ct).ConfigureAwait(false);
            // R2-3: o particular de fora de outro mês não põe o profissional na lista do mês (a linha ficaria sem frase).
            var doParticular = calculo.ParticularDeFora.Where(x => x.Data >= inicio && x.Data <= fim).ToList();
            if (calculo.Linhas.Count == 0 && calculo.DeFora.Count == 0 && calculo.Producao.Count == 0 && doParticular.Count == 0 && fechadoNoDia == 0 && aCaminho == 0)
            {
                continue;
            }

            var semRegraDoConvenio = calculo.DeFora.Where(g => g.Motivo == MotivoDeFicarDeFora.SemRegra).ToList();
            var semRegra = semRegraDoConvenio.Count;
            var esperam = calculo.DeFora.Where(g => g.Motivo != MotivoDeFicarDeFora.SemRegra).ToList();
            guiasSemRegra += semRegra;
            guiasQueFicam += esperam.Count;
            convenioAReceber += esperam.Count;
            fica += esperam.Sum(g => g.ValorDaGuia);
            if (calculo.Total > 0)
            {
                aFechar += calculo.Total;
                profissionaisAFechar++;
            }

            // Quem já tem regra do particular que só começa depois: o que veio antes dela não pede regra nova, só é dito.
            // v122 (A13): um atendimento pago em dois recibos dava duas entradas; conta-se o atendimento, como no RDO e em "Com repasse".
            // v122 (R2-3): as frases da linha contam só os atendimentos do mês escolhido. O de mês anterior, sem regra na data dele,
            // não entra nunca neste mês e aparecia todo mês ("9 de antes de 01/12" em dezembro, que nenhum atendimento de dezembro é).
            var semRegraDoParticular = DoMes(doParticular, MotivoDoParticularDeFora.SemRegra);
            var semPagamento = DoMes(doParticular, MotivoDoParticularDeFora.AguardandoPagamento);
            var comecaEm = FrasesDoQueFicaFora.ComecaEm(regras.Where(r => r.ProfissionalId == p.Id));
            var antesDaRegra = semRegraDoParticular.Where(x => FrasesDoQueFicaFora.AntesDaRegra(x, comecaEm)).ToList();
            var antes = antesDaRegra.Count;
            var particularSemRegra = semRegraDoParticular.Count - antes;
            guiasSemRegra += particularSemRegra;
            var situacao = calculo.Total > 0 ? SituacaoDoRepasse.AFechar : fechadoNoDia > 0 ? SituacaoDoRepasse.FechadoNoDia : SituacaoDoRepasse.SemValor;
            linhas.Add(new ProfissionalNoRepasse(p.Id, p.Nome, null, calculo.Total, situacao, semRegra + particularSemRegra)
            {
                FechadoNoDia = fechadoNoDia,
                SemRegraDoConvenio = semRegra,
                AntesDaRegra = antes,
                RegraDesde = antes > 0 ? comecaEm : null,
                ValorSemRegra = semRegraDoConvenio.Sum(g => g.ValorDaGuia) + semRegraDoParticular.Where(x => !antesDaRegra.Contains(x)).Sum(x => x.Valor),
                ValorAntesDaRegra = antesDaRegra.Sum(x => x.Valor),
                SemPagamento = semPagamento.Count,
                ValorSemPagamento = semPagamento.Sum(x => x.Valor),
                ConvenioAReceber = esperam.Count + aCaminho,
                ValorConvenioAReceber = esperam.Sum(g => g.ValorDaGuia) + valorACaminho,
                CadastroDesativado = calculo.Total > 0 && desativados.ContainsKey(p.Id),
                DoParticular = calculo.TotalDoParticular,
                DoConvenio = calculo.TotalDoConvenio,
                Atendimentos = calculo.Producao.Where(l => l.Origem == OrigemDaProducao.Particular).Select(l => l.AgendamentoId).Distinct().Count()
                    + calculo.Producao.Count(l => l.Origem == OrigemDaProducao.SessaoDePacote) + calculo.Linhas.Select(l => l.GuiaId).Distinct().Count(),
            });
        }

        var titulos = vigentes.Select(f => f.TituloId).ToList();
        var emAberto = titulos.Count == 0
            ? []
            : await Dados.ListarAsync(
                from parcela in Dados.Ler<Parcela>()
                join titulo in Dados.Ler<Titulo>() on parcela.TituloId equals titulo.Id
                where titulos.Contains(titulo.Id) && titulo.CanceladoEm == null && parcela.ValorBaixado < parcela.Valor
                select new { Saldo = parcela.Valor - parcela.ValorBaixado, parcela.Vencimento }, ct).ConfigureAwait(false);

        var registros = profissionais.Select(Registro).ToHashSet();
        var fechadoPorDia = porDia.Values.Sum();
        return new ResumoDosRepasses(ano, mes, aFechar + fechamentos.Sum(f => f.Total) + fechadoPorDia, aFechar, profissionaisAFechar,
            emAberto.Sum(p => p.Saldo), emAberto.Count == 0 ? null : emAberto.Min(p => p.Vencimento), fica, guiasQueFicam, guiasSemRegra,
            guias.Count(g => !registros.Contains(Registro(g))),
            linhas.OrderBy(l => l.Situacao == SituacaoDoRepasse.SemValor).ThenBy(l => l.Nome, StringComparer.Create(PtBr, ignoreCase: true)).ToList())
        {
            FechadoPorDia = fechadoPorDia,
            ConvenioAReceber = convenioAReceber,
        };
    }

    public async Task<PreviaDoRepasse?> CalcularPreviaAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default)
    {
        ExigirVer();
        var fim = FechamentoDeRepasse.FimDaCompetencia(ano, mes);
        var profissional = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId), ct).ConfigureAwait(false);
        if (profissional is null)
        {
            return null;
        }

        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == profissionalId), ct).ConfigureAwait(false);
        var frase = RegraEmFrase(regras, convenios, fim, $"no fim de {GuardiaoDoPeriodo.NomeDoMes(ano, mes).ToLower(PtBr)}");
        // Uma leitura: os fechamentos do mês (Dia nulo) e os do dia deste mês (item 18), separados em memória.
        var daCompetencia = await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.ProfissionalId == profissionalId && f.Ano == ano && f.Mes == mes), ct).ConfigureAwait(false);
        var doMes = daCompetencia.Where(f => !f.EhDoDia).ToList();
        var estornados = Estornados(doMes);
        var fechamento = doMes.FirstOrDefault(f => f.Vigente);
        var doDia = daCompetencia.Where(f => f.EhDoDia && f.Vigente).ToList();
        var contas = await ContasDosRepassesAsync([.. doDia.Select(f => f.TituloId), .. fechamento is null ? Array.Empty<Guid>() : [fechamento.TituloId]], ct).ConfigureAwait(false);
        var fechadosNoDia = FechamentosDoDia(doDia, contas);
        if (fechamento is not null)
        {
            var conta = contas.GetValueOrDefault(fechamento.TituloId);
            return new PreviaDoRepasse(profissional.Id, profissional.Nome, null, ano, mes, SituacaoDoRepasse.Fechado, frase,
                Origens(fechamento.Itens.Select(i => i.ComoLinha()), convenios), [], fechamento.Total, null, [],
                new RepasseFechado(fechamento.Id, fechamento.FechadoEm, fechamento.FechadoPorNome, fechamento.TituloId, conta?.Vencimento)
                {
                    AguardaAprovacao = conta?.AguardaAprovacao == true,
                    Paga = conta?.Paga == true,
                    Conta = conta?.Descricao,
                })
            {
                Estornados = estornados,
                Producao = fechamento.Producao.Select(i => i.ComoLinha()).OrderBy(l => l.Data).ThenBy(l => l.Detalhe, StringComparer.Ordinal).ToList(),
                Guias = fechamento.Itens.Select(i => i.ComoLinha()).ToList(),
                TotalDoConvenio = fechamento.Itens.Sum(i => i.Valor),
                FechadosNoDia = fechadosNoDia,
                Convenios = convenios,
            };
        }

        var (calculo, ajustes) = await CalcularTudoAsync(profissional, ano, mes, regras, await GuiasPendentesAsync(fim, profissional, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        var impedimento = FechamentoDeRepasse.ImpedimentoDeData(ano, mes, Hoje)
            ?? (calculo.Total > 0 ? await CadastroDesativadoAsync(profissional, ct).ConfigureAwait(false) : fechadosNoDia.Count > 0 ? FraseTudoFechadoPorDia : FraseNadaAFecharNoMes);
        var categorias = await CategoriasParaPagarAsync(ct).ConfigureAwait(false);
        var situacao = calculo.Total > 0 ? SituacaoDoRepasse.AFechar : fechadosNoDia.Count > 0 ? SituacaoDoRepasse.FechadoNoDia : SituacaoDoRepasse.SemValor;
        return new PreviaDoRepasse(profissional.Id, profissional.Nome, null, ano, mes,
            situacao, frase, Origens(calculo.Linhas, convenios), DeFora(calculo.DeFora), calculo.Total,
            impedimento, categorias, null)
        {
            Estornados = estornados,
            Producao = calculo.Producao.OrderBy(l => l.Data).ThenBy(l => l.Detalhe, StringComparer.Ordinal).ToList(),
            Guias = calculo.Linhas,
            TotalDoConvenio = calculo.TotalDoConvenio,
            ParticularDeFora = ParticularDeFora(calculo.ParticularDeFora, "mês", profissional.Nome, FrasesDoQueFicaFora.ComecaEm(regras)),
            Ajustes = ajustes.Select(a => new AjusteNaTela(a.Id, a.Valor, a.Motivo, a.CriadoPorNome, a.CriadoEm)).ToList(),
            FechadosNoDia = fechadosNoDia,
            Convenios = convenios,
        };
    }

    public Task<Resultado<Guid>> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses, async () => (await FecharUmAsync(pedido, null, ct).ConfigureAwait(false)).FechamentoId, ct);

    /// <summary>
    /// O fechamento de UM profissional, a regra num lugar só: o fechamento individual e o lote (ServicoDeRepasses.Lote.cs) passam
    /// por aqui. Grava as linhas, a conta a pagar e a trilha no mesmo salvamento; com <paramref name="lote"/>, a trilha leva também a
    /// linha que liga este fechamento ao lote (a chave de idempotência), no mesmo salvamento.
    /// </summary>
    /// <param name="valorDaPrevia">No lote: o total que a pessoa confirmou na prévia. Se o recálculo der outro valor, nada é gravado.</param>
    private async Task<(Guid FechamentoId, decimal Total)> FecharUmAsync(PedidoDeFechamentoDeRepasse pedido, LoteEmCurso? lote, CancellationToken ct, decimal? valorDaPrevia = null)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var fim = FechamentoDeRepasse.FimDaCompetencia(pedido.Ano, pedido.Mes);
        var nomeDoMes = GuardiaoDoPeriodo.NomeDoMes(pedido.Ano, pedido.Mes).ToLower(PtBr);
        var profissional = await ObterAsync(Dados.Consultar<ProfissionalDaClinica>().Where(p => p.Id == pedido.ProfissionalId), "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
        await RecusarSeJaFechadoAsync(profissional.Id, profissional.Nome, pedido.Ano, pedido.Mes, ct).ConfigureAwait(false);

        if (FechamentoDeRepasse.ImpedimentoDeData(pedido.Ano, pedido.Mes, Hoje) is { } cedo)
        {
            throw new RegraVioladaException(cedo, "mes");
        }

        var vencimento = ConferirVencimento(pedido.Vencimento);

        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == profissional.Id), ct).ConfigureAwait(false);
        var (calculo, _) = await CalcularTudoAsync(profissional, pedido.Ano, pedido.Mes, regras, await GuiasPendentesAsync(fim, profissional, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

        if (calculo.Total <= 0)
        {
            // Entre a conferência acima e a leitura das guias, outro envio pode ter fechado: a frase certa é "já foi fechado".
            await RecusarSeJaFechadoAsync(profissional.Id, profissional.Nome, pedido.Ano, pedido.Mes, ct).ConfigureAwait(false);
            var (ano, mes, id) = (pedido.Ano, pedido.Mes, profissional.Id);
            var tudoPorDia = await Dados.ExisteAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.ProfissionalId == id && f.Ano == ano && f.Mes == mes && f.Dia != null && f.EstornadoEm == null), ct)
                .ConfigureAwait(false);
            throw new RegraVioladaException(tudoPorDia ? FraseTudoFechadoPorDia : FraseNadaAFecharNoMes, "mes");
        }

        if (valorDaPrevia is { } confirmado && confirmado != calculo.Total)
        {
            throw new RegraVioladaException(PedidoDeFechamentoEmLote.FraseValorMudou, "profissionais");
        }

        await RecusarNaConferenciaAsync(calculo, ct).ConfigureAwait(false);   // issue #10: o bloqueio da conferência, de novo no servidor
        var (contraparteId, categoriaId) = await QuemRecebeECategoriaAsync(profissional, pedido.CategoriaId, ct).ConfigureAwait(false);
        var competencia = await CompetenciaDaContaAsync(pedido.Ano, pedido.Mes, "mes", ct).ConfigureAwait(false);
        var fechamento = FechamentoDeRepasse.Fechar(profissional.Id, pedido.Ano, pedido.Mes, calculo, contraparteId, Hoje, Autor, Agora);
        try
        {
            await GravarFechamentoAsync(fechamento, profissional.Nome, categoriaId, competencia, vencimento, $"Repasse de {nomeDoMes} · {profissional.Nome}",
                ChaveDoTitulo(profissional.Id, pedido.Ano, pedido.Mes), lote, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is RegistroRepetidoException or GravacaoConcorrenteException)
        {
            // Outro envio da mesma competência gravou primeiro (duplo clique, duas pessoas): nada deste entrou.
            Dados.Descartar();
            await RecusarSeJaFechadoAsync(pedido.ProfissionalId, profissional.Nome, pedido.Ano, pedido.Mes, ct).ConfigureAwait(false);
            throw;
        }

        return (fechamento.Id, fechamento.Total);
    }

    /// <summary>Fechar o mês sem valor: nada calculado.</summary>
    internal const string FraseNadaAFecharNoMes = "Não há valor de repasse a fechar neste mês.";

    /// <summary>Fechar o mês sem valor porque tudo já foi fechado por dia (item 18): nenhuma conta nova.</summary>
    internal const string FraseTudoFechadoPorDia = "Não há valor de repasse a fechar neste mês: tudo já foi fechado por dia.";

    /// <summary>
    /// A competência da conta a pagar: a do repasse, ou o mês de hoje se aquela já foi fechada no financeiro (ajuste no mês aberto),
    /// como no recebível do convênio. O fechamento do dia segue a mesma regra, pelo mês do dia.
    /// </summary>
    private async Task<DateOnly> CompetenciaDaContaAsync(int ano, int mes, string campo, CancellationToken ct)
    {
        var competencia = new DateOnly(ano, mes, 1);
        try
        {
            await ConferirPeriodoAsync(competencia, campo, ct).ConfigureAwait(false);
        }
        catch (PeriodoFechadoException)
        {
            competencia = new DateOnly(Hoje.Year, Hoje.Month, 1);
            await ConferirPeriodoAsync(competencia, campo, ct).ConfigureAwait(false);
        }

        return competencia;
    }

    /// <summary>
    /// Grava o fechamento (do mês ou do dia), a conta a pagar e a trilha no mesmo salvamento; com <paramref name="lote"/>, também a
    /// linha que liga o fechamento ao lote. Quem chama trata o envio repetido (índices únicos).
    /// </summary>
    private async Task GravarFechamentoAsync(FechamentoDeRepasse fechamento, string nome, Guid categoriaId, DateOnly competencia, DateOnly vencimento, string descricao,
        string chave, LoteEmCurso? lote, CancellationToken ct)
    {
        var titulo = Titulo.Criar(NaturezaDoTitulo.Pagar, fechamento.ContraparteId, descricao, null, categoriaId, competencia,
            [new ParcelaPlanejada(fechamento.Total, vencimento, calendario.ProximoDiaUtil(vencimento))], null, null, OrigemDoTitulo.Repasse, Autor, Agora, chave);
        fechamento.LigarAoTitulo(titulo.Id);
        Dados.Adicionar(titulo);
        Dados.Adicionar(fechamento);
        var guias = fechamento.Itens.Select(i => i.GuiaId).Distinct().Count();
        var atendimentos = fechamento.Producao.Count(i => i.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote);
        var qual = QualRepasse(fechamento);
        Auditar("repasse.fechado", nameof(FechamentoDeRepasse), fechamento.Id,
            $"Repasse {qual} de {nome} fechado: {Moeda(fechamento.Total)} sobre {OrigensEmFrase(guias, atendimentos)}");
        Auditar("titulo.lancado", nameof(Titulo), titulo.Id,
            $"Conta a pagar lançada pelo fechamento do repasse: {titulo.Descricao}, {Moeda(titulo.ValorTotal)}, vencimento em {titulo.Parcelas[0].Vencimento:dd/MM/yyyy}");
        if (lote is not null)
        {
            Auditar(AcaoDoFechamentoEmLote, nameof(FechamentoDeRepasse), fechamento.Id,
                $"Repasse {qual} de {nome} fechado no lote ({Plural.Contagem(lote.Confirmados, "profissional confirmado", "profissionais confirmados")})",
                lote.Marca);
        }

        await Dados.SalvarAsync(ct).ConfigureAwait(false);
    }

    /// <summary>"de outubro de 2026" (o mês) ou "do dia 16/12/2026" (o dia): o mesmo texto da trilha para os dois.</summary>
    private static string QualRepasse(FechamentoDeRepasse f) =>
        f.Dia is { } dia ? $"do dia {dia:dd/MM/yyyy}" : $"de {GuardiaoDoPeriodo.NomeDoMes(f.Ano, f.Mes).ToLower(PtBr)}";

    /// <summary>O vencimento da conta a pagar do repasse: obrigatório e não antes de hoje (o individual e o lote, a mesma frase).</summary>
    private DateOnly ConferirVencimento(DateOnly? informado)
    {
        if (informado is not { } vencimento)
        {
            throw new RegraVioladaException("Informe o vencimento da conta a pagar.", "vencimento");
        }

        if (vencimento < Hoje)
        {
            throw new RegraVioladaException("O vencimento da conta a pagar não pode ser antes de hoje.", "vencimento");
        }

        return vencimento;
    }

    public Task<Resultado> EstornarFechamentoAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses, async () =>
        {
            var fechamento = await ObterAsync(Dados.Consultar<FechamentoDeRepasse>().Where(f => f.Id == fechamentoId), "Fechamento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            fechamento.Estornar(motivo, Autor, Agora);
            await RecusarSeAbatidoDepoisAsync(fechamento, ct).ConfigureAwait(false);
            var nome = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == fechamento.ProfissionalId).Select(p => p.Nome), ct).ConfigureAwait(false) ?? "profissional";

            // A conta a pagar sai junto, pelo cancelamento de título que o motor já tem. Com pagamento vivo, nada é estornado.
            var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Id == fechamento.TituloId), "A conta a pagar deste repasse não foi encontrada.", null, ct).ConfigureAwait(false);
            if (!titulo.Cancelado)
            {
                if (titulo.Parcelas.Any(p => p.ValorBaixado != 0))
                {
                    throw new RegraVioladaException(
                        $"A conta a pagar deste repasse já tem pagamento registrado ({Moeda(titulo.Parcelas.Sum(p => p.ValorBaixado))}): estorne o pagamento em Contas a pagar e depois estorne o fechamento.", "titulo");
                }

                await ConferirPeriodoAsync(titulo.Competencia, "titulo", ct).ConfigureAwait(false);
                var motivoDaConta = $"Estorno do fechamento do repasse: {fechamento.MotivoDoEstorno}";
                titulo.Cancelar(motivoDaConta.Length > 500 ? motivoDaConta[..500] : motivoDaConta, Autor, Agora);
                if (!fechamento.EhDoDia)
                {
                    // A chave do mês volta a servir para o próximo fechamento da competência. A do dia já leva o fechamento (é única por
                    // ele): nunca se repete, e com o sufixo de cancelado passaria do tamanho da coluna.
                    titulo.LiberarChaveDeOrigem();
                }
                Auditar("titulo.cancelado", nameof(Titulo), titulo.Id, $"Conta cancelada pelo estorno do fechamento do repasse: {titulo.Descricao}, {Moeda(titulo.ValorTotal)}", fechamento.MotivoDoEstorno);
            }

            var guias = fechamento.Itens.Select(i => i.GuiaId).Distinct().Count();
            var doParticular = fechamento.Producao.Count;
            Auditar("repasse.estornado", nameof(FechamentoDeRepasse), fechamento.Id,
                $"Fechamento do repasse {QualRepasse(fechamento)} de {nome} estornado: {Moeda(fechamento.Total)}, {OrigensEmFrase(guias, doParticular)} {(guias + doParticular == 1 ? "volta" : "voltam")} a poder entrar em outro fechamento",
                fechamento.MotivoDoEstorno);
            // v120: o ajuste da correção do médico que ainda não entrou em fechamento sai junto: o item dele deixa de estar pago.
            await RepasseDaCorrecao.AcertarNaReaberturaAsync(Dados, fechamento, Hoje, Autor, Agora, ct).ConfigureAwait(false);
            try
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
            catch (GravacaoConcorrenteException)
            {
                // Outro envio estornou primeiro (duplo clique, duas pessoas): nada deste entrou.
                Dados.Descartar();
                var agora = await Dados.PrimeiroAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.Id == fechamentoId), ct).ConfigureAwait(false);
                if (agora is { Vigente: false })
                {
                    throw new RegraVioladaException($"{(agora.EhDoDia ? "Este dia" : "Este mês")} já foi reaberto por {agora.EstornadoPorNome} em {DiaEmBrasilia.De(agora.EstornadoEm!.Value):dd/MM/yyyy}.", "fechamento");
                }

                throw;
            }
        }, ct);

    /// <summary>
    /// A conta a pagar que nasceu de um fechamento de repasse ainda vigente? Contas a pagar pergunta antes de
    /// cancelar: essa conta só sai pelo estorno do fechamento, para a tela de Repasses nunca dizer "Fechado" sem conta.
    /// </summary>
    internal static Task<bool> EhContaDeRepasseVigenteAsync(IDadosDoFinanceiro dados, Guid tituloId, CancellationToken ct) =>
        dados.ExisteAsync(dados.Ler<FechamentoDeRepasse>().Where(f => f.TituloId == tituloId && f.EstornadoEm == null), ct);

    protected override string FraseDeRepetido(string? indice) =>
        // Mês e dia ao mesmo tempo: o índice da chave de origem dos itens recusa o segundo.
        indice?.Contains("OrigemUmaVez", StringComparison.Ordinal) == true ? FraseAtendimentoJaFechado
        : indice?.Contains("Repasse", StringComparison.Ordinal) == true || indice?.Contains("ChaveDeOrigem", StringComparison.Ordinal) == true
            ? "Este repasse já foi fechado (clique repetido, ou outra pessoa fechou agora). Recarregue a tela e confira."
            : base.FraseDeRepetido(indice);

    // ───────────── Peças ─────────────

    /// <summary>
    /// Um fechamento do MÊS por profissional e competência: o segundo é recusado com quem fechou e quando. Os fechamentos do dia
    /// (item 18) não contam aqui: o que eles levaram já fica de fora do cálculo do mês pelas chaves fechadas.
    /// </summary>
    private async Task RecusarSeJaFechadoAsync(Guid profissionalId, string nome, int ano, int mes, CancellationToken ct)
    {
        var jaFechado = await Dados.PrimeiroAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.ProfissionalId == profissionalId && f.Ano == ano && f.Mes == mes && f.Dia == null && f.EstornadoEm == null)
            .Select(f => new { f.FechadoEm, f.FechadoPorNome }), ct).ConfigureAwait(false);
        if (jaFechado is not null)
        {
            throw new RegraVioladaException(
                $"O repasse de {GuardiaoDoPeriodo.NomeDoMes(ano, mes).ToLower(PtBr)} de {nome} já foi fechado por {jaFechado.FechadoPorNome} em {DiaEmBrasilia.De(jaFechado.FechadoEm):dd/MM/yyyy}. A conta a pagar está em Contas a pagar.", "mes");
        }
    }

    /// <summary>As categorias para a tela escolher, só quando o plano de contas não tem a de repasses (vazio: já sabe).</summary>
    private async Task<IReadOnlyList<OpcaoDeLista>> CategoriasParaPagarAsync(CancellationToken ct) =>
        await CategoriaDeRepassesAsync(ct).ConfigureAwait(false) is not null
            ? []
            : await Dados.ListarAsync(Dados.Ler<Categoria>().Where(c => c.Natureza == NaturezaDaCategoria.Despesa && c.AceitaLancamento && c.Ativa).OrderBy(c => c.Codigo)
                .Select(c => new OpcaoDeLista(c.Id, c.Codigo + " " + c.Nome, null)), ct).ConfigureAwait(false);

    /// <summary>A conta a pagar de um fechamento, como a tela precisa dizê-la.</summary>
    private sealed record ContaDoRepasse(DateOnly Vencimento, bool AguardaAprovacao, bool Paga, string Descricao);

    /// <summary>As contas a pagar dos fechamentos (vencimento da primeira parcela, aprovação e pagamento), sem leitura em laço.</summary>
    private async Task<Dictionary<Guid, ContaDoRepasse>> ContasDosRepassesAsync(IReadOnlyCollection<Guid> titulos, CancellationToken ct)
    {
        if (titulos.Count == 0)
        {
            return [];
        }

        var parcelas = await Dados.ListarAsync(Dados.Ler<Parcela>().Where(p => titulos.Contains(p.TituloId)), ct).ConfigureAwait(false);
        var descricoes = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => titulos.Contains(t.Id)).Select(t => new { t.Id, t.Descricao }), ct).ConfigureAwait(false))
            .ToDictionary(t => t.Id, t => t.Descricao);
        var limite = (await ConfiguracaoAsync(ct).ConfigureAwait(false)).LimiteDeAprovacao;
        return parcelas.GroupBy(p => p.TituloId).ToDictionary(g => g.Key, g => new ContaDoRepasse(
            g.OrderBy(p => p.Numero).First().Vencimento,
            g.Any(p => p.Aprovacao(NaturezaDoTitulo.Pagar, limite) == SituacaoDaAprovacao.Aguardando),
            g.All(p => p.Saldo <= 0),
            descricoes.GetValueOrDefault(g.Key, string.Empty)));
    }

    private static List<RepasseEstornado> Estornados(IEnumerable<FechamentoDeRepasse> fechamentos) =>
        fechamentos.Where(f => !f.Vigente).OrderByDescending(f => f.EstornadoEm)
            .Select(f => new RepasseEstornado(f.Id, f.Total, f.FechadoEm, f.FechadoPorNome, f.EstornadoEm!.Value, f.EstornadoPorNome ?? string.Empty, f.MotivoDoEstorno ?? string.Empty)).ToList();

    /// <summary>Os fechamentos do dia vigentes, do mais recente ao mais antigo, com as linhas que levaram.</summary>
    private static List<FechamentoDoDia> FechamentosDoDia(IEnumerable<FechamentoDeRepasse> fechamentos, IReadOnlyDictionary<Guid, ContaDoRepasse> contas) =>
        fechamentos.Where(f => f is { EhDoDia: true, Vigente: true }).OrderByDescending(f => f.FechadoEm)
            .Select(f => (Fechamento: f, Conta: contas.GetValueOrDefault(f.TituloId)))
            .Select(x => new FechamentoDoDia(x.Fechamento.Id, x.Fechamento.Dia!.Value, x.Fechamento.Total, x.Fechamento.FechadoEm, x.Fechamento.FechadoPorNome, x.Fechamento.TituloId, x.Conta?.Vencimento,
                x.Fechamento.Producao.Select(i => i.ComoLinha()).OrderBy(l => l.Data).ThenBy(l => l.Detalhe, StringComparer.Ordinal).ToList())
            {
                AguardaAprovacao = x.Conta?.AguardaAprovacao == true,
                Paga = x.Conta?.Paga == true,
                Conta = x.Conta?.Descricao,
            })
            .ToList();

    private static (string Conselho, string Numero, string Uf) Registro(ProfissionalDaClinica p) => (p.Conselho, p.NumeroNoConselho, p.UfDoConselho);

    private static (string Conselho, string Numero, string Uf) Registro(Guia g) => (g.Conselho, g.NumeroNoConselho, g.UfDoConselho);

    /// <summary>As guias já baixadas até o fim da competência que ainda não entraram em fechamento nenhum (de um profissional, ou de todos).</summary>
    private Task<List<Guia>> GuiasPendentesAsync(DateOnly fim, ProfissionalDaClinica? profissional, CancellationToken ct)
    {
        var repassadas = Dados.Ler<ItemDoFechamentoDeRepasse>();
        var consulta = Dados.Ler<Guia>().Where(g => Faturadas.Contains(g.Situacao) && g.BaixadaEm <= fim && !repassadas.Any(i => i.GuiaId == g.Id && i.EstornadoEm == null));
        if (profissional is not null)
        {
            var (conselho, numero, uf) = Registro(profissional);
            consulta = consulta.Where(g => g.Conselho == conselho && g.NumeroNoConselho == numero && g.UfDoConselho == uf);
        }

        return Dados.ListarAsync(consulta, ct);
    }

    private async Task<Dictionary<Guid, string>> NomesDosConveniosAsync(CancellationToken ct) =>
        (await Dados.ListarAsync(
            from convenio in Dados.Ler<ConvenioDeFaturamento>()
            join contraparte in Dados.Ler<Contraparte>() on convenio.ContraparteId equals contraparte.Id
            select new { convenio.Id, contraparte.Nome }, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);

    private Task<Guid?> CategoriaDeRepassesAsync(CancellationToken ct) =>
        Dados.PrimeiroAsync(Dados.Ler<Categoria>().Where(c => c.Papel == PapelDaCategoria.Repasses && c.Ativa && c.AceitaLancamento).Select(c => (Guid?)c.Id), ct);

    private static string Alcance(RegraDeRepasse r, IReadOnlyDictionary<Guid, string> convenios)
    {
        var procedimento = r.CodigoDoProcedimento is null ? (r.TipoDeAtendimentoId is null ? null : r.DescricaoDoProcedimento ?? "Tipo de atendimento")
            : r.DescricaoDoProcedimento ?? r.CodigoDoProcedimento;
        procedimento ??= r.TipoDoAtendimento is { } t ? NomeDoTipo(t) : null;
        var convenio = r.ConvenioId is { } id ? convenios.GetValueOrDefault(id, "Convênio") : null;
        if (r.Origem == OrigemDaRegra.Particular)
        {
            return procedimento is { } alvo ? $"Particular · {alvo}" : "Todo o particular";
        }

        if (r.Origem == OrigemDaRegra.Convenio && procedimento is null && convenio is null)
        {
            return "Todo o convênio";
        }

        return (procedimento, convenio) switch
        {
            (null, null) => "Todos os atendimentos",
            (not null, null) => procedimento,
            (null, not null) => convenio,
            _ => $"{procedimento} · {convenio}",
        };
    }

    /// <param name="quando">"no fim de outubro de 2026" (o mês) ou "em 16/12/2026" (o dia).</param>
    private static string RegraEmFrase(IEnumerable<RegraDeRepasse> regras, IReadOnlyDictionary<Guid, string> convenios, DateOnly data, string quando)
    {
        var vigentes = regras.Where(r => r.VigenteEm(data)).OrderBy(r => r.Especificidade).ThenBy(r => r.VigenteDe).ToList();
        if (vigentes.Count == 0)
        {
            return $"Sem regra de repasse vigente {quando}.";
        }

        var frases = vigentes.Select(r => r.Especificidade == 0 ? r.EmFrase() : $"{Alcance(r, convenios)}: {r.EmFrase()}");
        return vigentes.Count == 1
            ? $"Regra vigente desde {vigentes[0].VigenteDe:dd/MM/yyyy}: {frases.First()}."
            : $"Regras vigentes: {string.Join("; ", frases)}.";
    }

    private static List<OrigemDoRepasse> Origens(IEnumerable<LinhaDeRepasse> linhas, IReadOnlyDictionary<Guid, string> convenios) =>
        linhas.GroupBy(l => (l.CodigoDoProcedimento, l.ConvenioId, l.RegraId, l.Base, l.TipoDaRegra, l.ValorDaRegra))
            .Select(g =>
            {
                var descricao = g.Select(l => l.DescricaoDoProcedimento).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d)) ?? g.Key.CodigoDoProcedimento;
                var guias = g.Select(l => l.GuiaId).Distinct().Count();
                return new OrigemDoRepasse(descricao, $"{convenios.GetValueOrDefault(g.Key.ConvenioId, "Convênio")} · {Plural.Contagem(guias, "guia", "guias")}",
                    g.Key.Base, g.Sum(l => l.ValorBase), RegraDeRepasse.ValorEmTexto(g.Key.TipoDaRegra, g.Key.ValorDaRegra), g.Sum(l => l.Valor), guias);
            })
            .OrderByDescending(o => o.Valor).ThenBy(o => o.Origem, StringComparer.Create(PtBr, ignoreCase: true)).ToList();

    /// <param name="periodo">"mês" ou "dia": quando entra o que espera o pagamento ou o atendimento.</param>
    /// <param name="nome">O profissional do cálculo: para quem passa o que está no repasse de outro.</param>
    /// <param name="comecaEm">v123 (R3-15): o 1º dia da regra do particular; o sem regra de antes dele é dito como tal, como na linha.</param>
    private static List<ForaDoRepasse> ParticularDeFora(IReadOnlyList<ParticularForaDoRepasse> deFora, string periodo, string nome, DateOnly? comecaEm) =>
        deFora.Where(g => g.Motivo != MotivoDoParticularDeFora.EmRepasseDeOutro).GroupBy(g => (g.Motivo, Antes: FrasesDoQueFicaFora.AntesDaRegra(g, comecaEm)))
            .OrderBy(g => g.Key.Motivo).ThenByDescending(g => g.Key.Antes).Select(g =>
        {
            var n = Atendimentos(g);
            var valor = g.Sum(x => x.Valor);
            var atendimentos = Plural.Contagem(n, "atendimento particular", "atendimentos particulares");
            var frase = g.Key.Motivo switch
            {
                // v123 (R3-15): o mesmo motivo da linha do Dia e do Mês, com a saída (mudar o "Vale desde", não cadastrar regra).
                MotivoDoParticularDeFora.SemRegra when g.Key.Antes =>
                    $"{atendimentos} ({Moeda(valor)}, {Periodo(g.Select(x => x.Data))}) de antes de {comecaEm!.Value:dd/MM/yyyy}, quando a regra começa. " +
                    $"Para {Plural.Palavra(n, "ele entrar", "eles entrarem")}, a regra precisa valer desde {g.Min(x => x.Data):dd/MM/yyyy}: " +
                    "mude o \"Vale desde\" em Repasses › Valores do repasse.",
                // Teste de uso do Master (01/12/2026): a regra vale pela DATA DO ATENDIMENTO, e o mês também traz o particular pago e
                // ainda não repassado de meses antes. Sem dizer isso, "20 sem regra" parecia erro com a regra de 01/12 vigente.
                MotivoDoParticularDeFora.SemRegra =>
                    $"{atendimentos} ({Moeda(valor)}) sem regra do particular na data do atendimento ({Periodo(g.Select(x => x.Data))}) para " +
                    $"{string.Join(", ", g.Select(x => x.ItemSemRegra).Where(p => p is not null).Distinct().Take(3))}. " +
                    $"Para {Plural.Palavra(n, "ele entrar", "eles entrarem")}, a regra precisa valer desde {g.Min(x => x.Data):dd/MM/yyyy}: " +
                    "mude o \"Vale desde\" em Repasses › Valores do repasse.",
                // v123 (R3-16): com o que falta receber (o "A receber" do RDO): o leigo ia ao RDO perguntar quanto.
                MotivoDoParticularDeFora.AguardandoPagamento =>
                    $"{atendimentos} {Plural.Palavra(n, "atendido", "atendidos")} sem pagamento no balcão{(valor > 0 ? $" ({Moeda(valor)})" : null)}. {Plural.Palavra(n, "Entra", "Entram")} no {periodo} em que o paciente pagar.",
                _ => $"{Moeda(valor)} em {atendimentos} {Plural.Palavra(n, "pago", "pagos")} antes, ainda sem atendimento. {Plural.Palavra(n, "Entra", "Entram")} no {periodo} do atendimento.",
            };
            return new ForaDoRepasse(MotivoDeFicarDeFora.SemRegra, n, valor, frase) { DoParticular = true, MotivoDoParticular = g.Key.Motivo };
        }).Concat(deFora.Where(g => g.Motivo == MotivoDoParticularDeFora.EmRepasseDeOutro).OrderBy(g => g.Data).ThenBy(g => g.Paciente, StringComparer.Ordinal).Select(g =>
            // Um aviso por atendimento: a pessoa precisa saber qual é, para saber que fechamento reabrir.
            new ForaDoRepasse(MotivoDeFicarDeFora.SemRegra, 1, g.Valor,
                $"{g.Paciente} · {g.Data:dd/MM/yyyy}. Este atendimento está no repasse de {g.OutroProfissional} fechado em {g.OutroFechadoEm:dd/MM/yyyy}. Reabra aquele fechamento para ele passar para {nome}.")
            { DoParticular = true, MotivoDoParticular = g.Motivo })).ToList();

    /// <summary>
    /// v122 (R2-3): um por atendimento e motivo, com o valor dele somado (pago em dois recibos são duas entradas do mesmo
    /// atendimento): a linha do mês diz quantos e quanto.
    /// </summary>
    private static List<ParticularForaDoRepasse> DoMes(IEnumerable<ParticularForaDoRepasse> deFora, MotivoDoParticularDeFora motivo) =>
        deFora.Where(x => x.Motivo == motivo).GroupBy(x => x.AgendamentoId).Select(g => g.First() with { Valor = g.Sum(x => x.Valor) }).ToList();

    /// <summary>v122 (A13): quantos atendimentos (agendamentos distintos) há num grupo do que ficou de fora.</summary>
    internal static int Atendimentos(IEnumerable<ParticularForaDoRepasse> deFora) => deFora.Select(x => x.AgendamentoId).Distinct().Count();

    /// <summary>"12/11/2026" ou "de 03/11 a 28/11/2026": os dias dos atendimentos de um grupo.</summary>
    private static string Periodo(IEnumerable<DateOnly> dias)
    {
        var lista = dias.ToList();
        var (de, ate) = (lista.Min(), lista.Max());
        return de == ate ? $"{de:dd/MM/yyyy}" : de.Year == ate.Year ? $"de {de:dd/MM} a {ate:dd/MM/yyyy}" : $"de {de:dd/MM/yyyy} a {ate:dd/MM/yyyy}";
    }

    private static List<ForaDoRepasse> DeFora(IReadOnlyList<GuiaForaDoRepasse> deFora) =>
        deFora.GroupBy(g => g.Motivo).OrderBy(g => g.Key).Select(g =>
        {
            var n = g.Count();
            var valor = g.Sum(x => x.ValorDaGuia);
            var guias = Plural.Contagem(n, "guia", "guias");
            var frase = g.Key switch
            {
                MotivoDeFicarDeFora.SemRegra =>
                    $"{guias} ({Moeda(valor)}) sem regra de repasse para {string.Join(", ", g.Select(x => x.ProcedimentoSemRegra).Where(p => p is not null).Distinct().Take(3))}. " +
                    $"Defina o valor em Repasses › Valores do repasse para {Plural.Palavra(n, "ela entrar", "elas entrarem")}.",
                MotivoDeFicarDeFora.AguardandoPagamento =>
                    $"{Moeda(valor)} em {guias} ainda não {Plural.Palavra(n, "foi pago", "foram pagos")} pelo convênio. {Plural.Palavra(n, "Entra", "Entram")} no repasse do mês em que o convênio pagar.",
                _ => $"{Moeda(valor)} em {guias} com glosa em recurso. {Plural.Palavra(n, "Entra", "Entram")} no repasse quando o recurso terminar.",
            };
            return new ForaDoRepasse(g.Key, n, valor, frase);
        }).ToList();

    /// <summary>"2 guias", "3 linhas do particular" ou "2 guias e 3 linhas do particular": o que é zero não aparece.</summary>
    internal static string OrigensEmFrase(int guias, int doParticular)
    {
        var partes = new List<string>();
        if (guias > 0 || doParticular == 0) partes.Add(Plural.Contagem(guias, "guia", "guias"));
        if (doParticular > 0) partes.Add(Plural.Contagem(doParticular, "linha do particular", "linhas do particular"));
        return string.Join(" e ", partes);
    }
}
