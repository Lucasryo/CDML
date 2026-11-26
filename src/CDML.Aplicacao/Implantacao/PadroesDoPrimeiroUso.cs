using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Implantacao;

/// <summary>
/// Os padrões do primeiro uso, num lugar só (dono, 26/11/2026: "esses impedimentos não podem travar a recepção"). Onde falta um
/// cadastro que tem um padrão SEGURO, o sistema cria o padrão na hora, com a trilha (<see cref="AcaoCriadoSozinho"/>), em vez de
/// recusar: o plano de contas inicial e as formas de pagamento, a categoria da receita do particular (1.01 Consultas
/// particulares), a categoria da diferença de caixa, a conta de recebimentos do PIX e dos cartões e a gaveta "Caixa da recepção".
/// O que pede decisão humana (o nome do banco de verdade, a chave PIX, os preços) fica na Primeira configuração; o padrão criado
/// aparece lá para conferir. Quem chama: o começo de cada ato do balcão e da venda de pacote (antes de mexer em qualquer coisa),
/// e salva logo, para o resto do ato ler o que foi criado.
/// </summary>
public static class PadroesDoPrimeiroUso
{
    public const string NomeDaGaveta = "Caixa da recepção";
    public const string NomeDaContaDeRecebimentos = "Recebimentos no banco";
    public const string AcaoCriadoSozinho = "primeiro-uso.criado";
    public const string CodigoDaReceitaDoParticular = "1.01";

    /// <summary>Quem "assina" a configuração do balcão feita pelo padrão: a Primeira configuração pede para conferir enquanto for ele.</summary>
    public const string NomeDoAutorDoPadrao = "Padrão do primeiro uso";

    public delegate void Trilha(string acao, string entidade, Guid? id, string resumo, string? motivo);

    /// <summary>
    /// Garante os padrões do balcão (plano, formas, categoria da receita, contas do PIX e dos cartões, diferença de caixa) e, com
    /// <paramref name="gaveta"/>, a gaveta. Não salva; devolve se criou algo (quem chama salva antes de seguir).
    /// </summary>
    public static async Task<bool> GarantirDoBalcaoAsync(IDadosDoFinanceiro dados, Autor autor, DateTimeOffset agora, DateOnly hoje, Trilha trilha, bool gaveta,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        ArgumentNullException.ThrowIfNull(trilha);
        var criou = false;

        // 1. O plano de contas e as formas de pagamento (banco novo): o plano inicial, o mesmo do botão "Carregar o plano inicial".
        var categorias = await dados.ListarAsync(dados.Consultar<Categoria>(), ct).ConfigureAwait(false);
        if (categorias.Count == 0)
        {
            categorias = CriarPlanoInicial(dados, []);
            trilha(AcaoCriadoSozinho, nameof(Categoria), null, $"Plano de contas inicial criado sozinho no primeiro uso ({categorias.Count} itens)", null);
            criou = true;
        }

        var formas = await dados.ListarAsync(dados.Ler<FormaDePagamento>(), ct).ConfigureAwait(false);
        foreach (var (nome, tipo) in PlanoDeContasInicial.FormasDePagamento.Where(f => !formas.Any(x => x.Tipo == f.Tipo)))
        {
            // Só a forma que nunca existiu: a desativada pelo financeiro continua desativada.
            var forma = FormaDePagamento.Criar(nome, tipo);
            dados.Adicionar(forma);
            trilha(AcaoCriadoSozinho, nameof(FormaDePagamento), forma.Id, $"Forma de pagamento {nome} criada sozinha no primeiro uso", null);
            criou = true;
        }

        // 2. A configuração do balcão: a categoria da receita do particular e a conta do PIX e dos cartões.
        var config = await dados.PrimeiroAsync(dados.Consultar<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
        if (config is null)
        {
            config = ConfiguracaoDoBalcao.Padrao();
            dados.Adicionar(config);
        }

        var categoria = config.CategoriaDaReceitaId;
        var feitas = new List<string>();
        if (categoria is null)
        {
            categoria = Categoria(dados, categorias, CodigoDaReceitaDoParticular, trilha, ref criou).Id;
            feitas.Add("a categoria da receita do particular (1.01 Consultas particulares)");
        }

        Guid? pix = config.ContaDoPixId, cartoes = config.ContaDosCartoesId;
        if (pix is null || cartoes is null)
        {
            var bancos = await dados.ListarAsync(dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.Banco && c.Ativa).OrderBy(c => c.CriadaEm), ct)
                .ConfigureAwait(false);
            // Um banco só: é ele. Nenhum: nasce "Recebimentos no banco" (saldo zero). Mais de um: o mais antigo, para conferir.
            var banco = bancos.FirstOrDefault();
            if (banco is null)
            {
                banco = ContaFinanceira.Criar(NomeDaContaDeRecebimentos, TipoDeContaFinanceira.Banco, 0m, hoje, agora);
                dados.Adicionar(banco);
                trilha(AcaoCriadoSozinho, nameof(ContaFinanceira), banco.Id, $"Conta {banco.Nome} criada sozinha no primeiro uso (saldo zero), para o PIX e os cartões do balcão", null);
                criou = true;
            }

            pix ??= banco.Id;
            cartoes ??= banco.Id;
            feitas.Add($"a conta do PIX e dos cartões ({banco.Nome})");
        }

        if (feitas.Count > 0)
        {
            config.Definir(pix, cartoes, categoria, new Autor(null, NomeDoAutorDoPadrao), agora);
            trilha(AcaoCriadoSozinho, nameof(ConfiguracaoDoBalcao), config.Id, $"Balcão configurado sozinho no primeiro uso: {string.Join("; ", feitas)}. Confira na Primeira configuração.", null);
            criou = true;
        }

        // 3. A categoria da diferença de caixa (a abertura e o fechamento cegos lançam nela).
        if (!categorias.Any(c => c.Papel == PapelDaCategoria.DiferencaDeCaixa && c.Ativa))
        {
            Categoria(dados, categorias, CodigoDoPapel(PapelDaCategoria.DiferencaDeCaixa), trilha, ref criou);
        }

        // 4. A gaveta: a conta Caixa em dinheiro do balcão.
        if (gaveta && !await dados.ExisteAsync(dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico && c.Ativa), ct).ConfigureAwait(false))
        {
            var conta = ContaFinanceira.Criar(NomeDaGaveta, TipoDeContaFinanceira.CaixaFisico, 0m, hoje, agora);
            dados.Adicionar(conta);
            trilha(AcaoCriadoSozinho, nameof(ContaFinanceira), conta.Id, $"Gaveta {conta.Nome} (Caixa em dinheiro) criada sozinha no primeiro Abrir o caixa, com saldo zero", null);
            criou = true;
        }

