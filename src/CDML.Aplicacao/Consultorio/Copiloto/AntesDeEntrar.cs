using System.Globalization;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio.Copiloto;

/// <summary>A parte do resumo: diz à tela para onde a linha leva (o detalhe) e dá o marcador do teste.</summary>
public enum ParteDoAntesDeEntrar
{
    Horario = 1,
    UltimaVinda = 2,
    OQueMudou = 3,
    Alergias = 4,
    Acompanhar = 5,
    Exames = 6,
    Retorno = 7,
    Documentos = 8,
    Faltas = 9,
}

/// <summary>O peso visual da linha: normal, atenção (falta, retorno fora do prazo marcado) ou erro (alergia grave, prazo vencido).</summary>
public enum TomDaLinha
{
    Normal = 0,
    Atencao = 1,
    Erro = 2,
}

/// <summary>Uma linha do "Antes de entrar": o rótulo curto, o dado registrado e, quando há, um apoio (o começo da última evolução).</summary>
public sealed record LinhaDoAntesDeEntrar(ParteDoAntesDeEntrar Parte, string Rotulo, string Texto, string? Apoio = null, TomDaLinha Tom = TomDaLinha.Normal);

/// <summary>O horário de hoje, como a tela que abre o cartão já sabe (o tipo e a observação do agendamento).</summary>
public sealed record HorarioDeHoje(string Tipo, string? Motivo);

/// <summary>O que a tela pede. <paramref name="HistoricoJaLido"/>: o histórico que a tela já leu (não se lê nem se registra a leitura duas vezes).</summary>
public sealed record PedidoDoAntesDeEntrar(Guid PacienteId, Guid? AtendimentoId, Guid? AgendamentoId, HorarioDeHoje? Horario, HistoricoDoPaciente? HistoricoJaLido = null);

/// <summary>
/// "Antes de entrar" (v111): o que o médico lê em 20 segundos ao abrir o atendimento. Só o que está registrado, em linhas curtas;
/// nada de conduta, exame, dose ou diagnóstico sugerido (Anvisa RDC 657). <paramref name="Mudou"/> é o mesmo "O que mudou" do
/// atendimento (a tela mostra o detalhe sem ler de novo). <paramref name="Incompleto"/>: uma das leituras de apoio falhou.
/// </summary>
public sealed record AntesDeEntrar(Guid PacienteId, bool PrimeiraVez, IReadOnlyList<LinhaDoAntesDeEntrar> Linhas, OQueMudou? Mudou, bool Incompleto = false);

/// <summary>A regra do "Antes de entrar" num lugar só, sem banco: o sistema real e a prévia montam com os mesmos dados.</summary>
public static class RegrasDoAntesDeEntrar
{
    /// <summary>Faltas "recentes": as dos últimos 180 dias.</summary>
    public const int DiasDasFaltas = 180;
    private const int MaximoNaLinha = 4;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    private static readonly TipoNoHistorico[] TiposDeDocumento =
        [TipoNoHistorico.Prescricao, TipoNoHistorico.Atestado, TipoNoHistorico.PedidoDeExame, TipoNoHistorico.Documento];

    /// <summary>Nulo para quem não lê o prontuário (o histórico administrativo não vira resumo clínico).</summary>
    public static AntesDeEntrar? Montar(HistoricoDoPaciente historico, PedidoDoAntesDeEntrar pedido, DateOnly hoje, SinaisNoTempo? sinais,
        IReadOnlyList<AlergiaOuProblemaNaTela> problemas, IReadOnlyList<RetornoNaTela> retornos, IReadOnlyList<AnexoNaTela> examesTrazidos, bool incompleto = false)
    {
        ArgumentNullException.ThrowIfNull(historico);
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(problemas);
        ArgumentNullException.ThrowIfNull(retornos);
        ArgumentNullException.ThrowIfNull(examesTrazidos);
        if (!historico.Prontuario) return null;

        var linhas = new List<LinhaDoAntesDeEntrar>();
        if (pedido.Horario is { } h)
        {
            linhas.Add(new(ParteDoAntesDeEntrar.Horario, "Hoje", string.IsNullOrWhiteSpace(h.Motivo) ? h.Tipo : $"{h.Tipo} · {h.Motivo.Trim()}"));
        }

        var mudou = RegrasDoQueMudou.Montar(historico, pedido.AtendimentoId, hoje, sinais, problemas, retornos);
        var ultima = historico.Itens
            .Where(i => i.Tipo == TipoNoHistorico.Atendimento && !i.EmAberto && i.AtendimentoId is not null && i.AtendimentoId != pedido.AtendimentoId)
            .MaxBy(i => i.Em);
        if (ultima is not null && mudou is not null)
        {
            linhas.Add(new(ParteDoAntesDeEntrar.UltimaVinda, "Última vinda",
                $"{Data(mudou.UltimaConsulta)} · {mudou.ComQuem} · {HaDias(mudou.DiasDesde)}", string.IsNullOrWhiteSpace(ultima.Detalhe) ? null : ultima.Detalhe));
            if (ResumoDoQueMudou(mudou) is { } resumo) linhas.Add(new(ParteDoAntesDeEntrar.OQueMudou, "Desde então", resumo));
        }

        var ativos = problemas.Where(p => p.Situacao == SituacaoDoProblema.Ativo).ToList();
        var alergias = ativos.Where(p => p.Tipo == TipoDeProblema.Alergia).OrderByDescending(p => p.Gravidade == GravidadeDaAlergia.Grave).ThenBy(p => p.RegistradoEm).ToList();
        if (alergias.Count > 0)
        {
            linhas.Add(new(ParteDoAntesDeEntrar.Alergias, alergias.Count == 1 ? "Alergia" : "Alergias",
                Juntar(alergias.Select(a => a.Gravidade == GravidadeDaAlergia.Grave ? $"{a.Descricao} (grave)" : a.Descricao).ToList()),
                Tom: alergias.Any(a => a.Gravidade == GravidadeDaAlergia.Grave) ? TomDaLinha.Erro : TomDaLinha.Atencao));
        }

        var acompanhar = ativos.Where(p => p.Tipo != TipoDeProblema.Alergia && p.Acompanhar).OrderBy(p => p.RegistradoEm).Select(p => p.Descricao).ToList();
        if (acompanhar.Count > 0) linhas.Add(new(ParteDoAntesDeEntrar.Acompanhar, "Acompanhar", Juntar(acompanhar)));

        if (examesTrazidos.Count > 0)
        {
            linhas.Add(new(ParteDoAntesDeEntrar.Exames, "Trouxe hoje", Juntar(examesTrazidos.Select(x => x.Descricao).ToList())));
        }

        foreach (var r in retornos.Where(r => r.PacienteId == historico.PacienteId && r.Estado != EstadoDoRetorno.Dispensado).OrderBy(r => r.Prazo).Take(2))
        {
            linhas.Add(DoRetorno(r));
        }

        if (ultima is not null)
        {
            var documentos = historico.Itens.Where(i => i.AtendimentoId == ultima.AtendimentoId && TiposDeDocumento.Contains(i.Tipo)).OrderBy(i => i.Em)
                .Select(i => i.Titulo).ToList();
            if (documentos.Count > 0) linhas.Add(new(ParteDoAntesDeEntrar.Documentos, "Saiu na última vinda", Juntar(documentos)));
        }

        var faltas = historico.Itens.Where(i => i.Tipo == TipoNoHistorico.Falta && Dia(i.Em) is var d && d <= hoje && hoje.DayNumber - d.DayNumber <= DiasDasFaltas)
            .OrderByDescending(i => i.Em).ToList();
        if (faltas.Count > 0)
        {
            linhas.Add(new(ParteDoAntesDeEntrar.Faltas, faltas.Count == 1 ? "Falta recente" : "Faltas recentes",
                $"{faltas.Count.ToString(PtBr)} em 6 meses · {Juntar(faltas.Select(f => Data(Dia(f.Em))).ToList())}", Tom: TomDaLinha.Atencao));
        }

        return new AntesDeEntrar(historico.PacienteId, ultima is null, linhas, mudou, incompleto);
    }

