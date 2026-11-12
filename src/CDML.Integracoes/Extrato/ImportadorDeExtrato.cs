using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Extrato;

/// <summary>
/// Importador de extrato: OFX ou planilha (CSV, XLSX, XLS). Não grava nada e nunca lança exceção
/// por causa do arquivo: o que não deu para ler vira <see cref="LinhaRecusada"/> com o motivo em
/// português (número da linha 0 quando o problema é o arquivo inteiro).
/// Planilha sem mapeamento é recusada: a tela chama <see cref="Sugerir"/> antes, mostra a sugestão
/// e a pessoa confirma.
/// </summary>
public sealed class ImportadorDeExtrato : IImportadorDeExtrato, ISugestaoDeMapeamento
{
    /// <summary>Extrato de banco é pequeno; 20 MB já é muito. Mais que isso, provavelmente é o arquivo errado.</summary>
    public const int TamanhoMaximoEmBytes = 20 * 1024 * 1024;

    public PreviaDeExtrato Ler(Stream arquivo, string nomeDoArquivo, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento)
    {
        try
        {
            var (bytes, erro) = LerBytes(arquivo);
            if (erro is not null)
            {
                return Vazia(erro);
            }

            if (formato == FormatoDeExtrato.Ofx)
            {
                return LeitorOfx.Ler(bytes!);
            }

            if (mapeamento is null)
            {
                return Vazia("Para importar planilha, diga antes qual coluna é a data, a descrição e o valor.");
            }

            return LeitorDeExtratoEmPlanilha.Ler(LeitorDePlanilha.Abrir(bytes!, nomeDoArquivo ?? string.Empty), mapeamento);
        }
#pragma warning disable CA1031 // Arquivo ruim nunca derruba a tela: qualquer falha vira recusa com motivo.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            return Vazia("Não consegui ler este arquivo. Confira se é o extrato certo e exporte de novo pelo banco.");
        }
    }

    public SugestaoDeMapeamento Sugerir(Stream arquivo, string nomeDoArquivo)
    {
        try
        {
            var (bytes, erro) = LerBytes(arquivo);
            var tabela = erro is not null
                ? new TabelaDaPlanilha([], null, erro)
                : LeitorDePlanilha.Abrir(bytes!, nomeDoArquivo ?? string.Empty, maximoDeLinhas: 200);
            return SugeridorDeMapeamento.Sugerir(tabela);
        }
#pragma warning disable CA1031
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            return SugeridorDeMapeamento.Sugerir(new TabelaDaPlanilha([], null, "Não consegui ler este arquivo."));
        }
    }

    private static (byte[]? Bytes, string? Erro) LerBytes(Stream arquivo)
    {
        ArgumentNullException.ThrowIfNull(arquivo);
        using var memoria = new MemoryStream();
        var buffer = new byte[81920];
        int lidos;
        while ((lidos = arquivo.Read(buffer, 0, buffer.Length)) > 0)
        {
            memoria.Write(buffer, 0, lidos);
            if (memoria.Length > TamanhoMaximoEmBytes)
            {
                return (null, "O arquivo passa de 20 MB: não parece um extrato. Exporte um período menor.");
            }
        }

        return memoria.Length == 0 ? (null, "O arquivo está vazio.") : (memoria.ToArray(), null);
    }

    private static PreviaDeExtrato Vazia(string motivo) =>
        new(null, null, null, null, null, null, [], [new LinhaRecusada(0, string.Empty, motivo)]);
}
