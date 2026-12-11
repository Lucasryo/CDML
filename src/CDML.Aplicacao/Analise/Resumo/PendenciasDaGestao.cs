using System.Globalization;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Analise.Resumo;

/// <summary>
/// v115: o que pede ação fora do financeiro e entra em "Precisa de você" do Início, junto das pendências do painel: a glosa com prazo de
/// recurso vencendo ou vencido (a mesma regra do contador de Glosas no menu, <see cref="ResumoDasGlosas.PedemAcao"/>) e o repasse do mês
/// que acabou ainda sem fechamento (o "A fechar" da tela Repasses, <see cref="IServicoDeRepasses.ResumirAsync"/>). Nenhuma regra nova:
/// aqui só se escreve a linha da fila.
/// </summary>
public static class RegrasDasPendenciasDaGestao
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// As glosas na vez da clínica (sem recurso ou em preparo) com o prazo vencido ou vencendo: uma linha, com a quantidade, a glosa em
    /// aberto e o prazo mais perto. Nenhuma: nulo.
    /// </summary>
    public static Pendencia? DeGlosas(IEnumerable<LinhaDeGlosa> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var perto = linhas.Where(l => l.ParaAgir && l.PedeAcao).ToList();
        if (perto.Count == 0) return null;
        var vencidas = perto.Count(l => l.PrazoVencido);
        var proximo = perto.Where(l => !l.PrazoVencido).Min(l => l.PrazoDoRecurso);
        var apoio = proximo is { } p
            ? $"O prazo mais perto vence em {p.ToString("dd/MM", CultureInfo.InvariantCulture)}" + (vencidas > 0 ? $"; {Plural.Contagem(vencidas, "já venceu", "já venceram")}" : string.Empty)
            : vencidas == 1 ? "O prazo de recurso já venceu" : "Os prazos de recurso já venceram";
        var titulo = Plural.Palavra(perto.Count, "Glosa com prazo de recurso", "Glosas com prazo de recurso");
        return new Pendencia(TiposDePendencia.GlosasComPrazo, "Glosas", $"{Plural.Contagem(perto.Count, "glosa", "glosas")} com prazo de recurso vencendo ou vencido.",
            perto.Sum(l => l.GlosaEmAberto), perto.Min(l => l.PrazoDoRecurso), "Recorrer", null, perto.Count, titulo, apoio);
    }

    /// <summary>O repasse da competência que já pode ser fechada com valor a fechar: uma linha. Nada a fechar: nulo.</summary>
    public static Pendencia? DeRepasses(ResumoDosRepasses repasses)
    {
        ArgumentNullException.ThrowIfNull(repasses);
        if (repasses.AFechar <= 0m) return null;
        var mes = PtBr.DateTimeFormat.GetMonthName(repasses.Mes);
        var fim = new DateOnly(repasses.Ano, repasses.Mes, 1).AddMonths(1).AddDays(-1);
        var quem = Plural.Contagem(repasses.ProfissionaisAFechar, "profissional", "profissionais");
        return new Pendencia(TiposDePendencia.RepassesAFechar, "Repasses", $"Os repasses de {mes} ainda não foram fechados ({quem}).", repasses.AFechar, fim, "Fechar", null,
            repasses.ProfissionaisAFechar, $"Repasses de {mes} a fechar", $"{quem} sem fechamento");
    }
}

/// <summary>
/// v117 (TOP5 do financeiro, item 3; L4/L8 do teste de leigo): o que pede ação no dinheiro e ficava espalhado. Cada linha lê a MESMA
/// leitura da tela de origem (regra de UX 13): a faixa dos atendidos sem conta e a das devoluções de Contas a receber, e a aba A vencer
/// de Contas a pagar filtrada pelos próximos 3 dias. Aqui só se escreve a linha.
/// </summary>
public static class RegrasDosAlertasDoDinheiro
{
    /// <summary>Até quantos dias à frente a conta a pagar "vence logo".</summary>
    public const int DiasParaVencer = 3;

