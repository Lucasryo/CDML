namespace CDML.Aplicacao.Portas;

/// <summary>Um arquivo guardado: comprovante, boleto, nota do fornecedor, extrato importado.</summary>
/// <param name="Chave">Identificador opaco para buscar de volta. Não é caminho de disco.</param>
/// <param name="Sha256">Impressão do conteúdo: o mesmo arquivo enviado duas vezes é reconhecido.</param>
public sealed record ArquivoGuardado(string Chave, string NomeOriginal, string TipoDeConteudo, long Tamanho, string Sha256);

/// <summary>Guarda e devolve arquivos anexados a lançamentos. Nunca apaga: lançamento estornado mantém o anexo.</summary>
public interface IArmazenamentoDeArquivos
{
    Task<ArquivoGuardado> GuardarAsync(Stream conteudo, string nomeOriginal, string tipoDeConteudo, CancellationToken ct = default);

    Task<Stream?> AbrirAsync(string chave, CancellationToken ct = default);
}
