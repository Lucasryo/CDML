using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Servicos;

/// <summary>O que a limpeza desliga (na prévia) ou desligou (ao aplicar). Zero em tudo: já estava limpo.</summary>
/// <param name="Tipos">Tipos de atendimento com o texto de uma especialidade.</param>
/// <param name="Precos">Preços com tipo de atendimento (ou código) que guardam uma especialidade.</param>
/// <param name="Profissionais">Profissionais com especialidade no cadastro.</param>
/// <param name="Especialidades">Especialidades ativas (ficam inativas).</param>
/// <param name="PrecosAntigos">Preços só por especialidade (sem tipo): ficam como estão, no histórico, sem valer para nada.</param>
/// <param name="ConversaoPendente">A conversão da partida ainda não rodou: a limpeza roda ela antes (o preço antigo ganha o tipo dele).</param>
public sealed record ResultadoDaLimpeza(int Tipos, int Precos, int Profissionais, int Especialidades, int PrecosAntigos, bool ConversaoPendente)
{
    public int Vinculos => Tipos + Precos + Profissionais;

    public bool NadaAFazer => Vinculos == 0 && Especialidades == 0 && !ConversaoPendente;

    public string Frase(bool previa) => NadaAFazer
        ? "Nada a limpar: nenhum vínculo de especialidade e nenhuma especialidade ativa."
        : $"{(previa ? "Vai desligar" : "Desligou")} {Vinculos} vínculo(s) de especialidade: {Tipos} tipo(s) de atendimento, {Precos} preço(s) e {Profissionais} profissional(is); "
          + $"{(previa ? "vai desativar" : "desativou")} {Especialidades} especialidade(s). {PrecosAntigos} preço(s) antigo(s) só por especialidade ficam no histórico, sem valer."
          + (ConversaoPendente ? $" Antes, {(previa ? "vai copiar" : "copiou")} o preço antigo para o tipo de atendimento dele (a conversão da partida)." : string.Empty);
}

/// <summary>
/// v95, adendo 3 (dono, 29/11/2026: "Retirar todo vínculo de especialidade, vamos ter somente profissionais e tipos de serviços"): a
/// limpeza dos dados, rodada UMA vez na produção depois da publicação, com backup e o OK do dono (comando "limpar-especialidades"). É
/// idempotente (a segunda vez acha zero) e tem prévia. Na ordem:
/// <list type="number">
/// <item>roda a conversão da partida (<see cref="ServicosSemEspecialidade"/>), se ainda não rodou: o preço antigo por especialidade
/// ganha o tipo de atendimento dele, achado pelo TEXTO da especialidade (na produção a ligação é só por texto);</item>
/// <item>tira o texto da especialidade dos tipos de atendimento, dos preços com tipo (ou código) e dos profissionais;</item>
/// <item>deixa todas as especialidades inativas.</item>
/// </list>
/// Nada se apaga: as tabelas e colunas ficam. O agendamento sem tipo não é tocado (não tem vínculo de especialidade). Cada mudança
/// tem trilha, no mesmo salvamento.
/// </summary>
public static class LimpezaDasEspecialidades
{
    public const string Comando = "limpar-especialidades";

    public static readonly Autor Sistema = new(null, "Sistema (limpeza das especialidades)");

    public static async Task<ResultadoDaLimpeza> PreverAsync(IDadosDoFinanceiro dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var pendente = !await dados.ExisteAsync(dados.Ler<RegistroDeAuditoria>().Where(r => r.Acao == ServicosSemEspecialidade.Acao), ct).ConfigureAwait(false);
        var tipos = await dados.ContarAsync(dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Especialidade != null), ct).ConfigureAwait(false);
        var precos = await dados.ContarAsync(dados.Ler<PrecoDoParticular>().Where(p => p.Especialidade != null && (p.TipoDeAtendimentoId != null || p.CodigoDoProcedimento != null)), ct)
            .ConfigureAwait(false);
        var antigos = await dados.ContarAsync(dados.Ler<PrecoDoParticular>().Where(p => p.Especialidade != null && p.TipoDeAtendimentoId == null && p.CodigoDoProcedimento == null), ct)
            .ConfigureAwait(false);
        var profissionais = await dados.ContarAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Especialidade != null), ct).ConfigureAwait(false);
        var especialidades = await dados.ContarAsync(dados.Ler<EspecialidadeDaClinica>().Where(e => e.Ativa), ct).ConfigureAwait(false);
        return new ResultadoDaLimpeza(tipos, precos, profissionais, especialidades, antigos, pendente);
    }

    /// <summary>Aplica e devolve o que fez (a prévia de antes, quando havia o que fazer). Um salvamento só para a limpeza.</summary>
    public static async Task<ResultadoDaLimpeza> AplicarAsync(IDadosDoFinanceiro dados, DateTimeOffset agora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var antes = await PreverAsync(dados, ct).ConfigureAwait(false);
        if (antes.NadaAFazer) return antes;
        if (antes.ConversaoPendente) await ServicosSemEspecialidade.RodarAsync(dados, agora, ct).ConfigureAwait(false);

        void Trilha(string acao, string entidade, Guid? id, string resumo) =>
            dados.Adicionar(RegistroDeAuditoria.Novo(acao, entidade, id, resumo, null, Sistema, agora));

        foreach (var t in await dados.ListarAsync(dados.Consultar<TipoDeAtendimentoDaAgenda>().Where(t => t.Especialidade != null), ct).ConfigureAwait(false))
        {
            var era = t.Especialidade;
            t.TirarEspecialidade(Sistema, agora);
            Trilha("agenda.tipo-sem-especialidade", nameof(TipoDeAtendimentoDaAgenda), t.Id, $"Tipo de atendimento {t.Nome}: saiu o vínculo com a especialidade {era}");
        }

        var precos = await dados.ListarAsync(dados.Consultar<PrecoDoParticular>().Where(p => p.Especialidade != null && (p.TipoDeAtendimentoId != null || p.CodigoDoProcedimento != null)), ct)
            .ConfigureAwait(false);
        foreach (var p in precos) p.TirarEspecialidade();
        if (precos.Count > 0)
        {
            Trilha("particular.precos-sem-especialidade", nameof(PrecoDoParticular), null,
                $"{precos.Count} preço(s) com tipo de atendimento ou código: saiu o vínculo com a especialidade (o valor e a vigência ficam)");
        }

        foreach (var p in await dados.ListarAsync(dados.Consultar<ProfissionalDaClinica>().Where(p => p.Especialidade != null), ct).ConfigureAwait(false))
        {
            var era = p.Especialidade;
            p.TirarEspecialidade();
            Trilha("profissional.sem-especialidade", nameof(ProfissionalDaClinica), p.Id, $"Profissional {p.Nome}: saiu o vínculo com a especialidade {era}");
        }

        foreach (var e in await dados.ListarAsync(dados.Consultar<EspecialidadeDaClinica>().Where(e => e.Ativa), ct).ConfigureAwait(false))
        {
            e.Desativar(Sistema, agora);
            Trilha("especialidade.desativada", nameof(EspecialidadeDaClinica), e.Id, $"Especialidade {e.Nome} desativada: o sistema não usa mais especialidade");
        }

        Trilha("especialidades.limpeza", nameof(EspecialidadeDaClinica), null, antes.Frase(previa: false));
        await dados.SalvarAsync(ct).ConfigureAwait(false);
        return antes;
    }
}
