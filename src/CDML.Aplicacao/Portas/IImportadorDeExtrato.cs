namespace CDML.Aplicacao.Portas;

/// <summary>Formatos de extrato que a clínica pode importar.</summary>
public enum FormatoDeExtrato
{
    Ofx,
    Planilha
}

/// <summary>Uma linha do extrato como o banco mandou. Valor positivo entra, negativo sai.</summary>
/// <param name="IdentificadorNoBanco">Identificador da transação no arquivo (FITID no OFX), quando houver. É o que impede importar a mesma linha duas vezes.</param>
public sealed record LinhaDeExtrato(
    DateOnly Data,
    decimal Valor,
    string Descricao,
    string? IdentificadorNoBanco,
    string? Documento,
    decimal? SaldoApos);

/// <summary>Linha que o importador não aceitou, com o número da linha no arquivo e o motivo em português.</summary>
public sealed record LinhaRecusada(int NumeroDaLinha, string Conteudo, string Motivo);

/// <summary>Como ler uma planilha de extrato: qual coluna é o quê. Fica salvo por conta bancária.</summary>
public sealed record MapeamentoDePlanilha(
    string ColunaData,
    string ColunaDescricao,
    string? ColunaValor,
    string? ColunaEntrada,
    string? ColunaSaida,
    string? ColunaDocumento,
    string FormatoDaData,
    int LinhasDeCabecalho);

/// <summary>O que o arquivo trouxe, antes de qualquer gravação: a tela mostra a prévia e só grava quando a pessoa confirma.</summary>
public sealed record PreviaDeExtrato(
    string? Banco,
    string? Agencia,
    string? Conta,
    DateOnly? Inicio,
    DateOnly? Fim,
    decimal? SaldoFinal,
    IReadOnlyList<LinhaDeExtrato> Linhas,
    IReadOnlyList<LinhaRecusada> Recusadas);

/// <summary>Lê um arquivo de extrato e devolve a prévia. Não grava nada.</summary>
public interface IImportadorDeExtrato
{
    PreviaDeExtrato Ler(Stream arquivo, string nomeDoArquivo, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento);
}
