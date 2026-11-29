using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Design;
using PeriodoDoMotor = CDML.Aplicacao.Financeiro.PeriodoDoPainel;

namespace CDML.Web.Ligacoes;

/// <summary>
/// Convênios e preços sobre IServicoDeConvenios e IConsultasDoFaturamento (núcleo do faturamento). Só tradução: as regras
/// (prazo, versão TISS, encerrar definitivo, preço novo que encerra o anterior, retroativo que não mexe em guia baixada)
/// moram no serviço; os erros voltam com o nome do campo do formulário.
/// </summary>
public sealed class ConveniosSobreOMotor(
    IServicoDeConvenios convenios,
    IConsultasDoFaturamento consultas,
    IServicoDeContrapartes contrapartes,
    IServicoDeCadastrosFinanceiros cadastros) : IConveniosDaClinica
{
    /// <summary>Campo do serviço → campo do formulário, quando o nome muda.</summary>
    private static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["codigoNaOperadora"] = "CodigoDaClinicaNaOperadora",
        ["nome"] = "NomeDoConvenio",
        ["documento"] = "Cnpj",
        ["prazoDeEnvio"] = "PrazoDeEnvioEmDias",
        ["prazoDePagamento"] = "PrazoDePagamentoEmDias",
        ["prazoDeRecurso"] = "PrazoDeRecursoEmDias",
        ["categoria"] = "CategoriaDeReceitaId",
        ["contraparte"] = "ContraparteId",
        ["codigo"] = "CodigoTuss",
    };

    public async Task<IReadOnlyList<ItemDeConvenio>> ListarAsync(CancellationToken ct = default) =>
        (await consultas.ListarConveniosAsync(true, ct))
            .OrderBy(c => c.Situacao == SituacaoDoConvenio.Encerrado)
            .ThenBy(c => c.Nome, StringComparer.CurrentCulture)
            .ToList();

    public Task<DetalheDoConvenio?> ObterAsync(Guid convenioId, CancellationToken ct = default) => consultas.ObterConvenioAsync(convenioId, ct);

    public async Task<IReadOnlyList<EscolhaDeConvenio>> CadastrosSemFaturamentoAsync(CancellationToken ct = default)
    {
        var configurados = (await consultas.ListarConveniosAsync(true, ct)).Select(c => c.ContraparteId).ToHashSet();
        return (await contrapartes.BuscarOpcoesAsync(null, TipoDeContraparte.Convenio, ct))
            .Where(o => !configurados.Contains(o.Id))
            .Select(o => new EscolhaDeConvenio(o.Id, o.Rotulo))
            .ToList();
    }

    public async Task<IReadOnlyList<EscolhaDeConvenio>> CategoriasDeReceitaAsync(CancellationToken ct = default) =>
        (await cadastros.ListarPlanoDeContasAsync(false, ct))
            .Where(n => n.Natureza == NaturezaDaCategoria.Receita && n.AceitaLancamento && n.Ativa)
            .Select(n => new EscolhaDeConvenio(n.Id, $"{n.Codigo} · {n.Nome}"))
            .ToList();

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? convenioId, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (convenioId is { } id)
        {
            return Traducao.Acao(await convenios.AlterarAsync(id, dados, ct), "Regras salvas. Valem para as guias novas.", Campos);
        }

        return Traducao.Acao(await convenios.CriarAsync(dados, ct), "Convênio configurado. Agora cadastre os preços na tabela.", Campos);
    }

    public async Task<ResultadoDaAcao> CriarComCadastroAsync(string nome, string? cnpj, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.CriarComCadastroAsync(nome, cnpj, dados, ct), "Convênio cadastrado e configurado. Agora cadastre os preços na tabela.", Campos);

    public async Task<ResultadoDaAcao> PausarAsync(Guid convenioId, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.PausarAsync(convenioId, ct), "Convênio pausado: não aceita guia nova; as existentes seguem.", Campos);

    public async Task<ResultadoDaAcao> ReativarAsync(Guid convenioId, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.ReativarAsync(convenioId, ct), "Convênio reativado.", Campos);

    public async Task<ResultadoDaAcao> EncerrarAsync(Guid convenioId, DateOnly em, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.EncerrarAsync(convenioId, em, ct), $"Convênio encerrado em {Formato.Data(em)}. As guias e as contas dele continuam nos relatórios.", Campos);

    public async Task<ResultadoDaAcao> ExcluirAsync(Guid convenioId, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.ExcluirAsync(convenioId, ct), "Convênio excluído, com a tabela de preços.", Campos);

    public Task<PreviaDaJuncao> PreverJuncaoAsync(Guid sai, Guid fica, CancellationToken ct = default) => convenios.PreverJuncaoAsync(sai, fica, ct);

    public async Task<ResultadoDaAcao> JuntarAsync(Guid sai, Guid fica, bool ficaEhOperadoraAns, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.JuntarAsync(sai, fica, ficaEhOperadoraAns, ct), "Convênios juntados. O que saiu ficou encerrado, com o nome de onde foi parar.", Campos);

    public async Task<ResultadoDaAcao> NovoPrecoAsync(NovoPreco preco, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preco);
        return Traducao.Acao(await convenios.IncluirPrecoAsync(preco, ct),
            $"Preço de {preco.CodigoTuss} salvo: {Formato.Dinheiro(preco.Valor)} a partir de {Formato.Data(preco.VigenteDe)}.", Campos);
    }

    public async Task<ResultadoDaAcao> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.EncerrarPrecoAsync(precoId, ultimoDia, ct), $"Vigência encerrada em {Formato.Data(ultimoDia)}.", Campos);

    public async Task<ResultadoDaAcao> ExcluirPrecoAsync(Guid precoId, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.ExcluirPrecoAsync(precoId, ct), "Preço excluído.", Campos);
}

