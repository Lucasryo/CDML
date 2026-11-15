using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// A fila das senhas de autorização, num lugar só: quais guias entram, em que situação e em que ordem. O que impede a
/// guia (sem senha, sem data, vencida antes do atendimento) é o que a <see cref="Conferencia"/> já diz; aqui só se soma
/// o aviso de validade chegando.
/// </summary>
public static class FilaDeAutorizacoes
{
    /// <summary>Em quantos dias, a contar de hoje, a validade da senha entra em "vencendo".</summary>
    public const int DiasDeSenhaVencendo = 7;

    /// <summary>
    /// A linha da guia na fila, ou nulo quando ela não entra: só rascunho e pronta, e só se o convênio exige autorização
    /// para algum procedimento dela.
    /// </summary>
    public static LinhaDeAutorizacao? Linha(Guia guia, ConvenioDeFaturamento convenio, string nomeDoConvenio, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(guia);
        ArgumentNullException.ThrowIfNull(convenio);
        if (guia.Situacao is not (SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))
        {
            return null;
        }

        var exigem = guia.Itens.Where(i => convenio.ExigeAutorizacaoPara(i.CodigoTuss)).ToList();
        if (exigem.Count == 0)
        {
            return null;
        }

        var pendencias = Conferencia.Detalhadas(guia, convenio, hoje).Where(p => p.Acao == AcoesDePendencia.InformarAutorizacao).ToList();
        var dias = guia.ValidadeDaSenha is { } validade ? validade.DayNumber - hoje.DayNumber : (int?)null;
        var situacao = pendencias.Any(p => p.Codigo == CodigosDePendencia.AutorizacaoVencida) ? SituacaoDaAutorizacao.Vencida
            : pendencias.Count > 0 ? SituacaoDaAutorizacao.SemSenha
            : dias is >= 0 and <= DiasDeSenhaVencendo ? SituacaoDaAutorizacao.Vencendo
            : SituacaoDaAutorizacao.EmDia;
        var primeiro = exigem[0];
        return new LinhaDeAutorizacao(guia.Id, guia.Numero, guia.Situacao, guia.ConvenioId, nomeDoConvenio, guia.PacienteNome, guia.DataDoAtendimento,
            primeiro.Descricao.Length > 0 ? primeiro.Descricao : primeiro.CodigoTuss, exigem.Select(i => i.CodigoTuss).Distinct().ToList(),
            guia.SenhaDaAutorizacao, guia.DataDaAutorizacao, guia.ValidadeDaSenha, situacao, pendencias.Count > 0 ? pendencias[0].Texto : null, dias);
    }

    /// <summary>A fila na ordem de quem pede ação primeiro, com a contagem das quatro situações.</summary>
    public static FilaDasAutorizacoes Montar(IEnumerable<LinhaDeAutorizacao> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var itens = linhas.OrderBy(l => l.Situacao).ThenBy(l => l.ValidadeDaSenha ?? DateOnly.MaxValue).ThenBy(l => l.DataDoAtendimento).ThenBy(l => l.Numero).ToList();
        int Quantas(SituacaoDaAutorizacao s) => itens.Count(l => l.Situacao == s);
        return new FilaDasAutorizacoes(itens, new ResumoDasAutorizacoes(Quantas(SituacaoDaAutorizacao.SemSenha), Quantas(SituacaoDaAutorizacao.Vencida),
            Quantas(SituacaoDaAutorizacao.Vencendo), Quantas(SituacaoDaAutorizacao.EmDia)));
    }
}
