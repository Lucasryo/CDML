using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// A conferência de "pronta", num lugar só: o que falta para a guia ir ao portal, em frases que dizem
/// o que fazer. A tela mostra a lista; marcar como pronta recusa enquanto houver item.
/// </summary>
public static class Conferencia
{
    /// <summary>As frases de sempre (o <see cref="PendenciaDaGuia.Texto"/> de cada pendência).</summary>
    public static IReadOnlyList<string> Pendencias(Guia guia, ConvenioDeFaturamento convenio, DateOnly hoje) =>
        Detalhadas(guia, convenio, hoje).Select(p => p.Texto).ToList();

    /// <summary>A conferência estruturada: código, frase, campo e ação, na ordem em que a tela mostra.</summary>
    public static IReadOnlyList<PendenciaDaGuia> Detalhadas(Guia guia, ConvenioDeFaturamento convenio, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(guia);
        ArgumentNullException.ThrowIfNull(convenio);
        var p = new List<PendenciaDaGuia>();
        void Add(string codigo, string texto, string campo, string acao, string? referencia = null) => p.Add(new PendenciaDaGuia(codigo, texto, campo, acao, referencia));

        if (convenio.Situacao == SituacaoDoConvenio.Pausado)
        {
            Add(CodigosDePendencia.ConvenioPausado, "o convênio está pausado: reative o convênio ou use outro", "convenio", AcoesDePendencia.ReativarConvenio);
        }
        else if (convenio.Situacao == SituacaoDoConvenio.Encerrado)
        {
            Add(CodigosDePendencia.ConvenioEncerrado, "o convênio está encerrado: escolha outro convênio", "convenio", AcoesDePendencia.TrocarConvenio);
        }

        if (guia.DataDoAtendimento > hoje)
        {
            Add(CodigosDePendencia.AtendimentoFuturo, "a data do atendimento é futura", "dataDoAtendimento", AcoesDePendencia.CorrigirData);
        }

        if (guia.Carteirinha is null)
        {
            Add(CodigosDePendencia.CarteirinhaAusente, "informe a carteirinha do paciente", "carteirinha", AcoesDePendencia.CompletarCarteirinha);
        }
        else if (guia.ValidadeDaCarteirinha is { } validade && validade < guia.DataDoAtendimento)
        {
            Add(CodigosDePendencia.CarteirinhaVencida, $"a carteirinha venceu em {validade:dd/MM/yyyy}, antes do atendimento: confira a carteirinha nova", "validadeDaCarteirinha", AcoesDePendencia.CompletarCarteirinha);
        }

        var exigem = guia.Itens.Where(i => convenio.ExigeAutorizacaoPara(i.CodigoTuss)).Select(i => i.CodigoTuss).Distinct().ToList();
        if (exigem.Count > 0)
        {
            if (guia.SenhaDaAutorizacao is null)
            {
                Add(CodigosDePendencia.AutorizacaoAusente, $"o convênio exige autorização para {string.Join(", ", exigem)}: informe a senha da autorização (está no portal)", "senhaDaAutorizacao", AcoesDePendencia.InformarAutorizacao);
            }
            else if (guia.ValidadeDaSenha is { } va && Guia.SenhaVenceAntesDoAtendimento(va, guia.DataDoAtendimento))
            {
                Add(CodigosDePendencia.AutorizacaoVencida, $"a senha da autorização venceu em {va:dd/MM/yyyy}, antes do atendimento: peça uma nova à operadora", "validadeDaSenha", AcoesDePendencia.InformarAutorizacao);
            }

            if (guia.DataDaAutorizacao is null)
            {
                Add(CodigosDePendencia.DataDaAutorizacaoAusente, "informe a data da autorização (está no portal)", "dataDaAutorizacao", AcoesDePendencia.InformarAutorizacao);
            }
        }

        foreach (var item in guia.Itens.Where(i => i.ValorUnitario is null))
        {
            Add(CodigosDePendencia.ItemSemPreco, $"sem preço na tabela do convênio em {guia.DataDoAtendimento:dd/MM/yyyy}: {item.CodigoTuss}{(item.Descricao.Length > 0 ? $" ({item.Descricao})" : string.Empty)}",
                "itens", AcoesDePendencia.IncluirPreco, item.CodigoTuss);
        }

        if (guia.Tipo == TipoDeGuia.Consulta && (guia.Itens.Count != 1 || guia.Itens[0].Quantidade != 1))
        {
            Add(CodigosDePendencia.ConsultaComMaisDeUmItem, "guia de consulta tem um procedimento só, com quantidade 1: use SP/SADT para mais de um", "itens", AcoesDePendencia.RevisarItens);
        }

        if (guia.Tipo == TipoDeGuia.Consulta && guia.TipoDeConsulta is null)
        {
            Add(CodigosDePendencia.TipoDeConsultaAusente, "diga o tipo da consulta (primeira consulta ou retorno)", "tipoDeConsulta", AcoesDePendencia.EscolherTipoDeConsulta);
        }

        if (guia.Tipo == TipoDeGuia.SpSadt)
        {
            if (guia.TipoDeAtendimento is null)
            {
                Add(CodigosDePendencia.TipoDeAtendimentoAusente, "diga o tipo de atendimento (exame, terapia, pequena cirurgia…)", "tipoDeAtendimento", AcoesDePendencia.EscolherTipoDeAtendimento);
            }
            else if (guia.TipoDeAtendimento == TipoDeAtendimento.Consulta && guia.TipoDeConsulta is null)
            {
                Add(CodigosDePendencia.TipoDeConsultaAusente, "atendimento do tipo consulta pede o tipo da consulta (primeira consulta ou retorno)", "tipoDeConsulta", AcoesDePendencia.EscolherTipoDeConsulta);
            }
        }

        if (!guia.Profissional.Completo)
        {
            Add(CodigosDePendencia.ProfissionalIncompleto, "complete o profissional: nome, conselho, número, UF e CBO", "profissional", AcoesDePendencia.CompletarProfissional);
        }
        else
        {
            if (!TabelasTiss.Conselhos.ContainsKey(guia.Conselho))
            {
                Add(CodigosDePendencia.ConselhoInvalido, $"conselho \"{guia.Conselho}\" não está na tabela do TISS: use a sigla (CRM, CRP, CREFITO, COREN…)", "profissional.conselho", AcoesDePendencia.CompletarProfissional);
            }

            if (!TabelasTiss.Ufs.ContainsKey(guia.UfDoConselho))
            {
                Add(CodigosDePendencia.UfInvalida, $"UF do conselho \"{guia.UfDoConselho}\" inválida: use a sigla do estado (SP, RJ…)", "profissional.uf", AcoesDePendencia.CompletarProfissional);
            }

            if (guia.Cbo.Length != 6 || !guia.Cbo.All(char.IsAsciiDigit))
            {
                Add(CodigosDePendencia.CboInvalido, "o CBO do profissional tem 6 números", "profissional.cbo", AcoesDePendencia.CompletarProfissional);
            }

            if (guia.NumeroNoConselho.Length > 15)
            {
                Add(CodigosDePendencia.NumeroNoConselhoLongo, "o número no conselho tem até 15 caracteres (TISS)", "profissional.numero", AcoesDePendencia.CompletarProfissional);
            }
        }

        if (guia.Valor > TabelasTiss.ValorMaximo || guia.Itens.Any(i => i.Valor > TabelasTiss.ValorMaximo))
        {
            Add(CodigosDePendencia.ValorAcimaDoLimite, "valor acima do que o TISS aceita (R$ 99.999.999,99)", "itens", AcoesDePendencia.RevisarItens);
        }

        return p;
    }

    public static string Rotulo(SituacaoDaGuia s) => s switch
    {
        SituacaoDaGuia.Rascunho => "Rascunho",
        SituacaoDaGuia.Pronta => "Pronta para registrar",
        SituacaoDaGuia.Baixada => "Registrada · aguardando pagamento",
        SituacaoDaGuia.Paga => "Paga",
        SituacaoDaGuia.Glosada => "Glosada",
        SituacaoDaGuia.EmRecurso => "Glosada · em recurso",
        SituacaoDaGuia.Perda => "Perda aprovada",
        SituacaoDaGuia.Cancelada => "Cancelada",
        _ => s.ToString(),
    };
}
