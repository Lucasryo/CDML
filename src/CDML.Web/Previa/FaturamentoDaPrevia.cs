using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Previa;

/// <summary>
/// Faturamento na prévia: convênios, tabela de preços e o painel com dados fictícios (os de dados-f1.md). As frases de erro
/// são as do serviço; as regras de verdade moram no núcleo (ServicoDeConvenios), não aqui.
/// </summary>
public sealed class FaturamentoDaPrevia
{
    public object Trava { get; } = new();

    public List<ItemDeConvenio> Convenios { get; } = [];

    public List<(Guid ConvenioId, LinhaDaTabela Linha)> Precos { get; } = [];

    public static readonly Guid CategoriaConvenios = Guid.Parse("00000000-0000-0000-0000-0000000000c1");

    public FaturamentoDaPrevia()
    {
        var a = Convenio("Convênio Fictício A", "999981", SituacaoDoConvenio.Ativo, 60, ExigenciaDeAutorizacao.SoNosProcedimentos, ["20104219", "31601014"], guias: 2);
        Convenio("Convênio Fictício B", "999982", SituacaoDoConvenio.Ativo, 30, ExigenciaDeAutorizacao.SoNosProcedimentos, ["40304361"], guias: 3);
        Convenio("Convênio Fictício C", "999983", SituacaoDoConvenio.Pausado, 30, ExigenciaDeAutorizacao.SoNosProcedimentos, ["40304361"], guias: 1);
        Convenio("Operadora Exemplo", "999984", SituacaoDoConvenio.Ativo, 90, ExigenciaDeAutorizacao.Sempre, [], guias: 0);
        Convenio("Convênio Fictício D", "999985", SituacaoDoConvenio.Encerrado, 30, ExigenciaDeAutorizacao.Nunca, [], guias: 0, encerradoEm: new DateOnly(2026, 6, 30));
        // v92: o cartão de desconto que não é operadora ANS (sem registro, sem guia; cobra como particular pela tabela dele).
        Convenio("Cartão Fictício Mais", string.Empty, SituacaoDoConvenio.Ativo, 30, ExigenciaDeAutorizacao.Nunca, [], guias: 0, operadoraAns: false);

        Preco(a, "10101012", "Consulta em consultório", 98.40m, new DateOnly(2025, 1, 1), new DateOnly(2026, 3, 31), usado: true);
        Preco(a, "10101012", "Consulta em consultório", 112.75m, new DateOnly(2026, 4, 1), new DateOnly(2026, 8, 31), usado: true);
        Preco(a, "10101012", "Consulta em consultório", 120.00m, new DateOnly(2026, 9, 1), null, usado: true);
        Preco(a, "40101010", "ECG convencional de até 12 derivações", 38.90m, new DateOnly(2026, 1, 1), null, usado: false);
        Preco(a, "40304361", "Hemograma com contagem de plaquetas", 11.37m, new DateOnly(2026, 1, 1), null, usado: true);
        Preco(a, "20104219", "Sessão de psicoterapia individual", 71.80m, new DateOnly(2026, 1, 1), null, usado: false);
    }

    private Guid Convenio(string nome, string ans, SituacaoDoConvenio situacao, int envio, ExigenciaDeAutorizacao autorizacao, string[] procedimentos, int guias, DateOnly? encerradoEm = null,
        bool operadoraAns = true)
    {
        var id = Guid.NewGuid();
        Convenios.Add(new ItemDeConvenio(id, Guid.NewGuid(), nome, ans, TabelasTiss.VersaoPadrao, null, null, situacao, encerradoEm, envio, 30, autorizacao, procedimentos,
            CategoriaConvenios, "1.02 · Receita de convênios", 0, guias, operadoraAns));
        return id;
    }

    /// <summary>Autoria fictícia: incluído um mês antes da vigência; encerrado por quem incluiu o seguinte.</summary>
    private void Preco(Guid convenio, string codigo, string descricao, decimal valor, DateOnly de, DateOnly? ate, bool usado)
    {
        static DateTimeOffset Em(DateOnly d) => new(d.ToDateTime(new TimeOnly(10, 0)), TimeSpan.FromHours(-3));
        var incluido = de.AddMonths(-1);
        Precos.Add((convenio, new LinhaDaTabela(Guid.NewGuid(), codigo, TabelasTiss.TabelaDeProcedimentos, descricao, valor, de, ate, false, usado,
            "Camila Rodrigues", Em(incluido), ate is null ? null : "Renata Gestora", ate is { } a ? Em(a.AddDays(1).AddMonths(-1)) : null)));
    }
}

