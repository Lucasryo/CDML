namespace CDML.Aplicacao.Portas;

/// <summary>Dados de um PIX estático (copia e cola), no padrão BR Code do Banco Central.</summary>
/// <param name="Chave">Chave PIX da clínica (CPF, CNPJ, e-mail, telefone ou aleatória).</param>
/// <param name="NomeDoRecebedor">Até 25 caracteres, sem acento, como o padrão exige.</param>
/// <param name="Cidade">Até 15 caracteres, sem acento.</param>
/// <param name="Valor">Nulo deixa o valor em aberto para quem paga.</param>
/// <param name="Identificador">Até 25 caracteres alfanuméricos: é o que aparece no extrato e ajuda a conciliar.</param>
public sealed record CobrancaPix(string Chave, string NomeDoRecebedor, string Cidade, decimal? Valor, string Identificador, string? Mensagem);

/// <summary>O PIX pronto para o recibo e a cobrança: o texto copia e cola e o QR Code em SVG.</summary>
public sealed record PixGerado(string CopiaECola, string QrCodeSvg);

/// <summary>Gera PIX estático. Não fala com banco nenhum: o pagamento aparece depois no extrato.</summary>
public interface IGeradorDePix
{
    PixGerado Gerar(CobrancaPix cobranca);
}