    public static Pendencia? DeAtendidosSemConta(IReadOnlyList<AtendidoSemConta> atendidos)
    {
        ArgumentNullException.ThrowIfNull(atendidos);
        if (atendidos.Count == 0) return null;
        var maisAntigo = atendidos.Min(a => a.Data);
        var semPreco = atendidos.Count(a => a.Valor is null);
        var apoio = $"O mais antigo é de {maisAntigo.ToString("dd/MM", CultureInfo.InvariantCulture)}" + (semPreco > 0 ? $"; {Plural.Contagem(semPreco, "sem preço na tabela", "sem preço na tabela")}" : string.Empty);
        var valor = atendidos.Where(a => a.Valor is not null).Sum(a => a.Valor!.Value);
        return new Pendencia(TiposDePendencia.AtendidosSemConta, "Contas a receber", $"{Plural.Contagem(atendidos.Count, "atendido", "atendidos")} sem conta a receber.",
            valor > 0 ? valor : null, maisAntigo, "Lançar", null, atendidos.Count, Plural.Palavra(atendidos.Count, "Atendido sem conta", "Atendidos sem conta"), apoio);
    }

    public static Pendencia? DeDevolucoes(int pacientes, decimal total)
    {
        if (pacientes == 0 || total <= 0m) return null;
        var quem = Plural.Contagem(pacientes, "paciente", "pacientes");
        return new Pendencia(TiposDePendencia.DevolverAPacientes, "Devoluções", $"Devolver {Dinheiro.Formatar(total)} a {quem}.", total, null, "Devolver", null,
            pacientes, $"Devolver {Dinheiro.Formatar(total)}", $"a {quem}");
    }

    public static Pendencia? DePagarVencendo(TotalDaAba aVencer, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(aVencer);
        if (aVencer.Quantidade == 0) return null;
        // (a leitura: as parcelas a pagar em aberto com vencimento de hoje até hoje + 3, a mesma janela da aba A vencer filtrada)
        var contas = Plural.Contagem(aVencer.Quantidade, "conta a pagar", "contas a pagar");
        return new Pendencia(TiposDePendencia.PagarVencendo, "Contas a pagar", $"{contas} {(aVencer.Quantidade == 1 ? "vence" : "vencem")} em até {DiasParaVencer} dias.",
            aVencer.Soma, hoje.AddDays(DiasParaVencer), "Pagar", null, aVencer.Quantidade, Plural.Palavra(aVencer.Quantidade, "Conta a pagar vencendo", "Contas a pagar vencendo"),
            $"até {hoje.AddDays(DiasParaVencer).ToString("dd/MM", CultureInfo.InvariantCulture)}");
    }
}

/// <summary>v118 (M7): a mescla que a recepção pediu ao gerente vira linha do "Precisa de você" de quem mescla.</summary>
public static class RegrasDosPedidosDeMescla
{
    /// <summary>Os pedidos em aberto (o cadastro que fica de cada um, o mais antigo primeiro). Nenhum: nulo. A linha leva ao mais antigo; mesclado, vem o seguinte.</summary>
    public static Pendencia? DePedidos(IReadOnlyList<(Guid PacienteId, DateTimeOffset Em)> pedidos)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        if (pedidos.Count == 0) return null;
        var n = pedidos.Count;
        return new Pendencia(TiposDePendencia.MesclasPedidas, "Pacientes", $"{Plural.Contagem(n, "cadastro duplicado", "cadastros duplicados")} para mesclar, a pedido da recepção.",
            null, null, "Conferir", pedidos[0].PacienteId, n, Plural.Palavra(n, "Mescla pedida", "Mesclas pedidas"), "a recepção achou a mesma pessoa duas vezes");
    }
}

/// <summary>As pendências de fora do financeiro que entram em "Precisa de você" (<see cref="RegrasDasPendenciasDaGestao"/>).</summary>
public interface IPendenciasDaGestao
{
    Task<IReadOnlyList<Pendencia>> ListarAsync(CancellationToken ct = default) => ListarAsync(true, ct);

    /// <summary>
    /// v117: <paramref name="comOsAlertasDoDinheiro"/> falso para o sino da moldura: os alertas do dinheiro (TOP5 item 3) moram no
    /// "Precisa de você" do Início e não somam idas ao banco a cada tela (Chefe, 07/12/2026: a Recepção do dia no número da main).
    /// </summary>
    Task<IReadOnlyList<Pendencia>> ListarAsync(bool comOsAlertasDoDinheiro, CancellationToken ct = default);
}