public sealed class ConveniosDaPrevia(FaturamentoDaPrevia f, IRelogio relogio) : IConveniosDaClinica
{
    private static readonly Guid CadastroLivre = Guid.Parse("00000000-0000-0000-0000-0000000000a9");

    private ItemDeConvenio ComContagem(ItemDeConvenio c)
    {
        var hoje = relogio.Hoje;
        var vigentes = f.Precos.Count(p => p.ConvenioId == c.ConvenioId && p.Linha.VigenteDe <= hoje && (p.Linha.VigenteAte is null || p.Linha.VigenteAte >= hoje));
        return c with { PrecosVigentes = vigentes };
    }

    public async Task<IReadOnlyList<ItemDeConvenio>> ListarAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (f.Trava)
            return f.Convenios.Select(ComContagem).OrderBy(c => c.Situacao == SituacaoDoConvenio.Encerrado).ThenBy(c => c.Nome, StringComparer.CurrentCulture).ToList();
    }

    public async Task<DetalheDoConvenio?> ObterAsync(Guid convenioId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var hoje = relogio.Hoje;
        lock (f.Trava)
        {
            var c = f.Convenios.FirstOrDefault(x => x.ConvenioId == convenioId);
            if (c is null) return null;
            var tabela = f.Precos.Where(p => p.ConvenioId == convenioId)
                .Select(p => p.Linha with { VigenteHoje = p.Linha.VigenteDe <= hoje && (p.Linha.VigenteAte is null || p.Linha.VigenteAte >= hoje) })
                .OrderBy(p => p.CodigoTuss, StringComparer.Ordinal).ThenByDescending(p => p.VigenteDe).ToList();
            return new DetalheDoConvenio(ComContagem(c), tabela);
        }
    }

    public async Task<IReadOnlyList<EscolhaDeConvenio>> CadastrosSemFaturamentoAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (f.Trava)
            return f.Convenios.Any(c => c.ContraparteId == CadastroLivre) ? [] : [new EscolhaDeConvenio(CadastroLivre, "Plano Saúde Exemplo")];
    }

    public Task<IReadOnlyList<EscolhaDeConvenio>> CategoriasDeReceitaAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<EscolhaDeConvenio>>([new EscolhaDeConvenio(FaturamentoDaPrevia.CategoriaConvenios, "1.02 · Receita de convênios")]);

    private static ResultadoDaAcao Erro(string campo, string frase) =>
        ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [campo] = frase });

    public async Task<ResultadoDaAcao> CriarComCadastroAsync(string nome, string? cnpj, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (string.IsNullOrWhiteSpace(nome)) return Erro("NomeDoConvenio", "Escreva o nome do convênio (como aparece no cartão do paciente).");
        var r = await SalvarAsync(null, dados with { ContraparteId = Guid.NewGuid() }, ct);
        if (!r.Ok) return r;
        lock (f.Trava) f.Convenios[^1] = f.Convenios[^1] with { Nome = nome.Trim() };
        return ResultadoDaAcao.Feito("Convênio cadastrado e configurado. Agora cadastre os preços na tabela.");
    }

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? convenioId, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        await Espera.Curta(ct);
        if (dados.ContraparteId == Guid.Empty) return Erro("ContraparteId", "Escolha o cadastro do convênio.");
        // v92: cartão ou assistência sem ANS não tem registro (a regra do motor: ConvenioDeFaturamento.Alterar).
        var ans = dados.EhOperadoraAns ? dados.RegistroAns : string.Empty;
        if (dados.EhOperadoraAns && (ans is not { Length: 6 } || !ans.All(char.IsAsciiDigit))) return Erro("RegistroAns", ConvenioDeFaturamento.FraseDoAns);
        if (dados.PrazoDeEnvioEmDias is < 1 or > 365) return Erro("PrazoDeEnvioEmDias", "O prazo de envio fica entre 1 e 365 dias depois do atendimento.");
        if (dados.PrazoDePagamentoEmDias is < 0 or > 365) return Erro("PrazoDePagamentoEmDias", "O prazo de pagamento fica entre 0 e 365 dias.");
        if (dados.ExigeAutorizacao == ExigenciaDeAutorizacao.SoNosProcedimentos && dados.ProcedimentosQueExigemAutorizacao is not { Count: > 0 })
            return Erro("ProcedimentosQueExigemAutorizacao", "Diga quais procedimentos pedem autorização, ou escolha \"sempre\" ou \"nunca\".");
        lock (f.Trava)
        {
            if (convenioId is { } id)
            {
                var i = f.Convenios.FindIndex(c => c.ConvenioId == id);
                if (i < 0) return ResultadoDaAcao.Recusado("Convênio não encontrado.");
                f.Convenios[i] = f.Convenios[i] with
                {
                    RegistroAns = ans, EhOperadoraAns = dados.EhOperadoraAns, PrazoDeEnvioEmDias = dados.PrazoDeEnvioEmDias, PrazoDePagamentoEmDias = dados.PrazoDePagamentoEmDias,
                    ExigeAutorizacao = dados.ExigeAutorizacao, ProcedimentosQueExigemAutorizacao = dados.ProcedimentosQueExigemAutorizacao ?? [],
                    VersaoTiss = dados.VersaoTiss ?? TabelasTiss.VersaoPadrao, PrazoDeRecursoEmDias = dados.PrazoDeRecursoEmDias, CodigoDaClinicaNaOperadora = dados.CodigoDaClinicaNaOperadora,
                };
                return ResultadoDaAcao.Feito("Regras salvas. Valem para as guias novas.");
            }

            f.Convenios.Add(new ItemDeConvenio(Guid.NewGuid(), dados.ContraparteId, "Plano Saúde Exemplo", ans, dados.VersaoTiss ?? TabelasTiss.VersaoPadrao, dados.PrazoDeRecursoEmDias,
                dados.CodigoDaClinicaNaOperadora, SituacaoDoConvenio.Ativo, null, dados.PrazoDeEnvioEmDias, dados.PrazoDePagamentoEmDias, dados.ExigeAutorizacao,
                dados.ProcedimentosQueExigemAutorizacao ?? [], dados.CategoriaDeReceitaId, "1.02 · Receita de convênios", 0, 0, dados.EhOperadoraAns));
        }

        return ResultadoDaAcao.Feito("Convênio configurado. Agora cadastre os preços na tabela.");
    }

    private async Task<ResultadoDaAcao> TrocarAsync(Guid id, Func<ItemDeConvenio, (ItemDeConvenio? Novo, string? Erro)> troca, string feito, CancellationToken ct)
    {
        await Espera.Curta(ct);
        lock (f.Trava)
        {
            var i = f.Convenios.FindIndex(c => c.ConvenioId == id);
            if (i < 0) return ResultadoDaAcao.Recusado("Convênio não encontrado.");
            var (novo, erro) = troca(f.Convenios[i]);
            if (erro is not null) return ResultadoDaAcao.Recusado(erro);
            f.Convenios[i] = novo!;
        }

        return ResultadoDaAcao.Feito(feito);
    }

    public Task<ResultadoDaAcao> PausarAsync(Guid convenioId, CancellationToken ct = default) =>
        TrocarAsync(convenioId, c => c.Situacao == SituacaoDoConvenio.Encerrado ? (null, "Este convênio está encerrado.") : (c with { Situacao = SituacaoDoConvenio.Pausado }, null),
            "Convênio pausado: não aceita guia nova; as existentes seguem.", ct);

    public Task<ResultadoDaAcao> ReativarAsync(Guid convenioId, CancellationToken ct = default) =>
        TrocarAsync(convenioId, c => c.Situacao == SituacaoDoConvenio.Encerrado
            ? (null, "Convênio encerrado não volta: cadastre de novo se a clínica voltar a atender.") : (c with { Situacao = SituacaoDoConvenio.Ativo }, null), "Convênio reativado.", ct);

    public Task<ResultadoDaAcao> EncerrarAsync(Guid convenioId, DateOnly em, CancellationToken ct = default) =>
        TrocarAsync(convenioId, c => (c with { Situacao = SituacaoDoConvenio.Encerrado, EncerradoEm = em }, null),
            $"Convênio encerrado em {Formato.Data(em)}. As guias e as contas dele continuam nos relatórios.", ct);

    public async Task<PreviaDaJuncao> PreverJuncaoAsync(Guid sai, Guid fica, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (f.Trava)
        {
            var s = f.Convenios.First(c => c.ConvenioId == sai);
            var x = f.Convenios.First(c => c.ConvenioId == fica);
            var hoje = relogio.Hoje;
            var precos = f.Precos.Count(p => p.ConvenioId == sai);
            var historico = f.Precos.Count(p => p.ConvenioId == sai && (p.Linha.VigenteAte is null || p.Linha.VigenteAte >= hoje)
                && f.Precos.Any(o => o.ConvenioId == fica && o.Linha.CodigoTuss == p.Linha.CodigoTuss && (o.Linha.VigenteAte is null || o.Linha.VigenteAte >= hoje)));
            List<string> impedimentos = x.Situacao == SituacaoDoConvenio.Encerrado ? [$"{x.Nome} está encerrado: escolha um convênio ativo para ficar."] : [];
            return new PreviaDaJuncao(sai, s.Nome, s.EhOperadoraAns, fica, x.Nome, x.EhOperadoraAns, precos, historico, 0, 0, s.GuiasNaoBaixadas, 0, 0, impedimentos);
        }
    }

    public async Task<ResultadoDaAcao> JuntarAsync(Guid sai, Guid fica, bool ficaEhOperadoraAns, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (f.Trava)
        {
            var i = f.Convenios.FindIndex(c => c.ConvenioId == sai);
            var j = f.Convenios.FindIndex(c => c.ConvenioId == fica);
            if (i < 0 || j < 0 || i == j) return ResultadoDaAcao.Recusado("Escolha o convênio que fica.");
            var hoje = relogio.Hoje;
            for (var k = 0; k < f.Precos.Count; k++)
            {
                if (f.Precos[k].ConvenioId == sai) f.Precos[k] = (fica, f.Precos[k].Linha);
            }

            var nome = f.Convenios[i].Nome;
            f.Convenios[i] = f.Convenios[i] with { Situacao = SituacaoDoConvenio.Encerrado, EncerradoEm = hoje, Nome = $"{nome} (juntado em {f.Convenios[j].Nome})" };
            f.Convenios[j] = f.Convenios[j] with { EhOperadoraAns = ficaEhOperadoraAns };
        }

        return ResultadoDaAcao.Feito("Convênios juntados. O que saiu ficou encerrado, com o nome de onde foi parar.");
    }

    public async Task<ResultadoDaAcao> ExcluirAsync(Guid convenioId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (f.Trava)
        {
            var c = f.Convenios.FirstOrDefault(x => x.ConvenioId == convenioId);
            if (c is null) return ResultadoDaAcao.Recusado("Convênio não encontrado.");
            if (c.GuiasNaoBaixadas > 0) return ResultadoDaAcao.Recusado("Este convênio já tem guia: não se exclui, encerre.");
            f.Convenios.Remove(c);
            f.Precos.RemoveAll(p => p.ConvenioId == convenioId);
        }

        return ResultadoDaAcao.Feito("Convênio excluído, com a tabela de preços.");
    }

    public async Task<ResultadoDaAcao> NovoPrecoAsync(NovoPreco preco, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preco);
        await Espera.Curta(ct);
        if (preco.CodigoTuss is not { Length: 8 } codigo || !codigo.All(char.IsAsciiDigit)) return Erro("CodigoTuss", "Informe o código do procedimento (TUSS tem 8 números).");
        if (preco.Valor <= 0 || decimal.Round(preco.Valor, 2) != preco.Valor) return Erro("Valor", "Informe o valor (maior que zero, duas casas).");
        if (string.IsNullOrWhiteSpace(preco.Descricao)) return Erro("Descricao", "Informe a descrição do procedimento.");
        lock (f.Trava)
        {
            var c = f.Convenios.First(x => x.ConvenioId == preco.ConvenioId);
            if (c.Situacao == SituacaoDoConvenio.Encerrado) return Erro("Convenio", "Convênio encerrado não recebe preço novo.");
            var abertos = f.Precos.Where(p => p.ConvenioId == preco.ConvenioId && p.Linha.CodigoTuss == codigo && (p.Linha.VigenteAte is null || p.Linha.VigenteAte >= preco.VigenteDe)).ToList();
            if (abertos.FirstOrDefault(p => p.Linha.VigenteDe >= preco.VigenteDe) is { Linha: { } conflito })
                return Erro("VigenteDe", $"Já existe preço para este procedimento desde {conflito.VigenteDe:dd/MM/yyyy}: o novo começa depois disso.");
            foreach (var a in abertos)
            {
                var i = f.Precos.IndexOf(a);
                f.Precos[i] = (a.ConvenioId, a.Linha with { VigenteAte = preco.VigenteDe.AddDays(-1), EncerradoPor = "Camila Rodrigues", EncerradoEm = relogio.Agora });
            }

            f.Precos.Add((preco.ConvenioId, new LinhaDaTabela(Guid.NewGuid(), codigo, preco.CodigoTabela, preco.Descricao.Trim(), preco.Valor, preco.VigenteDe, null, false, false, "Camila Rodrigues", relogio.Agora)));
        }

        return ResultadoDaAcao.Feito($"Preço de {codigo} salvo: {Formato.Dinheiro(preco.Valor)} a partir de {Formato.Data(preco.VigenteDe)}.");
    }

    public async Task<ResultadoDaAcao> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (f.Trava)
        {
            var i = f.Precos.FindIndex(p => p.Linha.PrecoId == precoId);
            if (i < 0) return ResultadoDaAcao.Recusado("Preço não encontrado.");
            if (ultimoDia < f.Precos[i].Linha.VigenteDe) return Erro("VigenteAte", "O fim da vigência vem depois do início.");
            f.Precos[i] = (f.Precos[i].ConvenioId, f.Precos[i].Linha with { VigenteAte = ultimoDia, EncerradoPor = "Camila Rodrigues", EncerradoEm = relogio.Agora });
        }

        return ResultadoDaAcao.Feito($"Vigência encerrada em {Formato.Data(ultimoDia)}.");
    }

    public async Task<ResultadoDaAcao> ExcluirPrecoAsync(Guid precoId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (f.Trava)
        {
            var p = f.Precos.FirstOrDefault(x => x.Linha.PrecoId == precoId);
            if (p.Linha is null) return ResultadoDaAcao.Recusado("Preço não encontrado.");
            if (p.Linha.Usado) return ResultadoDaAcao.Recusado("Este preço já foi usado em guia: não se exclui; encerre a vigência.");
            f.Precos.Remove(p);
        }

        return ResultadoDaAcao.Feito("Preço excluído.");
    }
}