/// <summary>
/// Painel do faturamento sobre IConsultasDoFaturamento (ciclo e rosca do período, pendências contadas no servidor, prazo
/// vencido) e ILeiturasDoPainel (as datas das abas e o a receber de convênio, a MESMA leitura da rosca de Contas a receber,
/// para os dois números baterem). A tela só desenha.
/// </summary>
public sealed class PainelDoFaturamentoSobreOMotor(IConsultasDoFaturamento consultas, ILeiturasDoPainel financeiro) : IPainelDoFaturamento
{
    /// <summary>Guias da lista "Hoje": as mais antigas com pendência. Só elas são abertas para ler o texto da primeira pendência.</summary>
    public const int GuiasNaListaHoje = 5;

    /// <summary>
    /// As datas da aba. Hoje e o mês vêm de ILeiturasDoPainel.IntervaloDe; "30 dias" no faturamento olha para trás (guia é
    /// de atendimento que já aconteceu): os mesmos 30 dias do intervalo do financeiro, terminando hoje.
    /// </summary>
    public (DateOnly Inicio, DateOnly Fim) Intervalo(AbaDoPainel aba)
    {
        switch (aba)
        {
            case AbaDoPainel.Hoje:
                return financeiro.IntervaloDe(PeriodoDoMotor.Hoje);
            case AbaDoPainel.Trinta:
                var (inicio, fim) = financeiro.IntervaloDe(PeriodoDoMotor.Proximos30Dias);
                return (inicio.AddDays(inicio.DayNumber - fim.DayNumber), inicio);
            default:
                return financeiro.IntervaloDe(PeriodoDoMotor.MesAtual);
        }
    }

