using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recursos;

/// <summary>
/// v111 ("O que há de novo"): se a pessoa que está na tela já viu as novidades de uma versão, e a marca de que viu. Cada um só
/// lê e grava a PRÓPRIA marca (não há como perguntar por outra pessoa). Quem não tem identidade (sem Id) conta como "já viu":
/// nada aparece e nada grava.
/// </summary>
public interface IServicoDeNovidades
{
    Task<bool> JaViuAsync(string versao, CancellationToken ct = default);

    /// <summary>Marca como vista. Repetir não muda nada (duplo clique, duas abas).</summary>
    Task<Resultado> MarcarVistaAsync(string versao, CancellationToken ct = default);
}

public sealed class ServicoDeNovidades(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio) : IServicoDeNovidades
{
    public async Task<bool> JaViuAsync(string versao, CancellationToken ct = default)
    {
        if (usuario.Id is not { } eu || !NovidadeVista.VersaoValida(versao)) return true;
        var v = versao.Trim();
        return await dados.ExisteAsync(dados.Ler<NovidadeVista>().Where(n => n.UsuarioId == eu && n.Versao == v), ct).ConfigureAwait(false);
    }

    public async Task<Resultado> MarcarVistaAsync(string versao, CancellationToken ct = default)
    {
        // Quem é e que horas são: lidos antes do primeiro await (lição do circuito que fecha no meio).
        var eu = usuario.Id;
        var agora = relogio.Agora;
        if (eu is not { } id) return Resultado.Ok();
        if (!NovidadeVista.VersaoValida(versao)) return Resultado.Falha("Versão inválida.", "versao", MotivoDaFalha.Regra);
        var v = versao.Trim();
        if (await dados.ExisteAsync(dados.Ler<NovidadeVista>().Where(n => n.UsuarioId == id && n.Versao == v), ct).ConfigureAwait(false)) return Resultado.Ok();
        try
        {
            dados.Adicionar(NovidadeVista.Marcar(id, v, agora));
            await dados.SalvarAsync(ct).ConfigureAwait(false);
        }
        catch (RegistroRepetidoException)
        {
            // Outra aba marcou no mesmo instante: já está visto, que é o que se queria.
            dados.Descartar();
        }

        return Resultado.Ok();
    }
}