/// <summary>O painel do faturamento na prévia, com os totais de dados-f1.md.</summary>
/// <summary>O painel da prévia. O mês é o de dados-f1.md; Hoje e 30 dias mudam só o que é do período (ciclo, rosca, baixadas).</summary>
public sealed class PainelDoFaturamentoDaPrevia(IRelogio relogio) : IPainelDoFaturamento
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid O = Guid.Parse("00000000-0000-0000-0000-0000000000a4");

    public async Task<PainelDoFaturamento> LerAsync(AbaDoPainel aba, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var hoje = relogio.Hoje;
        var (inicio, fim) = aba switch
        {
            AbaDoPainel.Hoje => (hoje, hoje),
            AbaDoPainel.Trinta => (hoje.AddDays(-29), hoje),
            _ => (new DateOnly(hoje.Year, hoje.Month, 1), new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(1).AddDays(-1)),
        };
        IReadOnlyList<TotalPorSituacaoDaGuia> ciclo = aba switch
        {
            AbaDoPainel.Hoje => [new(SituacaoDaGuia.Rascunho, "Rascunho", 2, 163.20m), new(SituacaoDaGuia.Pronta, "Pronta para registrar", 1, 120.00m),
                new(SituacaoDaGuia.Baixada, "Registrada · aguardando pagamento", 0, 0m), new(SituacaoDaGuia.Paga, "Paga", 0, 0m), new(SituacaoDaGuia.Cancelada, "Cancelada", 0, 0m)],
            AbaDoPainel.Trinta => [new(SituacaoDaGuia.Rascunho, "Rascunho", 6, 474.87m), new(SituacaoDaGuia.Pronta, "Pronta para registrar", 5, 443.94m),
                new(SituacaoDaGuia.Baixada, "Registrada · aguardando pagamento", 8, 1011.40m), new(SituacaoDaGuia.Paga, "Paga", 6, 562.15m), new(SituacaoDaGuia.Cancelada, "Cancelada", 1, 43.37m)],
            _ => [new(SituacaoDaGuia.Rascunho, "Rascunho", 6, 474.87m), new(SituacaoDaGuia.Pronta, "Pronta para registrar", 5, 443.94m),
                new(SituacaoDaGuia.Baixada, "Registrada · aguardando pagamento", 5, 710.20m), new(SituacaoDaGuia.Paga, "Paga", 2, 179.35m), new(SituacaoDaGuia.Cancelada, "Cancelada", 0, 0m)],
        };
        IReadOnlyList<GuiasDoConvenio> porConvenio = aba switch
        {
            AbaDoPainel.Hoje => [new(A, "Convênio Fictício A", 2, 240.00m), new(B, "Convênio Fictício B", 1, 43.20m)],
            AbaDoPainel.Trinta => [new(A, "Convênio Fictício A", 9, 1012.62m), new(B, "Convênio Fictício B", 6, 581.52m), new(O, "Operadora Exemplo", 5, 488.17m), new(C, "Convênio Fictício C", 5, 410.05m)],
            _ => [new(A, "Convênio Fictício A", 6, 692.82m), new(B, "Convênio Fictício B", 4, 388.92m), new(O, "Operadora Exemplo", 4, 392.17m), new(C, "Convênio Fictício C", 4, 334.45m)],
        };
        var baixadas = aba switch { AbaDoPainel.Hoje => new QuantasGuias(0, 0m), AbaDoPainel.Trinta => new QuantasGuias(14, 1573.55m), _ => new QuantasGuias(7, 889.55m) };
        return new PainelDoFaturamento(aba, inicio, fim, ciclo, porConvenio, baixadas,
            new ChipDoFaturamento(3, 234.57m, "3 guias · 4 pendências"),
            new ChipDoFaturamento(1, 93.25m, "1 guia · venceu em 07 nov"),
            26107.65m,
            4,
            [
                new(Guid.NewGuid(), 1231, "José Roberto Alves", "Convênio Fictício A", TipoDeGuia.Consulta, 120.00m,
                    "a carteirinha venceu em 31/10/2026, antes do atendimento: confira a carteirinha nova", 1),
                new(Guid.NewGuid(), 1236, "Lucas Henrique Barros", "Convênio Fictício B", TipoDeGuia.SpSadt, 71.20m,
                    "o convênio exige autorização para 40304361: informe a senha da autorização (está no portal)", 2),
                new(Guid.NewGuid(), 1240, "Marina Souza Lima", "Convênio Fictício C", TipoDeGuia.Consulta, 43.37m,
                    "o convênio está pausado: reative o convênio ou use outro", 1),
            ]);
    }
}

