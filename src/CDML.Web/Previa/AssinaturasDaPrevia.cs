using System.Collections.Concurrent;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Web.Previa;

/// <summary>
/// v107: a assinatura digitalizada na prévia, em memória, com as mesmas regras do motor (só o Master; PNG ou JPG pelos bytes; até
/// 1 MB). Os profissionais da Equipe da prévia e os assinantes dos documentos da prévia são listas fictícias diferentes: a imagem vale
/// para o id de quem a recebeu, como no sistema.
/// </summary>
public sealed class AssinaturasDaPrevia
{
    /// <summary>
    /// Só na prévia: o Master envia a assinatura de quem assina os documentos da prévia (a Equipe da prévia lista outros
    /// profissionais fictícios). POST com a imagem no corpo e ?nome= do profissional. Para a prova da folha impressa com a imagem.
    /// </summary>
    public const string EnderecoDeQuemAssina = "/previa/assinatura-de-quem-assina";

    private readonly ConcurrentDictionary<Guid, AssinaturaNaTela> _imagens = new();

    public IAssinaturaDoProfissional Servico(IUsuarioAtual usuario, IRelogio relogio) => new Na(this, usuario, relogio);

    private sealed class Na(AssinaturasDaPrevia banco, IUsuarioAtual usuario, IRelogio relogio) : IAssinaturaDoProfissional
    {
        public Task<AssinaturaNaTela?> ImagemAsync(Guid profissionalId, CancellationToken ct = default) =>
            Task.FromResult(banco._imagens.TryGetValue(profissionalId, out var a) ? a : null);

        public async Task<Resultado> EnviarAsync(Guid profissionalId, Stream conteudo, string nomeOriginal, CancellationToken ct = default)
        {
            if (!usuario.Pode(PermissoesDoAcesso.Gerenciar)) return Resultado.Falha("A assinatura digitalizada é cadastrada pelo Master.", motivo: MotivoDaFalha.SemPermissao);
            using var memoria = new MemoryStream();
            var buffer = new byte[81920];
            int lidos;
            while ((lidos = await conteudo.ReadAsync(buffer, ct)) > 0)
            {
                memoria.Write(buffer, 0, lidos);
                if (memoria.Length > ImagemDaAssinatura.TamanhoMaximo) break;
            }

            try
            {
                var tipo = ImagemDaAssinatura.Conferir(memoria.GetBuffer().AsSpan(0, (int)Math.Min(memoria.Length, 16)), memoria.Length);
                banco._imagens[profissionalId] = new AssinaturaNaTela(tipo, memoria.ToArray(), relogio.Agora);
                return Resultado.Ok();
            }
            catch (RegraVioladaException e)
            {
                return Resultado.Falha(e.Message, e.Campo);
            }
        }

        public Task<Resultado> RemoverAsync(Guid profissionalId, CancellationToken ct = default)
        {
            if (!usuario.Pode(PermissoesDoAcesso.Gerenciar)) return Task.FromResult(Resultado.Falha("A assinatura digitalizada é cadastrada pelo Master.", motivo: MotivoDaFalha.SemPermissao));
            return Task.FromResult(banco._imagens.TryRemove(profissionalId, out _)
                ? Resultado.Ok()
                : Resultado.Falha("Este profissional não tem assinatura em imagem.", "assinatura"));
        }
    }
}