    public async Task<PainelDoFaturamento> LerAsync(AbaDoPainel aba, CancellationToken ct = default)
    {
        var (inicio, fim) = Intervalo(aba);
        var doPeriodo = new FiltroDeGuias(AtendimentoDe: inicio, AtendimentoAte: fim);
        var ciclo = await consultas.TotaisPorSituacaoAsync(doPeriodo, ct);
        var nenhuma = ciclo.All(c => c.Quantidade == 0) && (await consultas.ListarGuiasAsync(new FiltroDeGuias(TamanhoDaPagina: 1), ct)).Pagina.Total == 0;

        var porConvenio = new List<GuiasDoConvenio>();
        foreach (var c in await consultas.ListarConveniosAsync(true, ct))
        {
            var totais = await consultas.TotaisPorSituacaoAsync(doPeriodo with { ConvenioId = c.ConvenioId }, ct);
            var vivas = totais.Where(t => t.Situacao != SituacaoDaGuia.Cancelada).ToList();
            if (vivas.Sum(t => t.Quantidade) > 0)
            {
                porConvenio.Add(new GuiasDoConvenio(c.ConvenioId, c.Nome, vivas.Sum(t => t.Quantidade), vivas.Sum(t => t.Valor)));
            }
        }

        var baixadas = await consultas.ListarGuiasAsync(new FiltroDeGuias(BaixadaDe: inicio, BaixadaAte: fim, TamanhoDaPagina: 1), ct);

        // Rascunhos com pendência: contados no servidor, com as regras da conferência (nenhuma guia aberta uma a uma).
        var pendentes = await consultas.ListarGuiasAsync(new FiltroDeGuias(SituacaoDaGuia.Rascunho, SoComPendencia: true, TamanhoDaPagina: 500), ct);
        var linhas = pendentes.Pagina.Itens;
        var pendencias = linhas.Sum(l => l.QuantidadeDePendencias);
        var comPendencia = new ChipDoFaturamento(pendentes.Pagina.Total, pendentes.ValorDoFiltro,
            pendentes.Pagina.Total == 0 ? "nenhum rascunho com pendência" : $"{Formato.Quantos(pendentes.Pagina.Total, "guia", "guias")} · {Formato.Quantos(pendencias, "pendência", "pendências")}");

        var hoje = new List<GuiaQuePedeAcao>();
        foreach (var r in linhas.Take(GuiasNaListaHoje))
        {
            var primeira = (await consultas.ObterGuiaAsync(r.GuiaId, ct))?.Pendencias is { Count: > 0 } lista ? lista[0] : null;
            hoje.Add(new GuiaQuePedeAcao(r.GuiaId, r.Numero, r.Paciente, r.Convenio, r.Tipo, r.Valor, primeira ?? "confira a guia", r.QuantidadeDePendencias));
        }

        var vencidas = await consultas.ListarGuiasAsync(new FiltroDeGuias(SoComPrazoDeEnvioVencido: true, TamanhoDaPagina: 500), ct);
        var desde = vencidas.Pagina.Itens.Select(g => (DateOnly?)g.PrazoDeEnvio).Min();
        var prazoVencido = new ChipDoFaturamento(vencidas.Pagina.Total, vencidas.ValorDoFiltro,
            vencidas.Pagina.Total == 0 ? "nenhuma guia com prazo vencido" : $"{Formato.Quantos(vencidas.Pagina.Total, "guia", "guias")}{(desde is { } dd ? $" · venceu em {Formato.DataCurta(dd)}" : "")}");

        decimal? aReceber = null;
        var convenios = 0;
        try
        {
            var origens = await financeiro.AReceberPorOrigemAsync(ct);
            var fatias = origens.Fatias.Where(f => f.Origem == OrigemDoRecebivel.Convenio).ToList();
            aReceber = fatias.Sum(f => f.Valor);
            convenios = fatias.Count;
        }
        catch (UnauthorizedAccessException)
        {
            // quem só fatura não vê o financeiro: o chip mostra "—" e o link some
        }

        return new PainelDoFaturamento(aba, inicio, fim, ciclo, porConvenio.OrderByDescending(p => p.Valor).ToList(), new QuantasGuias(baixadas.Pagina.Total, baixadas.ValorDoFiltro),
            comPendencia, prazoVencido, aReceber, convenios, hoje, nenhuma);
    }
}

/// <summary>Profissionais da clínica sobre IServicoDeCadastrosDoFaturamento. As regras (siglas da tabela TISS, CBO, registro único) são do serviço.</summary>
public sealed class ProfissionaisSobreOMotor(IServicoDeCadastrosDoFaturamento cadastros) : IProfissionaisDaClinica
{
    private static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["uf"] = nameof(DadosDoProfissional.UfDoConselho),
        ["contraparte"] = nameof(DadosDoProfissional.ContraparteId),
    };

    public Task<IReadOnlyList<ItemDeProfissional>> ListarAsync(bool incluirInativos, CancellationToken ct = default) => cadastros.ListarProfissionaisAsync(incluirInativos, ct);

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? profissionalId, DadosDoProfissional dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return profissionalId is { } id
            ? Traducao.Acao(await cadastros.AlterarProfissionalAsync(id, dados, ct), $"{dados.Nome.Trim()}: cadastro salvo. Vale para as guias novas.", Campos)
            : Traducao.Acao(await cadastros.CriarProfissionalAsync(dados, ct), $"{dados.Nome.Trim()} cadastrado. Já pode ir na guia.", Campos);
    }

    public async Task<ResultadoDaAcao> DefinirAtivoAsync(Guid profissionalId, bool ativo, CancellationToken ct = default) =>
        Traducao.Acao(await cadastros.DefinirProfissionalAtivoAsync(profissionalId, ativo, ct),
            ativo ? "Profissional reativado." : "Profissional desativado: não aparece na guia nova; as guias dele continuam.", Campos);
}