/// <summary>Profissionais e carteirinhas da prévia (dados inventados). As frases de recusa são as do domínio (CadastrosDoFaturamento).</summary>
public sealed class CadastrosDoFaturamentoDaPrevia
{
    public object Trava { get; } = new();

    public List<ItemDeProfissional> Profissionais { get; } =
    [
        new(Guid.NewGuid(), "Dra. Helena Prado", "CRM", "000101", "SP", "225125", "Clínica geral", null, true),
        new(Guid.NewGuid(), "Dr. Rafael Moura", "CRM", "000202", "SP", "225285", "Urologia", null, true),
        new(Guid.NewGuid(), "Bruna Teixeira", "CRP", "000303", "SP", "251510", "Psicologia", null, true),
        new(Guid.NewGuid(), "Dr. Otávio Lins", "CRM", "000404", "RJ", "225125", null, null, false),
    ];

    /// <summary>Carteirinhas por paciente; semeadas pelo nome na primeira leitura.</summary>
    public Dictionary<Guid, List<(ItemDeCarteirinha Item, DateTimeOffset CriadaEm)>> Carteirinhas { get; } = [];

    internal static ResultadoDaAcao Erro(string campo, string frase) =>
        ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [campo] = frase });
}

/// <summary>
/// Os profissionais da prévia (falso do cadastro do faturamento). A especialidade é conferida no MESMO cadastro de especialidades
/// da prévia (o motor de verdade sobre os dados em memória), com a regra de compatibilidade do motor: o valor que o
/// profissional já tinha continua; o novo tem de estar ativo no cadastro.
/// </summary>
public sealed class ProfissionaisDaPrevia(CadastrosDoFaturamentoDaPrevia c, IEspecialidadesNaTela especialidades) : IProfissionaisDaClinica
{
    public async Task<IReadOnlyList<ItemDeProfissional>> ListarAsync(bool incluirInativos, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (c.Trava) return c.Profissionais.Where(p => incluirInativos || p.Ativo).OrderBy(p => p.Nome, StringComparer.CurrentCulture).ToList();
    }

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? profissionalId, DadosDoProfissional dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        await Espera.Curta(ct);
        var nome = dados.Nome.Trim();
        var conselho = dados.Conselho.Trim().ToUpperInvariant();
        var numero = dados.NumeroNoConselho.Trim();
        var uf = dados.UfDoConselho.Trim().ToUpperInvariant();
        var cbo = dados.Cbo.Trim();
        if (nome.Length is 0 or > 70) return CadastrosDoFaturamentoDaPrevia.Erro("Nome", "Informe o nome do profissional (até 70 caracteres, como vai na guia).");
        if (!TabelasTiss.Conselhos.ContainsKey(conselho)) return CadastrosDoFaturamentoDaPrevia.Erro("Conselho", "Conselho fora da tabela do TISS: use a sigla (CRM, CRP, CREFITO, COREN…).");
        if (numero.Length is 0 or > 15) return CadastrosDoFaturamentoDaPrevia.Erro("NumeroNoConselho", "Informe o número no conselho (até 15 caracteres).");
        if (!TabelasTiss.Ufs.ContainsKey(uf)) return CadastrosDoFaturamentoDaPrevia.Erro("UfDoConselho", "UF do conselho inválida: use a sigla do estado (SP, RJ…).");
        if (cbo.Length != 6 || !cbo.All(char.IsAsciiDigit)) return CadastrosDoFaturamentoDaPrevia.Erro("Cbo", "O CBO tem 6 números.");
        var escolhida = CDML.Dominio.Cadastros.EspecialidadeDaClinica.Limpar(dados.Especialidade);
        string? atual;
        lock (c.Trava) atual = c.Profissionais.FirstOrDefault(p => p.ProfissionalId == profissionalId)?.Especialidade;
        if (escolhida is not null && !CDML.Dominio.Cadastros.EspecialidadeDaClinica.MesmoNome(escolhida, atual))
        {
            var ativa = (await especialidades.ListarAsync(false, ct)).FirstOrDefault(e => CDML.Dominio.Cadastros.EspecialidadeDaClinica.MesmoNome(e.Nome, escolhida));
            if (ativa is null) return CadastrosDoFaturamentoDaPrevia.Erro("Especialidade", $"\"{escolhida}\" não está no cadastro de especialidades: escolha uma da lista.");
            escolhida = ativa.Nome;
        }

