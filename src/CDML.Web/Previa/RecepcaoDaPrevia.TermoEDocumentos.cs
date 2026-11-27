using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// O termo LGPD e os documentos do paciente na prévia: José Roberto com o termo aceito e dois documentos (identidade e um pedido
/// médico de fora), Helena com o termo aceito, Lucas com o aceite revogado; os demais sem termo. Os arquivos são de
/// mentira e moram só na memória (nada vai ao disco). O serviço é o do motor.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    private static readonly ArquivosDaPrevia ArquivosEmMemoria = new();

    /// <summary>Guarda um arquivo semeado (ex.: o XML da nota já importada) no mesmo armazenamento em memória dos serviços da prévia.</summary>
    internal static ArquivoGuardado GuardarArquivoSemeado(byte[] conteudo, string nomeOriginal, string tipoDeConteudo) =>
        ArquivosEmMemoria.Guardar(conteudo, nomeOriginal, tipoDeConteudo);

    public ITermoEDocumentosNaTela TermoEDocumentos(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new TermoEDocumentosSobreOMotor(new ServicoDoTermoEDosDocumentos(dados, usuario, relogio, ArquivosEmMemoria));
    }

    private static void SemearTermoEDocumentos(DadosEmMemoria d, Autor autor, DateTimeOffset agora)
    {
        // Só quem tem ficha da recepção (a prévia tem uma Helena duplicada, sem ficha, para a mescla).
        var comFicha = d.Ler<Paciente>().Select(p => p.Id).ToHashSet();
        Guid? Pessoa(string nome) => d.Ler<Contraparte>().FirstOrDefault(c => c.Nome == nome && c.Tipo == TipoDeContraparte.Paciente && comFicha.Contains(c.Id))?.Id;
        if (Pessoa("José Roberto Alves") is { } jose)
        {
            d.Por(TermoDeDadosDoPaciente.Aceitar(jose, autor, agora.AddDays(-30)));
            Documento(d, jose, TipoDeDocumentoAdministrativo.Identidade, null, "rg-jose-frente-e-verso.pdf", autor, agora.AddDays(-30));
            Documento(d, jose, TipoDeDocumentoAdministrativo.PedidoExterno, "Ultrassom de abdome, pedido de fora", "pedido-ultrassom.jpg", autor, agora.AddDays(-2));
        }

        if (Pessoa("Helena Prado Nunes") is { } helena) d.Por(TermoDeDadosDoPaciente.Aceitar(helena, autor, agora.AddDays(-90)));
        if (Pessoa("Lucas Henrique Barros") is { } lucas)
        {
            var t = d.Por(TermoDeDadosDoPaciente.Aceitar(lucas, autor, agora.AddDays(-200)));
            t.Revogar(new Autor(null, "Sofia Lima"), agora.AddDays(-12));
        }
    }

    private static void Documento(DadosEmMemoria d, Guid paciente, TipoDeDocumentoAdministrativo tipo, string? descricao, string nome, Autor autor, DateTimeOffset em)
    {
        var conteudo = Encoding.UTF8.GetBytes($"Arquivo fictício da prévia: {nome}");
        var guardado = ArquivosEmMemoria.Guardar(conteudo, nome, DocumentoAdministrativoDoPaciente.TiposAceitos[Path.GetExtension(nome)]);
        d.Por(DocumentoAdministrativoDoPaciente.Anexar(paciente, tipo, descricao, guardado.Chave, nome, guardado.TipoDeConteudo, guardado.Tamanho, guardado.Sha256, autor, em));
    }

    /// <summary>A porta de arquivos da prévia: só memória, nunca disco. Como a de verdade, não apaga.</summary>
    private sealed class ArquivosDaPrevia : IArmazenamentoDeArquivos
    {
        private readonly ConcurrentDictionary<string, byte[]> _arquivos = new(StringComparer.Ordinal);

        public ArquivoGuardado Guardar(byte[] conteudo, string nomeOriginal, string tipoDeConteudo)
        {
            var chave = Guid.NewGuid().ToString("N");
            _arquivos[chave] = conteudo;
            return new ArquivoGuardado(chave, nomeOriginal, tipoDeConteudo, conteudo.LongLength, Convert.ToHexString(SHA256.HashData(conteudo)).ToLowerInvariant());
        }

        public async Task<ArquivoGuardado> GuardarAsync(Stream conteudo, string nomeOriginal, string tipoDeConteudo, CancellationToken ct = default)
        {
            using var m = new MemoryStream();
            await conteudo.CopyToAsync(m, ct).ConfigureAwait(false);
            return Guardar(m.ToArray(), nomeOriginal, tipoDeConteudo);
        }

        public Task<Stream?> AbrirAsync(string chave, CancellationToken ct = default) =>
            Task.FromResult<Stream?>(_arquivos.TryGetValue(chave, out var b) ? new MemoryStream(b, writable: false) : null);
    }
}
