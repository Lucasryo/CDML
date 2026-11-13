using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// A conferência de "pronta", num lugar só: o que falta para a guia ir ao portal, em frases que dizem
/// o que fazer. A tela mostra a lista; marcar como pronta recusa enquanto houver item.
/// </summary>
public static class Conferencia
{
    public static IReadOnlyList<string> Pendencias(Guia guia, ConvenioDeFaturamento convenio, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(guia);
        ArgumentNullException.ThrowIfNull(convenio);
        var p = new List<string>();
        if (convenio.Situacao == SituacaoDoConvenio.Pausado)
        {
            p.Add("o convênio está pausado: reative o convênio ou use outro");
        }
        else if (convenio.Situacao == SituacaoDoConvenio.Encerrado)
        {
            p.Add("o convênio está encerrado: escolha outro convênio");
        }

        if (guia.DataDoAtendimento > hoje)
        {
            p.Add("a data do atendimento é futura");
        }

        if (guia.Carteirinha is null)
        {
            p.Add("informe a carteirinha do paciente");
        }
        else if (guia.ValidadeDaCarteirinha is { } validade && validade < guia.DataDoAtendimento)
        {
            p.Add($"a carteirinha venceu em {validade:dd/MM/yyyy}, antes do atendimento: confira a carteirinha nova");
        }

        var exigem = guia.Itens.Where(i => convenio.ExigeAutorizacaoPara(i.CodigoTuss)).Select(i => i.CodigoTuss).Distinct().ToList();
        if (exigem.Count > 0)
        {
            if (guia.NumeroDaAutorizacao is null)
            {
                p.Add($"o convênio exige autorização para {string.Join(", ", exigem)}: informe o número da autorização");
            }
            else if (guia.ValidadeDaAutorizacao is { } va && va < guia.DataDoAtendimento)
            {
                p.Add($"a autorização venceu em {va:dd/MM/yyyy}, antes do atendimento: peça uma nova à operadora");
            }
        }

        foreach (var item in guia.Itens.Where(i => i.ValorUnitario is null))
        {
            p.Add($"sem preço na tabela do convênio em {guia.DataDoAtendimento:dd/MM/yyyy}: {item.CodigoTuss}{(item.Descricao.Length > 0 ? $" ({item.Descricao})" : string.Empty)}");
        }

        if (guia.Tipo == TipoDeGuia.Consulta && (guia.Itens.Count != 1 || guia.Itens[0].Quantidade != 1))
        {
            p.Add("guia de consulta tem um procedimento só, com quantidade 1: use SP/SADT para mais de um");
        }

        if (!guia.Profissional.Completo)
        {
            p.Add("complete o profissional: nome, conselho, número, UF e CBO");
        }

        return p;
    }

    public static string Rotulo(SituacaoDaGuia s) => s switch
    {
        SituacaoDaGuia.Rascunho => "Rascunho",
        SituacaoDaGuia.Pronta => "Pronta para baixar",
        SituacaoDaGuia.Baixada => "Baixada · aguardando pagamento",
        SituacaoDaGuia.Paga => "Paga",
        SituacaoDaGuia.Glosada => "Glosada",
        SituacaoDaGuia.EmRecurso => "Glosada · em recurso",
        SituacaoDaGuia.Perda => "Perda aprovada",
        SituacaoDaGuia.Cancelada => "Cancelada",
        _ => s.ToString(),
    };
}
