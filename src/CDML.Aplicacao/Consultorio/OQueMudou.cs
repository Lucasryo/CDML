using System.Globalization;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>Uma medida da última consulta comparada com a mais nova: a seta (<paramref name="Sentido"/> -1, 0 ou 1) e a diferença.</summary>
public sealed record MedidaComparada(string Nome, string Antes, string Agora, string Diferenca, int Sentido, DateTimeOffset AgoraEm);

/// <summary>Um direito de retorno (prazo do cadastro) que ainda não tem horário marcado.</summary>
public sealed record RetornoEmAberto(string ComQuem, DateOnly PedidoEm, DateOnly Prazo, bool Vencido);

/// <summary>
/// "O que mudou desde a última consulta" (dono, 22/11/2026): o que aconteceu com o paciente depois do último atendimento
/// FINALIZADO, sem contar o de agora. Tudo vem do que o sistema já guarda (o histórico, os sinais no tempo, a lista de alergias, os
/// retornos devidos); o que o sistema não sabe não aparece. <see cref="Vazio"/>: nada mudou, e o cartão não aparece.
/// </summary>
/// <param name="RemediosEmUso">A lista atual de remédios em uso, só quando foi atualizada depois da última consulta (o texto livre
/// não guarda a versão anterior: o sistema não sabe dizer o que saiu, e não diz).</param>
public sealed record OQueMudou(
    DateOnly UltimaConsulta,
    int DiasDesde,
    string ComQuem,
    IReadOnlyList<ItemDoHistorico> ExamesEAnexos,
    IReadOnlyList<ItemDoHistorico> Documentos,
    IReadOnlyList<string> Receitados,
    IReadOnlyList<string> RemediosEmUso,
    DateTimeOffset? RemediosAtualizadosEm,
    string? RemediosAtualizadosPor,
    IReadOnlyList<string> AlergiasNovas,
    IReadOnlyList<MedidaComparada> Medidas,
    IReadOnlyList<RetornoEmAberto> Retornos,
    IReadOnlyList<ItemDoHistorico> Faltas)
{
    public bool Vazio => ExamesEAnexos.Count == 0 && Documentos.Count == 0 && Receitados.Count == 0 && RemediosEmUso.Count == 0 && AlergiasNovas.Count == 0
        && Medidas.Count == 0 && Retornos.Count == 0 && Faltas.Count == 0;
}

