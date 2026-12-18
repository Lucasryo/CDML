using System.Globalization;
using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Repasses;

/// <summary>
/// A tabela dos valores do repasse (v121), sem banco: o alcance de cada célula, a regra própria dela e a que vale no lugar, pela
/// MESMA escolha do motor (<see cref="MotorDoRepasseParticular.EscolherRegra"/> no particular e no convênio sem guia,
/// <see cref="MotorDeRepasse.EscolherRegra"/> na guia). Assim o cinza da tela é o que o fechamento vai usar.
/// </summary>
public static class MontagemDaTabelaDoRepasse
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Um tipo de atendimento do cadastro, com o código que o atendimento leva para a guia. Sem <paramref name="Id"/>: a natureza
    /// (Consulta, Retorno, Exame, Sessão) que o cadastro não tem com esse nome, a mesma linha que Equipe › Nova regra oferece (v122, A12).
    /// </summary>
    public sealed record TipoNaTabela(Guid? Id, string Nome, TipoDeAgendamento Natureza, string? Codigo)
    {
        /// <summary>A natureza da regra: só na linha da natureza (a do cadastro vai pelo tipo).</summary>
        public TipoDeAgendamento? SoANatureza => Id is null ? Natureza : null;

        /// <summary>"tipo:{id}" ou "natureza:Consulta": o que o pedido de mudança leva de volta.</summary>
        public string Chave => Id is { } id ? EscolhaDoProcedimento.DoTipo(id) : EscolhaDoProcedimento.DaNatureza(Natureza);
    }

    /// <summary>O nome da natureza, o mesmo de Equipe › Nova regra.</summary>
    public static string NomeDaNatureza(TipoDeAgendamento natureza) => natureza switch
    {
        TipoDeAgendamento.Retorno => "Retorno",
        TipoDeAgendamento.Exame => "Exame",
        TipoDeAgendamento.Sessao => "Sessão",
        _ => "Consulta",
    };

    /// <summary>
    /// v122 (A12): as linhas da tabela são as de Equipe › Nova regra: os tipos do cadastro e as naturezas que o cadastro não tem com o
    /// mesmo nome. Sem isso a "Consulta" (a regra por natureza) não tinha linha, e Repasses avisava "Consulta sem regra".
    /// </summary>
    public static IReadOnlyList<TipoNaTabela> ComAsNaturezas(IEnumerable<TipoNaTabela> doCadastro)
    {
        ArgumentNullException.ThrowIfNull(doCadastro);
        var porNome = StringComparer.Create(PtBr, ignoreCase: true);
        var tipos = doCadastro.ToList();
        var nomes = tipos.Select(t => t.Nome.Trim()).ToHashSet(porNome);
        return [.. tipos, .. Enum.GetValues<TipoDeAgendamento>().Where(n => !nomes.Contains(NomeDaNatureza(n))).Select(n => new TipoNaTabela(null, NomeDaNatureza(n), n, null))];
    }

    /// <summary>Um pacote do catálogo: a sessão segue a regra do tipo de atendimento dela.</summary>
    public sealed record PacoteNaTabela(Guid Id, string Nome, TipoDeAgendamento Natureza, string? Codigo, Guid? TipoDeAtendimentoId);

    /// <summary>A quem a regra da célula vale: o convênio, o código TUSS (guia), a origem, o tipo de atendimento (balcão) ou a natureza.</summary>
    public sealed record AlcanceDaCelula(Guid? ConvenioId, string? Codigo, OrigemDaRegra Origem, Guid? TipoDeAtendimentoId, TipoDeAgendamento? Natureza = null);

    /// <summary>A linha da natureza não tem código TUSS: na guia, o valor vai pelo código do atendimento do cadastro.</summary>
    private const string NaturezaSemGuia = "Na guia vale o código TUSS do atendimento: dê o valor do convênio na linha do atendimento do cadastro.";

    public static IReadOnlyList<LinhaDoRepasse> Montar(Guid profissionalId, IReadOnlyCollection<RegraDeRepasse> regras, IReadOnlyList<ColunaDoRepasse> colunas,
        IReadOnlyList<TipoNaTabela> tipos, IReadOnlyList<PacoteNaTabela> pacotes, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(regras);
        ArgumentNullException.ThrowIfNull(colunas);
        ArgumentNullException.ThrowIfNull(tipos);
        ArgumentNullException.ThrowIfNull(pacotes);
        var porNome = StringComparer.Create(PtBr, ignoreCase: true);
        var linhas = new List<LinhaDoRepasse>
        {
            new(LinhaDoRepasse.Geral, "Todos os atendimentos", GrupoDeServicos.Todos, colunas.Select(c => Celula(profissionalId, regras, null, c, hoje)).ToList()),
        };
        linhas.AddRange(tipos.OrderBy(t => Grupo(t.Natureza)).ThenBy(t => t.Nome, porNome)
            .Select(t => new LinhaDoRepasse(t.Chave, t.Nome, Grupo(t.Natureza), colunas.Select(c => Celula(profissionalId, regras, t, c, hoje)).ToList())));
        linhas.AddRange(pacotes.OrderBy(p => p.Nome, porNome)
            .Select(p => new LinhaDoRepasse($"pacote:{p.Id:N}", p.Nome, GrupoDeServicos.Pacotes, colunas.Select(c => DoPacote(profissionalId, regras, p, tipos, c, hoje)).ToList())));
        return linhas;
    }

    public static GrupoDeServicos Grupo(TipoDeAgendamento natureza) => natureza switch
    {
        TipoDeAgendamento.Consulta or TipoDeAgendamento.Retorno => GrupoDeServicos.Consultas,
        TipoDeAgendamento.Exame => GrupoDeServicos.Exames,
        _ => GrupoDeServicos.Sessoes,
    };

    /// <summary>O alcance da célula: o particular e o convênio sem guia vão pelo tipo; a guia, pelo código TUSS do tipo.</summary>
    public static AlcanceDaCelula Alcance(TipoNaTabela? tipo, ColunaDoRepasse coluna)
    {
        ArgumentNullException.ThrowIfNull(coluna);
        if (coluna.ConvenioId is null) return new(null, null, OrigemDaRegra.Particular, tipo?.Id, tipo?.SoANatureza);
        if (!coluna.PorGuia) return new(coluna.ConvenioId, null, OrigemDaRegra.Convenio, tipo?.Id, tipo?.SoANatureza);
        var codigo = tipo is null ? null : Procedimento.LimparCodigo(tipo.Codigo);
        return new(coluna.ConvenioId, string.IsNullOrEmpty(codigo) ? null : codigo, OrigemDaRegra.Convenio, null);
    }

    /// <summary>A regra só desta célula, vigente hoje (nula: a célula segue a regra de cima).</summary>
    public static RegraDeRepasse? Propria(IEnumerable<RegraDeRepasse> regras, Guid profissionalId, AlcanceDaCelula a, DateOnly hoje) =>
        regras.Where(r => r.VigenteEm(hoje) && r.TemOMesmoAlcance(profissionalId, a.ConvenioId, a.Codigo, a.Origem, a.Natureza, a.TipoDeAtendimentoId))
            .OrderByDescending(r => r.VigenteDe).ThenByDescending(r => r.CriadaEm).FirstOrDefault();

    /// <summary>A regra que o motor usaria hoje para um atendimento desta célula.</summary>
    public static RegraDeRepasse? QueVale(IEnumerable<RegraDeRepasse> regras, Guid profissionalId, TipoDeAgendamento? natureza, string? codigo, Guid? tipoId,
        ColunaDoRepasse coluna, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(coluna);
        return coluna is { PorGuia: true, ConvenioId: { } convenio }
            ? MotorDeRepasse.EscolherRegra(regras, profissionalId, convenio, codigo ?? string.Empty, hoje)
            : MotorDoRepasseParticular.EscolherRegra(regras, profissionalId, natureza, codigo, hoje, tipoId, coluna.ConvenioId);
    }

    /// <summary>
    /// O que a pessoa digitou: "40%" é percentual; "150" (ou "R$ 150,00") é valor em reais, por atendimento no particular e por
    /// item no convênio (o valor por atendimento só existe no particular). Vazio: nulo, tirar o valor. Recusa com a frase do campo.
    /// </summary>
    public static (TipoDeRepasse Tipo, decimal Valor)? LerValor(string? texto, bool noParticular)
    {
        var limpo = (texto ?? string.Empty).Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        if (limpo.Length == 0) return null;
        var percentual = limpo.EndsWith('%');
        var numero = limpo.TrimEnd('%').Trim();
        if (!decimal.TryParse(numero, NumberStyles.Number, PtBr, out var valor) || valor <= 0 || decimal.Round(valor, 2) != valor)
        {
            throw new RegraVioladaException("Digite o valor em reais (150,00) ou o percentual (40%), maior que zero.", "valor");
        }

        if (percentual && valor > 100m)
        {
            throw new RegraVioladaException("O percentual vai até 100%.", "valor");
        }

        return (percentual ? TipoDeRepasse.Percentual : noParticular ? TipoDeRepasse.ValorFixoPorAtendimento : TipoDeRepasse.ValorFixo, valor);
    }

    /// <summary>O que mudar a célula faz: a regra própria que valia (encerrada ontem) e a nova (de hoje). Os dois nulos: nada a fazer.</summary>
    public sealed record MudancaDaCelula(RegraDeRepasse? Encerrada, RegraDeRepasse? Nova);

    /// <summary>
    /// Mudar a célula, sem gravar (quem chama grava as duas no mesmo salvamento, com a trilha). A regra própria que valia é encerrada
    /// na véspera (a que nasceu hoje e muda de novo hoje nunca chega a valer); a nova vale de hoje. A base e o cálculo do particular
    /// seguem a regra que valia ali (a própria ou a de cima); sem nenhuma, o recebido e o líquido. Recusa com a frase do campo.
    /// </summary>
    /// <summary>
    /// v122 (A22): o primeiro dia do valor novo. Vazio é hoje; data futura é recusada (o valor que só começa depois se marca na regra do
    /// profissional, em Configuração › Equipe). A data passada refaz os dias ainda abertos; o fechado guarda o valor do fechamento.
    /// </summary>
    public static DateOnly ValeDesde(DateOnly? pedido, DateOnly hoje)
    {
        if (pedido is not { } desde) return hoje;
        if (desde > hoje)
        {
            throw new RegraVioladaException($"O valor vale desde um dia até hoje ({hoje:dd/MM/yyyy}). Para começar depois, use a regra do profissional em Configuração › Equipe.",
                "valeDesde");
        }

        return desde;
    }

    /// <param name="hoje">O primeiro dia do valor novo (o "Vale desde"; por padrão, hoje): a regra própria que valia fecha na véspera.</param>
    public static MudancaDaCelula Mudar(IReadOnlyCollection<RegraDeRepasse> regras, Guid profissionalId, TipoNaTabela? tipo, ColunaDoRepasse coluna, string? texto,
        DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(regras);
        ArgumentNullException.ThrowIfNull(coluna);
        var alcance = Alcance(tipo, coluna);
        if (tipo is { Id: null } && coluna.PorGuia) throw new RegraVioladaException(NaturezaSemGuia, "valor");
        if (tipo is not null && coluna.PorGuia && alcance.Codigo is null)
        {
            throw new RegraVioladaException("Este atendimento não tem código TUSS no cadastro: ponha o código em Serviços e preços para dar o valor no convênio.", "valor");
        }

        var lido = LerValor(texto, coluna.ConvenioId is null);
        var mesmoAlcance = regras.Where(r => r.TemOMesmoAlcance(profissionalId, alcance.ConvenioId, alcance.Codigo, alcance.Origem, alcance.Natureza, alcance.TipoDeAtendimentoId)
            && r.ValeApartirDe(hoje)).ToList();
        if (mesmoAlcance.FirstOrDefault(r => r.VigenteDe > hoje) is { } futura)
        {
            throw new RegraVioladaException(
                $"Já há um valor que começa em {futura.VigenteDe:dd/MM/yyyy}: ponha o \"Vale desde\" nesse dia ou depois, ou encerre-o em Regras de repasse.", "valor");
        }

        var atual = Propria(mesmoAlcance, profissionalId, alcance, hoje);
        if (atual is null && lido is null) return new(null, null);
        if (atual is not null && lido is { } igual && atual.Tipo == igual.Tipo && atual.Valor == igual.Valor) return new(null, null);
        var antes = atual ?? QueVale(regras, profissionalId, tipo?.Natureza, tipo?.Codigo, tipo?.Id, coluna, hoje);
        atual?.Encerrar(hoje.AddDays(-1), autor, agora);
        var nova = lido is { } valor
            ? RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(profissionalId, alcance.ConvenioId, alcance.Codigo, tipo?.Nome, valor.Tipo, valor.Valor,
                coluna.PorGuia ? antes?.Base ?? BaseDoRepasse.Recebido : BaseDoRepasse.Recebido, hoje, alcance.Origem, alcance.Natureza,
                antes?.CalculoDoParticular ?? CalculoDoParticular.Liquido, alcance.TipoDeAtendimentoId), autor, agora)
            : null;
        return new(atual, nova);
    }

    private static CelulaDoRepasse Celula(Guid profissionalId, IReadOnlyCollection<RegraDeRepasse> regras, TipoNaTabela? tipo, ColunaDoRepasse coluna, DateOnly hoje)
    {
        var alcance = Alcance(tipo, coluna);
        if (tipo is { Id: null } && coluna.PorGuia) return Cinza(coluna, QueVale(regras, profissionalId, tipo.Natureza, null, null, coluna, hoje), NaturezaSemGuia);
        if (tipo is not null && coluna.PorGuia && alcance.Codigo is null)
        {
            return Cinza(coluna, QueVale(regras, profissionalId, tipo.Natureza, null, tipo.Id, coluna, hoje),
                "Este atendimento não tem código TUSS no cadastro: a guia segue a regra do convênio.");
        }

        if (Propria(regras, profissionalId, alcance, hoje) is { } propria)
        {
            return new(coluna.ConvenioId, ValorCurto(propria), Apoio(propria, coluna), true, ParaEditar(propria), true);
        }

        return Cinza(coluna, QueVale(regras, profissionalId, tipo?.Natureza, tipo?.Codigo, tipo?.Id, coluna, hoje), null);
    }

    private static CelulaDoRepasse DoPacote(Guid profissionalId, IReadOnlyCollection<RegraDeRepasse> regras, PacoteNaTabela p, IReadOnlyList<TipoNaTabela> tipos,
        ColunaDoRepasse coluna, DateOnly hoje)
    {
        if (coluna.ConvenioId is not null) return new(coluna.ConvenioId, null, null, false, null, false, "O pacote é só do particular.");
        var sessao = tipos.FirstOrDefault(t => t.Id is not null && t.Id == p.TipoDeAtendimentoId)?.Nome;
        return Cinza(coluna, QueVale(regras, profissionalId, p.Natureza, p.Codigo, p.TipoDeAtendimentoId, coluna, hoje),
            sessao is null ? "A sessão do pacote segue a regra do atendimento dela." : $"A sessão do pacote segue a regra de {sessao}: mude o valor na linha dela.");
    }

    private static CelulaDoRepasse Cinza(ColunaDoRepasse coluna, RegraDeRepasse? vale, string? porQueNao) =>
        new(coluna.ConvenioId, vale is null ? null : ValorCurto(vale), vale is null ? "sem regra" : DeOnde(vale), false, null, porQueNao is null, porQueNao);

    /// <summary>"40%" ou "R$ 150,00": o número da célula.</summary>
    public static string ValorCurto(RegraDeRepasse r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.Tipo == TipoDeRepasse.Percentual ? r.Valor.ToString("0.##", PtBr) + "%" : Dinheiro.Formatar(r.Valor);
    }

    private static string ParaEditar(RegraDeRepasse r) =>
        r.Tipo == TipoDeRepasse.Percentual ? r.Valor.ToString("0.##", PtBr) + "%" : r.Valor.ToString("0.00", PtBr);

    private static string Apoio(RegraDeRepasse r, ColunaDoRepasse coluna) => r.Tipo switch
    {
        TipoDeRepasse.ValorFixoPorAtendimento => "por atendimento",
        TipoDeRepasse.ValorFixo => "por item",
        _ when coluna.PorGuia => r.Base == BaseDoRepasse.Faturado ? "do faturado" : "do recebido",
        _ => r.CalculoDoParticular == CalculoDoParticular.Bruto ? "do bruto" : "do líquido",
    };

    /// <summary>De onde vem o valor cinza: a regra geral, a de outro tipo ou a de um código.</summary>
    private static string DeOnde(RegraDeRepasse r) => r switch
    {
        { EhGeral: true } => "regra geral",
        { TipoDeAtendimentoId: not null } => $"como {r.DescricaoDoProcedimento ?? "o tipo"}",
        { CodigoDoProcedimento: { } codigo } => $"como o código {codigo}",
        { TipoDoAtendimento: { } natureza } => $"como {natureza switch { TipoDeAgendamento.Retorno => "Retorno", TipoDeAgendamento.Exame => "Exame", TipoDeAgendamento.Sessao => "Sessão", _ => "Consulta" }}",
        _ => "regra geral",
    };
}
