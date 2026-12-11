using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// A central de documentos, num lugar só: todo documento clínico emitido ganha aqui, no MESMO salvamento da emissão, o número
/// do ano, o código de conferência e o conteúdo congelado. Quem emite chama <see cref="RegistrarSemSalvarAsync"/> e salva.
/// </summary>
public static class CentralDeDocumentos
{
    /// <summary>Quantas vezes sorteia outro código, se o sorteado já existir (praticamente nunca: 32^8 combinações).</summary>
    private const int Sorteios = 5;

    public static async Task<DocumentoNaCentralDeDocumentos> RegistrarSemSalvarAsync(IDadosDoFinanceiro dados, TipoNaCentral tipo, Guid origemId,
        Guid? atendimentoId, Guid pacienteId, string titulo, string conteudo, string profissional, Autor autor, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var ano = agora.Year;

        // O próximo do ano. Dois documentos no mesmo instante: o índice único (Ano, Sequencia) recusa o segundo, que tenta de novo.
        var ultimo = await dados.PrimeiroAsync(dados.Ler<DocumentoNaCentralDeDocumentos>().Where(d => d.Ano == ano)
            .OrderByDescending(d => d.Sequencia).Select(d => (int?)d.Sequencia), ct).ConfigureAwait(false) ?? 0;
        var codigo = DocumentoNaCentralDeDocumentos.NovoCodigo();
        for (var i = 0; i < Sorteios && await dados.ExisteAsync(dados.Ler<DocumentoNaCentralDeDocumentos>().Where(d => d.Codigo == codigo), ct).ConfigureAwait(false); i++)
        {
            codigo = DocumentoNaCentralDeDocumentos.NovoCodigo();
        }

        var registro = DocumentoNaCentralDeDocumentos.Registrar(tipo, origemId, atendimentoId, pacienteId, ano, ultimo + 1, codigo, titulo, conteudo, profissional, autor, agora);
        dados.Adicionar(registro);
        return registro;
    }

    /// <summary>O conteúdo congelado de uma lista (receita, pedido de exame): título, paciente, data, itens numerados e o resto.</summary>
    public static string Conteudo(string titulo, string paciente, DateOnly data, IEnumerable<string> linhas, string profissional, string? rodape = null)
    {
        var corpo = string.Join('\n', linhas);
        return $"{titulo}\nPaciente: {paciente}\nData: {data:dd/MM/yyyy}\n\n{corpo}\n\n{profissional}" + (rodape is null ? string.Empty : $"\n{rodape}");
    }

    /// <summary>
    /// v118: só o corpo do <see cref="Conteudo"/> (sem o título, o paciente e a data do topo nem o profissional e o número do pé), para
    /// a folha A4 montar o cabeçalho e a assinatura do jeito dela. Texto fora do molde volta inteiro.
    /// </summary>
    public static string Corpo(string conteudo)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        var texto = conteudo.Replace("\r\n", "\n", StringComparison.Ordinal);
        var inicio = texto.IndexOf("\n\n", StringComparison.Ordinal);
        var fim = texto.LastIndexOf("\n\n", StringComparison.Ordinal);
        return inicio < 0 || fim <= inicio ? texto.Trim() : texto[(inicio + 2)..fim].Trim('\n');
    }

    public static IEnumerable<string> Numerados(IEnumerable<string> itens) => itens.Select((x, i) => $"{i + 1}. {x}");
}