/// <summary>A regra do "O que mudou" num lugar só, sem banco: a tela da prévia e a do sistema real montam com os mesmos dados.</summary>
public static class RegrasDoQueMudou
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly TipoNoHistorico[] TiposDeDocumento =
        [TipoNoHistorico.Prescricao, TipoNoHistorico.Atestado, TipoNoHistorico.PedidoDeExame, TipoNoHistorico.Documento];

    /// <summary>
    /// Monta a comparação. Nulo quando não há atendimento finalizado antes do de agora (primeira consulta: nada a comparar) ou
    /// quando o histórico é a versão administrativa (sem prontuário).
    /// </summary>
    public static OQueMudou? Montar(HistoricoDoPaciente historico, Guid? atendimentoAtual, DateOnly hoje, SinaisNoTempo? sinais,
        IReadOnlyList<AlergiaOuProblemaNaTela> problemas, IReadOnlyList<RetornoNaTela> retornos)
    {
        ArgumentNullException.ThrowIfNull(historico);
        ArgumentNullException.ThrowIfNull(problemas);
        ArgumentNullException.ThrowIfNull(retornos);
        if (!historico.Prontuario) return null;

        var ultima = historico.Itens
            .Where(i => i.Tipo == TipoNoHistorico.Atendimento && !i.EmAberto && i.AtendimentoId is not null && i.AtendimentoId != atendimentoAtual)
            .MaxBy(i => i.Em);
        if (ultima is null) return null;

        var desde = ultima.Em;
        var dia = DateOnly.FromDateTime(desde.ToOffset(TimeSpan.FromHours(-3)).DateTime);
        // O que foi feito NA última consulta (a receita, o pedido de exame) não é novidade, mesmo com hora depois do início dela.
        bool Depois(ItemDoHistorico i) => i.Em > desde && (atendimentoAtual is null || i.AtendimentoId != atendimentoAtual)
            && (i.AtendimentoId is null || i.AtendimentoId != ultima.AtendimentoId);
        var novos = historico.Itens.Where(Depois).OrderByDescending(i => i.Em).ToList();

        var exames = novos.Where(i => i.Tipo == TipoNoHistorico.Anexo).ToList();
        var documentos = novos.Where(i => TiposDeDocumento.Contains(i.Tipo)).ToList();
        var receitados = novos.Where(i => i.Tipo == TipoNoHistorico.Prescricao && !string.IsNullOrWhiteSpace(i.Detalhe))
            .SelectMany(i => i.Detalhe!.Split(" · ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Distinct().ToList();

        var resumo = historico.Resumo;
        var remediosNovos = resumo?.AtualizadoEm is { } atualizado && atualizado > desde && !string.IsNullOrWhiteSpace(resumo.MedicamentosEmUso)
            ? resumo.MedicamentosEmUso.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
            : [];

        var alergias = problemas.Where(p => p.Tipo == TipoDeProblema.Alergia && p.Situacao == SituacaoDoProblema.Ativo && p.RegistradoEm > desde)
            .OrderBy(p => p.RegistradoEm).Select(p => p.Descricao).ToList();

        var abertos = retornos.Where(r => r.PacienteId == historico.PacienteId && r.Estado is EstadoDoRetorno.NoPrazo or EstadoDoRetorno.Vencendo or EstadoDoRetorno.Vencido)
            .OrderBy(r => r.Prazo).Select(r => new RetornoEmAberto(r.ComQuem, r.DataDeOrigem, r.Prazo, r.Estado == EstadoDoRetorno.Vencido)).ToList();

        var faltas = novos.Where(i => i.Tipo == TipoNoHistorico.Falta).ToList();

        return new OQueMudou(dia, Math.Max(0, hoje.DayNumber - dia.DayNumber), ultima.Autor, exames, documentos, receitados,
            remediosNovos, remediosNovos.Count > 0 ? resumo!.AtualizadoEm : null, remediosNovos.Count > 0 ? resumo!.AtualizadoPor : null,
            alergias, Medidas(sinais, desde), abertos, faltas);
    }

    /// <summary>Peso, pressão, IMC e glicemia: o último valor até a consulta anterior contra o mais novo depois dela.</summary>
    public static IReadOnlyList<MedidaComparada> Medidas(SinaisNoTempo? sinais, DateTimeOffset desde)
    {
        if (sinais is null) return [];
        var lista = new List<MedidaComparada>();
        Comparar(lista, "Peso", sinais.Peso, desde, v => $"{v.Valor.ToString("0.#", PtBr)} kg", (a, b) => Diferenca(b.Valor - a.Valor, "0.#", " kg"));
        Comparar(lista, "PA", sinais.Pressao, desde, v => $"{v.Valor:0}/{v.Valor2:0}",
            (a, b) => $"{Diferenca(b.Valor - a.Valor, "0", null)}/{Diferenca((b.Valor2 ?? 0) - (a.Valor2 ?? 0), "0", null)} mmHg");
        Comparar(lista, "IMC", sinais.Imc, desde, v => v.Valor.ToString("0.0", PtBr), (a, b) => Diferenca(b.Valor - a.Valor, "0.0", null));
        Comparar(lista, "Glicemia", sinais.Glicemia, desde, v => $"{v.Valor:0} mg/dL", (a, b) => Diferenca(b.Valor - a.Valor, "0", " mg/dL"));
        return lista;
    }

    private static void Comparar(List<MedidaComparada> lista, string nome, IReadOnlyList<PontoDeSinal> serie, DateTimeOffset desde,
        Func<PontoDeSinal, string> valor, Func<PontoDeSinal, PontoDeSinal, string> diferenca)
    {
        var antes = serie.Where(p => p.Em <= desde).MaxBy(p => p.Em);
        var agora = serie.Where(p => p.Em > desde).MaxBy(p => p.Em);
        if (antes is null || agora is null) return;
        lista.Add(new MedidaComparada(nome, valor(antes), valor(agora), diferenca(antes, agora), Math.Sign(agora.Valor - antes.Valor), agora.Em));
    }

    private static string Diferenca(decimal d, string formato, string? unidade) =>
        (d > 0 ? "+" : d < 0 ? "−" : "±") + Math.Abs(d).ToString(formato, PtBr) + unidade;
}
