using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Cadastros;

public enum TipoDeContaFinanceira
{
    /// <summary>Conta em banco: recebe extrato e entra na conciliação.</summary>
    Banco = 1,

    /// <summary>Dinheiro em espécie (gaveta da recepção). Só aceita movimento com sessão de caixa aberta.</summary>
    CaixaFisico = 2,

    /// <summary>Cartão de crédito da clínica: as compras saem daqui e a fatura é paga a partir de um banco.</summary>
    CartaoDeCredito = 3
}

/// <summary>Onde o dinheiro está. O saldo não é guardado: é o saldo inicial mais a soma dos movimentos.</summary>
public sealed class ContaFinanceira
{
    private ContaFinanceira()
    {
        Nome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    public TipoDeContaFinanceira Tipo { get; private set; }

    public string? Banco { get; private set; }

    public string? Agencia { get; private set; }

    public string? Numero { get; private set; }

    public decimal SaldoInicial { get; private set; }

    /// <summary>Dia do saldo inicial: a conta "começa" nesse dia; movimento anterior é recusado.</summary>
    public DateOnly DataDoSaldoInicial { get; private set; }

    /// <summary>Cartão de crédito: dia do vencimento da fatura.</summary>
    public int? DiaDeVencimentoDaFatura { get; private set; }

    public bool Ativa { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public static ContaFinanceira Criar(string nome, TipoDeContaFinanceira tipo, decimal saldoInicial, DateOnly dataDoSaldoInicial, DateTimeOffset agora)
    {
        var conta = new ContaFinanceira { Id = Guid.NewGuid(), Tipo = tipo, Ativa = true, CriadaEm = agora };
        conta.Renomear(nome);
        conta.DefinirSaldoInicial(saldoInicial, dataDoSaldoInicial);
        return conta;
    }

    public void Renomear(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new RegraVioladaException("Dê um nome à conta (por exemplo, \"Banco · conta movimento\").", "nome");
        }

        Nome = nome.Trim();
    }

    public void DefinirDadosBancarios(string? banco, string? agencia, string? numero)
    {
        Banco = string.IsNullOrWhiteSpace(banco) ? null : banco.Trim();
        Agencia = string.IsNullOrWhiteSpace(agencia) ? null : agencia.Trim();
        Numero = string.IsNullOrWhiteSpace(numero) ? null : numero.Trim();
    }

    /// <summary>Mudar o saldo inicial só antes do primeiro movimento: depois disso, a correção é um ajuste.</summary>
    public void DefinirSaldoInicial(decimal saldo, DateOnly data)
    {
        if (!Dinheiro.TemDuasCasas(saldo))
        {
            throw new RegraVioladaException("O saldo inicial tem no máximo duas casas decimais.", "saldoInicial");
        }

        if (Tipo == TipoDeContaFinanceira.CaixaFisico && saldo < 0)
        {
            throw new RegraVioladaException("O caixa em espécie não começa negativo.", "saldoInicial");
        }

        SaldoInicial = saldo;
        DataDoSaldoInicial = data;
    }

    public void DefinirVencimentoDaFatura(int? dia)
    {
        if (dia is < 1 or > 31)
        {
            throw new RegraVioladaException("O dia do vencimento da fatura vai de 1 a 31.", "diaDeVencimentoDaFatura");
        }

        DiaDeVencimentoDaFatura = Tipo == TipoDeContaFinanceira.CartaoDeCredito ? dia : null;
    }

    public void ConferirMovimento(DateOnly data)
    {
        if (!Ativa)
        {
            throw new RegraVioladaException($"A conta \"{Nome}\" está desativada: escolha outra conta ou reative-a no cadastro.", "conta");
        }

        if (data < DataDoSaldoInicial)
        {
            throw new RegraVioladaException(
                $"A conta \"{Nome}\" começa em {DataDoSaldoInicial:dd/MM/yyyy}, com o saldo inicial: use uma data a partir desse dia.", "data");
        }
    }

    public void Ativar() => Ativa = true;

    public void Desativar() => Ativa = false;
}