        lock (c.Trava)
        {
            if (c.Profissionais.Any(p => p.ProfissionalId != profissionalId && p.Conselho == conselho && p.NumeroNoConselho == numero && p.UfDoConselho == uf))
                return CadastrosDoFaturamentoDaPrevia.Erro("NumeroNoConselho", $"Já existe profissional com {conselho} {numero}/{uf}.");
            var especialidade = escolhida is not null && CDML.Dominio.Cadastros.EspecialidadeDaClinica.MesmoNome(escolhida, atual) ? atual : escolhida;
            if (profissionalId is { } id)
            {
                var i = c.Profissionais.FindIndex(p => p.ProfissionalId == id);
                c.Profissionais[i] = c.Profissionais[i] with { Nome = nome, Conselho = conselho, NumeroNoConselho = numero, UfDoConselho = uf, Cbo = cbo, Especialidade = especialidade };
                return ResultadoDaAcao.Feito($"{nome}: cadastro salvo. Vale para as guias novas.");
            }

            c.Profissionais.Add(new(Guid.NewGuid(), nome, conselho, numero, uf, cbo, especialidade, null, true));
            return ResultadoDaAcao.Feito($"{nome} cadastrado. Já pode ir na guia.");
        }
    }

    public async Task<ResultadoDaAcao> DefinirAtivoAsync(Guid profissionalId, bool ativo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (c.Trava)
        {
            var i = c.Profissionais.FindIndex(p => p.ProfissionalId == profissionalId);
            c.Profissionais[i] = c.Profissionais[i] with { Ativo = ativo };
        }

        return ResultadoDaAcao.Feito(ativo ? "Profissional reativado." : "Profissional desativado: não aparece na guia nova; as guias dele continuam.");
    }
}

