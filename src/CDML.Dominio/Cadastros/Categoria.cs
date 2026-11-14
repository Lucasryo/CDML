using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Cadastros;

public enum NaturezaDaCategoria
{
    Receita = 1,
    Despesa = 2
}

/// <summary>
/// Papel fixo que o motor procura sozinho (juros recebidos, tarifa de banco…). A clínica pode
/// renomear a categoria; o papel é o que o código usa, nunca o nome.
/// </summary>
public enum PapelDaCategoria
{
    Nenhum = 0,
    JurosEMultasRecebidos = 1,
    JurosEMultasPagos = 2,
    DescontosConcedidos = 3,
    DescontosObtidos = 4,
    TarifasBancarias = 5,
    DiferencaDeCaixa = 6,

    /// <summary>Repasses a profissionais: a conta a pagar que o fechamento do repasse gera.</summary>
    Repasses = 7
}

/// <summary>
/// Conta do plano de contas, em árvore (grupo → conta). Grupo só agrupa; lançamento vai na conta
/// de último nível (<see cref="AceitaLancamento"/>).
/// </summary>
public sealed class Categoria
{
    private Categoria()
    {
        Codigo = string.Empty;
        Nome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Código hierárquico: "1", "1.02", "2.05.03".</summary>
    public string Codigo { get; private set; }

    public string Nome { get; private set; }

    public NaturezaDaCategoria Natureza { get; private set; }

    public Guid? PaiId { get; private set; }

    public bool AceitaLancamento { get; private set; }

    public PapelDaCategoria Papel { get; private set; }

    public bool Ativa { get; private set; }

    public static Categoria Criar(string codigo, string nome, NaturezaDaCategoria natureza, Categoria? pai, bool aceitaLancamento, PapelDaCategoria papel = PapelDaCategoria.Nenhum)
    {
        if (pai is not null)
        {
            if (pai.Natureza != natureza)
            {
                throw new RegraVioladaException("A conta precisa ter a mesma natureza (receita ou despesa) do grupo.", "pai");
            }

            if (pai.AceitaLancamento)
            {
                throw new RegraVioladaException($"\"{pai.Nome}\" recebe lançamentos e não pode virar grupo.", "pai");
            }
        }

        var c = new Categoria { Id = Guid.NewGuid(), Natureza = natureza, PaiId = pai?.Id, AceitaLancamento = aceitaLancamento, Papel = papel, Ativa = true };
        c.Alterar(codigo, nome);
        return c;
    }

    public void Alterar(string codigo, string nome)
    {
        if (string.IsNullOrWhiteSpace(codigo) || !codigo.Trim().All(ch => char.IsAsciiDigit(ch) || ch == '.'))
        {
            throw new RegraVioladaException("O código usa números separados por ponto (exemplo: 2.05).", "codigo");
        }

        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new RegraVioladaException("Informe o nome da categoria.", "nome");
        }

        Codigo = codigo.Trim();
        Nome = nome.Trim();
    }

    public void ConferirLancamento(NaturezaDaCategoria esperada)
    {
        if (!Ativa)
        {
            throw new RegraVioladaException($"A categoria \"{Nome}\" está desativada: escolha outra.", "categoria");
        }

        if (!AceitaLancamento)
        {
            throw new RegraVioladaException($"\"{Nome}\" é um grupo: escolha uma das contas dentro dele.", "categoria");
        }

        if (Natureza != esperada)
        {
            throw new RegraVioladaException(
                esperada == NaturezaDaCategoria.Receita
                    ? $"\"{Nome}\" é categoria de despesa: para conta a receber, escolha uma categoria de receita."
                    : $"\"{Nome}\" é categoria de receita: para conta a pagar, escolha uma categoria de despesa.",
                "categoria");
        }
    }

    public void Ativar() => Ativa = true;

    public void Desativar() => Ativa = false;
}

/// <summary>Segunda dimensão do resultado (unidade, especialidade, profissional): a clínica escolhe.</summary>
public sealed class CentroDeCusto
{
    private CentroDeCusto()
    {
        Codigo = string.Empty;
        Nome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Codigo { get; private set; }

    public string Nome { get; private set; }

    public bool Ativo { get; private set; }

    public static CentroDeCusto Criar(string codigo, string nome)
    {
        var c = new CentroDeCusto { Id = Guid.NewGuid(), Ativo = true };
        c.Alterar(codigo, nome);
        return c;
    }

    public void Alterar(string codigo, string nome)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            throw new RegraVioladaException("Informe o código do centro de custo.", "codigo");
        }

        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new RegraVioladaException("Informe o nome do centro de custo.", "nome");
        }

        Codigo = codigo.Trim();
        Nome = nome.Trim();
    }

    public void Ativar() => Ativo = true;

    public void Desativar() => Ativo = false;
}

public enum TipoDeFormaDePagamento
{
    Dinheiro = 1,
    Pix = 2,
    Boleto = 3,
    Transferencia = 4,
    CartaoDeDebito = 5,
    CartaoDeCredito = 6,
    Cheque = 7,
    DebitoAutomatico = 8,
    Outro = 9
}

/// <summary>Como o dinheiro foi pago ou recebido (Pix, boleto, dinheiro…).</summary>
public sealed class FormaDePagamento
{
    private FormaDePagamento()
    {
        Nome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    public TipoDeFormaDePagamento Tipo { get; private set; }

    public bool Ativa { get; private set; }

    public static FormaDePagamento Criar(string nome, TipoDeFormaDePagamento tipo)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new RegraVioladaException("Informe o nome da forma de pagamento.", "nome");
        }

        return new FormaDePagamento { Id = Guid.NewGuid(), Nome = nome.Trim(), Tipo = tipo, Ativa = true };
    }

    public void Renomear(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new RegraVioladaException("Informe o nome da forma de pagamento.", "nome");
        }

        Nome = nome.Trim();
    }

    public void Ativar() => Ativa = true;

    public void Desativar() => Ativa = false;
}