    /// <summary>O "O que mudou" numa linha: só as contagens e as medidas (o detalhe fica no cartão dele). Retornos e faltas têm linha própria.</summary>
    public static string? ResumoDoQueMudou(OQueMudou mudou)
    {
        ArgumentNullException.ThrowIfNull(mudou);
        var partes = new List<string>();
        partes.AddRange(mudou.Medidas.Select(m => $"{m.Nome} {m.Diferenca}"));
        if (mudou.AlergiasNovas.Count > 0) partes.Add(mudou.AlergiasNovas.Count == 1 ? "1 alergia nova" : $"{mudou.AlergiasNovas.Count.ToString(PtBr)} alergias novas");
        if (mudou.Receitados.Count > 0 || mudou.RemediosEmUso.Count > 0) partes.Add("remédios atualizados");
        if (mudou.ExamesEAnexos.Count > 0) partes.Add(mudou.ExamesEAnexos.Count == 1 ? "1 exame ou arquivo" : $"{mudou.ExamesEAnexos.Count.ToString(PtBr)} exames e arquivos");
        if (mudou.Documentos.Count > 0) partes.Add(mudou.Documentos.Count == 1 ? "1 documento" : $"{mudou.Documentos.Count.ToString(PtBr)} documentos");
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    private static LinhaDoAntesDeEntrar DoRetorno(RetornoNaTela r)
    {
        // Só o direito de retorno do cadastro (o pedido do profissional saiu em 07/12/2026, dono).
        var pedido = $"Da consulta de {Data(r.DataDeOrigem)} · até {Data(r.Prazo)}";
        return r.Estado switch
        {
            EstadoDoRetorno.Marcado when r.MarcadoPara is { } dia && dia > r.Prazo =>
                new(ParteDoAntesDeEntrar.Retorno, "Retorno", $"{pedido} · marcado para {Data(dia)}, fora do prazo", Tom: TomDaLinha.Atencao),
            EstadoDoRetorno.Marcado => new(ParteDoAntesDeEntrar.Retorno, "Retorno", $"{pedido} · marcado{(r.MarcadoPara is { } dia ? $" para {Data(dia)}" : null)}, no prazo"),
            EstadoDoRetorno.Vencido => new(ParteDoAntesDeEntrar.Retorno, "Retorno", $"{pedido} · sem horário, prazo vencido", Tom: TomDaLinha.Erro),
            _ => new(ParteDoAntesDeEntrar.Retorno, "Retorno", $"{pedido} · sem horário, no prazo"),
        };
    }

    private static string Juntar(IReadOnlyList<string> itens) => itens.Count <= MaximoNaLinha
        ? string.Join(" · ", itens)
        : $"{string.Join(" · ", itens.Take(MaximoNaLinha))} e mais {(itens.Count - MaximoNaLinha).ToString(PtBr)}";

    private static string HaDias(int dias) => dias switch { 0 => "hoje", 1 => "há 1 dia", _ => $"há {dias.ToString(PtBr)} dias" };

    private static string Data(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static DateOnly Dia(DateTimeOffset em) => DateOnly.FromDateTime(em.ToOffset(Brasilia).DateTime);
}
