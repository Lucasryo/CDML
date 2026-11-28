using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Cadastros.Especialidades;

/// <summary>
/// v89 (dono, 28/11/2026): o "Quem atende" que a clínica escreveu à mão vira ligação com os profissionais cadastrados. Roda uma vez
/// por especialidade (idempotente: marca <see cref="EspecialidadeDaClinica.TextoConferidoEm"/>), com trilha. O nome que bate com UM
/// profissional liga; o que não bate (ou bate com mais de um) fica "a ligar" e vira pendência do Termine a configuração. Um título
/// de uma palavra só ("Pediatra", o do catálogo) não é nome de pessoa: não liga e não vira pendência.
/// </summary>
public static class LigacaoAutomaticaDasEspecialidades
{
    public static readonly Autor Sistema = new(null, "Sistema (ligação automática das especialidades)");

    /// <summary>Quantas especialidades foram conferidas agora (0 quando já estava tudo conferido).</summary>
    public static async Task<int> RodarAsync(IDadosDoFinanceiro dados, DateTimeOffset agora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var pendentes = await dados.ListarAsync(dados.Consultar<EspecialidadeDaClinica>().Where(e => e.TextoConferidoEm == null && e.TituloDoProfissional != null), ct)
            .ConfigureAwait(false);
        if (pendentes.Count == 0) return 0;
        var profissionais = (await dados.ListarAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .Select(p => (p.Id, p.Nome)).ToList();
        var ids = pendentes.Select(e => e.Id).ToList();
        var existentes = (await dados.ListarAsync(dados.Ler<ProfissionalDaEspecialidade>().Where(l => ids.Contains(l.EspecialidadeId)), ct).ConfigureAwait(false))
            .Select(l => (l.EspecialidadeId, l.ProfissionalId)).ToHashSet();
        var titulos = CatalogoInicialDaClinica.Padrao.Especialidades.Select(e => e.Profissional).Where(t => t is not null).Select(t => NomesDeQuemAtende.Comparavel(t)).ToHashSet();
        foreach (var e in pendentes)
        {
            var (ligados, sobra) = NomesDeQuemAtende.Ligar(e.TituloDoProfissional, profissionais);
            var novos = ligados.Where(p => !existentes.Contains((e.Id, p))).ToList();
            foreach (var p in novos) dados.Adicionar(ProfissionalDaEspecialidade.Ligar(e.Id, p, Sistema, agora));
            // Título, não pessoa: uma palavra só, ou o título do catálogo ("Pediatra", "Psicóloga").
            var aLigar = sobra.Where(s => s.Trim().Contains(' ', StringComparison.Ordinal) && !titulos.Contains(NomesDeQuemAtende.Comparavel(s))).ToList();
            e.TextoConferido(aLigar.Count == 0 ? null : string.Join(", ", aLigar), agora);
            dados.Adicionar(RegistroDeAuditoria.Novo("especialidade.quem-atende-ligado", nameof(EspecialidadeDaClinica), e.Id,
                $"Quem atende de {e.Nome}: {novos.Count} profissional(is) ligado(s) pelo texto \"{e.TituloDoProfissional}\""
                + (aLigar.Count > 0 ? $"; a ligar: {string.Join(", ", aLigar)}" : string.Empty), null, Sistema, agora));
        }

        await dados.SalvarAsync(ct).ConfigureAwait(false);
        return pendentes.Count;
    }
}