/// <summary>
/// Lê, em sequência, a fila de Glosas (só para quem vê o faturamento) e o resumo dos Repasses do mês que acabou (para quem vê o
/// financeiro). Quem não vê uma das duas não recebe a linha dela.
/// </summary>
public sealed class ServicoDasPendenciasDaGestao(IUsuarioAtual usuario, IRelogio relogio, IConsultasDoFaturamento? faturamento = null, IServicoDeRepasses? repasses = null,
    IAtendidosSemConta? atendidos = null, CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro? dados = null, IServicoDeRecursos? recursos = null)
    : IPendenciasDaGestao
{
    public async Task<IReadOnlyList<Pendencia>> ListarAsync(bool comOsAlertasDoDinheiro, CancellationToken ct = default)
    {
        var lista = new List<Pendencia>();
        if (faturamento is not null && usuario.Pode(PermissoesDoFaturamento.Ver)
            && RegrasDasPendenciasDaGestao.DeGlosas((await faturamento.ListarGlosasAsync(ct).ConfigureAwait(false)).Itens) is { } glosas)
        {
            lista.Add(glosas);
        }

        var anterior = relogio.Hoje.AddMonths(-1);
        if (repasses is not null && usuario.Pode(PermissoesDoFinanceiro.Ver)
            && await repasses.PodeTerAFecharAsync(anterior.Year, anterior.Month, ct).ConfigureAwait(false)
            && RegrasDasPendenciasDaGestao.DeRepasses(await repasses.ResumirAsync(anterior.Year, anterior.Month, ct).ConfigureAwait(false)) is { } repasse)
        {
            lista.Add(repasse);
        }

        // v118 (M7): os pedidos de mescla da recepção, para quem mescla (uma consulta pequena: só os pedidos em aberto).
        if (dados is not null && usuario.Pode(PermissoesDaRecepcao.MesclarPacientes))
        {
            var pedidos = await dados.ListarAsync(dados.Ler<CDML.Dominio.Recepcao.Paciente>()
                .Where(p => p.MesclaPedidaEm != null && p.MescladoNoId == null)
                .OrderBy(p => p.MesclaPedidaEm).ThenBy(p => p.Id)
                .Select(p => new { p.Id, Em = p.MesclaPedidaEm!.Value }), ct).ConfigureAwait(false);
            if (RegrasDosPedidosDeMescla.DePedidos(pedidos.Select(p => (p.Id, p.Em)).ToList()) is { } mesclas) lista.Add(mesclas);
        }

        // v117 (TOP5 item 3): os alertas do dinheiro, para quem vê o financeiro, em sequência (nunca em paralelo no mesmo contexto).
        if (comOsAlertasDoDinheiro && usuario.Pode(PermissoesDoFinanceiro.Ver) && await RecursoNoMotor.LigadoAsync(recursos, RecursosDaClinicaV117.AlertasDoDinheiro, ct).ConfigureAwait(false))
        {
            if (atendidos is not null && RegrasDosAlertasDoDinheiro.DeAtendidosSemConta(await atendidos.ListarAsync(ct).ConfigureAwait(false)) is { } semConta) lista.Add(semConta);
            if (dados is not null)
            {
                // Uma consulta para cada (o sino relê a moldura): o total a devolver e as parcelas a pagar dos próximos 3 dias.
                var (pacientes, total) = await ServicoDasDevolucoesPendentes.ResumoAsync(dados, ct).ConfigureAwait(false);
                if (RegrasDosAlertasDoDinheiro.DeDevolucoes(pacientes, total) is { } devolver) lista.Add(devolver);
                var hoje = relogio.Hoje;
                var ate = hoje.AddDays(RegrasDosAlertasDoDinheiro.DiasParaVencer);
                var saldos = await dados.ListarAsync(
                    from t in dados.Ler<Titulo>()
                    where t.Natureza == NaturezaDoTitulo.Pagar && t.CanceladoEm == null
                    from p in t.Parcelas
                    where p.ValorBaixado < p.Valor && p.Vencimento >= hoje && p.Vencimento <= ate
                    select p.Valor - p.ValorBaixado, ct).ConfigureAwait(false);
                if (RegrasDosAlertasDoDinheiro.DePagarVencendo(new TotalDaAba(AbaDasContas.AVencer, saldos.Count, saldos.Sum()), hoje) is { } vencendo) lista.Add(vencendo);
            }
        }

        return lista;
    }
}