public sealed class CarteirinhasDaPrevia(CadastrosDoFaturamentoDaPrevia c, FaturamentoDaPrevia f, BancoDaPrevia b, IRelogio relogio) : ICarteirinhasDoPaciente
{
    private List<(ItemDeCarteirinha Item, DateTimeOffset CriadaEm)> Do(Guid pacienteId)
    {
        if (c.Carteirinhas.TryGetValue(pacienteId, out var lista)) return lista;
        lista = [];
        string? nome;
        lock (b.Trava) nome = b.Contrapartes.FirstOrDefault(x => x.Id == pacienteId)?.Nome;
        var a = f.Convenios.First(x => x.Nome == "Convênio Fictício A");
        var bb = f.Convenios.First(x => x.Nome == "Convênio Fictício B");
        void Mais(ItemDeConvenio cv, string numero, DateOnly? validade, bool ativa, int diasAtras) =>
            lista.Add((new ItemDeCarteirinha(Guid.NewGuid(), pacienteId, cv.ConvenioId, cv.Nome, numero, validade, validade is { } v && v < relogio.Hoje, ativa), relogio.Agora.AddDays(-diasAtras)));
        if (nome == "José Roberto Alves")
        {
            Mais(a, "0009912345", new DateOnly(2026, 10, 31), true, 400);
            Mais(bb, "B-0077881", new DateOnly(2027, 6, 30), true, 90);
            Mais(a, "0009900017", new DateOnly(2025, 10, 31), false, 800);
        }
        else if (nome == "Ana Paula Ferreira")
        {
            Mais(a, "0009934567", new DateOnly(2027, 3, 31), true, 200);
        }

        c.Carteirinhas[pacienteId] = lista;
        return lista;
    }

