using CDML.Dominio.Acesso;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Cadastros.Profissionais;

/// <summary>A imagem da assinatura como a tela e a folha usam: o tipo, os bytes e quando foi enviada.</summary>
public sealed record AssinaturaNaTela(string Tipo, byte[] Conteudo, DateTimeOffset EnviadaEm)
{
    /// <summary>A imagem dentro da página (data:), sem endereço: a folha só existe dentro da sessão de quem a abriu.</summary>
    public string DataUrl => $"data:{Tipo};base64,{Convert.ToBase64String(Conteudo)}";
}

/// <summary>
/// v107 (dono, 03/12/2026): a assinatura digitalizada do profissional. O Master (<see cref="PermissoesDoAcesso.Gerenciar"/>) envia,
/// troca e remove no cadastro do profissional, com trilha; a folha impressa a usa acima da linha. Não substitui a assinatura digital
/// (ICP-Brasil): a tela avisa.
/// </summary>
public interface IAssinaturaDoProfissional
{
    /// <summary>
    /// A imagem para a folha e para a prévia do cadastro; nula sem imagem (ou se o arquivo sumiu: a folha sai com a linha, como antes).
    /// Sem permissão própria: não há endereço que a sirva; só as telas da equipe, já com sessão, a pedem.
    /// </summary>
    Task<AssinaturaNaTela?> ImagemAsync(Guid profissionalId, CancellationToken ct = default);

    /// <summary>Guarda a imagem (PNG ou JPG, até 1 MB) e a liga ao profissional. Campo: assinatura.</summary>
    Task<Resultado> EnviarAsync(Guid profissionalId, Stream conteudo, string nomeOriginal, CancellationToken ct = default);

    Task<Resultado> RemoverAsync(Guid profissionalId, CancellationToken ct = default);
}

public sealed class AssinaturaDoProfissional(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IArmazenamentoDeArquivos arquivos)
    : ServicoDoFinanceiro(dados, usuario, relogio), IAssinaturaDoProfissional
{
    private const string NaoAchado = "Profissional não encontrado: recarregue a lista.";

    public async Task<AssinaturaNaTela?> ImagemAsync(Guid profissionalId, CancellationToken ct = default)
    {
        var p = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == profissionalId && x.AssinaturaArquivo != null)
            .Select(x => new { x.AssinaturaArquivo, x.AssinaturaTipo, x.AssinaturaEm }), ct).ConfigureAwait(false);
        if (p is not { AssinaturaArquivo: { } chave, AssinaturaTipo: { } tipo })
        {
            return null;
        }

        await using var s = await arquivos.AbrirAsync(chave, ct).ConfigureAwait(false);
        if (s is null)
        {
            return null;
        }

        using var memoria = new MemoryStream();
        await s.CopyToAsync(memoria, ct).ConfigureAwait(false);
        return new AssinaturaNaTela(tipo, memoria.ToArray(), p.AssinaturaEm ?? default);
    }

    public Task<Resultado> EnviarAsync(Guid profissionalId, Stream conteudo, string nomeOriginal, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoAcesso.Gerenciar, async () =>
        {
            ArgumentNullException.ThrowIfNull(conteudo);
            var p = await ObterAsync(Dados.Consultar<ProfissionalDaClinica>().Where(x => x.Id == profissionalId), NaoAchado, "profissional", ct).ConfigureAwait(false);

            // Lê até 1 byte além do limite: o tamanho de verdade, não o que o navegador disse.
            using var memoria = new MemoryStream();
            var buffer = new byte[81920];
            int lidos;
            while ((lidos = await conteudo.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await memoria.WriteAsync(buffer.AsMemory(0, lidos), ct).ConfigureAwait(false);
                if (memoria.Length > ImagemDaAssinatura.TamanhoMaximo)
                {
                    break;
                }
            }

            var tipo = ImagemDaAssinatura.Conferir(memoria.GetBuffer().AsSpan(0, (int)Math.Min(memoria.Length, 16)), memoria.Length);
            memoria.Position = 0;
            var guardado = await arquivos.GuardarAsync(memoria, nomeOriginal, tipo, ct).ConfigureAwait(false);
            var trocou = p.AssinaturaArquivo is not null;
            p.TrocarAssinatura(guardado.Chave, tipo, Agora);
            Auditar("profissional.assinatura", nameof(ProfissionalDaClinica), p.Id,
                $"Assinatura digitalizada de {p.Nome} {(trocou ? "trocada" : "enviada")} ({(tipo == "image/png" ? "PNG" : "JPG")}, {guardado.Tamanho / 1024.0:0.#} KB)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RemoverAsync(Guid profissionalId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoAcesso.Gerenciar, async () =>
        {
            var p = await ObterAsync(Dados.Consultar<ProfissionalDaClinica>().Where(x => x.Id == profissionalId), NaoAchado, "profissional", ct).ConfigureAwait(false);
            if (p.AssinaturaArquivo is null)
            {
                throw new RegraVioladaException("Este profissional não tem assinatura em imagem.", "assinatura");
            }

            p.RemoverAssinatura();
            Auditar("profissional.assinatura", nameof(ProfissionalDaClinica), p.Id, $"Assinatura digitalizada de {p.Nome} removida");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
