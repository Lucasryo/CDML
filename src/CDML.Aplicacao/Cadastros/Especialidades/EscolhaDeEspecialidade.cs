using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Cadastros.Especialidades;

/// <summary>
/// A regra única da escolha da especialidade, usada pelos cinco lugares que a guardam (profissional, tipo de atendimento,
/// lista de espera, regra de retenção e retorno devido): o nome escolhido tem de estar ATIVO no cadastro da clínica e é
/// guardado como está lá. Compatibilidade com o que já está gravado: o valor que o registro já tinha (texto livre de antes do
/// cadastro, ou especialidade desativada depois) continua valendo enquanto não for trocado.
/// </summary>
public static class EscolhaDeEspecialidade
{
    /// <param name="informada">O que a tela mandou (nulo ou vazio: nenhuma especialidade).</param>
    /// <param name="atual">O que o registro já guarda (nulo ao criar).</param>
    /// <returns>O nome como está no cadastro; nulo quando nenhuma foi escolhida.</returns>
    public static async Task<string?> ConferirAsync(IDadosDoFinanceiro dados, string? informada, string? atual, CancellationToken ct, string campo = "especialidade")
    {
        ArgumentNullException.ThrowIfNull(dados);
        var nome = EspecialidadeDaClinica.Limpar(informada);
        if (nome is null)
        {
            return null;
        }

        if (atual is not null && EspecialidadeDaClinica.MesmoNome(nome, atual))
        {
            return atual;
        }

        var cadastro = await dados.ListarAsync(dados.Ler<EspecialidadeDaClinica>().Select(e => new { e.Nome, e.Ativa }), ct).ConfigureAwait(false);
        var achada = cadastro.FirstOrDefault(e => EspecialidadeDaClinica.MesmoNome(e.Nome, nome));
        if (achada is null)
        {
            throw new RegraVioladaException($"\"{nome}\" não está no cadastro de especialidades: escolha uma da lista (ou cadastre-a em Especialidades e exames).", campo);
        }

        if (!achada.Ativa)
        {
            throw new RegraVioladaException($"{achada.Nome} está desativada no cadastro de especialidades: escolha outra ou reative-a em Especialidades e exames.", campo);
        }

        return achada.Nome;
    }
}