    public async Task<IReadOnlyList<ItemDeCarteirinha>> ListarAsync(Guid pacienteId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (c.Trava) return Do(pacienteId).OrderByDescending(x => x.Item.Ativa).ThenByDescending(x => x.CriadaEm).Select(x => x.Item).ToList();
    }

    public async Task<IReadOnlyList<EscolhaDeConvenio>> ConveniosAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        return f.Convenios.Where(x => x.Situacao != SituacaoDoConvenio.Encerrado).OrderBy(x => x.Nome, StringComparer.CurrentCulture).Select(x => new EscolhaDeConvenio(x.ConvenioId, x.Nome)).ToList();
    }

    private static ResultadoDaAcao? ConferirNumero(string numero) =>
        numero.Length == 0 ? CadastrosDoFaturamentoDaPrevia.Erro("Numero", "Informe o número da carteirinha.")
        : numero.Length > 20 ? CadastrosDoFaturamentoDaPrevia.Erro("Numero", "O número da carteirinha tem até 20 caracteres (TISS).") : null;

    public async Task<ResultadoDaAcao> IncluirAsync(DadosDaCarteirinha dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        await Espera.Curta(ct);
        var numero = dados.Numero.Trim();
        if (f.Convenios.FirstOrDefault(x => x.ConvenioId == dados.ConvenioId) is not { } cv) return CadastrosDoFaturamentoDaPrevia.Erro("ConvenioId", "Convênio não encontrado.");
        if (ConferirNumero(numero) is { } erro) return erro;
        lock (c.Trava)
        {
            var lista = Do(dados.PacienteId);
            if (lista.Any(x => x.Item.ConvenioId == dados.ConvenioId && x.Item.Numero == numero))
                return CadastrosDoFaturamentoDaPrevia.Erro("Numero", "Esta carteirinha já está no cadastro do paciente neste convênio.");
            var trocadas = 0;
            for (var i = 0; i < lista.Count; i++)
            {
                if (lista[i].Item.ConvenioId == dados.ConvenioId && lista[i].Item.Ativa) { lista[i] = (lista[i].Item with { Ativa = false }, lista[i].CriadaEm); trocadas++; }
            }

            lista.Add((new ItemDeCarteirinha(Guid.NewGuid(), dados.PacienteId, cv.ConvenioId, cv.Nome, numero, dados.Validade, dados.Validade is { } v && v < relogio.Hoje, true), relogio.Agora));
            return ResultadoDaAcao.Feito(trocadas > 0 ? "Carteirinha incluída. A anterior deste convênio foi desativada." : "Carteirinha incluída.");
        }
    }

    public async Task<ResultadoDaAcao> AlterarAsync(Guid carteirinhaId, string numero, DateOnly? validade, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        numero = (numero ?? string.Empty).Trim();
        if (ConferirNumero(numero) is { } erro) return erro;
        lock (c.Trava)
        {
            foreach (var lista in c.Carteirinhas.Values)
            {
                var i = lista.FindIndex(x => x.Item.CarteirinhaId == carteirinhaId);
                if (i >= 0) lista[i] = (lista[i].Item with { Numero = numero, Validade = validade, Vencida = validade is { } v && v < relogio.Hoje }, lista[i].CriadaEm);
            }
        }

        return ResultadoDaAcao.Feito("Carteirinha salva.");
    }

    public async Task<ResultadoDaAcao> DefinirAtivaAsync(Guid pacienteId, Guid carteirinhaId, bool ativa, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (c.Trava)
        {
            var lista = Do(pacienteId);
            var i = lista.FindIndex(x => x.Item.CarteirinhaId == carteirinhaId);
            if (i < 0) return ResultadoDaAcao.Recusado("Carteirinha não encontrada.");
            var trocadas = 0;
            if (ativa)
            {
                for (var k = 0; k < lista.Count; k++)
                {
                    if (k != i && lista[k].Item.ConvenioId == lista[i].Item.ConvenioId && lista[k].Item.Ativa) { lista[k] = (lista[k].Item with { Ativa = false }, lista[k].CriadaEm); trocadas++; }
                }
            }

            lista[i] = (lista[i].Item with { Ativa = ativa }, lista[i].CriadaEm);
            return ResultadoDaAcao.Feito(!ativa ? "Carteirinha desativada. Ela fica no histórico do paciente." : trocadas > 0 ? "Carteirinha reativada. A outra deste convênio foi desativada." : "Carteirinha reativada.");
        }
    }
}