/// <summary>
/// Carteirinhas do paciente sobre IServicoDeCadastrosDoFaturamento. "Uma ativa por convênio": ao incluir ou reativar, as
/// outras ativas do mesmo convênio se desativam pelo próprio serviço (DefinirCarteirinhaAtivaAsync, que audita cada uma).
/// </summary>
public sealed class CarteirinhasSobreOMotor(IServicoDeCadastrosDoFaturamento cadastros, IConsultasDoFaturamento consultas) : ICarteirinhasDoPaciente
{
    private static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["convenio"] = nameof(DadosDaCarteirinha.ConvenioId),
        ["paciente"] = nameof(DadosDaCarteirinha.PacienteId),
    };

    public Task<IReadOnlyList<ItemDeCarteirinha>> ListarAsync(Guid pacienteId, CancellationToken ct = default) => cadastros.ListarCarteirinhasAsync(pacienteId, true, ct);

    public async Task<IReadOnlyList<EscolhaDeConvenio>> ConveniosAsync(CancellationToken ct = default) =>
        (await consultas.ListarConveniosAsync(false, ct))
            .Where(c => c.Situacao != SituacaoDoConvenio.Encerrado)
            .OrderBy(c => c.Nome, StringComparer.CurrentCulture)
            .Select(c => new EscolhaDeConvenio(c.ConvenioId, c.Nome))
            .ToList();

    public async Task<ResultadoDaAcao> IncluirAsync(DadosDaCarteirinha dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var antes = await cadastros.ListarCarteirinhasAsync(dados.PacienteId, false, ct);
        var r = await cadastros.IncluirCarteirinhaAsync(dados, ct);
        if (!r.Sucesso) return Traducao.Acao(r, string.Empty, Campos);
        var trocadas = await DesativarAsOutrasAsync(antes, dados.ConvenioId, r.Valor, ct);
        return Traducao.Acao(r, trocadas > 0 ? "Carteirinha incluída. A anterior deste convênio foi desativada." : "Carteirinha incluída.", Campos);
    }

    public async Task<ResultadoDaAcao> AlterarAsync(Guid carteirinhaId, string numero, DateOnly? validade, CancellationToken ct = default) =>
        Traducao.Acao(await cadastros.AlterarCarteirinhaAsync(carteirinhaId, numero, validade, ct), "Carteirinha salva.", Campos);

    public async Task<ResultadoDaAcao> DefinirAtivaAsync(Guid pacienteId, Guid carteirinhaId, bool ativa, CancellationToken ct = default)
    {
        if (!ativa)
        {
            return Traducao.Acao(await cadastros.DefinirCarteirinhaAtivaAsync(carteirinhaId, false, ct), "Carteirinha desativada. Ela fica no histórico do paciente.", Campos);
        }

        var antes = await cadastros.ListarCarteirinhasAsync(pacienteId, false, ct);
        var r = await cadastros.DefinirCarteirinhaAtivaAsync(carteirinhaId, true, ct);
        if (!r.Sucesso) return Traducao.Acao(r, string.Empty, Campos);
        var convenio = (await cadastros.ListarCarteirinhasAsync(pacienteId, true, ct)).FirstOrDefault(c => c.CarteirinhaId == carteirinhaId)?.ConvenioId;
        var trocadas = convenio is { } cv ? await DesativarAsOutrasAsync(antes, cv, carteirinhaId, ct) : 0;
        return Traducao.Acao(r, trocadas > 0 ? "Carteirinha reativada. A outra deste convênio foi desativada." : "Carteirinha reativada.", Campos);
    }

    private async Task<int> DesativarAsOutrasAsync(IReadOnlyList<ItemDeCarteirinha> ativas, Guid convenioId, Guid ficar, CancellationToken ct)
    {
        var n = 0;
        foreach (var c in ativas.Where(c => c.ConvenioId == convenioId && c.CarteirinhaId != ficar))
        {
            if ((await cadastros.DefinirCarteirinhaAtivaAsync(c.CarteirinhaId, false, ct)).Sucesso) n++;
        }

        return n;
    }
}