        return criou;
    }

    /// <summary>A categoria de um papel (tarifa, diferença de caixa…): a do plano, ou a do plano inicial criada na hora (sem salvar).</summary>
    public static async Task<Guid> CategoriaDoPapelAsync(IDadosDoFinanceiro dados, PapelDaCategoria papel, Trilha trilha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var categorias = await dados.ListarAsync(dados.Ler<Categoria>(), ct).ConfigureAwait(false);
        if (categorias.FirstOrDefault(c => c.Papel == papel && c.Ativa) is { } existente) return existente.Id;
        var criou = false;
        return Categoria(dados, categorias, CodigoDoPapel(papel), trilha, ref criou).Id;
    }

    /// <summary>O plano inicial que ainda falta (por código) e as formas de pagamento; devolve as categorias criadas.</summary>
    public static List<Categoria> CriarPlanoInicial(IDadosDoFinanceiro dados, IReadOnlyCollection<Categoria> existentes)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(existentes);
        var porCodigo = existentes.ToDictionary(c => c.Codigo, StringComparer.Ordinal);
        var criadas = new List<Categoria>();
        foreach (var item in PlanoDeContasInicial.Itens)
        {
            if (porCodigo.ContainsKey(item.Codigo)) continue;
            Categoria? pai = null;
            if (item.CodigoDoPai is { } codigoDoPai && (!porCodigo.TryGetValue(codigoDoPai, out pai) || pai.AceitaLancamento)) continue;
            var categoria = Dominio.Cadastros.Categoria.Criar(item.Codigo, item.Nome, item.Natureza, pai, item.AceitaLancamento, item.Papel);
            dados.Adicionar(categoria);
            porCodigo[item.Codigo] = categoria;
            criadas.Add(categoria);
        }

        return criadas;
    }

    /// <summary>O código do plano inicial, ou, se a clínica já o usa para outra coisa, o primeiro livre abaixo dele (1.01.1, 1.01.2…).</summary>
    private static string CodigoLivre(List<Categoria> categorias, string codigo)
    {
        if (!categorias.Any(c => c.Codigo == codigo)) return codigo;
        for (var n = 1; ; n++)
        {
            var candidato = $"{codigo}.{n}";
            if (!categorias.Any(c => c.Codigo == candidato)) return candidato;
        }
    }

    private static string CodigoDoPapel(PapelDaCategoria papel) =>
        PlanoDeContasInicial.Itens.First(i => i.Papel == papel).Codigo;

    /// <summary>A categoria do código do plano inicial: a que existe (ativa), ou ela e o grupo dela criados agora.</summary>
    private static Categoria Categoria(IDadosDoFinanceiro dados, List<Categoria> categorias, string codigo, Trilha trilha, ref bool criou)
    {
        if (categorias.FirstOrDefault(c => c.Codigo == codigo && c.Ativa && c.AceitaLancamento) is { } existente) return existente;
        var item = PlanoDeContasInicial.Itens.First(i => i.Codigo == codigo);
        var pai = item.CodigoDoPai is { } codigoDoPai ? categorias.FirstOrDefault(c => c.Codigo == codigoDoPai && !c.AceitaLancamento) : null;
        if (item.CodigoDoPai is { } cp && pai is null)
        {
            var itemDoPai = PlanoDeContasInicial.Itens.First(i => i.Codigo == cp);
            pai = Dominio.Cadastros.Categoria.Criar(CodigoLivre(categorias, itemDoPai.Codigo), itemDoPai.Nome, itemDoPai.Natureza, null, false, itemDoPai.Papel);
            dados.Adicionar(pai);
            categorias.Add(pai);
        }

        var nova = Dominio.Cadastros.Categoria.Criar(CodigoLivre(categorias, item.Codigo), item.Nome, item.Natureza, pai, true, item.Papel);
        dados.Adicionar(nova);
        categorias.Add(nova);
        trilha(AcaoCriadoSozinho, nameof(Categoria), nova.Id, $"Categoria {nova.Codigo} {nova.Nome} criada sozinha no primeiro uso", null);
        criou = true;
        return nova;
    }
}
